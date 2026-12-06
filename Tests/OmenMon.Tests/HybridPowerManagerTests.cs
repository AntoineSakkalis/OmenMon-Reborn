using System;
using OmenMon.Library;

namespace OmenMon.Tests {

    public class HybridPowerManagerTests {

        private static readonly BiosCpuPowerLimits DefaultBaseline = new BiosCpuPowerLimits(150, 200, 254, 150);

        [Fact]
        public void AllowsHybridDrain_Above50PercentFloor() {
            var mgr = new HybridPowerManager();
            mgr.Configure(true, 50, 5, 0, 45, HybridPowerPriority.GpuPriority);
            var t0 = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

            bool changed = mgr.Evaluate(
                onAc: true,
                batteryPct: 51,
                drainWatts: 28.5,
                gpuWatts: 195.0,
                liveGpuCoreMHz: 2350,
                baselineCpu: DefaultBaseline,
                userGpuCapMHz: 0,
                utcNow: t0,
                out var action);

            Assert.False(changed);
            Assert.False(mgr.IsLimiting);
            Assert.False(action.ApplyCpuLimits);
            Assert.False(action.ApplyGpuClockCap);
            Assert.Contains("Allowing hybrid drain", mgr.LastStatusText, StringComparison.Ordinal);
        }

        [Fact]
        public void GpuPriority_EngagesAtFloor_TrimsCpuFirstThenGpuAfterCooldown() {
            var mgr = new HybridPowerManager();
            mgr.Configure(true, 50, 5, 0, 45, HybridPowerPriority.GpuPriority);
            var t = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

            // First trigger at 50% while draining: trim CPU PL1 from 150 -> 135W, leave GPU untouched.
            bool changed1 = mgr.Evaluate(true, 50, 22.0, 195.0, 2350, DefaultBaseline, 0, t, out var a1);
            Assert.True(changed1);
            Assert.True(mgr.IsLimiting);
            Assert.True(a1.ApplyCpuLimits);
            Assert.Equal(135, a1.TargetCpuLimits.Pl1);
            Assert.False(a1.ApplyGpuClockCap);

            // Within StepCooldownSeconds (3s later): must not step again.
            bool tooSoon = mgr.Evaluate(true, 50, 22.0, 195.0, 2350, DefaultBaseline, 0, t.AddSeconds(3), out _);
            Assert.False(tooSoon);

            // Step CPU down all the way to floor 45W (135 -> 120 -> 105 -> 90 -> 75 -> 60 -> 45).
            for(int i = 1; i <= 6; i++) {
                t = t.AddSeconds(10);
                bool step = mgr.Evaluate(true, 49, 18.0, 195.0, 2350, DefaultBaseline, 0, t, out var stepAct);
                Assert.True(step);
                Assert.True(stepAct.ApplyCpuLimits);
            }
            Assert.Equal(45, mgr.CurrentCpuPl1Cap);

            // Next step while still draining > 5W: CPU is at floor, so GpuPriority now trims GPU clock.
            t = t.AddSeconds(10);
            bool gpuStep = mgr.Evaluate(true, 49, 18.0, 195.0, 2350, DefaultBaseline, 0, t, out var gpuAct);
            Assert.True(gpuStep);
            Assert.False(gpuAct.ApplyCpuLimits);
            Assert.True(gpuAct.ApplyGpuClockCap);
            Assert.InRange(gpuAct.TargetGpuClockMHz, HybridPowerManager.GpuClockFloorMHz, 2350);
        }

        [Fact]
        public void Hysteresis_HoldsAt52Percent_AndRestoresAt55Percent() {
            var mgr = new HybridPowerManager();
            mgr.Configure(true, 50, 5, 0, 45, HybridPowerPriority.GpuPriority);
            var t = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

            Assert.True(mgr.Evaluate(true, 50, 15.0, 175.0, 2200, DefaultBaseline, 0, t, out _));
            Assert.True(mgr.IsLimiting);

            // Drain stopped, battery rose to 52% (< 50 + 5): hold cap without restoring yet.
            t = t.AddSeconds(15);
            bool at52 = mgr.Evaluate(true, 52, 0.0, 120.0, 2100, DefaultBaseline, 0, t, out var a52);
            Assert.False(at52);
            Assert.False(a52.RestoreBaseline);
            Assert.True(mgr.IsLimiting);
            Assert.Contains("Holding cap", mgr.LastStatusText, StringComparison.Ordinal);

            // Battery reaches 55% (floor + hysteresis) and not draining: restore baseline cleanly.
            t = t.AddSeconds(15);
            bool at55 = mgr.Evaluate(true, 55, 0.0, 100.0, 2100, DefaultBaseline, 0, t, out var a55);
            Assert.True(at55);
            Assert.True(a55.RestoreBaseline);
            Assert.True(a55.ReleaseGpuClockCap);
            Assert.False(mgr.IsLimiting);
        }

        [Fact]
        public void CombinedBudget_EngagesAboveFloorWhenDraining() {
            var mgr = new HybridPowerManager();
            mgr.Configure(true, 50, 5, 220, 45, HybridPowerPriority.GpuPriority);
            var t = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

            // Battery is 85% (above 50% floor), but GPU=175W + CPU baseline 150W > 220W budget while draining.
            bool engaged = mgr.Evaluate(true, 85, 16.0, 175.0, 2250, DefaultBaseline, 0, t, out var act);
            Assert.True(engaged);
            Assert.True(act.ApplyCpuLimits);
            Assert.True(act.TargetCpuLimits.Pl1 <= 135 && act.TargetCpuLimits.Pl1 >= 45);
        }

        [Fact]
        public void CpuPriority_TrimsGpuBeforeCpu() {
            var mgr = new HybridPowerManager();
            mgr.Configure(true, 50, 5, 0, 45, HybridPowerPriority.CpuPriority);
            var t = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

            bool changed = mgr.Evaluate(true, 50, 19.0, 190.0, 2400, DefaultBaseline, 0, t, out var act);
            Assert.True(changed);
            Assert.False(act.ApplyCpuLimits);
            Assert.True(act.ApplyGpuClockCap);
            Assert.Equal(2355, act.TargetGpuClockMHz);
        }

        [Fact]
        public void RestoresBaselineImmediately_WhenDisabledOrOnBattery() {
            var mgr = new HybridPowerManager();
            mgr.Configure(true, 50, 5, 0, 45, HybridPowerPriority.GpuPriority);
            var t = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

            Assert.True(mgr.Evaluate(true, 48, 12.0, 170.0, 2200, DefaultBaseline, 0, t, out _));
            Assert.True(mgr.IsLimiting);

            bool offAc = mgr.Evaluate(false, 48, 25.0, 50.0, 1200, DefaultBaseline, 0, t.AddSeconds(2), out var act);
            Assert.True(offAc);
            Assert.True(act.RestoreBaseline);
            Assert.True(act.ReleaseGpuClockCap);
            Assert.False(mgr.IsLimiting);
        }

        [Fact]
        public void ControlProtocol_ParsesPowerMgrCommand() {
            const string json = "{\"cmd\":\"power_mgr\",\"enabled\":true,\"floor_pct\":50,\"budget_w\":230,\"min_cpu_pl1\":45,\"priority\":\"Balanced\"}";
            var cmd = ControlProtocol.ParseCommand(json);

            Assert.NotNull(cmd);
            Assert.Equal("power_mgr", cmd!.Cmd);
            Assert.True(cmd.Enabled);
            Assert.Equal(50, cmd.FloorPct);
            Assert.Equal(230, cmd.BudgetWatts);
            Assert.Equal(45, cmd.MinCpuPl1);
            Assert.Equal("Balanced", cmd.Priority);
        }
    }
}
