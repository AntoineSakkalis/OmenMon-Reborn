  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Native NVIDIA GPU OC & Control Hub additions © 2026 AntoineSakkalis

using System;

// Main project compiles with nullable disabled; OmenMon.Tests (.NET 8) enables it.
#nullable disable

namespace OmenMon.Hardware.Gpu {

    // Target GPU clock offsets & optional core clock ceiling (0 = uncapped).
    public struct GpuOcSettings {
        public int CoreOffsetMHz;
        public int MemOffsetMHz;
        public int MaxClockMHz;

        public GpuOcSettings(int coreOffsetMHz, int memOffsetMHz, int maxClockMHz = 0) {
            this.CoreOffsetMHz = coreOffsetMHz;
            this.MemOffsetMHz = memOffsetMHz;
            this.MaxClockMHz = maxClockMHz;
        }
    }

    // Live NVIDIA telemetry + active applied OC state.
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

            return new GpuOcSettings(core, mem, cap);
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
            return s.CoreOffsetMHz == 0 && s.MemOffsetMHz == 0 && s.MaxClockMHz == 0;
        }

    }

}
