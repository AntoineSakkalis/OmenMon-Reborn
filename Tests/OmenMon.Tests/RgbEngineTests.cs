  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using OmenMon.Library;

namespace OmenMon.Tests {

    public class RgbEngineTests {

        [Theory]
        [InlineData(RgbMode.Off, false)]
        [InlineData(RgbMode.Static, false)]
        [InlineData(RgbMode.Ambient, true)]
        [InlineData(RgbMode.Audio, true)]
        [InlineData(RgbMode.Hybrid, true)]
        [InlineData(RgbMode.Breathing, true)]
        public void IsDynamicMode_GuaranteesZeroCpuWhenOffOrStatic(RgbMode mode, bool expectedDynamic) {
            Assert.Equal(expectedDynamic, RgbEngineMath.IsDynamicMode(mode));
        }

        [Fact]
        public void PrimaxProtocolGuard_AllowsSafeRamCommands_AndBlocksFlashAndBootloader() {
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdGetDeviceInfo, 0x01, 0, 0));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdGetEffect, 0x00, 0, 0));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdLightingPower, 0x00, 1, 1));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdLightingPower, 0x00, 1, 0));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdWriteRed, 0, 168, 0));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdWriteGreen, 1, 168, 0));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdWriteBlue, 2, 167, 0));
            Assert.True(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdWriteBlue, 2, 0, 0));

            // Strictly block MCU flash commit (0x0A) and factory reset/bootloader (0x10)
            Assert.False(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdFlashCommit, 0x00, 2, 0xAC));
            Assert.False(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdBootloader, 0x00, 0, 0));
            Assert.False(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdWriteRed, 3, 168, 0));
            Assert.False(PrimaxProtocolGuard.IsAllowedCommand(PrimaxProtocolGuard.CmdWriteRed, 0, 60, 0));
            Assert.False(PrimaxProtocolGuard.IsAllowedCommand(0x99, 0, 0, 0));
        }

        [Fact]
        public void AmbientKeyColors_SampleAndSmoothCorrectly() {
            // 2x1 screen grid: left = Pure Red, right = Pure Blue
            var grid = new[] {
                new RgbColor(255, 0, 0),
                new RgbColor(0, 0, 255)
            };
            var normX = new[] { 0.0f, 1.0f };
            var normY = new[] { 0.5f, 0.5f };

            var frame = RgbEngineMath.ComputeAmbientKeyColors(
                grid, 2, 1, normX, normY,
                prevColors: null, smoothingAlpha: 1.0, vibrance: 0.0, brightness: 1.0);

            Assert.Equal(2, frame.Length);
            Assert.True(frame[0].R > 240 && frame[0].B < 15);
            Assert.True(frame[1].B > 240 && frame[1].R < 15);
        }

        [Fact]
        public void AudioKeyColors_VuBar_LightsLeftKeysOnlyAtHalfPeak() {
            var normX = new[] { 0.1f, 0.4f, 0.9f };
            var normY = new[] { 0.5f, 0.5f, 0.5f };
            var accent = new RgbColor(0, 128, 255);

            var frame = RgbEngineMath.ComputeAudioKeyColors(
                peakLevel: 0.5f, bassLevel: 0.5f, midLevel: 0.4f, highLevel: 0.2f,
                style: RgbAudioStyle.VuBar,
                accentColor: accent,
                keyNormX: normX,
                keyNormY: normY,
                brightness: 1.0);

            int leftSum = frame[0].R + frame[0].G + frame[0].B;
            int rightSum = frame[2].R + frame[2].G + frame[2].B;
            Assert.True(leftSum > rightSum * 3);
        }

        [Fact]
        public void HybridAndFourZoneDownsample_PreserveChannelIntegrity() {
            var ambient = new[] {
                new RgbColor(200, 20, 20),
                new RgbColor(20, 200, 20),
                new RgbColor(20, 20, 200),
                new RgbColor(200, 200, 200)
            };
            var normX = new[] { 0.85f, 0.50f, 0.12f, 0.20f };

            var hybridLoud = RgbEngineMath.ComputeHybridKeyColors(ambient, peakLevel: 1.0f, brightness: 1.0);
            var hybridQuiet = RgbEngineMath.ComputeHybridKeyColors(ambient, peakLevel: 0.0f, brightness: 1.0);
            Assert.True(hybridLoud[0].R > hybridQuiet[0].R);

            var fourZones = RgbEngineMath.DownsampleToFourZones(ambient, normX);
            Assert.Equal(4, fourZones.Length);
            Assert.Equal(200, fourZones[0].R); // Right
            Assert.Equal(200, fourZones[1].G); // Middle
            Assert.Equal(200, fourZones[2].B); // Left
            Assert.Equal(200, fourZones[3].R); // WASD
        }

        [Fact]
        public void RgbColor_HexRoundTripAndVibranceBoostWork() {
            Assert.True(RgbColor.TryParseHex("#06B6D4", out var c));
            Assert.Equal("06B6D4", c.ToHex());
            var boosted = new RgbColor(150, 90, 80).BoostVibrance(0.8);
            Assert.True(boosted.R - boosted.B > 70);
        }

    }

}
