  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;
using OmenMon.Library;

namespace OmenMon.AppGui {

    public enum ThemeModePreference {
        System = 0,
        Light = 1,
        Dark = 2
    }

    public sealed class ThemePalette {
        public bool IsDark;
        public Color Canvas;
        public Color HeaderBg;
        public Color CardBg;
        public Color Surface;
        public Color SurfaceHover;
        public Color Border;
        public Color BorderStrong;
        public Color Text;
        public Color TextMuted;
        public Color TextDim;
        public Color AccentBlue;
        public Color AccentCyan;
        public Color AccentGreen;
        public Color AccentAmber;
        public Color AccentRose;
        public Color AccentViolet;
        public Color ActiveCardBg;
        public Color SliderTrack;
        public Color SliderThumb;
        public Color InputBg;
    }

    // Live Windows Light & Dark theme manager backed by HKCU\...\Personalize\AppsUseLightTheme
    // and SystemEvents.UserPreferenceChanged for instant theme switching with zero restart.
    public static class HubTheme {

        public static readonly ThemePalette DarkPalette = new ThemePalette {
            IsDark       = true,
            Canvas       = Color.FromArgb(17, 21, 28),    // #11151C
            HeaderBg     = Color.FromArgb(22, 27, 36),    // #161B24
            CardBg       = Color.FromArgb(26, 32, 44),    // #1A202C
            Surface      = Color.FromArgb(35, 43, 59),    // #232B3B
            SurfaceHover = Color.FromArgb(44, 54, 74),    // #2C364A
            Border       = Color.FromArgb(46, 56, 74),    // #2E384A
            BorderStrong = Color.FromArgb(66, 80, 105),   // #425069
            Text         = Color.FromArgb(241, 245, 249), // #F1F5F9
            TextMuted    = Color.FromArgb(148, 163, 184), // #94A3B8
            TextDim      = Color.FromArgb(100, 116, 139), // #64748B
            AccentBlue   = Color.FromArgb(59, 130, 246),  // #3B82F6
            AccentCyan   = Color.FromArgb(6, 182, 212),   // #06B6D4
            AccentGreen  = Color.FromArgb(16, 185, 129),  // #10B981
            AccentAmber  = Color.FromArgb(245, 158, 11),  // #F59E0B
            AccentRose   = Color.FromArgb(239, 68, 68),   // #EF4444
            AccentViolet = Color.FromArgb(139, 92, 246),  // #8B5CF6
            ActiveCardBg = Color.FromArgb(27, 45, 76),    // #1B2D4C
            SliderTrack  = Color.FromArgb(51, 65, 85),    // #334155
            SliderThumb  = Color.FromArgb(248, 250, 252), // #F8FAFC
            InputBg      = Color.FromArgb(30, 38, 52)     // #1E2634
        };

        public static readonly ThemePalette LightPalette = new ThemePalette {
            IsDark       = false,
            Canvas       = Color.FromArgb(243, 245, 249), // #F3F5F9
            HeaderBg     = Color.FromArgb(255, 255, 255), // #FFFFFF
            CardBg       = Color.FromArgb(255, 255, 255), // #FFFFFF
            Surface      = Color.FromArgb(241, 245, 249), // #F1F5F9
            SurfaceHover = Color.FromArgb(226, 232, 240), // #E2E8F0
            Border       = Color.FromArgb(226, 232, 240), // #E2E8F0
            BorderStrong = Color.FromArgb(203, 213, 225), // #CBD5E1
            Text         = Color.FromArgb(15, 23, 42),    // #0F172A
            TextMuted    = Color.FromArgb(71, 85, 105),   // #475569
            TextDim      = Color.FromArgb(148, 163, 184), // #94A3B8
            AccentBlue   = Color.FromArgb(37, 99, 235),   // #2563EB
            AccentCyan   = Color.FromArgb(8, 145, 178),   // #0891B2
            AccentGreen  = Color.FromArgb(5, 150, 105),   // #059669
            AccentAmber  = Color.FromArgb(217, 119, 6),   // #D97706
            AccentRose   = Color.FromArgb(220, 38, 38),   // #DC2626
            AccentViolet = Color.FromArgb(124, 58, 237),  // #7C3AED
            ActiveCardBg = Color.FromArgb(239, 246, 255), // #EFF6FF
            SliderTrack  = Color.FromArgb(203, 213, 225), // #CBD5E1
            SliderThumb  = Color.FromArgb(255, 255, 255), // #FFFFFF
            InputBg      = Color.FromArgb(248, 250, 252)  // #F8FAFC
        };

        private static readonly object _lock = new object();
        private static bool _listening;
        private static string _fontFamilyName;

        public static event Action<ThemePalette> ThemeChanged;

        public static string UiFontName {
            get {
                if(_fontFamilyName != null)
                    return _fontFamilyName;
                try {
                    foreach(var ff in FontFamily.Families) {
                        if(string.Equals(ff.Name, "Segoe UI Variable Text", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ff.Name, "Segoe UI Variable Display", StringComparison.OrdinalIgnoreCase)) {
                            _fontFamilyName = ff.Name;
                            return _fontFamilyName;
                        }
                    }
                } catch { }
                _fontFamilyName = "Segoe UI";
                return _fontFamilyName;
            }
        }

        public static Font MakeFont(float size, FontStyle style = FontStyle.Regular) {
            return new Font(UiFontName, size, style, GraphicsUnit.Point);
        }

        public static bool IsSystemDarkMode() {
            try {
                using(RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) {
                    if(k != null) {
                        object v = k.GetValue("AppsUseLightTheme");
                        if(v != null)
                            return Convert.ToInt32(v) == 0;
                    }
                }
            } catch { }
            return true;
        }

        public static ThemeModePreference ParsePreference(string mode) {
            ThemeModePreference pref;
            if(!string.IsNullOrWhiteSpace(mode) && Enum.TryParse(mode.Trim(), true, out pref))
                return pref;
            return ThemeModePreference.System;
        }

        public static ThemePalette Resolve(string mode = null) {
            EnsureListening();
            ThemeModePreference pref = ParsePreference(mode ?? Config.GuiThemeMode);
            if(pref == ThemeModePreference.Light) return LightPalette;
            if(pref == ThemeModePreference.Dark)  return DarkPalette;
            return IsSystemDarkMode() ? DarkPalette : LightPalette;
        }

        public static ThemePalette Current => Resolve(Config.GuiThemeMode);

        public static void SetModePreference(ThemeModePreference pref) {
            Config.GuiThemeMode = pref.ToString();
            Config.Save();
            NotifyChanged();
        }

        public static void CyclePreference() {
            ThemeModePreference cur = ParsePreference(Config.GuiThemeMode);
            ThemeModePreference next = cur == ThemeModePreference.System
                ? ThemeModePreference.Light
                : (cur == ThemeModePreference.Light ? ThemeModePreference.Dark : ThemeModePreference.System);
            SetModePreference(next);
        }

        public static void NotifyChanged() {
            ThemePalette p = Current;
            try { ThemeChanged?.Invoke(p); } catch { }
        }

        private static void EnsureListening() {
            if(_listening)
                return;
            lock(_lock) {
                if(_listening)
                    return;
                _listening = true;
                SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
            }
        }

        private static void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) {
            if(e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color) {
                if(ParsePreference(Config.GuiThemeMode) == ThemeModePreference.System)
                    NotifyChanged();
            }
        }

        public static GraphicsPath RoundedRect(Rectangle rect, int radius) {
            var path = new GraphicsPath();
            int r = Math.Max(1, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));
            int d = r * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

}
