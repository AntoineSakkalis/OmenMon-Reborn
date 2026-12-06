  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/
// Advanced Performance & Telemetry Helpers © 2026 AntoineSakkalis

using System;
using System.Collections.Generic;
using System.Globalization;
using OmenMon.Hardware.Bios;

// Main project compiles with nullable disabled; OmenMon.Tests (.NET 8) enables it.
#nullable disable

namespace OmenMon.Library {

    // BIOS CPU Power Limit quartet (WMI 0x29: PL1, PL2, PL4, Concurrent CPU+GPU limit).
    // A value of 0 means "unchanged" (encoded as 0xFF when calling BIOS SetCpuPower).
    public struct BiosCpuPowerLimits {
        public const int Pl1Min   = 15;
        public const int Pl1Max   = 254;
        public const int Pl2Min   = 15;
        public const int Pl2Max   = 254;
        public const int Pl4Min   = 100;
        public const int Pl4Max   = 254;
        public const int PlGpuMin = 15;
        public const int PlGpuMax = 254;

        public int Pl1;
        public int Pl2;
        public int Pl4;
        public int PlWithGpu;

        public BiosCpuPowerLimits(int pl1, int pl2 = 0, int pl4 = 0, int plWithGpu = 0) {
            this.Pl1 = pl1;
            this.Pl2 = pl2;
            this.Pl4 = pl4;
            this.PlWithGpu = plWithGpu;
        }

        public bool HasAny => this.Pl1 > 0 || this.Pl2 > 0 || this.Pl4 > 0 || this.PlWithGpu > 0;

        public static int ClampPl1(int watts) {
            if(watts <= 0) return 0;
            if(watts < Pl1Min) return Pl1Min;
            if(watts > Pl1Max) return Pl1Max;
            return watts;
        }

        public static int ClampPl2(int watts) {
            if(watts <= 0) return 0;
            if(watts < Pl2Min) return Pl2Min;
            if(watts > Pl2Max) return Pl2Max;
            return watts;
        }

        public static int ClampPl4(int watts) {
            if(watts <= 0) return 0;
            if(watts < Pl4Min) return Pl4Min;
            if(watts > Pl4Max) return Pl4Max;
            return watts;
        }

        public static int ClampPlWithGpu(int watts) {
            if(watts <= 0) return 0;
            if(watts < PlGpuMin) return PlGpuMin;
            if(watts > PlGpuMax) return PlGpuMax;
            return watts;
        }

        public BiosCpuPowerLimits Clamp() {
            return new BiosCpuPowerLimits(
                ClampPl1(this.Pl1),
                ClampPl2(this.Pl2),
                ClampPl4(this.Pl4),
                ClampPlWithGpu(this.PlWithGpu));
        }

        // Updates PL1 while preserving existing higher PL2, PL4, and CPU+GPU shared limits.
        public BiosCpuPowerLimits WithPl1Override(int newPl1) {
            int pl1 = ClampPl1(newPl1);
            int pl2 = this.Pl2 > 0 ? Math.Max(ClampPl2(this.Pl2), pl1) : 0;
            return new BiosCpuPowerLimits(
                pl1,
                pl2,
                ClampPl4(this.Pl4),
                ClampPlWithGpu(this.PlWithGpu));
        }

        public static BiosCpuPowerLimits MaxPerformancePreset() {
            return new BiosCpuPowerLimits(200, 254, 254, 254);
        }

        public BiosData.CpuPowerData ToBiosCpuPowerData() {
            var clamped = this.Clamp();
            var data = new BiosData.CpuPowerData();
            if(clamped.Pl1 > 0)
                data.Limit1 = (byte) clamped.Pl1;

            if(clamped.Pl2 > 0)
                data.Limit2 = (byte) clamped.Pl2;
            else if(clamped.Pl1 > 0 && clamped.Pl4 == 0 && clamped.PlWithGpu == 0)
                data.Limit2 = (byte) clamped.Pl1; // Preserve legacy SetCpuPower1 behavior

            if(clamped.Pl4 > 0)
                data.Limit4 = (byte) clamped.Pl4;

            if(clamped.PlWithGpu > 0)
                data.LimitWithGpu = (byte) clamped.PlWithGpu;

            return data;
        }
    }

    // Windows PowrProf Processor/PCIe AC values (native PowerReadACValueIndex/PowerWriteACValueIndex).
    // -1 marks any field as "unset / leave unchanged".
    public struct PowerPlanTuningValues {
        public int CoreParkingMinPct; // 0..100 (100 = all cores unparked)
        public int EppPct;            // 0..100 (0 = max perf, 100 = max power save)
        public int HeteroPolicy;      // 1=PerformantOnly, 2=PreferPerformant, 4=PreferEfficient, 5=Auto
        public int BoostMode;         // 0=Disabled, 1=Enabled, 2=Aggressive, 4=EffAggressive
        public int PcieAspm;          // 0=Off, 1=Moderate, 2=MaxPowerSavings

        public static PowerPlanTuningValues Unset() {
            return new PowerPlanTuningValues {
                CoreParkingMinPct = -1,
                EppPct = -1,
                HeteroPolicy = -1,
                BoostMode = -1,
                PcieAspm = -1
            };
        }

        public static PowerPlanTuningValues GamingPreset() {
            return new PowerPlanTuningValues {
                CoreParkingMinPct = 100,
                EppPct = 0,
                HeteroPolicy = 2,
                BoostMode = 2,
                PcieAspm = 0
            };
        }

        public static PowerPlanTuningValues EcoPreset() {
            return new PowerPlanTuningValues {
                CoreParkingMinPct = 10,
                EppPct = 80,
                HeteroPolicy = 5,
                BoostMode = 0,
                PcieAspm = 2
            };
        }

        public PowerPlanTuningValues Clamp() {
            return new PowerPlanTuningValues {
                CoreParkingMinPct = ClampRange(this.CoreParkingMinPct, 0, 100),
                EppPct = ClampRange(this.EppPct, 0, 100),
                HeteroPolicy = ClampRange(this.HeteroPolicy, 0, 5),
                BoostMode = ClampRange(this.BoostMode, 0, 6),
                PcieAspm = ClampRange(this.PcieAspm, 0, 2)
            };
        }

        public string FormatSummary() {
            string park = this.CoreParkingMinPct >= 0 ? (this.CoreParkingMinPct + "%") : "Unk";
            string epp = this.EppPct >= 0 ? (this.EppPct + "%") : "Unk";
            string boost;
            switch(this.BoostMode) {
                case 0: boost = "Off"; break;
                case 1: boost = "On"; break;
                case 2: boost = "Agg"; break;
                case 3: boost = "EffOn"; break;
                case 4: boost = "EffAgg"; break;
                case 5: boost = "AggGuar"; break;
                case 6: boost = "EffAggGuar"; break;
                default: boost = this.BoostMode > 6 ? this.BoostMode.ToString(CultureInfo.InvariantCulture) : "Unk"; break;
            }
            string baseStr = string.Format("MinCores {0} • EPP {1} • Boost {2}", park, epp, boost);
            if(this.HeteroPolicy >= 0) {
                string hetero;
                switch(this.HeteroPolicy) {
                    case 1: hetero = "P-Only"; break;
                    case 2: hetero = "Pref-P"; break;
                    case 4: hetero = "Pref-E"; break;
                    case 5: hetero = "AutoPE"; break;
                    default: hetero = "H" + this.HeteroPolicy.ToString(CultureInfo.InvariantCulture); break;
                }
                baseStr += " • " + hetero;
            }
            if(this.PcieAspm >= 0) {
                string aspm = this.PcieAspm == 0 ? "Off" : (this.PcieAspm == 2 ? "Max" : "Mod");
                baseStr += " • ASPM " + aspm;
            }
            return baseStr;
        }

        private static int ClampRange(int val, int min, int max) {
            if(val < 0) return -1;
            if(val < min) return min;
            if(val > max) return max;
            return val;
        }
    }

    // Native NVIDIA Driver Settings (NVAPI DRS) global profile state.
    public struct NvDrsState {
        public const uint SettingCudaForceP2State    = 0x5016ECE0u;
        public const uint SettingPowerManagementMode = 0x1057EB71u;

        public const uint PowerModeAdaptive = 0u;
        public const uint PowerModeMaxPerf  = 1u;
        public const uint PowerModeNormal   = 5u;

        public bool Available;
        public bool CudaForceP2Off;
        public uint PowerManagementMode;
    }

    public sealed class ThrottleStopAuditResult {
        public bool Found;
        public int ActiveProfileIndex;
        public string ActiveProfileName = "";
        public readonly List<string> Findings = new List<string>();
        public string Summary = "No ThrottleStop.ini loaded";
    }

    // Read-only pure parser highlighting common hidden CPU/power bottlenecks in ThrottleStop.ini.
    public static class ThrottleStopIniAuditor {

        public static ThrottleStopAuditResult Analyze(string iniContent) {
            var res = new ThrottleStopAuditResult();
            if(string.IsNullOrWhiteSpace(iniContent)) {
                res.Summary = "ThrottleStop.ini not found";
                return res;
            }

            res.Found = true;
            var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = iniContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach(string raw in lines) {
                string line = raw.Trim();
                if(line.Length == 0 || line[0] == ';' || line[0] == '[' || line[0] == '#')
                    continue;
                int eq = line.IndexOf('=');
                if(eq <= 0)
                    continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                kv[key] = val;
            }

            int profIdx = ParseInt(kv, "Profile", 0);
            if(profIdx < 0) profIdx = 0;
            if(profIdx > 3) profIdx = 3;
            res.ActiveProfileIndex = profIdx;

            string pNameKey = "ProfileName" + (profIdx + 1);
            string profName;
            if(kv.TryGetValue(pNameKey, out profName) && !string.IsNullOrWhiteSpace(profName))
                res.ActiveProfileName = profName.Trim();
            else
                res.ActiveProfileName = "Profile " + (profIdx + 1);

            int syncMmio = ParseInt(kv, "SyncMMIO", -1);
            int lockPl = ParseInt(kv, "LockPowerLimits", -1);
            if(syncMmio == 0)
                res.Findings.Add("SyncMMIO=0 (EC can clamp MMIO PL)");
            else if(lockPl == 0 && syncMmio < 0)
                res.Findings.Add("LockPL=0");

            // Core IccMax on active profile: TS 9.6+ encodes bit 10 (0x400) = Unlock, bits 0..9 = IccMax * 4 (max 0x3FF = 255.75A)
            int iccRaw = ParseInt(kv, "IccMaxNew0" + profIdx, -1);
            if(iccRaw >= 0) {
                bool iccUnlocked = (iccRaw & 0x400) != 0;
                double iccAmps = (iccRaw & 0x3FF) / 4.0;
                if(!iccUnlocked && iccAmps > 0 && iccAmps < 250.0)
                    res.Findings.Add(string.Format(CultureInfo.InvariantCulture, "Core IccMax={0:0.#}A (locked)", iccAmps));
                else if(iccUnlocked && iccAmps > 0 && iccAmps < 250.0)
                    res.Findings.Add(string.Format(CultureInfo.InvariantCulture, "Core IccMax={0:0.#}A (<255.8A)", iccAmps));
            }

            int sstEpp = ParseInt(kv, "SSTEPP", 0);
            int eppVal = ParseInt(kv, "EnPerfPref" + profIdx, -1);
            if(sstEpp != 0 && eppVal > 32)
                res.Findings.Add("EPP=" + eppVal + " (slow ramp)");

            int profBit = 1 << profIdx;
            int vmax = ParseInt(kv, "VMaxStress", 0);
            if((vmax & profBit) != 0)
                res.Findings.Add("VMaxStress ON (clips boost)");

            int tvBoost = ParseInt(kv, "TVBoost", 0);
            if((tvBoost & profBit) != 0)
                res.Findings.Add("TVBoost ON (>70°C bin drop)");

            int ringDownBin = ParseInt(kv, "RingDownBin", 0);
            if((ringDownBin & profBit) != 0)
                res.Findings.Add("RingDownBin ON");

            int unlockCoreUv = ParseInt(kv, "UnlockVoltage0" + profIdx, -1);
            if(unlockCoreUv == 0)
                res.Findings.Add("Core UV disabled");

            int prochotRaw = ParseInt(kv, "PROCHOT_Offset" + profIdx, -1);
            if(prochotRaw < 0)
                prochotRaw = ParseInt(kv, "PROCHOT_Offset", 0);
            int prochotOffC = prochotRaw & 0x3F;
            if(prochotOffC > 0)
                res.Findings.Add("PROCHOT -" + prochotOffC + "°C");

            if(res.Findings.Count == 0) {
                res.Summary = string.Format(
                    "Active #{0} ({1}): Clean — no obvious caps detected",
                    profIdx + 1, res.ActiveProfileName);
            } else {
                res.Summary = string.Format(
                    "Active #{0} ({1}): {2}",
                    profIdx + 1, res.ActiveProfileName, string.Join(" • ", res.Findings));
            }
            return res;
        }

        private static int ParseInt(Dictionary<string, string> kv, string key, int defVal) {
            string s;
            if(!kv.TryGetValue(key, out s) || string.IsNullOrWhiteSpace(s))
                return defVal;

            s = s.Trim();
            if(s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                int hv;
                if(int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hv))
                    return hv;
                return defVal;
            }

            int iv;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) ? iv : defVal;
        }
    }

}
