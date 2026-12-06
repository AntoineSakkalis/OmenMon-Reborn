  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Native NVIDIA GPU OC & Control Hub additions © 2026 AntoineSakkalis

using System;

// Main project compiles with nullable disabled; OmenMon.Tests (.NET 8) enables it.
#nullable disable

namespace OmenMon.Hardware.Gpu {

    // Target GPU clock offsets, optional core clock ceiling (0 = uncapped),
    // and optional per-mode thermal ceiling in °C (0 = off / stock 87°C).
    public struct GpuOcSettings {
        public int CoreOffsetMHz;
        public int MemOffsetMHz;
        public int MaxClockMHz;
        public int MaxTempC;

        public GpuOcSettings(int coreOffsetMHz, int memOffsetMHz, int maxClockMHz = 0, int maxTempC = 0) {
            this.CoreOffsetMHz = coreOffsetMHz;
            this.MemOffsetMHz = memOffsetMHz;
            this.MaxClockMHz = maxClockMHz;
            this.MaxTempC = maxTempC;
        }
    }

    // Live NVIDIA telemetry + active applied OC & thermal policy state.
    public struct GpuTelemetry {
        public bool Available;
        public string Name;
        public int CoreClockMHz;
        public int MemClockMHz;
        public int TempC;
        public double PowerWatts;
        public int AppliedCoreOffsetMHz;
        public int AppliedMemOffsetMHz;
        public int AppliedMaxClockMHz;
        public int HwTempLimitC;
        public int HwTempLimitMinC;
        public int HwTempLimitMaxC;
        public int TargetMaxTempC;
        public int ThermalGuardCapMHz;
        public bool HwTempPolicySupported;
        public int PcieLinkGen;
        public int PcieLinkWidth;
        public int PState;
        public int GpuUtilPct;
        public int MemUtilPct;
        public int VramUsedMB;
        public int VramTotalMB;
        public int EnforcedPowerLimitWatts;
        public ulong ThrottleReasons;
    }

    // Pure, dependency-free GPU overclock validation and unit-conversion helpers.
    // Compiled into both OmenMon (.NET 4.8) and OmenMon.Tests (.NET 8).
    public static class GpuOcLogic {

        public const int CoreOffsetMin = -500;
        public const int CoreOffsetMax = 400;
        public const int MemOffsetMin  = -500;
        public const int MemOffsetMax  = 1500;
        public const int ClockCapMin   = 1200;
        public const int ClockCapMax   = 3150;
        public const int TempLimitMin  = 60;
        public const int TempLimitMax  = 87;
        public const int ThermalGovernorFloorMHz = 900;

        public static int ClampMaxTemp(int rawTempC) {
            if(rawTempC <= 0)
                return 0;
            if(rawTempC < TempLimitMin) return TempLimitMin;
            if(rawTempC > TempLimitMax) return TempLimitMax;
            return rawTempC;
        }

        public static GpuOcSettings Clamp(GpuOcSettings raw) {
            int core = raw.CoreOffsetMHz;
            if(core < CoreOffsetMin) core = CoreOffsetMin;
            if(core > CoreOffsetMax) core = CoreOffsetMax;

            int mem = raw.MemOffsetMHz;
            if(mem < MemOffsetMin) mem = MemOffsetMin;
            if(mem > MemOffsetMax) mem = MemOffsetMax;

            int cap = raw.MaxClockMHz;
            if(cap <= 0)
                cap = 0;
            else {
                if(cap < ClockCapMin) cap = ClockCapMin;
                if(cap > ClockCapMax) cap = ClockCapMax;
            }

            int maxTemp = ClampMaxTemp(raw.MaxTempC);
            return new GpuOcSettings(core, mem, cap, maxTemp);
        }

        // Core delta in NVAPI Pstates20 is 1x kHz.
        public static int CoreOffsetToNvApiKHz(int coreMHz) {
            return coreMHz * 1000;
        }

        // Memory delta in NVAPI Pstates20 on RTX 40xx (dom=4) is 1x kHz
        // matching MSI Afterburner's Memory Clock slider (+347 MHz -> +347000 kHz -> +347 MHz NVML).
        public static int MemOffsetToNvApiKHz(int memMHz) {
            return memMHz * 1000;
        }

        public static bool IsStock(GpuOcSettings s) {
            return s.CoreOffsetMHz == 0 && s.MemOffsetMHz == 0 && s.MaxClockMHz == 0 && s.MaxTempC == 0;
        }

        // Decodes NVML nvmlDeviceGetCurrentClocksThrottleReasons bitmask into concise readable status.
        public static string FormatThrottleReasons(ulong mask) {
            if(mask == 0UL)
                return "None";
            var parts = new System.Collections.Generic.List<string>(4);
            if((mask & 0x01UL) != 0UL) parts.Add("Idle");
            if((mask & 0x02UL) != 0UL) parts.Add("App Clock");
            if((mask & 0x04UL) != 0UL) parts.Add("Power Cap");
            if((mask & 0x08UL) != 0UL) parts.Add("HW Slowdown");
            if((mask & 0x10UL) != 0UL) parts.Add("Sync Boost");
            if((mask & 0x20UL) != 0UL) parts.Add("Sw Thermal");
            if((mask & 0x40UL) != 0UL) parts.Add("HW Thermal");
            if((mask & 0x80UL) != 0UL) parts.Add("Power Brake");
            return parts.Count > 0 ? string.Join(", ", parts) : ("0x" + mask.ToString("X"));
        }

    }

    // Pure, deterministic closed-loop thermal governor using NVML core clock capping
    // to enforce GPU temperature limits below NVIDIA hardware policy minimums (e.g. 60-74°C)
    // or as a safety net if hardware PMU thermal throttling alone overshoots.
    public sealed class GpuThermalGovernor {

        private const int HysteresisDeadbandC = 2;
        private const int ReleaseCeilingMHz = 2955;

        public int TargetTempC { get; private set; }
        public int UserMaxClockMHz { get; private set; }
        public bool HwPolicyActive { get; private set; }
        public int HwTempLimitMinC { get; private set; } = 75;
        public int ActiveCapMHz { get; private set; }
        public DateTime LastAdjustUtc { get; private set; } = DateTime.MinValue;

        public bool IsEnabled => this.TargetTempC > 0;

        public void Configure(int targetTempC, int userMaxClockMHz, bool hwPolicyActive, int hwTempLimitMinC = 75) {
            int clampedTarget = GpuOcLogic.ClampMaxTemp(targetTempC);
            int clampedUserCap = userMaxClockMHz > 0
                ? Math.Max(GpuOcLogic.ClockCapMin, Math.Min(GpuOcLogic.ClockCapMax, userMaxClockMHz))
                : 0;
            int minHw = hwTempLimitMinC > 0 ? hwTempLimitMinC : 75;

            bool targetChanged = clampedTarget != this.TargetTempC;
            this.TargetTempC = clampedTarget;
            this.UserMaxClockMHz = clampedUserCap;
            this.HwPolicyActive = hwPolicyActive;
            this.HwTempLimitMinC = minHw;

            if(clampedTarget <= 0 || targetChanged)
                Reset();
        }

        public void Reset() {
            this.ActiveCapMHz = 0;
            this.LastAdjustUtc = DateTime.MinValue;
        }

        // Evaluates one thermal tick and outputs the next NVML clock cap (15 MHz grid) or release command.
        public bool Evaluate(int liveTempC, int liveCoreClockMHz, DateTime nowUtc, out int nextCapMHz, out bool releaseCap) {
            nextCapMHz = 0;
            releaseCap = false;

            if(this.TargetTempC <= 0 || liveTempC <= 0)
                return false;

            // When NVIDIA hardware thermal policy covers this temperature (e.g. >= 75°C),
            // let the GPU PMU regulate clocks with zero driver traffic unless temp exceeds Target + 1°C
            // or a software cap is already active and waiting to recover.
            if(this.HwPolicyActive
                && this.TargetTempC >= this.HwTempLimitMinC
                && liveTempC <= this.TargetTempC + 1
                && this.ActiveCapMHz == 0) {
                return false;
            }

            if(liveTempC > this.TargetTempC) {
                if(this.LastAdjustUtc != DateTime.MinValue && (nowUtc - this.LastAdjustUtc).TotalSeconds < 3.0)
                    return false;

                int overshoot = liveTempC - this.TargetTempC;
                int stepDown = Math.Min(90, Math.Max(15, overshoot * 30));

                int baseClk;
                if(this.ActiveCapMHz > 0) {
                    baseClk = this.ActiveCapMHz;
                } else if(liveCoreClockMHz > GpuOcLogic.ThermalGovernorFloorMHz) {
                    baseClk = ((liveCoreClockMHz + 7) / 15) * 15;
                    if(this.UserMaxClockMHz > 0 && baseClk > this.UserMaxClockMHz)
                        baseClk = this.UserMaxClockMHz;
                } else {
                    baseClk = this.UserMaxClockMHz > 0 ? this.UserMaxClockMHz : 2400;
                }

                nextCapMHz = Math.Max(GpuOcLogic.ThermalGovernorFloorMHz, ((baseClk - stepDown) / 15) * 15);
                this.ActiveCapMHz = nextCapMHz;
                this.LastAdjustUtc = nowUtc;
                return true;
            }

            if(liveTempC <= this.TargetTempC - HysteresisDeadbandC && this.ActiveCapMHz > 0) {
                if(this.LastAdjustUtc != DateTime.MinValue && (nowUtc - this.LastAdjustUtc).TotalSeconds < 5.0)
                    return false;

                int candidate = ((this.ActiveCapMHz + 15) / 15) * 15;
                if(this.UserMaxClockMHz > 0 && candidate >= this.UserMaxClockMHz) {
                    this.ActiveCapMHz = 0;
                    this.LastAdjustUtc = nowUtc;
                    nextCapMHz = this.UserMaxClockMHz;
                    releaseCap = false;
                    return true;
                }

                if(this.UserMaxClockMHz <= 0 && candidate >= ReleaseCeilingMHz) {
                    this.ActiveCapMHz = 0;
                    this.LastAdjustUtc = nowUtc;
                    nextCapMHz = 0;
                    releaseCap = true;
                    return true;
                }

                this.ActiveCapMHz = candidate;
                this.LastAdjustUtc = nowUtc;
                nextCapMHz = candidate;
                return true;
            }

            return false;
        }
    }

}
