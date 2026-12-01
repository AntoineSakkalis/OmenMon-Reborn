  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Globalization;

// Main project compiles with nullable disabled; OmenMon.Tests (.NET 8) enables it.
#nullable disable

namespace OmenMon.Library {

    public enum RgbMode {
        Off = 0,
        Static = 1,
        Ambient = 2,
        Audio = 3,
        Hybrid = 4,
        Breathing = 5
    }

    public enum RgbAudioStyle {
        VuBar = 0,
        BeatPulse = 1,
        Spectrum = 2
    }

    public struct RgbColor {
        public byte R;
        public byte G;
        public byte B;

        public RgbColor(byte r, byte g, byte b) {
            this.R = r;
            this.G = g;
            this.B = b;
        }

        public static RgbColor Black => new RgbColor(0, 0, 0);

        public string ToHex() {
            return this.R.ToString("X2", CultureInfo.InvariantCulture)
                 + this.G.ToString("X2", CultureInfo.InvariantCulture)
                 + this.B.ToString("X2", CultureInfo.InvariantCulture);
        }

        public int ToArgbInt() {
            return unchecked((int)(0xFF000000u | ((uint)this.R << 16) | ((uint)this.G << 8) | this.B));
        }

        public static RgbColor FromArgbInt(int argb) {
            return new RgbColor((byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF));
        }

        public static bool TryParseHex(string hex, out RgbColor color) {
            color = Black;
            if(string.IsNullOrWhiteSpace(hex))
                return false;
            string s = hex.Trim();
            if(s.StartsWith("#", StringComparison.Ordinal))
                s = s.Substring(1);
            if(s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(2);
            if(s.Length != 6)
                return false;
            int val;
            if(!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                return false;
            color = new RgbColor((byte)((val >> 16) & 0xFF), (byte)((val >> 8) & 0xFF), (byte)(val & 0xFF));
            return true;
        }

        public static RgbColor ParseHexOrDefault(string hex, RgbColor fallback) {
            RgbColor parsed;
            return TryParseHex(hex, out parsed) ? parsed : fallback;
        }

        public RgbColor Scale(double factor) {
            double f = factor < 0 ? 0 : (factor > 1 ? 1 : factor);
            return new RgbColor(
                (byte)Math.Round(this.R * f),
                (byte)Math.Round(this.G * f),
                (byte)Math.Round(this.B * f));
        }

        public static RgbColor Lerp(RgbColor a, RgbColor b, double t) {
            double u = t < 0 ? 0 : (t > 1 ? 1 : t);
            return new RgbColor(
                (byte)Math.Round(a.R + (b.R - a.R) * u),
                (byte)Math.Round(a.G + (b.G - a.G) * u),
                (byte)Math.Round(a.B + (b.B - a.B) * u));
        }

        public RgbColor BoostVibrance(double amount) {
            double a = amount < 0 ? 0 : (amount > 1 ? 1 : amount);
            if(a <= 0.001)
                return this;

            double r = this.R / 255.0;
            double g = this.G / 255.0;
            double b = this.B / 255.0;

            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double avg = (r + g + b) / 3.0;

            if(max - min < 0.02)
                return this;

            double gain = 1.0 + a * 1.45;
            double nr = Clamp01(avg + (r - avg) * gain);
            double ng = Clamp01(avg + (g - avg) * gain);
            double nb = Clamp01(avg + (b - avg) * gain);

            // Slight luminance lift on saturated colors so rich tones punch nicely on LEDs
            double maxOut = Math.Max(nr, Math.Max(ng, nb));
            if(maxOut > 0.05 && maxOut < 0.85) {
                double lift = 1.0 + a * 0.22;
                nr = Clamp01(nr * lift);
                ng = Clamp01(ng * lift);
                nb = Clamp01(nb * lift);
            }

            return new RgbColor(
                (byte)Math.Round(nr * 255.0),
                (byte)Math.Round(ng * 255.0),
                (byte)Math.Round(nb * 255.0));
        }

        public static RgbColor FromHsv(double hueDeg, double sat, double val) {
            double h = ((hueDeg % 360.0) + 360.0) % 360.0;
            double s = Clamp01(sat);
            double v = Clamp01(val);
            double c = v * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = v - c;

            double r = 0, g = 0, b = 0;
            if(h < 60) { r = c; g = x; }
            else if(h < 120) { r = x; g = c; }
            else if(h < 180) { g = c; b = x; }
            else if(h < 240) { g = x; b = c; }
            else if(h < 300) { r = x; b = c; }
            else { r = c; b = x; }

            return new RgbColor(
                (byte)Math.Round((r + m) * 255.0),
                (byte)Math.Round((g + m) * 255.0),
                (byte)Math.Round((b + m) * 255.0));
        }

        private static double Clamp01(double x) {
            return x < 0.0 ? 0.0 : (x > 1.0 ? 1.0 : x);
        }
    }

    // Strict allow-list for Primax Per-Key MCU HID commands (VID 0x0461, Cybug/Ralph).
    // Explicitly forbids 0x0A (MCU flash write - prevents wear during animations) and
    // 0x10 (factory restore / bootloader mode).
    public static class PrimaxProtocolGuard {

        public const byte CmdWriteRed      = 0x05;
        public const byte CmdWriteGreen    = 0x06;
        public const byte CmdWriteBlue     = 0x07;
        public const byte CmdLightingPower = 0x09;
        public const byte CmdFlashCommit   = 0x0A; // NEVER ALLOWED
        public const byte CmdBootloader    = 0x10; // NEVER ALLOWED
        public const byte CmdGetDeviceInfo = 0x80;
        public const byte CmdGetEffect     = 0x83;

        public static bool IsAllowedCommand(byte cmd, byte index, int payloadLen, byte firstByte) {
            if(cmd == CmdFlashCommit || cmd == CmdBootloader)
                return false;

            if(cmd == CmdGetDeviceInfo && (index == 0x01 || index == 0x02) && payloadLen == 0)
                return true;

            if(cmd == CmdGetEffect && index == 0x00 && payloadLen == 0)
                return true;

            if(cmd == CmdLightingPower && index == 0x00 && payloadLen == 1 && firstByte <= 1)
                return true;

            if((cmd == CmdWriteRed || cmd == CmdWriteGreen || cmd == CmdWriteBlue)
                && index <= 2
                && (payloadLen == 0 || payloadLen == 167 || payloadLen == 168))
                return true;

            return false;
        }
    }

    // Pure, dependency-free RGB frame synthesis math (tested in .NET 8 OmenMon.Tests).
    public static class RgbEngineMath {

        // Guarantee: ONLY dynamic modes run background animation / sampling threads.
        // Off and Static apply once and use 0 threads, 0 timers, 0% CPU.
        public static bool IsDynamicMode(RgbMode mode) {
            return mode == RgbMode.Ambient
                || mode == RgbMode.Audio
                || mode == RgbMode.Hybrid
                || mode == RgbMode.Breathing;
        }

        public static bool NeedsScreenCapture(RgbMode mode) {
            return mode == RgbMode.Ambient || mode == RgbMode.Hybrid;
        }

        public static bool NeedsAudioCapture(RgbMode mode) {
            return mode == RgbMode.Audio || mode == RgbMode.Hybrid;
        }

        public static RgbMode ParseMode(string text, RgbMode fallback = RgbMode.Off) {
            RgbMode parsed;
            if(!string.IsNullOrWhiteSpace(text) && Enum.TryParse(text.Trim(), true, out parsed))
                return parsed;
            return fallback;
        }

        public static RgbAudioStyle ParseAudioStyle(string text, RgbAudioStyle fallback = RgbAudioStyle.VuBar) {
            RgbAudioStyle parsed;
            if(!string.IsNullOrWhiteSpace(text) && Enum.TryParse(text.Trim(), true, out parsed))
                return parsed;
            return fallback;
        }

        public static double NormalizeBrightness(int brightnessPercent) {
            if(brightnessPercent <= 0) return 0.0;
            if(brightnessPercent >= 100) return 1.0;
            return brightnessPercent / 100.0;
        }

        public static RgbColor[] ComputeStaticKeyColors(int keyCount, RgbColor baseColor, double brightness) {
            var outColors = new RgbColor[keyCount];
            RgbColor scaled = baseColor.Scale(brightness);
            for(int i = 0; i < keyCount; i++)
                outColors[i] = scaled;
            return outColors;
        }

        public static RgbColor[] ComputeBreathingKeyColors(int keyCount, RgbColor baseColor, double phaseRad, double brightness) {
            double wave = 0.12 + 0.88 * (0.5 * (1.0 - Math.Cos(phaseRad)));
            RgbColor scaled = baseColor.Scale(wave * brightness);
            var outColors = new RgbColor[keyCount];
            for(int i = 0; i < keyCount; i++)
                outColors[i] = scaled;
            return outColors;
        }

        public static RgbColor[] ComputeAmbientKeyColors(
            RgbColor[] gridSamples,
            int gridCols,
            int gridRows,
            float[] keyNormX,
            float[] keyNormY,
            RgbColor[] prevColors,
            double smoothingAlpha,
            double vibrance,
            double brightness) {

            int count = keyNormX != null ? keyNormX.Length : 0;
            var result = new RgbColor[count];
            if(count == 0)
                return result;

            bool hasGrid = gridSamples != null && gridCols > 0 && gridRows > 0 && gridSamples.Length >= gridCols * gridRows;
            double alpha = smoothingAlpha < 0.05 ? 0.05 : (smoothingAlpha > 1.0 ? 1.0 : smoothingAlpha);

            for(int k = 0; k < count; k++) {
                RgbColor raw = RgbColor.Black;
                if(hasGrid) {
                    double nx = Clamp01(keyNormX[k]);
                    double ny = keyNormY != null && k < keyNormY.Length ? Clamp01(keyNormY[k]) : 0.5;
                    raw = SampleBilinear(gridSamples, gridCols, gridRows, nx, ny);
                }

                RgbColor boosted = raw.BoostVibrance(vibrance).Scale(brightness);
                if(prevColors != null && k < prevColors.Length)
                    result[k] = RgbColor.Lerp(prevColors[k], boosted, alpha);
                else
                    result[k] = boosted;
            }
            return result;
        }

        public static RgbColor[] ComputeAudioKeyColors(
            float peakLevel,
            float bassLevel,
            float midLevel,
            float highLevel,
            RgbAudioStyle style,
            RgbColor accentColor,
            float[] keyNormX,
            float[] keyNormY,
            double brightness) {

            int count = keyNormX != null ? keyNormX.Length : 0;
            var result = new RgbColor[count];
            if(count == 0)
                return result;

            double peak = Clamp01(peakLevel);
            double bass = Clamp01(bassLevel);
            double mid  = Clamp01(midLevel);
            double high = Clamp01(highLevel);

            if(style == RgbAudioStyle.BeatPulse) {
                double energy = Math.Max(peak, bass * 1.15);
                if(energy > 1.0) energy = 1.0;
                double floorGlow = 0.08 + 0.92 * Math.Pow(energy, 0.85);
                RgbColor c = accentColor.Scale(floorGlow * brightness);
                for(int k = 0; k < count; k++)
                    result[k] = c;
                return result;
            }

            if(style == RgbAudioStyle.Spectrum) {
                for(int k = 0; k < count; k++) {
                    double x = Clamp01(keyNormX[k]);
                    double bandEnergy;
                    RgbColor bandColor;
                    if(x < 0.34) {
                        bandEnergy = bass;
                        bandColor = RgbColor.Lerp(new RgbColor(239, 68, 68), new RgbColor(245, 158, 11), x / 0.34);
                    } else if(x < 0.68) {
                        bandEnergy = mid;
                        bandColor = RgbColor.Lerp(new RgbColor(16, 185, 129), new RgbColor(6, 182, 212), (x - 0.34) / 0.34);
                    } else {
                        bandEnergy = high;
                        bandColor = RgbColor.Lerp(new RgbColor(59, 130, 246), new RgbColor(168, 85, 247), (x - 0.68) / 0.32);
                    }
                    double intens = 0.08 + 0.92 * bandEnergy;
                    result[k] = bandColor.Scale(intens * brightness);
                }
                return result;
            }

            // Default: VuBar sweep left-to-right with smooth tip falloff & rich gradient
            double threshold = peak;
            RgbColor lowGlow = accentColor.Scale(0.06 * brightness);
            for(int k = 0; k < count; k++) {
                double x = Clamp01(keyNormX[k]);
                double diff = threshold - x;
                if(diff >= 0.0) {
                    RgbColor grad = VuGradientColor(x);
                    result[k] = grad.Scale(brightness);
                } else if(diff > -0.09 && threshold > 0.02) {
                    double feather = (diff + 0.09) / 0.09;
                    RgbColor grad = VuGradientColor(x).Scale(feather * brightness);
                    result[k] = RgbColor.Lerp(lowGlow, grad, feather);
                } else {
                    result[k] = lowGlow;
                }
            }
            return result;
        }

        public static RgbColor[] ComputeHybridKeyColors(
            RgbColor[] ambientColors,
            float peakLevel,
            double brightness) {

            int count = ambientColors != null ? ambientColors.Length : 0;
            var result = new RgbColor[count];
            if(count == 0)
                return result;

            double beatMod = 0.35 + 0.65 * Clamp01(peakLevel);
            // ambientColors are already brightness-scaled when coming from ComputeAmbientKeyColors;
            // Apply beat modulation and clamp cleanly via Scale.
            double scale = beatMod * (brightness <= 0 ? 0.0 : 1.0);
            for(int k = 0; k < count; k++)
                result[k] = ambientColors[k].Scale(scale);
            return result;
        }

        // Maps N per-key colors into the 4 BIOS zones expected by BiosData.ColorTable:
        //   Zone 0 = Right, Zone 1 = Middle, Zone 2 = Left, Zone 3 = WASD
        public static RgbColor[] DownsampleToFourZones(RgbColor[] keyColors, float[] keyNormX) {
            var zones = new RgbColor[4];
            if(keyColors == null || keyColors.Length == 0 || keyNormX == null || keyNormX.Length != keyColors.Length)
                return zones;

            long[] sumR = new long[4], sumG = new long[4], sumB = new long[4];
            int[] cnt = new int[4];

            for(int i = 0; i < keyColors.Length; i++) {
                float x = keyNormX[i];
                int z;
                if(x > 0.72f) z = 0;       // Right (numpad/arrows)
                else if(x > 0.33f) z = 1;  // Middle
                else {
                    z = (x >= 0.14f && x <= 0.27f) ? 3 : 2; // WASD cluster vs Left modifiers
                }
                sumR[z] += keyColors[i].R;
                sumG[z] += keyColors[i].G;
                sumB[z] += keyColors[i].B;
                cnt[z]++;
            }

            // Fallback if WASD bucket missed
            if(cnt[3] == 0 && cnt[2] > 0) {
                sumR[3] = sumR[2]; sumG[3] = sumG[2]; sumB[3] = sumB[2]; cnt[3] = cnt[2];
            }

            for(int z = 0; z < 4; z++) {
                if(cnt[z] > 0)
                    zones[z] = new RgbColor(
                        (byte)(sumR[z] / cnt[z]),
                        (byte)(sumG[z] / cnt[z]),
                        (byte)(sumB[z] / cnt[z]));
            }
            return zones;
        }

        private static RgbColor SampleBilinear(RgbColor[] grid, int cols, int rows, double nx, double ny) {
            double fx = nx * Math.Max(0, cols - 1);
            double fy = ny * Math.Max(0, rows - 1);
            int x0 = (int)Math.Floor(fx);
            int y0 = (int)Math.Floor(fy);
            int x1 = Math.Min(cols - 1, x0 + 1);
            int y1 = Math.Min(rows - 1, y0 + 1);
            double tx = fx - x0;
            double ty = fy - y0;

            RgbColor c00 = grid[y0 * cols + x0];
            RgbColor c10 = grid[y0 * cols + x1];
            RgbColor c01 = grid[y1 * cols + x0];
            RgbColor c11 = grid[y1 * cols + x1];

            RgbColor top = RgbColor.Lerp(c00, c10, tx);
            RgbColor bot = RgbColor.Lerp(c01, c11, tx);
            return RgbColor.Lerp(top, bot, ty);
        }

        private static RgbColor VuGradientColor(double x) {
            if(x < 0.35)
                return RgbColor.Lerp(new RgbColor(16, 185, 129), new RgbColor(6, 182, 212), x / 0.35);
            if(x < 0.72)
                return RgbColor.Lerp(new RgbColor(6, 182, 212), new RgbColor(245, 158, 11), (x - 0.35) / 0.37);
            return RgbColor.Lerp(new RgbColor(245, 158, 11), new RgbColor(239, 68, 68), (x - 0.72) / 0.28);
        }

        private static double Clamp01(double v) {
            return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v);
        }
    }

}
