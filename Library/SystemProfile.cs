  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// System Profiles & Control Pipe protocol additions © 2026 AntoineSakkalis

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Main project compiles with nullable disabled; OmenMon.Tests (.NET 8) enables it.
#nullable disable

namespace OmenMon.Library {

#region Data Models
    // Defines a one-click full-PC profile combining fan program, Windows power plan,
    // BIOS CPU PL1, GPU power preset, optional Nvpwr wattage target, refresh rate, and
    // optional companion executable launch.
    public sealed class SystemProfileData {
        public string Name = "";
        public string FanProgram = "";      // Fan program name from <FanPrograms> (empty = unchanged)
        public string PowerPlan = "";       // Windows power plan GUID or friendly name (empty = unchanged)
        public int CpuPl1 = 0;              // BIOS CPU PL1 [W] (0 = unchanged)
        public int? CpuPl2;                 // Optional BIOS CPU PL2 short boost [W] (null/0 = unchanged or mirrors PL1)
        public int? CpuPl4;                 // Optional BIOS CPU PL4 peak electrical limit [W] (null/0 = unchanged)
        public int? CpuPlWithGpu;           // Optional BIOS concurrent CPU+GPU power limit [W] (null/0 = unchanged)
        public string GpuPower = "";        // Minimum | Medium | Maximum (empty = unchanged)
        public int NvpwrWatts = 0;          // 0 = unchanged, -1 = restore stock (175W), 150..225 = target [W]
        public int RefreshRate = 0;         // Display refresh rate [Hz] (0 = unchanged)
        public string LaunchExe = "";       // Optional companion exe to ensure running (empty = none)
        public bool LaunchMinimized = true;
        public int? GpuCoreOffset;          // Optional GPU Core MHz offset (null = unchanged, 0 = stock)
        public int? GpuMemOffset;           // Optional GPU Mem MHz offset (null = unchanged, 0 = stock)
        public int? GpuMaxClock;            // Optional GPU Core cap MHz (null = unchanged, 0 = uncapped)
        public int? GpuMaxTemp;             // Optional GPU Max Temp °C (null = unchanged, 0 = Off/Stock, 60..87 = target)
        public int? GpuSmartVramLockMHz;    // Optional core-only Smart VRAM lock MHz (null = unchanged, 0 = Off/Unlock, 810 = PearlHash boost)
        public bool? HighResTimer;          // Optional 0.5 ms Windows timer resolution while profile is active
        public bool? GamingPowerTweaks;     // Optional PowrProf Gaming tuning (Unpark/EPP=0/HeteroP/ASPM Off) on apply
        public bool? Caffeine;              // Optional Keep Awake override while profile is active (null = unchanged)
        public bool? CudaForceP2Off;        // Optional NVAPI DRS CUDA Force P2 State = Off override (null = unchanged)
        public bool? BiosIdleMode;          // Optional HP BIOS Idle Mode override (null = unchanged)
    }

    // Represents an installed Windows power scheme.
    public struct PowerPlanEntry {
        public Guid Guid;
        public string Name;
        public bool IsActive;

        public PowerPlanEntry(Guid guid, string name, bool isActive = false) {
            this.Guid = guid;
            this.Name = name ?? "";
            this.IsActive = isActive;
        }
    }

    // Parsed line-delimited JSON command received over \\.\pipe\OmenMon_Control.
    public sealed class ControlCommand {
        public string Cmd = "";
        public string Name = "";
        public string Guid = "";
        public string Level = "";
        public int? Pl1;
        public int? Pl2;
        public int? Pl4;
        public int? PlWithGpu;
        public int? Watts;
        public int? Hz;
        public int? Cpu;
        public int? Gpu;
        public int? Core;
        public int? Mem;
        public int? MaxClock;
        public int? MaxTemp;
        public string Profile = "";
        public string Preset = "";
        public bool? CudaP2Off;
        public int? NvPowerMode;
        public int? FloorPct;
        public int? BudgetWatts;
        public int? MinCpuPl1;
        public string Priority = "";
        public bool? Enabled;
        public bool? Reset;
    }
#endregion

#region Pure Protocol & Resolution Helpers
    // Dependency-free helpers compiled into both OmenMon (.NET 4.8) and OmenMon.Tests (.NET 8):
    //   - Power plan deduplication & GUID/name resolution
    //   - System profile lookup with friendly/scheduler alias normalization
    //   - Minimal zero-dependency JSON parser & serializer for \\.\pipe\OmenMon_Control
    public static class ControlProtocol {

        // Standard Windows power plan GUIDs prioritized when deduplicating identical names.
        public static readonly Guid GuidBalanced        = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        public static readonly Guid GuidHighPerformance = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        public static readonly Guid GuidPowerSaver      = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");
        public static readonly Guid GuidUltimatePerf    = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");

        // Deduplicates installed Windows power plans by friendly name (many laptops accumulate
        // 10+ identical "Ultimate Performance" / "High performance" copies), always keeping:
        //   1. The currently active scheme
        //   2. Well-known built-in Windows GUIDs
        //   3. First seen entry for that name
        public static List<PowerPlanEntry> DeduplicatePowerPlans(
            IEnumerable<PowerPlanEntry> plans,
            Guid activeGuid) {

            var byName = new Dictionary<string, PowerPlanEntry>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();

            if(plans != null) {
                foreach(var raw in plans) {
                    string name = string.IsNullOrWhiteSpace(raw.Name) ? raw.Guid.ToString() : raw.Name.Trim();
                    bool isActive = raw.Guid == activeGuid;
                    var candidate = new PowerPlanEntry(raw.Guid, name, isActive);

                    if(!byName.ContainsKey(name)) {
                        byName[name] = candidate;
                        order.Add(name);
                    } else {
                        var existing = byName[name];
                        if(PowerPlanPriority(candidate) > PowerPlanPriority(existing))
                            byName[name] = candidate;
                    }
                }
            }

            var result = new List<PowerPlanEntry>(order.Count);
            foreach(string key in order)
                result.Add(byName[key]);

            // Sort with active plan first, then alphabetically for a clean tray submenu.
            result.Sort((a, b) => {
                if(a.IsActive != b.IsActive)
                    return a.IsActive ? -1 : 1;
                return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            });
            return result;
        }

        private static int PowerPlanPriority(PowerPlanEntry e) {
            if(e.IsActive) return 100;
            if(e.Guid == GuidBalanced || e.Guid == GuidHighPerformance
                || e.Guid == GuidPowerSaver || e.Guid == GuidUltimatePerf)
                return 50;
            return 10;
        }

        private static readonly string[] CuratedPowerPlanOrder = new string[] {
            "Kryptex Min-CPU",
            "High performance",
            "Balanced",
            "Power saver"
        };

        private static bool IsCuratedPowerPlanName(string name) {
            if(string.IsNullOrWhiteSpace(name))
                return false;
            for(int i = 0; i < CuratedPowerPlanOrder.Length; i++) {
                if(string.Equals(name.Trim(), CuratedPowerPlanOrder[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsKnownBloatPowerPlanName(string name) {
            if(string.IsNullOrWhiteSpace(name))
                return false;
            string n = name.Trim();
            return n.IndexOf("Driver Booster", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("ChrisTitus", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(n, "Ultimate Performance", StringComparison.OrdinalIgnoreCase);
        }

        // Returns a clean curated subset of useful unique Windows power plans in consistent priority order:
        // Kryptex Min-CPU, High performance, Balanced, Power saver, plus the active plan if custom.
        // Falls back to unique non-bloat deduplicated plans if none of the curated names exist (e.g. localized OS).
        public static List<PowerPlanEntry> FilterCuratedPowerPlans(
            IEnumerable<PowerPlanEntry> rawPlans,
            Guid activeGuid) {

            var deduped = DeduplicatePowerPlans(rawPlans, activeGuid);
            var byName = new Dictionary<string, PowerPlanEntry>(StringComparer.OrdinalIgnoreCase);
            PowerPlanEntry? activeEntry = null;

            foreach(var p in deduped) {
                string cleanName = (p.Name ?? "").Trim();
                if(!byName.ContainsKey(cleanName))
                    byName[cleanName] = p;
                if(p.IsActive || p.Guid == activeGuid)
                    activeEntry = new PowerPlanEntry(p.Guid, p.Name, true);
            }

            var curated = new List<PowerPlanEntry>();
            for(int i = 0; i < CuratedPowerPlanOrder.Length; i++) {
                PowerPlanEntry found;
                if(byName.TryGetValue(CuratedPowerPlanOrder[i], out found))
                    curated.Add(found);
            }

            if(activeEntry.HasValue) {
                bool alreadyPresent = false;
                for(int i = 0; i < curated.Count; i++) {
                    if(curated[i].Guid == activeEntry.Value.Guid
                        || string.Equals(curated[i].Name?.Trim(), activeEntry.Value.Name?.Trim(), StringComparison.OrdinalIgnoreCase)) {
                        curated[i] = new PowerPlanEntry(curated[i].Guid, curated[i].Name, true);
                        alreadyPresent = true;
                        break;
                    }
                }
                if(!alreadyPresent)
                    curated.Add(activeEntry.Value);
            }

            if(curated.Count > 0)
                return curated;

            // Localized / clean fallback: exclude obvious bloat unless active
            var fallback = new List<PowerPlanEntry>();
            foreach(var p in deduped) {
                if(p.IsActive || !IsKnownBloatPowerPlanName(p.Name))
                    fallback.Add(p);
            }
            return fallback;
        }

        // Identifies orphaned duplicate clones & third-party/bloat Windows power schemes that can be safely deleted.
        // Guarantees:
        //   - Never returns the currently active scheme
        //   - Never deletes the highest-priority copy of any non-bloat plan
        //   - Never deletes the sole copy of any curated plan (Kryptex Min-CPU / High performance / Balanced / Power saver)
        public static List<PowerPlanEntry> FindDuplicatePowerPlans(
            IEnumerable<PowerPlanEntry> rawPlans,
            Guid activeGuid) {

            var toDelete = new List<PowerPlanEntry>();
            if(rawPlans == null)
                return toDelete;

            var all = new List<PowerPlanEntry>(rawPlans);
            var keptByName = new Dictionary<string, PowerPlanEntry>(StringComparer.OrdinalIgnoreCase);

            foreach(var raw in all) {
                string name = string.IsNullOrWhiteSpace(raw.Name) ? raw.Guid.ToString() : raw.Name.Trim();
                bool isActive = raw.IsActive || raw.Guid == activeGuid;
                var candidate = new PowerPlanEntry(raw.Guid, name, isActive);

                if(!keptByName.ContainsKey(name)) {
                    keptByName[name] = candidate;
                } else {
                    if(PowerPlanPriority(candidate) > PowerPlanPriority(keptByName[name]))
                        keptByName[name] = candidate;
                }
            }

            foreach(var raw in all) {
                if(raw.Guid == Guid.Empty || raw.Guid == activeGuid || raw.IsActive)
                    continue;

                string name = string.IsNullOrWhiteSpace(raw.Name) ? raw.Guid.ToString() : raw.Name.Trim();
                PowerPlanEntry kept = keptByName[name];
                if(raw.Guid == kept.Guid) {
                    // Only remove the sole copy if it is known third-party/clutter AND never a curated core plan
                    if(IsKnownBloatPowerPlanName(name) && !IsCuratedPowerPlanName(name))
                        toDelete.Add(new PowerPlanEntry(raw.Guid, name, false));
                } else {
                    // Duplicate clone with lower priority than kept copy
                    toDelete.Add(new PowerPlanEntry(raw.Guid, name, false));
                }
            }

            return toDelete;
        }

        // Resolves a fan program's linked Windows Power Plan, preferring its explicit <PowerPlan>
        // setting when configured and falling back to unambiguous <SystemProfiles> matching otherwise.
        public static string ResolveFanProgramPowerPlan(
            string explicitProgramPowerPlan,
            IList<SystemProfileData> profiles,
            string fanProgramName) {
            if(!string.IsNullOrWhiteSpace(explicitProgramPowerPlan))
                return explicitProgramPowerPlan.Trim();
            return FindPowerPlanForFanProgram(profiles, fanProgramName);
        }

        // Finds the Windows Power Plan configured for a given Fan Program via matching <SystemProfiles>.
        // Returns empty string when no unambiguous match exists.
        public static string FindPowerPlanForFanProgram(IList<SystemProfileData> profiles, string fanProgramName) {
            if(profiles == null || string.IsNullOrWhiteSpace(fanProgramName))
                return "";

            string target = fanProgramName.Trim();
            string fallbackMatch = "";
            for(int i = 0; i < profiles.Count; i++) {
                var p = profiles[i];
                if(p == null || string.IsNullOrWhiteSpace(p.FanProgram) || string.IsNullOrWhiteSpace(p.PowerPlan))
                    continue;
                if(string.Equals(p.FanProgram.Trim(), target, StringComparison.OrdinalIgnoreCase)) {
                    // If multiple profiles share the same FanProgram (e.g. "Power" -> Mining vs Gaming),
                    // prefer an exact profile/program affinity, otherwise pick first defined only when unambiguous.
                    if(string.IsNullOrEmpty(fallbackMatch))
                        fallbackMatch = p.PowerPlan.Trim();
                    else if(!string.Equals(fallbackMatch, p.PowerPlan.Trim(), StringComparison.OrdinalIgnoreCase))
                        return ""; // Ambiguous across profiles with different plans (let user/profile decide)
                }
            }
            return fallbackMatch;
        }

        // Resolves a power plan specification (either a GUID string or a friendly name) against
        // installed plans. If a well-known Windows GUID (e.g. High Performance 8c5e7fda-...)
        // is not directly registered on the host, falls back to matching its canonical name.
        public static bool TryResolvePowerPlan(
            IEnumerable<PowerPlanEntry> plans,
            string query,
            out PowerPlanEntry matched) {

            matched = default(PowerPlanEntry);
            if(plans == null || string.IsNullOrWhiteSpace(query))
                return false;

            string trimmed = query.Trim();
            Guid parsedGuid;
            bool isGuid = Guid.TryParse(trimmed, out parsedGuid);

            var list = new List<PowerPlanEntry>(plans);

            if(isGuid) {
                for(int i = 0; i < list.Count; i++) {
                    if(list[i].Guid == parsedGuid) {
                        matched = list[i];
                        return true;
                    }
                }
                // Well-known Windows GUID alias fallback by friendly name
                string aliasName = null;
                if(parsedGuid == GuidHighPerformance) aliasName = "High performance";
                else if(parsedGuid == GuidPowerSaver) aliasName = "Power saver";
                else if(parsedGuid == GuidBalanced) aliasName = "Balanced";
                else if(parsedGuid == GuidUltimatePerf) aliasName = "Ultimate Performance";
                if(aliasName != null)
                    return TryResolvePowerPlanByName(list, aliasName, out matched);
                return false;
            }

            return TryResolvePowerPlanByName(list, trimmed, out matched);
        }

        private static bool TryResolvePowerPlanByName(
            List<PowerPlanEntry> plans,
            string name,
            out PowerPlanEntry matched) {

            matched = default(PowerPlanEntry);
            bool found = false;
            int bestPrio = -1;

            for(int i = 0; i < plans.Count; i++) {
                if(string.Equals(plans[i].Name?.Trim(), name, StringComparison.OrdinalIgnoreCase)) {
                    int prio = PowerPlanPriority(plans[i]);
                    if(!found || prio > bestPrio) {
                        matched = plans[i];
                        bestPrio = prio;
                        found = true;
                    }
                }
            }
            return found;
        }

        // Normalizes profile names for forgiving lookup (strips spaces, hyphens, underscores)
        // so both "Max Gaming" and scheduler IDs like "MaxGaming" resolve cleanly.
        public static string NormalizeProfileKey(string name) {
            if(string.IsNullOrEmpty(name))
                return "";
            var sb = new StringBuilder(name.Length);
            for(int i = 0; i < name.Length; i++) {
                char c = name[i];
                if(char.IsLetterOrDigit(c))
                    sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        // Finds a SystemProfileData by exact match, normalized key, or well-known scheduler alias.
        public static SystemProfileData FindProfile(IList<SystemProfileData> profiles, string query) {
            if(profiles == null || string.IsNullOrWhiteSpace(query))
                return null;

            string trimmed = query.Trim();
            for(int i = 0; i < profiles.Count; i++) {
                if(string.Equals(profiles[i].Name, trimmed, StringComparison.OrdinalIgnoreCase))
                    return profiles[i];
            }

            string norm = NormalizeProfileKey(trimmed);
            // Map legacy Kryptex scheduler mode IDs cleanly to friendly profile names
            if(norm == "daytimemaxcool" || norm == "miningmaxfans")
                norm = "miningmaxfans";
            else if(norm == "eveningmininghi" || norm == "mininghimincpu")
                norm = "miningquiet";

            for(int i = 0; i < profiles.Count; i++) {
                string pNorm = NormalizeProfileKey(profiles[i].Name);
                if(pNorm == norm || pNorm.StartsWith(norm) || (norm == "miningquiet" && pNorm.Contains("mininghi")))
                    return profiles[i];
            }

            return null;
        }

        // Parses a flat JSON object command line such as:
        //   {"cmd":"profile","name":"Max Gaming"}
        //   {"cmd":"cpu_pl","pl1":150}
        //   {"cmd":"caffeine","enabled":true}
        public static ControlCommand ParseCommand(string jsonLine) {
            var cmd = new ControlCommand();
            if(string.IsNullOrWhiteSpace(jsonLine))
                return cmd;

            var map = ParseFlatJsonObject(jsonLine);
            if(map.Count == 0)
                return cmd;

            string v;
            if(map.TryGetValue("cmd", out v)) cmd.Cmd = v.Trim().ToLowerInvariant();
            if(map.TryGetValue("name", out v)) cmd.Name = v;
            if(map.TryGetValue("profile", out v)) cmd.Profile = v;
            if(map.TryGetValue("preset", out v)) cmd.Preset = v;
            if(map.TryGetValue("guid", out v)) cmd.Guid = v;
            if(map.TryGetValue("level", out v)) cmd.Level = v;

            int iv;
            if(map.TryGetValue("pl1", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Pl1 = iv;
            if(map.TryGetValue("pl2", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Pl2 = iv;
            if(map.TryGetValue("pl4", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Pl4 = iv;
            if(map.TryGetValue("pl_gpu", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.PlWithGpu = iv;
            if(map.TryGetValue("nv_power_mode", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.NvPowerMode = iv;
            if(map.TryGetValue("watts", out v)) {
                if(string.Equals(v, "stock", StringComparison.OrdinalIgnoreCase))
                    cmd.Watts = -1;
                else if(int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    cmd.Watts = iv;
            }
            if(map.TryGetValue("hz", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Hz = iv;
            if(map.TryGetValue("cpu", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Cpu = iv;
            if(map.TryGetValue("gpu", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Gpu = iv;
            if(map.TryGetValue("core", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Core = iv;
            if(map.TryGetValue("mem", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.Mem = iv;
            if(map.TryGetValue("max_clock", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.MaxClock = iv;
            if(map.TryGetValue("max_temp", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.MaxTemp = iv;
            if(map.TryGetValue("cuda_p2_off", out v)) {
                bool bv;
                if(bool.TryParse(v, out bv))
                    cmd.CudaP2Off = bv;
            }
            if(map.TryGetValue("floor_pct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.FloorPct = iv;
            if(map.TryGetValue("budget_w", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.BudgetWatts = iv;
            if(map.TryGetValue("min_cpu_pl1", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                cmd.MinCpuPl1 = iv;
            if(map.TryGetValue("priority", out v))
                cmd.Priority = v;
            if(map.TryGetValue("enabled", out v)) {
                bool bv;
                if(bool.TryParse(v, out bv))
                    cmd.Enabled = bv;
            }
            if(map.TryGetValue("reset", out v)) {
                bool bv;
                if(bool.TryParse(v, out bv))
                    cmd.Reset = bv;
            }

            return cmd;
        }

        // Minimal, allocation-light parser for flat JSON objects {"k":"v","n":123,"b":true}.
        public static Dictionary<string, string> ParseFlatJsonObject(string json) {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if(string.IsNullOrWhiteSpace(json))
                return dict;

            int i = 0;
            int len = json.Length;
            SkipWs(json, ref i);
            if(i >= len || json[i] != '{')
                return dict;
            i++;

            while(i < len) {
                SkipWs(json, ref i);
                if(i >= len || json[i] == '}')
                    break;
                if(json[i] == ',') { i++; continue; }
                if(json[i] != '"')
                    break;

                string key = ReadJsonString(json, ref i);
                SkipWs(json, ref i);
                if(i >= len || json[i] != ':')
                    break;
                i++;
                SkipWs(json, ref i);
                if(i >= len)
                    break;

                string val;
                if(json[i] == '"') {
                    val = ReadJsonString(json, ref i);
                } else {
                    int start = i;
                    while(i < len && json[i] != ',' && json[i] != '}' && !char.IsWhiteSpace(json[i]))
                        i++;
                    val = json.Substring(start, i - start);
                    if(string.Equals(val, "null", StringComparison.OrdinalIgnoreCase))
                        val = "";
                }

                if(!string.IsNullOrEmpty(key))
                    dict[key] = val;
            }

            return dict;
        }

        private static void SkipWs(string s, ref int i) {
            while(i < s.Length && char.IsWhiteSpace(s[i]))
                i++;
        }

        private static string ReadJsonString(string s, ref int i) {
            var sb = new StringBuilder();
            i++; // skip opening quote
            while(i < s.Length) {
                char c = s[i++];
                if(c == '"')
                    break;
                if(c == '\\' && i < s.Length) {
                    char esc = s[i++];
                    switch(esc) {
                        case '"':  sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/':  sb.Append('/'); break;
                        case 'n':  sb.Append('\n'); break;
                        case 'r':  sb.Append('\r'); break;
                        case 't':  sb.Append('\t'); break;
                        case 'u':
                            if(i + 4 <= s.Length) {
                                int code;
                                if(int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) {
                                    sb.Append((char) code);
                                    i += 4;
                                }
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                } else {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        public static string EscapeJson(string s) {
            if(string.IsNullOrEmpty(s))
                return "";
            var sb = new StringBuilder(s.Length + 8);
            for(int i = 0; i < s.Length; i++) {
                char c = s[i];
                switch(c) {
                    case '\\': sb.Append("\\\\"); break;
                    case '"':  sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if(c < 0x20)
                            sb.Append("\\u").Append(((int) c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string FormatJsonValue(object val) {
            if(val == null) return "null";
            if(val is bool) return ((bool) val) ? "true" : "false";
            if(val is int || val is long || val is byte || val is short || val is uint)
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            if(val is IEnumerable<string> strList && !(val is string)) {
                var sb = new StringBuilder();
                sb.Append('[');
                bool first = true;
                foreach(string item in strList) {
                    if(!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(EscapeJson(item)).Append('"');
                }
                sb.Append(']');
                return sb.ToString();
            }
            return "\"" + EscapeJson(val.ToString()) + "\"";
        }

        public static string FormatOk(string message = null, IDictionary<string, object> fields = null) {
            var sb = new StringBuilder();
            sb.Append("{\"ok\":true");
            if(!string.IsNullOrEmpty(message))
                sb.Append(",\"message\":").Append(FormatJsonValue(message));
            if(fields != null) {
                foreach(var kv in fields) {
                    sb.Append(",\"").Append(EscapeJson(kv.Key)).Append("\":").Append(FormatJsonValue(kv.Value));
                }
            }
            sb.Append("}\n");
            return sb.ToString();
        }

        public static string FormatError(string error) {
            return "{\"ok\":false,\"error\":\"" + EscapeJson(error ?? "Unknown error") + "\"}\n";
        }

    }
#endregion

}
