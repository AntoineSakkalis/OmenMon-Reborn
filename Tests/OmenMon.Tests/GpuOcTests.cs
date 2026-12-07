  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// GPU OC unit tests © 2026 AntoineSakkalis

using OmenMon.Hardware.Gpu;
using OmenMon.Library;

namespace OmenMon.Tests {

    public class GpuOcTests {

        [Theory]
        [InlineData(-999, -999, 500, -500, -500, 1200)]
        [InlineData(252, 347, 0, 252, 347, 0)]
        [InlineData(295, 925, 2550, 295, 925, 2550)]
        [InlineData(999, 2500, 5000, 400, 1500, 3150)]
        public void Clamp_EnforcesSafeBoundariesAndZeroUncapped(
            int rawCore, int rawMem, int rawCap,
            int expCore, int expMem, int expCap) {

            var clamped = GpuOcLogic.Clamp(new GpuOcSettings(rawCore, rawMem, rawCap));
            Assert.Equal(expCore, clamped.CoreOffsetMHz);
            Assert.Equal(expMem, clamped.MemOffsetMHz);
            Assert.Equal(expCap, clamped.MaxClockMHz);
        }

        [Fact]
        public void NvApiKHzConversions_MatchNvidiaPstates20Scale() {
            Assert.Equal(252000, GpuOcLogic.CoreOffsetToNvApiKHz(252));
            Assert.Equal(347000, GpuOcLogic.MemOffsetToNvApiKHz(347));
            Assert.Equal(925000, GpuOcLogic.MemOffsetToNvApiKHz(925));
            Assert.True(GpuOcLogic.IsStock(new GpuOcSettings(0, 0, 0)));
            Assert.False(GpuOcLogic.IsStock(new GpuOcSettings(252, 0, 0)));
        }

        [Fact]
        public void ControlProtocol_ParsesGpuOcAndResetCommands() {
            var c1 = ControlProtocol.ParseCommand("{\"cmd\":\"gpu_oc\",\"core\":252,\"mem\":347,\"max_clock\":2520}");
            Assert.Equal("gpu_oc", c1.Cmd);
            Assert.Equal(252, c1.Core);
            Assert.Equal(347, c1.Mem);
            Assert.Equal(2520, c1.MaxClock);

            var c2 = ControlProtocol.ParseCommand("{\"cmd\":\"gpu_oc\",\"reset\":true}");
            Assert.Equal("gpu_oc", c2.Cmd);
            Assert.True(c2.Reset);
        }

        [Fact]
        public void FormatThrottleReasons_DecodesNvmlBitmaskCleanly() {
            Assert.Equal("None", GpuOcLogic.FormatThrottleReasons(0UL));
            Assert.Equal("Idle", GpuOcLogic.FormatThrottleReasons(0x01UL));
            Assert.Equal("Sw Thermal", GpuOcLogic.FormatThrottleReasons(0x20UL));
            Assert.Equal("Power Cap, Sw Thermal", GpuOcLogic.FormatThrottleReasons(0x04UL | 0x20UL));
        }

        [Fact]
        public void SmartVramGovernor_ClampAndLifecycle_BehavesSafely() {
            Assert.Equal(0, SmartVramGovernor.ClampMemLockMHz(0));
            Assert.Equal(0, SmartVramGovernor.ClampMemLockMHz(-50));
            Assert.Equal(405, SmartVramGovernor.ClampMemLockMHz(200));
            Assert.Equal(810, SmartVramGovernor.ClampMemLockMHz(810));
            Assert.Equal(9001, SmartVramGovernor.ClampMemLockMHz(15000));

            var gov = new SmartVramGovernor();
            gov.Configure(810);
            Assert.True(gov.IsEnabled);
            Assert.False(gov.IsLocked);

            int lockMHz;
            bool unlock;
            // Core-only mining (100% GPU, 0% mem controller, 188 MB VRAM): needs 2 ticks to engage
            Assert.False(gov.Evaluate(100, 0, 188, out lockMHz, out unlock));
            Assert.False(gov.IsLocked);
            Assert.True(gov.Evaluate(100, 0, 188, out lockMHz, out unlock));
            Assert.True(gov.IsLocked);
            Assert.False(unlock);
            Assert.Equal(810, lockMHz);

            // Instant 0-tick release when switching to a VRAM-heavy algorithm (e.g. 4.5 GB DAG)
            Assert.True(gov.Evaluate(100, 10, 4500, out lockMHz, out unlock));
            Assert.True(unlock);
            Assert.False(gov.IsLocked);

            // Re-engage on core-only load, then verify instant release on high mem controller util
            Assert.False(gov.Evaluate(98, 2, 474, out lockMHz, out unlock));
            Assert.True(gov.Evaluate(99, 1, 474, out lockMHz, out unlock));
            Assert.True(gov.IsLocked);
            Assert.True(gov.Evaluate(100, 45, 900, out lockMHz, out unlock));
            Assert.True(unlock);
            Assert.False(gov.IsLocked);

            // Re-engage then verify 3-tick idle unlock
            Assert.False(gov.Evaluate(100, 0, 250, out lockMHz, out unlock));
            Assert.True(gov.Evaluate(100, 0, 250, out lockMHz, out unlock));
            Assert.True(gov.IsLocked);
            Assert.False(gov.Evaluate(5, 0, 250, out lockMHz, out unlock));
            Assert.False(gov.Evaluate(5, 0, 250, out lockMHz, out unlock));
            Assert.True(gov.Evaluate(5, 0, 250, out lockMHz, out unlock));
            Assert.True(unlock);
            Assert.False(gov.IsLocked);

            // Disabling while locked immediately emits unlock
            Assert.False(gov.Evaluate(100, 0, 250, out lockMHz, out unlock));
            Assert.True(gov.Evaluate(100, 0, 250, out lockMHz, out unlock));
            Assert.True(gov.IsLocked);
            gov.Configure(0);
            Assert.False(gov.IsEnabled);
            Assert.True(gov.Evaluate(100, 0, 250, out lockMHz, out unlock));
            Assert.True(unlock);
            Assert.False(gov.IsLocked);
        }

    }

}
