using System;
using OmenMon.Hardware.Gpu;
using OmenMon.Library;
using Xunit;

namespace OmenMon.Tests {

    public class GpuThermalGovernorTests {

        [Theory]
        [InlineData(-5, 0)]
        [InlineData(0, 0)]
        [InlineData(50, 60)]
        [InlineData(60, 60)]
        [InlineData(78, 78)]
        [InlineData(87, 87)]
        [InlineData(99, 87)]
        public void ClampMaxTemp_EnforcesExpectedBounds(int raw, int expected) {
            Assert.Equal(expected, GpuOcLogic.ClampMaxTemp(raw));
        }

        [Fact]
        public void IsStock_AccountsForMaxTemp() {
            Assert.True(GpuOcLogic.IsStock(new GpuOcSettings(0, 0, 0, 0)));
            Assert.False(GpuOcLogic.IsStock(new GpuOcSettings(0, 0, 0, 78)));
            Assert.False(GpuOcLogic.IsStock(new GpuOcSettings(252, 347, 0, 0)));
        }

        [Fact]
        public void Evaluate_DisabledOrInvalidTemp_NoOp() {
            var gov = new GpuThermalGovernor();
            gov.Configure(0, 0, hwPolicyActive: true);
            Assert.False(gov.IsEnabled);

            int nextCap;
            bool release;
            Assert.False(gov.Evaluate(90, 2600, DateTime.UtcNow, out nextCap, out release));

            gov.Configure(75, 0, hwPolicyActive: true);
            Assert.False(gov.Evaluate(0, 2600, DateTime.UtcNow, out nextCap, out release));
        }

        [Fact]
        public void Evaluate_HardwarePolicyCoversTargetWithoutOvershoot_NoOp() {
            var gov = new GpuThermalGovernor();
            gov.Configure(targetTempC: 78, userMaxClockMHz: 0, hwPolicyActive: true, hwTempLimitMinC: 75);

            int nextCap;
            bool release;
            // Inside hardware policy coverage (75..87) and <= target+1 with no prior SW cap -> let PMU handle it.
            Assert.False(gov.Evaluate(78, 2550, DateTime.UtcNow, out nextCap, out release));
            Assert.False(gov.Evaluate(79, 2400, DateTime.UtcNow, out nextCap, out release));
            Assert.Equal(0, gov.ActiveCapMHz);
        }

        [Fact]
        public void Evaluate_BelowHwFloor_EnforcesClosedLoopStepDownAndFloor() {
            var gov = new GpuThermalGovernor();
            gov.Configure(targetTempC: 70, userMaxClockMHz: 0, hwPolicyActive: true, hwTempLimitMinC: 75);

            var t0 = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
            int nextCap;
            bool release;

            // 73°C is +3°C over 70 -> step down min(90, 3*30)=90 MHz from snapped 2610 -> 2520 MHz
            Assert.True(gov.Evaluate(73, 2610, t0, out nextCap, out release));
            Assert.False(release);
            Assert.Equal(2520, nextCap);
            Assert.Equal(2520, gov.ActiveCapMHz);

            // Rate limited < 3s
            Assert.False(gov.Evaluate(74, 2520, t0.AddSeconds(2), out nextCap, out release));

            // After 3s, 72°C is +2°C -> step down 60 MHz -> 2460 MHz
            Assert.True(gov.Evaluate(72, 2520, t0.AddSeconds(3), out nextCap, out release));
            Assert.Equal(2460, nextCap);

            // Repeated severe overshoot stops safely at ThermalGovernorFloorMHz (900 MHz)
            for(int step = 1; step <= 30; step++)
                gov.Evaluate(80, 900, t0.AddSeconds(3 + step * 4), out nextCap, out release);

            Assert.Equal(GpuOcLogic.ThermalGovernorFloorMHz, gov.ActiveCapMHz);
        }

        [Fact]
        public void Evaluate_HysteresisDeadbandAndRecoveryToUserCapOrUncapped() {
            var gov = new GpuThermalGovernor();
            gov.Configure(targetTempC: 72, userMaxClockMHz: 2550, hwPolicyActive: true, hwTempLimitMinC: 75);

            var t0 = new DateTime(2026, 12, 2, 1, 0, 0, DateTimeKind.Utc);
            int nextCap;
            bool release;

            // Overshoot +1°C from user cap 2550 -> step down 30 MHz to 2520 MHz
            Assert.True(gov.Evaluate(73, 2550, t0, out nextCap, out release));
            Assert.Equal(2520, nextCap);

            // Deadband [70, 72] -> zero churn
            Assert.False(gov.Evaluate(72, 2520, t0.AddSeconds(10), out nextCap, out release));
            Assert.False(gov.Evaluate(71, 2520, t0.AddSeconds(20), out nextCap, out release));

            // Rate limited recovery < 5s after last adjust
            Assert.True(gov.Evaluate(73, 2520, t0.AddSeconds(25), out nextCap, out release)); // drops to 2490 at t0+25
            Assert.False(gov.Evaluate(69, 2490, t0.AddSeconds(28), out nextCap, out release));

            // >= 5s and <= 70 -> steps +15 to 2505, then +15 to 2520, then +15 to 2535, then 2550 (restores user cap & clears ActiveCapMHz)
            Assert.True(gov.Evaluate(69, 2490, t0.AddSeconds(31), out nextCap, out release));
            Assert.Equal(2505, nextCap);
            Assert.True(gov.Evaluate(68, 2505, t0.AddSeconds(37), out nextCap, out release));
            Assert.Equal(2520, nextCap);
            Assert.True(gov.Evaluate(68, 2520, t0.AddSeconds(43), out nextCap, out release));
            Assert.Equal(2535, nextCap);
            Assert.True(gov.Evaluate(68, 2535, t0.AddSeconds(49), out nextCap, out release));
            Assert.Equal(2550, nextCap);
            Assert.False(release);
            Assert.Equal(0, gov.ActiveCapMHz);

            // Uncapped mode releases clock lock cleanly at ReleaseCeilingMHz
            gov.Configure(targetTempC: 72, userMaxClockMHz: 0, hwPolicyActive: false);
            Assert.True(gov.Evaluate(73, 2970, t0.AddSeconds(60), out nextCap, out release));
            Assert.Equal(2940, nextCap);
            Assert.True(gov.Evaluate(68, 2940, t0.AddSeconds(66), out nextCap, out release));
            Assert.True(release);
            Assert.Equal(0, nextCap);
            Assert.Equal(0, gov.ActiveCapMHz);
        }

        [Fact]
        public void ParseCommand_ParsesGpuTempLimitAndProfile() {
            var cmd = ControlProtocol.ParseCommand("{\"cmd\":\"gpu_temp_limit\",\"max_temp\":76,\"profile\":\"Mining - Max Fans\"}");
            Assert.Equal("gpu_temp_limit", cmd.Cmd);
            Assert.Equal(76, cmd.MaxTemp);
            Assert.Equal("Mining - Max Fans", cmd.Profile);
        }

    }

}
