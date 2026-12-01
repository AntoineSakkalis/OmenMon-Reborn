  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Fan-drop protection & EC hardening additions © 2026 AntoineSakkalis

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

// The main project compiles with nullable reference types disabled, but this file is
// also linked into the .NET 8 test project, which enables them. Declaring the state
// explicitly keeps warnings identical across both builds.
#nullable disable

namespace OmenMon.Hardware.Platform {

#region Watchdog Types
    // Action recommended by the fan-drop watchdog after inspecting live EC state.
    public enum WatchdogAction {
        None = 0,
        ExtendCountdownOnly = 1,
        RecoverFull = 2
    }

    // Outcome of a single watchdog evaluation pass.
    public struct WatchdogDecision {
        public WatchdogAction Action;
        public string Reason;

        public WatchdogDecision(WatchdogAction action, string reason) {
            this.Action = action;
            this.Reason = reason;
        }
    }

    // Single recorded watchdog recovery or glitch-guard intervention for diagnostics (-Diag).
    public struct FanDropEvent {
        public DateTime TimestampUtc;
        public string ProgramName;
        public string Reason;
        public int CountdownBefore;
        public bool ManualBefore;
        public byte TargetCpu;
        public byte TargetGpu;
    }
#endregion

#region Pure Fan-Safety Logic
    // Pure, dependency-free fan-safety logic compiled into both OmenMon (.NET 4.8)
    // and OmenMon.Tests (.NET 8) so every anti-drop guard is covered by behavioral tests.
    public static class FanSafety {

        // Shipped OmenMon.xml curves reach 57 (GPU) even when FanLevelMax defaults to 55.
        // Using 57 as the minimum effective ceiling keeps every shipped curve untouched while
        // preventing percentage-style XML typos (e.g. 100 = 10,000 RPM) from writing
        // out-of-range setpoints into EC[0x34/0x35] on rate-limited boards like 8BAD.
        public const int DefaultSafeFloorCeiling = 57;

        // Sentinel written to fan level registers to release control back to BIOS auto.
        public const byte ReleaseToAutoLevel = byte.MaxValue;

        // Clamps a curve fan level to the valid krpm ceiling while preserving the
        // 0xFF release-to-auto sentinel and respecting any higher user FanLevelMax.
        public static byte ClampCurveLevel(
            byte rawLevel,
            int configuredMax,
            int hardFloorCeiling = DefaultSafeFloorCeiling) {

            if(rawLevel == ReleaseToAutoLevel)
                return ReleaseToAutoLevel;

            int effectiveMax = configuredMax > hardFloorCeiling ? configuredMax : hardFloorCeiling;
            if(effectiveMax < 0) effectiveMax = DefaultSafeFloorCeiling;
            if(effectiveMax > 254) effectiveMax = 254;

            return rawLevel > effectiveMax ? (byte) effectiveMax : rawLevel;
        }

        // Clamps a 2-element fan level array into a fresh array without mutating the source.
        public static byte[] ClampCurveLevels(
            byte[] rawLevels,
            int configuredMax,
            int hardFloorCeiling = DefaultSafeFloorCeiling) {

            if(rawLevels == null)
                return null;

            byte[] result = new byte[rawLevels.Length];
            for(int i = 0; i < rawLevels.Length; i++)
                result[i] = ClampCurveLevel(rawLevels[i], configuredMax, hardFloorCeiling);
            return result;
        }

        // Returns true when both temperatures transiently read 0 after valid non-zero
        // temperatures have already been observed during this program run, and we have
        // a prior target level to hold instead of dropping fans to the 0 C idle row.
        public static bool ShouldHoldOnZeroTemp(
            byte cpuTemp,
            byte gpuTemp,
            bool hasValidTemp,
            byte[] lastTargetLevels) {

            return cpuTemp == 0
                && gpuTemp == 0
                && hasValidTemp
                && lastTargetLevels != null
                && lastTargetLevels.Length >= 2;
        }

        // Evaluates live EC telemetry against the running fan program's desired state.
        // Only acts on readings that genuinely succeeded (has*Reading == true) so an EC
        // mutex timeout or transient I/O failure never triggers a false recovery storm.
        public static WatchdogDecision EvaluateWatchdog(
            bool useEc,
            bool needManual,
            bool hasManualReading,
            bool manualActive,
            bool hasCountdownReading,
            int countdown,
            int extendThreshold,
            bool hasLevelReadings,
            byte actualCpuLevel,
            byte actualGpuLevel,
            byte[] targetLevels) {

            if(targetLevels == null || targetLevels.Length < 2)
                return new WatchdogDecision(WatchdogAction.None, "");

            // If both fans are intentionally commanded to 0 (silent/idle), don't fight
            // the EC over level drift, though still keep manual/countdown healthy.
            bool wantsSpinning = targetLevels[0] > 0 || targetLevels[1] > 0;

            List<string> problems = null;

            if(needManual && hasManualReading && !manualActive) {
                problems = problems ?? new List<string>(3);
                problems.Add("ManualDropped");
            }

            if(useEc && wantsSpinning && hasLevelReadings
                && (actualCpuLevel != targetLevels[0] || actualGpuLevel != targetLevels[1])) {
                problems = problems ?? new List<string>(3);
                problems.Add("LevelDrifted(" + actualCpuLevel + "/" + actualGpuLevel
                    + "->" + targetLevels[0] + "/" + targetLevels[1] + ")");
            }

            if(hasCountdownReading && countdown == 0) {
                problems = problems ?? new List<string>(3);
                problems.Add("CountdownExpired");
            }

            if(problems != null && problems.Count > 0)
                return new WatchdogDecision(WatchdogAction.RecoverFull, string.Join("+", problems));

            int threshold = extendThreshold < 1 ? 1 : extendThreshold;
            if(hasCountdownReading && countdown <= threshold)
                return new WatchdogDecision(WatchdogAction.ExtendCountdownOnly, "CountdownLow(" + countdown + "s)");

            return new WatchdogDecision(WatchdogAction.None, "");
        }

    }
#endregion

#region Diagnostics Tracker
    // Bounded thread-safe ring buffer tracking fan-drop watchdog recoveries and glitch-guard
    // holds during the current OmenMon session. Surfaced in -Diag / Copy Diagnostic Info.
    public sealed class FanDropTracker {

        private const int Capacity = 32;

        private static readonly FanDropTracker instance = new FanDropTracker();
        public static FanDropTracker Instance { get { return instance; } }

        private readonly object sync = new object();
        private readonly FanDropEvent[] ring = new FanDropEvent[Capacity];
        private int writeIndex;
        private int count;
        private int totalRecoveries;
        private int totalCountdownExtensions;
        private int totalZeroTempHolds;
        private int totalLevelClamps;

        public int TotalRecoveries { get { return Volatile.Read(ref this.totalRecoveries); } }
        public int TotalCountdownExtensions { get { return Volatile.Read(ref this.totalCountdownExtensions); } }
        public int TotalZeroTempHolds { get { return Volatile.Read(ref this.totalZeroTempHolds); } }
        public int TotalLevelClamps { get { return Volatile.Read(ref this.totalLevelClamps); } }

        public void RecordCountdownExtension() {
            Interlocked.Increment(ref this.totalCountdownExtensions);
        }

        public void RecordZeroTempHold(string programName, byte targetCpu, byte targetGpu) {
            Interlocked.Increment(ref this.totalZeroTempHolds);
            RecordEvent(programName, "ZeroTempGlitchHold", -1, true, targetCpu, targetGpu);
        }

        public void RecordLevelClamp() {
            Interlocked.Increment(ref this.totalLevelClamps);
        }

        public void RecordRecovery(
            string programName,
            string reason,
            int countdownBefore,
            bool manualBefore,
            byte targetCpu,
            byte targetGpu) {

            Interlocked.Increment(ref this.totalRecoveries);
            RecordEvent(programName, reason, countdownBefore, manualBefore, targetCpu, targetGpu);
        }

        private void RecordEvent(
            string programName,
            string reason,
            int countdownBefore,
            bool manualBefore,
            byte targetCpu,
            byte targetGpu) {

            lock(this.sync) {
                this.ring[this.writeIndex] = new FanDropEvent {
                    TimestampUtc = DateTime.UtcNow,
                    ProgramName = programName ?? "",
                    Reason = reason ?? "",
                    CountdownBefore = countdownBefore,
                    ManualBefore = manualBefore,
                    TargetCpu = targetCpu,
                    TargetGpu = targetGpu
                };
                this.writeIndex = (this.writeIndex + 1) % Capacity;
                if(this.count < Capacity)
                    this.count++;
            }
        }

        public FanDropEvent[] Snapshot() {
            lock(this.sync) {
                FanDropEvent[] copy = new FanDropEvent[this.count];
                int start = this.count < Capacity ? 0 : this.writeIndex;
                for(int i = 0; i < this.count; i++)
                    copy[i] = this.ring[(start + i) % Capacity];
                return copy;
            }
        }

        public void Reset() {
            lock(this.sync) {
                Array.Clear(this.ring, 0, this.ring.Length);
                this.writeIndex = 0;
                this.count = 0;
                Interlocked.Exchange(ref this.totalRecoveries, 0);
                Interlocked.Exchange(ref this.totalCountdownExtensions, 0);
                Interlocked.Exchange(ref this.totalZeroTempHolds, 0);
                Interlocked.Exchange(ref this.totalLevelClamps, 0);
            }
        }

        public string FormatMarkdown(int maxEvents = 16) {
            FanDropEvent[] events = Snapshot();
            var sb = new StringBuilder();
            sb.AppendLine($"- Watchdog fan-drop recoveries: `{TotalRecoveries}`");
            sb.AppendLine($"- Watchdog proactive countdown extensions: `{TotalCountdownExtensions}`");
            sb.AppendLine($"- Zero-temp glitch holds: `{TotalZeroTempHolds}`");
            sb.AppendLine($"- Out-of-range curve level clamps: `{TotalLevelClamps}`");

            if(events.Length > 0) {
                int from = Math.Max(0, events.Length - maxEvents);
                sb.AppendLine();
                sb.AppendLine("| Time (UTC) | Program | Reason | Prior Manual | Prior Countdown | Restored Levels |");
                sb.AppendLine("|------------|---------|--------|--------------|-----------------|-----------------|");
                for(int i = from; i < events.Length; i++) {
                    FanDropEvent e = events[i];
                    string cd = e.CountdownBefore >= 0 ? e.CountdownBefore + " s" : "n/a";
                    sb.AppendLine($"| {e.TimestampUtc:yyyy-MM-dd HH:mm:ss} | `{e.ProgramName}` | `{e.Reason}` | `{e.ManualBefore}` | `{cd}` | `{e.TargetCpu}/{e.TargetGpu}` |");
                }
            }
            return sb.ToString().TrimEnd();
        }

    }
#endregion

}
