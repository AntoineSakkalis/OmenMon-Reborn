  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Fan-drop protection & EC hardening additions © 2026 AntoineSakkalis

using OmenMon.Hardware.Platform;

namespace OmenMon.Tests {

    // Behavioral unit tests for Hardware/FanSafety.cs:
    //   - Out-of-range curve level clamping (percentage typos vs valid krpm & 0xFF sentinel)
    //   - Zero-temperature glitch hold guard
    //   - Self-healing fan-drop watchdog evaluation across EC & BIOS modes
    //   - Bounded diagnostics ring buffer (FanDropTracker)
    public class FanSafetyTests {

        // --- Curve level clamping ---

        [Theory]
        [InlineData(0, 55, 0)]
        [InlineData(20, 55, 20)]
        [InlineData(40, 55, 40)]
        [InlineData(55, 55, 55)]
        [InlineData(57, 55, 57)]    // shipped OmenMon.xml GPU max stays untouched
        [InlineData(65, 55, 57)]    // out-of-range percentage typo clamped safely
        [InlineData(100, 55, 57)]   // 100% typo never sends 0x64 (10,000 RPM) to EC
        [InlineData(67, 67, 67)]    // higher user FanLevelMax (e.g. 8600 6700 RPM) respected
        [InlineData(100, 67, 67)]
        [InlineData(255, 55, 255)]  // 0xFF release-to-auto sentinel preserved verbatim
        public void ClampCurveLevel_RespectsValidKrpmSentinelAndCeiling(byte raw, int configuredMax, byte expected) {
            Assert.Equal(expected, FanSafety.ClampCurveLevel(raw, configuredMax));
        }

        [Fact]
        public void ClampCurveLevels_DoesNotMutateInputArray() {
            byte[] input = new byte[] { 100, 40 };
            byte[] clamped = FanSafety.ClampCurveLevels(input, 55);

            Assert.Equal(new byte[] { 57, 40 }, clamped);
            Assert.Equal(new byte[] { 100, 40 }, input);
        }

        // --- Zero-temperature glitch guard ---

        [Fact]
        public void ShouldHoldOnZeroTemp_HoldsOnlyWhenBothZeroAfterValidTemp() {
            byte[] target = new byte[] { 55, 55 };

            Assert.True(FanSafety.ShouldHoldOnZeroTemp(0, 0, hasValidTemp: true, target));
            Assert.False(FanSafety.ShouldHoldOnZeroTemp(0, 0, hasValidTemp: false, target));
            Assert.False(FanSafety.ShouldHoldOnZeroTemp(52, 0, hasValidTemp: true, target));  // dGPU parked is valid
            Assert.False(FanSafety.ShouldHoldOnZeroTemp(0, 65, hasValidTemp: true, target));
            Assert.False(FanSafety.ShouldHoldOnZeroTemp(0, 0, hasValidTemp: true, null));
        }

        // --- Fan-drop watchdog ---

        [Fact]
        public void EvaluateWatchdog_HealthyEcState_TakesNoAction() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: true,
                hasCountdownReading: true,
                countdown: 95,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 55,
                actualGpuLevel: 55,
                targetLevels: new byte[] { 55, 55 });

            Assert.Equal(WatchdogAction.None, decision.Action);
        }

        [Fact]
        public void EvaluateWatchdog_LowCountdown_ExtendsCountdownOnly() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: true,
                hasCountdownReading: true,
                countdown: 25,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 40,
                actualGpuLevel: 40,
                targetLevels: new byte[] { 40, 40 });

            Assert.Equal(WatchdogAction.ExtendCountdownOnly, decision.Action);
            Assert.Contains("CountdownLow(25s)", decision.Reason);
        }

        [Fact]
        public void EvaluateWatchdog_ManualDropped_TriggersFullRecovery() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: false,
                hasCountdownReading: true,
                countdown: 90,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 55,
                actualGpuLevel: 55,
                targetLevels: new byte[] { 55, 55 });

            Assert.Equal(WatchdogAction.RecoverFull, decision.Action);
            Assert.Contains("ManualDropped", decision.Reason);
        }

        [Fact]
        public void EvaluateWatchdog_LevelClobberedByFirmware_TriggersFullRecovery() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: true,
                hasCountdownReading: true,
                countdown: 85,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 15,
                actualGpuLevel: 15,
                targetLevels: new byte[] { 55, 55 });

            Assert.Equal(WatchdogAction.RecoverFull, decision.Action);
            Assert.Contains("LevelDrifted(15/15->55/55)", decision.Reason);
        }

        [Fact]
        public void EvaluateWatchdog_CountdownExpired_TriggersFullRecovery() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: true,
                hasCountdownReading: true,
                countdown: 0,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 40,
                actualGpuLevel: 40,
                targetLevels: new byte[] { 40, 40 });

            Assert.Equal(WatchdogAction.RecoverFull, decision.Action);
            Assert.Contains("CountdownExpired", decision.Reason);
        }

        [Fact]
        public void EvaluateWatchdog_CombinedFaults_ReportsAllReasons() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: false,
                hasCountdownReading: true,
                countdown: 0,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 0,
                actualGpuLevel: 0,
                targetLevels: new byte[] { 55, 55 });

            Assert.Equal(WatchdogAction.RecoverFull, decision.Action);
            Assert.Contains("ManualDropped", decision.Reason);
            Assert.Contains("LevelDrifted(0/0->55/55)", decision.Reason);
            Assert.Contains("CountdownExpired", decision.Reason);
        }

        [Fact]
        public void EvaluateWatchdog_EcReadFailures_DoNotTriggerFalseRecovery() {
            // Even though raw defaults are false/0/0/0, has*Reading=false means EC was busy —
            // watchdog must NOT misfire and spam EC writes during ACPI contention.
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: false,
                manualActive: false,
                hasCountdownReading: false,
                countdown: 0,
                extendThreshold: 30,
                hasLevelReadings: false,
                actualCpuLevel: 0,
                actualGpuLevel: 0,
                targetLevels: new byte[] { 55, 55 });

            Assert.Equal(WatchdogAction.None, decision.Action);
        }

        [Fact]
        public void EvaluateWatchdog_IntentionalZeroFans_IgnoresLevelDrift() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: true,
                needManual: true,
                hasManualReading: true,
                manualActive: true,
                hasCountdownReading: true,
                countdown: 100,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 20,
                actualGpuLevel: 20,
                targetLevels: new byte[] { 0, 0 });

            Assert.Equal(WatchdogAction.None, decision.Action);
        }

        [Fact]
        public void EvaluateWatchdog_BiosMode_IgnoresEcLevelsButCatchesCountdownExpiry() {
            var decision = FanSafety.EvaluateWatchdog(
                useEc: false,
                needManual: false,
                hasManualReading: false,
                manualActive: false,
                hasCountdownReading: true,
                countdown: 0,
                extendThreshold: 30,
                hasLevelReadings: true,
                actualCpuLevel: 0,
                actualGpuLevel: 0,
                targetLevels: new byte[] { 40, 40 });

            Assert.Equal(WatchdogAction.RecoverFull, decision.Action);
            Assert.Equal("CountdownExpired", decision.Reason);
        }

        // --- Diagnostics ring buffer ---

        [Fact]
        public void FanDropTracker_RingBufferWrapsAndFormatsMarkdown() {
            var tracker = new FanDropTracker();
            tracker.RecordCountdownExtension();
            tracker.RecordLevelClamp();
            tracker.RecordZeroTempHold("Power", 55, 55);

            for(int i = 1; i <= 40; i++)
                tracker.RecordRecovery("Power", "Fault" + i, i, false, 55, 55);

            Assert.Equal(40, tracker.TotalRecoveries);
            Assert.Equal(1, tracker.TotalCountdownExtensions);
            Assert.Equal(1, tracker.TotalZeroTempHolds);
            Assert.Equal(1, tracker.TotalLevelClamps);

            var events = tracker.Snapshot();
            Assert.Equal(32, events.Length);
            Assert.Equal("Fault9", events[0].Reason);
            Assert.Equal("Fault40", events[31].Reason);

            string md = tracker.FormatMarkdown(maxEvents: 5);
            Assert.Contains("Watchdog fan-drop recoveries: `40`", md);
            Assert.Contains("Fault40", md);
            Assert.Contains("Fault36", md);
            Assert.DoesNotContain("Fault35", md);

            tracker.Reset();
            Assert.Equal(0, tracker.TotalRecoveries);
            Assert.Empty(tracker.Snapshot());
        }

    }

}
