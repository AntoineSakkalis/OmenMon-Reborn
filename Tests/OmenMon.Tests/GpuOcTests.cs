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

    }

}
