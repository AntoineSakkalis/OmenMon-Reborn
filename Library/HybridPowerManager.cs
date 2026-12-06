// Main project compiles with nullable disabled; OmenMon.Tests (.NET 8) enables it.
#nullable disable

using System;
using System.Globalization;
using OmenMon.Hardware.Gpu;

namespace OmenMon.Library {

    public enum HybridPowerPriority {
        GpuPriority = 0,
        Balanced    = 1,
        CpuPriority = 2
    }

    public struct BatteryPowerReading {
        public bool Available;
        public bool PowerOnline;
        public bool Charging;
        public bool Discharging;
        public int Percent;
        public double DrainWatts;
        public double ChargeWatts;
    }

    public struct HybridPowerAction {
        public bool ApplyCpuLimits;
        public BiosCpuPowerLimits TargetCpuLimits;
        public bool ApplyGpuClockCap;
        public int TargetGpuClockMHz;
        public bool ReleaseGpuClockCap;
        public bool RestoreBaseline;
        public string StatusMessage;
    }

    // Dynamic Combined CPU+GPU & Hybrid Battery-Drain Manager.
    // Allows hybrid battery assist down to MinBatteryFloorPct (e.g. 50%) so gaming/load keeps
    // maximum performance while plenty of battery headroom remains, then smoothly steps down
    // CPU PL1/PL2/GPU+ (and/or GPU clock cap by Priority) to stop battery drain or stay within
    // CombinedBudgetWatts, restoring full baseline once recovered above Floor + Hysteresis.
    public sealed class HybridPowerManager {

        public const int MinFloorPct         = 20;
        public const int MaxFloorPct         = 95;
        public const int DefaultFloorPct     = 50;

        public const int MinHysteresisPct    = 2;
        public const int MaxHysteresisPct    = 20;
        public const int DefaultHysteresisPct = 5;

        public const int MinBudgetW          = 180;
        public const int MaxBudgetW          = 330;

        public const int MinCpuFloorW        = 25;
        public const int MaxCpuFloorW        = 120;
        public const int DefaultCpuFloorW    = 45;

        public const int GpuClockFloorMHz    = 1500;
        public const int StepCooldownSeconds = 8;

        private readonly object _lock = new object();

        private bool _enabled;
        private int _minBatteryFloorPct = DefaultFloorPct;
        private int _hysteresisPct = DefaultHysteresisPct;
        private int _combinedBudgetWatts = 0; // 0 = battery-floor-only mode
        private int _minCpuPl1Watts = DefaultCpuFloorW;
        private HybridPowerPriority _priority = HybridPowerPriority.GpuPriority;

        private bool _isLimiting;
        private int _currentCpuPl1Cap;
        private int _currentGpuClockCapMHz;
        private DateTime _lastActionUtc = DateTime.MinValue;
        private string _lastStatusText = "Disabled";

        public bool IsEnabled {
            get { lock(_lock) { return _enabled; } }
        }

        public int MinBatteryFloorPct {
            get { lock(_lock) { return _minBatteryFloorPct; } }
        }

        public int HysteresisPct {
            get { lock(_lock) { return _hysteresisPct; } }
        }

        public int CombinedBudgetWatts {
            get { lock(_lock) { return _combinedBudgetWatts; } }
        }

        public int MinCpuPl1Watts {
            get { lock(_lock) { return _minCpuPl1Watts; } }
        }

        public HybridPowerPriority Priority {
            get { lock(_lock) { return _priority; } }
        }

        public bool IsLimiting {
            get { lock(_lock) { return _isLimiting; } }
        }

        public int CurrentCpuPl1Cap {
            get { lock(_lock) { return _currentCpuPl1Cap; } }
        }

        public int CurrentGpuClockCapMHz {
            get { lock(_lock) { return _currentGpuClockCapMHz; } }
        }

        public string LastStatusText {
            get { lock(_lock) { return _lastStatusText; } }
        }

        public static HybridPowerPriority ParsePriority(string raw) {
            if(string.IsNullOrWhiteSpace(raw))
                return HybridPowerPriority.GpuPriority;
            string s = raw.Trim();
            if(string.Equals(s, "CpuPriority", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "CPU", StringComparison.OrdinalIgnoreCase))
                return HybridPowerPriority.CpuPriority;
            if(string.Equals(s, "Balanced", StringComparison.OrdinalIgnoreCase))
                return HybridPowerPriority.Balanced;
            return HybridPowerPriority.GpuPriority;
        }

        public void Configure(
            bool enabled,
            int minBatteryFloorPct,
            int hysteresisPct,
            int combinedBudgetWatts,
            int minCpuPl1Watts,
            HybridPowerPriority priority) {

            lock(_lock) {
                _enabled = enabled;
                _minBatteryFloorPct = ClampInt(minBatteryFloorPct, MinFloorPct, MaxFloorPct);
                _hysteresisPct = ClampInt(hysteresisPct, MinHysteresisPct, MaxHysteresisPct);
                _combinedBudgetWatts = combinedBudgetWatts <= 0 ? 0 : ClampInt(combinedBudgetWatts, MinBudgetW, MaxBudgetW);
                _minCpuPl1Watts = ClampInt(minCpuPl1Watts, MinCpuFloorW, MaxCpuFloorW);
                _priority = priority;

                if(!_enabled && !_isLimiting)
                    _lastStatusText = "Disabled";
            }
        }

        public void ResetLimitingState() {
            lock(_lock) {
                _isLimiting = false;
                _currentCpuPl1Cap = 0;
                _currentGpuClockCapMHz = 0;
                _lastActionUtc = DateTime.MinValue;
            }
        }

        public bool Evaluate(
            bool onAc,
            int batteryPct,
            double drainWatts,
            double gpuWatts,
            int liveGpuCoreMHz,
            BiosCpuPowerLimits baselineCpu,
            int userGpuCapMHz,
            DateTime utcNow,
            out HybridPowerAction action) {

            action = default(HybridPowerAction);

            lock(_lock) {
                if(!_enabled || !onAc) {
                    string idleMsg = !_enabled ? "Disabled" : "On battery (manager paused)";
                    if(_isLimiting) {
                        _isLimiting = false;
                        _currentCpuPl1Cap = 0;
                        _currentGpuClockCapMHz = 0;
                        _lastActionUtc = utcNow;
                        _lastStatusText = idleMsg;
                        action.RestoreBaseline = true;
                        action.ReleaseGpuClockCap = true;
                        action.StatusMessage = idleMsg;
                        return true;
                    }
                    _lastStatusText = idleMsg;
                    return false;
                }

                int basePl1   = baselineCpu.Pl1 > 0 ? baselineCpu.Pl1 : 150;
                int basePl2   = baselineCpu.Pl2 > 0 ? baselineCpu.Pl2 : Math.Max(basePl1, 150);
                int basePl4   = baselineCpu.Pl4 > 0 ? baselineCpu.Pl4 : 254;
                int basePlGpu = baselineCpu.PlWithGpu > 0 ? baselineCpu.PlWithGpu : basePl1;

                bool belowOrAtFloor = batteryPct > 0 && batteryPct <= _minBatteryFloorPct;
                bool draining = drainWatts > 2.0;
                int activeCpuEstimate = (_isLimiting && _currentCpuPl1Cap > 0) ? _currentCpuPl1Cap : basePl1;
                bool overCombinedBudget = _combinedBudgetWatts > 0
                    && gpuWatts > 0
                    && (gpuWatts + activeCpuEstimate) > _combinedBudgetWatts
                    && draining;

                int recoverPct = Math.Min(100, _minBatteryFloorPct + _hysteresisPct);
                bool recovered = (batteryPct <= 0 || batteryPct >= recoverPct) && !draining && !overCombinedBudget;

                if(!_isLimiting) {
                    bool shouldEngage = (belowOrAtFloor && (draining || batteryPct < _minBatteryFloorPct)) || overCombinedBudget;
                    if(!shouldEngage) {
                        _lastStatusText = draining
                            ? string.Format(CultureInfo.InvariantCulture,
                                "Allowing hybrid drain (Bat {0}% > {1}% floor, -{2:F0}W)",
                                batteryPct, _minBatteryFloorPct, drainWatts)
                            : string.Format(CultureInfo.InvariantCulture,
                                "Full performance (Bat {0}%, AC OK)",
                                batteryPct > 0 ? batteryPct : 100);
                        return false;
                    }
                } else {
                    if(recovered) {
                        if(_lastActionUtc != DateTime.MinValue && (utcNow - _lastActionUtc).TotalSeconds < StepCooldownSeconds) {
                            _lastStatusText = BuildLimitingStatus(batteryPct, drainWatts, gpuWatts, basePl1);
                            return false;
                        }
                        _isLimiting = false;
                        _currentCpuPl1Cap = 0;
                        _currentGpuClockCapMHz = 0;
                        _lastActionUtc = utcNow;
                        string recMsg = string.Format(CultureInfo.InvariantCulture,
                            "Restored full performance (Bat {0}% >= {1}%)", batteryPct, recoverPct);
                        _lastStatusText = recMsg;
                        action.RestoreBaseline = true;
                        action.ReleaseGpuClockCap = true;
                        action.StatusMessage = recMsg;
                        return true;
                    }

                    bool stillNeedTightening = (belowOrAtFloor && draining) || overCombinedBudget;
                    if(!stillNeedTightening) {
                        _lastStatusText = string.Format(CultureInfo.InvariantCulture,
                            "Holding cap until Bat {0}% (now {1}%, CPU {2}W{3})",
                            recoverPct,
                            batteryPct,
                            _currentCpuPl1Cap > 0 ? _currentCpuPl1Cap : basePl1,
                            _currentGpuClockCapMHz > 0 ? (", GPU " + _currentGpuClockCapMHz + "MHz") : "");
                        return false;
                    }

                    if(_lastActionUtc != DateTime.MinValue && (utcNow - _lastActionUtc).TotalSeconds < StepCooldownSeconds) {
                        _lastStatusText = BuildLimitingStatus(batteryPct, drainWatts, gpuWatts, basePl1);
                        return false;
                    }
                }

                bool firstEngage = !_isLimiting;
                int prevCpuCap = _currentCpuPl1Cap > 0 ? _currentCpuPl1Cap : basePl1;
                int prevGpuCap = _currentGpuClockCapMHz;

                int nextCpuCap = prevCpuCap;
                int nextGpuCap = prevGpuCap;
                bool cpuChanged = false;
                bool gpuChanged = false;

                int desiredCpuByBudget = _minCpuPl1Watts;
                if(overCombinedBudget) {
                    int headroom = (int)Math.Round(_combinedBudgetWatts - gpuWatts);
                    desiredCpuByBudget = Math.Max(_minCpuPl1Watts, Math.Min(basePl1, headroom));
                }

                if(_priority == HybridPowerPriority.GpuPriority) {
                    if(prevCpuCap > _minCpuPl1Watts) {
                        int stepDown = prevCpuCap - 15;
                        int target = overCombinedBudget ? Math.Min(stepDown, desiredCpuByBudget) : stepDown;
                        nextCpuCap = Math.Max(_minCpuPl1Watts, Math.Min(prevCpuCap - 5, target));
                        cpuChanged = nextCpuCap != prevCpuCap;
                    } else if(drainWatts > 5.0 || (firstEngage && overCombinedBudget && prevCpuCap <= _minCpuPl1Watts)) {
                        nextGpuCap = ComputeSteppedGpuClockCap(prevGpuCap, liveGpuCoreMHz, GpuClockFloorMHz, userGpuCapMHz);
                        gpuChanged = nextGpuCap > 0 && nextGpuCap != prevGpuCap;
                    }
                } else if(_priority == HybridPowerPriority.Balanced) {
                    if(prevCpuCap > _minCpuPl1Watts) {
                        int stepDown = prevCpuCap - 15;
                        int target = overCombinedBudget ? Math.Min(stepDown, desiredCpuByBudget) : stepDown;
                        nextCpuCap = Math.Max(_minCpuPl1Watts, Math.Min(prevCpuCap - 5, target));
                        cpuChanged = nextCpuCap != prevCpuCap;
                    }
                    if(drainWatts > 10.0) {
                        int balancedGpuFloor = Math.Max(GpuClockFloorMHz, 1650);
                        int stepped = ComputeSteppedGpuClockCap(prevGpuCap, liveGpuCoreMHz, balancedGpuFloor, userGpuCapMHz);
                        if(stepped > 0 && stepped != prevGpuCap) {
                            nextGpuCap = stepped;
                            gpuChanged = true;
                        }
                    }
                } else {
                    // CpuPriority: trim GPU boost first down to floor, then trim CPU PL1 if still draining
                    int steppedGpu = ComputeSteppedGpuClockCap(prevGpuCap, liveGpuCoreMHz, GpuClockFloorMHz, userGpuCapMHz);
                    if(steppedGpu > 0 && steppedGpu != prevGpuCap) {
                        nextGpuCap = steppedGpu;
                        gpuChanged = true;
                    } else if(drainWatts > 5.0 && prevCpuCap > _minCpuPl1Watts) {
                        nextCpuCap = Math.Max(_minCpuPl1Watts, prevCpuCap - 15);
                        cpuChanged = nextCpuCap != prevCpuCap;
                    }
                }

                if(!cpuChanged && !gpuChanged) {
                    if(firstEngage) {
                        _isLimiting = true;
                        _lastActionUtc = utcNow;
                    }
                    _lastStatusText = BuildLimitingStatus(batteryPct, drainWatts, gpuWatts, basePl1);
                    return false;
                }

                _isLimiting = true;
                _lastActionUtc = utcNow;

                if(cpuChanged) {
                    _currentCpuPl1Cap = nextCpuCap;
                    action.ApplyCpuLimits = true;
                    action.TargetCpuLimits = new BiosCpuPowerLimits(
                        nextCpuCap,
                        Math.Max(nextCpuCap, Math.Min(basePl2, nextCpuCap + 15)),
                        basePl4,
                        Math.Min(basePlGpu, nextCpuCap));
                }

                if(gpuChanged) {
                    _currentGpuClockCapMHz = nextGpuCap;
                    action.ApplyGpuClockCap = true;
                    action.TargetGpuClockMHz = nextGpuCap;
                }

                string status = BuildLimitingStatus(batteryPct, drainWatts, gpuWatts, basePl1);
                _lastStatusText = status;
                action.StatusMessage = status;
                return true;
            }
        }

        private string BuildLimitingStatus(int batteryPct, double drainWatts, double gpuWatts, int basePl1) {
            int cpuShown = _currentCpuPl1Cap > 0 ? _currentCpuPl1Cap : basePl1;
            string gpuPart = _currentGpuClockCapMHz > 0 ? (", GPU " + _currentGpuClockCapMHz + "MHz") : "";
            string drainPart = drainWatts > 0.5 ? string.Format(CultureInfo.InvariantCulture, " (-{0:F0}W)", drainWatts) : "";
            return string.Format(CultureInfo.InvariantCulture,
                "Limiting at Bat {0}%{1}: CPU {2}W{3}",
                batteryPct, drainPart, cpuShown, gpuPart);
        }

        private static int ComputeSteppedGpuClockCap(int currentCapMHz, int liveCoreMHz, int floorMHz, int userCapMHz) {
            int ceiling = userCapMHz > 0 ? Math.Min(GpuOcLogic.ClockCapMax, userCapMHz) : GpuOcLogic.ClockCapMax;
            int effectiveFloor = Math.Min(floorMHz, ceiling);

            int seed = currentCapMHz > 0
                ? (currentCapMHz - 45)
                : (liveCoreMHz > effectiveFloor + 60 ? (liveCoreMHz - 45) : Math.Min(ceiling, 2200));

            int clamped = Math.Max(effectiveFloor, Math.Min(ceiling, seed));
            return clamped;
        }

        private static int ClampInt(int val, int min, int max) {
            if(val < min) return min;
            if(val > max) return max;
            return val;
        }
    }

}
