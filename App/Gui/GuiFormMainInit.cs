  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OmenMon.Hardware;
using OmenMon.Hardware.Gpu;
using OmenMon.Library;
using OmenMon.Library.Gui;

namespace OmenMon.AppGui {

    // Main Control Hub Window — Windows 11 Fluent Left-Sidebar + True Native DPI Scaling
    public partial class GuiFormMain : Form {

        private float UiScale => DpiHelper.ScaleOf(this);

        private int S(int px) {
            return (int)Math.Round(px * this.UiScale);
        }

#region Preserved Internal Contract Fields
        private CheckBox ChkKbdBacklight;
        private ComboBox CmbFanMode;
        private RoundedCard GrpFan;
        private RoundedCard GrpKbd;
        private RoundedCard GrpTmp;
        private Label LblFan0Cap, LblFan1Cap;
        private Label LblFan0Rte, LblFan1Rte;
        private Label LblFan0Val, LblFan1Val;
        private Label LblFanCountdown;
        private Label LblFanUnitRte, LblFanUnitVal;
        private Label LblTmp0Cap, LblTmp1Cap, LblTmp2Cap, LblTmp3Cap, LblTmp4Cap, LblTmp5Cap, LblTmp6Cap, LblTmp7Cap, LblTmp8Cap;
        private Label LblTmp0Val, LblTmp1Val, LblTmp2Val, LblTmp3Val, LblTmp4Val, LblTmp5Val, LblTmp6Val, LblTmp7Val, LblTmp8Val;
        internal PictureBox PicKbd;
        private ModernProgressBar BarFan0Rte;
        private ModernProgressBar BarFan1Rte;
        private ModernSlider SldFan0Lvl, SldFan1Lvl;
        private ToolTip Tip;
#endregion

#region Sidebar, Header & Pages
        private Panel PnlSidebar;
        private Label LblSideBrand;
        private Label LblSideIdentity;
        private readonly List<NavSidebarItem> NavItems = new List<NavSidebarItem>();
        private StatPill StatSideCpu;
        private StatPill StatSideGpu;
        private StatPill StatSideWatchdog;

        private Panel PnlMainArea;
        private Panel PnlPageHeader;
        private Label LblPageTitle;
        private Label LblPageSubtitle;
        private Label LblStatusToast;
        private PillButton BtnHeaderMode;
        private PillButton BtnHeaderModeSave;
        private PillButton BtnHeaderModeRevert;
        private PillButton BtnHeaderTheme;
        private Panel PnlPageHost;

        private Panel PageOverview;
        private Panel PageGpuOc;
        private Panel PageFans;
        private Panel PageRgb;
        private Panel PageAdvanced;
        private Panel PageSettings;

        // Page 1: Dashboard
        private FlowLayoutPanel FlowProfiles;
        private PillButton BtnOvNewProfile;
        private readonly List<RoundedCard> ProfileCards = new List<RoundedCard>();
        private Label LblOvCpuSummary;
        private readonly List<PillButton> Pl1Pills = new List<PillButton>();
        private FlowLayoutPanel FlowOvPowerPlans;
        private readonly List<PillButton> PowerPlanPills = new List<PillButton>();
        private Label LblOvGpuSummary;
        private readonly List<PillButton> GpuPowerPills = new List<PillButton>();
        private readonly List<PillButton> NvpwrPills = new List<PillButton>();
        private PillButton BtnOvAntiCheatNote;
        private FlowLayoutPanel FlowOvRefresh;
        private readonly List<PillButton> RefreshPills = new List<PillButton>();
        private PillButton BtnOvDisplayOff;

        // Page 2: GPU Overclock
        private Label LblOcBanner;
        private Label LblOcBannerSub;
        private Label LblOcDirty;
        private Label LblOcStatus;
        private ModernSlider SldOcCore;
        private ValueStepper StpOcCore;
        private ModernSlider SldOcMem;
        private ValueStepper StpOcMem;
        private ModernToggleSwitch SwOcCapEnable;
        private Label LblOcCapText;
        private ModernSlider SldOcCap;
        private ValueStepper StpOcCap;
        private ModernToggleSwitch SwOcTempEnable;
        private Label LblOcTempText;
        private ModernSlider SldOcTemp;
        private ValueStepper StpOcTemp;
        private ModernToggleSwitch SwOcStartup;
        private Label LblOcStartupText;
        private ComboBox CmbOcSaveProfile;
        private PillButton BtnOcPresetStock, BtnOcPresetDaily, BtnOcPresetCool, BtnOcPresetMax;
        private PillButton BtnOcApply, BtnOcReset, BtnOcLoadMode, BtnOcSaveMode;
        private Label LblOcModePreview;

        // Page 3: Fans & Cooling
        private FlowLayoutPanel FlowFanProgs;
        private readonly List<PillButton> FanProgPills = new List<PillButton>();
        private PillButton BtnFanEditCurves;
        private PillButton BtnFanToggleManual;
        private Panel PnlFanManualOverride;
        private PillButton BtnManAuto, BtnManConst, BtnManMax, BtnManOff;
        private readonly List<PillButton> FanManualModePills = new List<PillButton>();
        private PillButton BtnFanSet;
        private Label LblFan0SetVal, LblFan1SetVal, LblFanManualNotice;
        private bool ManualOverrideExpanded;
        private readonly List<RoundedCard> TempTileCards = new List<RoundedCard>();
        private RoundedCard GrpFanSafety;
        private ModernToggleSwitch SwFanPanic;
        private ValueStepper StpFanPanicTemp, StpFanPanicHyst;
        private ModernToggleSwitch SwFanSharedTemp;
        private ValueStepper StpFanCountdown;
        private ModernToggleSwitch SwFanSuspend, SwFanHbBat, SwFanExtendAlways;
        private Panel PnlFansBottomSpacer;

        // Page 4: Keyboard RGB
        private KeyboardPreviewControl KbdPreview;
        private Label LblRgbStatus;
        private readonly List<PillButton> RgbModePills = new List<PillButton>();
        private readonly List<PillButton> RgbAudioPills = new List<PillButton>();
        private readonly List<PillButton> RgbSwatchPills = new List<PillButton>();
        private PillButton BtnRgbPickColor;
        private Label LblRgbAudioCap;
        private Label LblRgbColorCap;
        private Label LblRgbCpuBadge;
        private ModernSlider SldRgbBright;
        private Label LblRgbBrightVal;
        private ModernSlider SldRgbVibrance;
        private Label LblRgbVibranceVal;
        private ModernToggleSwitch SwRgbPauseSleep;
        private System.Windows.Forms.Timer RgbPreviewTimer;
        private System.Windows.Forms.Timer RgbDebounceTimer;

        // Page 5: Advanced Tuning
        private Label LblAdvBiosInfo;
        private ValueStepper StpAdvCpuPl1, StpAdvCpuPl2, StpAdvCpuPl4, StpAdvCpuGpu;
        private ComboBox CmbAdvSaveProfile;
        private PillButton BtnAdvCpuApply, BtnAdvCpuMax, BtnAdvLoadMode, BtnAdvSaveMode;
        private Label LblAdvModePreview;
        private ModernToggleSwitch SwAdvPwrMgr;
        private Label LblAdvPwrMgrStatus;
        private ValueStepper StpAdvPwrFloor, StpAdvPwrHyst, StpAdvPwrMinCpu;
        private readonly List<PillButton> AdvPwrPrioPills = new List<PillButton>();
        private Label LblAdvPlanInfo;
        private ComboBox CmbAdvTargetPlan;
        private Label LblAdvTargetTuningSummary;
        private readonly List<PillButton> AdvParkPills = new List<PillButton>();
        private readonly List<PillButton> AdvEppPills = new List<PillButton>();
        private readonly List<PillButton> AdvHeteroPills = new List<PillButton>();
        private readonly List<PillButton> AdvBoostPills = new List<PillButton>();
        private readonly List<PillButton> AdvAspmPills = new List<PillButton>();
        private ModernToggleSwitch SwAdvTimer;
        private PillButton BtnAdvPresetGaming, BtnAdvPresetEco;
        private ModernToggleSwitch SwAdvCudaP2Off;
        private readonly List<PillButton> AdvNvPowerPills = new List<PillButton>();
        private Label LblAdvKernelStatus;
        private PillButton BtnAdvAntiCheatMode, BtnAdvUnlockMode;
        private readonly List<PillButton> AdvMuxPills = new List<PillButton>();
        private Label LblAdvHwHealth;
        private Label LblAdvBatHealth;
        private ModernToggleSwitch SwAdvBiosIdle, SwAdvEcHid;
        private PillButton BtnAdvEcInspect;
        private Label LblAdvVbs, LblAdvPcie, LblAdvTsAudit;
        private PillButton BtnAdvOpenVbs, BtnAdvOpenTs, BtnAdvRefreshAudit;

        // Page 6: Settings
        private readonly List<PillButton> ThemePills = new List<PillButton>();
        private ModernToggleSwitch SwSetCaffeine;
        private ModernToggleSwitch SwSetStayTop;
        private ModernToggleSwitch SwSetDynIcon;
        private ModernToggleSwitch SwSetDynBg;
        private ModernToggleSwitch SwSetStartup;
        private ModernToggleSwitch SwSetAutoConfig;
        private ModernToggleSwitch SwSetStartupGpuOc;
        private ModernToggleSwitch SwSetFahrenheit;
        private ModernToggleSwitch SwSetCloseExit;
        private ComboBox CmbSetDefaultAc, CmbSetDefaultBat;
        private ModernToggleSwitch SwSetAcFlicker, SwSetBatGlitch, SwSetDispAwake, SwSetFanPipe, SwSetCtrlPipe;
        private readonly List<PillButton> AdvOmenKeyPills = new List<PillButton>();
        private TextBox TxtSetOmenKeyCmd;
        private PillButton BtnSetOmenKeyBrowse;
        private CheckBox ChkSetOmenKeyMin;
        private Label LblSetStartupSummary;
        private Label LblSetPlanCleanupInfo;
        private PillButton BtnSetCleanPlans;
        private PillButton BtnSetCalibrate;
        private PillButton BtnSetCopyDiag;
        private PillButton BtnSetScheduler, BtnSetOpenCfg;

        private readonly List<RoundedCard> AllCards = new List<RoundedCard>();
        private readonly List<Label> PrimaryLabels = new List<Label>();
        private readonly List<Label> MutedLabels = new List<Label>();
        private readonly List<ValueStepper> ThemeSteppers = new List<ValueStepper>();
        private int ActiveTabIndex;
#endregion

#region Initialization
        private void Initialize() {
            ThemePalette p = HubTheme.Current;

            this.FormClosing += EventFormClosing;
            this.VisibleChanged += EventFormVisibleChanged;
            this.Shown += EventFormShown;
            this.HelpButtonClicked += EventActionHelp;

            this.FigureFont = new Font(
                GdiFont.Get(0),
                S(22),
                FontStyle.Regular,
                GraphicsUnit.Pixel);

            this.Tip = new ToolTip(this.Components) {
                InitialDelay = 180,
                ReshowDelay = 60,
                AutoPopDelay = 6500
            };

            this.SuspendLayout();

            // Crucial: we handle DPI cleanly via S(px) so PerMonitorV2 never mis-scales custom owner-drawn controls.
            this.AutoScaleMode = AutoScaleMode.None;
            this.BackColor = p.Canvas;
            this.ForeColor = p.Text;
            this.Font = HubTheme.MakeFont(9.2F);

            Rectangle wa = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1920, 1080);
            int targetW = Math.Min((int)(wa.Width * 0.92), S(1100));
            int targetH = Math.Min((int)(wa.Height * 0.92), S(730));
            this.ClientSize = new Size(targetW, targetH);
            this.MinimumSize = new Size(Math.Min(wa.Width, S(960)), Math.Min(wa.Height, S(620)));
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Icon = OmenMon.Resources.IconTray;
            this.Name = Gui.T_FRM + "Main";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Text = "OmenMon Control Hub";
            this.DoubleBuffered = true;

            BuildSidebar(p);
            BuildMainArea(p);

            this.Controls.Add(this.PnlMainArea);
            this.Controls.Add(this.PnlSidebar);

            this.RgbPreviewTimer = new System.Windows.Forms.Timer(this.Components) {
                Interval = 90,
                Enabled = false
            };
            this.RgbPreviewTimer.Tick += EventRgbPreviewTick;

            this.RgbDebounceTimer = new System.Windows.Forms.Timer(this.Components) {
                Interval = 120,
                Enabled = false
            };
            this.RgbDebounceTimer.Tick += EventRgbDebounceTick;

            SelectTab(0);
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private RoundedCard CreateCard(string title, string subtitle, int x, int y, int w, int h) {
            var card = new RoundedCard {
                Title = title ?? "",
                Subtitle = subtitle ?? "",
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(h)),
                CornerRadius = 10
            };
            this.AllCards.Add(card);
            return card;
        }

        private Label MakeLabel(string text, int x, int y, int w, int h, float size, FontStyle style, bool muted) {
            ThemePalette p = HubTheme.Current;
            var lbl = new Label {
                Text = text,
                UseMnemonic = false,
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(h)),
                BackColor = Color.Transparent,
                ForeColor = muted ? p.TextMuted : p.Text,
                Font = HubTheme.MakeFont(size, style)
            };
            if(muted) this.MutedLabels.Add(lbl);
            else this.PrimaryLabels.Add(lbl);
            return lbl;
        }

        private ValueStepper MakeStepper(int x, int y, int w, int min, int max, int inc, string suffix) {
            var stp = new ValueStepper {
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(32)),
                Minimum = min,
                Maximum = max,
                Increment = inc,
                Suffix = suffix
            };
            this.ThemeSteppers.Add(stp);
            return stp;
        }

        private Panel CreateScrollPage(ThemePalette p, int initW, int initH) {
            return new Panel {
                Size = new Size(initW, initH),
                Dock = DockStyle.Fill,
                BackColor = p.Canvas,
                AutoScroll = true,
                Visible = false
            };
        }

        private void BuildSidebar(ThemePalette p) {
            int sideW = S(240);
            int baseH = this.ClientSize.Height;
            this.PnlSidebar = new Panel {
                Dock = DockStyle.Left,
                Size = new Size(sideW, baseH),
                BackColor = p.HeaderBg
            };
            this.PnlSidebar.Paint += (s, e) => {
                ThemePalette cur = HubTheme.Current;
                using(var pen = new Pen(cur.Border, 1f))
                    e.Graphics.DrawLine(pen, this.PnlSidebar.Width - 1, 0, this.PnlSidebar.Width - 1, this.PnlSidebar.Height);
            };

            var pnlLogo = new Panel {
                Location = new Point(S(18), S(16)),
                Size = new Size(S(28), S(28)),
                BackColor = Color.Transparent
            };
            pnlLogo.Paint += (s, e) => {
                ThemePalette cur = HubTheme.Current;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float cx = pnlLogo.Width / 2f;
                float cy = pnlLogo.Height / 2f;
                PointF[] outer = {
                    new PointF(cx, 1f),
                    new PointF(pnlLogo.Width - 1f, cy),
                    new PointF(cx, pnlLogo.Height - 1f),
                    new PointF(1f, cy)
                };
                using(var lg = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(4, pnlLogo.Width), Math.Max(4, pnlLogo.Height)),
                    cur.AccentBlue, cur.AccentCyan, 45f))
                    e.Graphics.FillPolygon(lg, outer);
                float inset = Math.Max(4f, pnlLogo.Width * 0.25f);
                PointF[] inner = {
                    new PointF(cx, inset),
                    new PointF(pnlLogo.Width - inset, cy),
                    new PointF(cx, pnlLogo.Height - inset),
                    new PointF(inset, cy)
                };
                using(var brIn = new SolidBrush(cur.HeaderBg))
                    e.Graphics.FillPolygon(brIn, inner);
            };

            this.LblSideBrand = new Label {
                Text = "OmenMon",
                UseMnemonic = false,
                Location = new Point(S(54), S(14)),
                Size = new Size(S(172), S(24)),
                BackColor = Color.Transparent,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(12.2F, FontStyle.Bold)
            };

            this.LblSideIdentity = new Label {
                Text = "Detecting HP OMEN...",
                UseMnemonic = false,
                Location = new Point(S(54), S(38)),
                Size = new Size(S(174), S(18)),
                BackColor = Color.Transparent,
                ForeColor = p.TextMuted,
                Font = HubTheme.MakeFont(8.2F)
            };

            var navDefs = new[] {
                new { Glyph = "⚡", Title = "Dashboard",      Desc = "Profiles & power" },
                new { Glyph = "◈", Title = "GPU Overclock",  Desc = "Clocks, TDP & temp" },
                new { Glyph = "❄", Title = "Fans & Cooling", Desc = "Curves & sensors" },
                new { Glyph = "⌨", Title = "Keyboard RGB",   Desc = "Per-key & sync" },
                new { Glyph = "❖", Title = "Advanced",       Desc = "BIOS, GPU & OS tuning" },
                new { Glyph = "⚙", Title = "Settings",       Desc = "Theme & cleanup" }
            };

            for(int i = 0; i < navDefs.Length; i++) {
                var nav = new NavSidebarItem {
                    Glyph = navDefs[i].Glyph,
                    Caption = navDefs[i].Title,
                    Description = navDefs[i].Desc,
                    Location = new Point(S(12), S(76 + i * 50)),
                    Size = new Size(S(216), S(45)),
                    Tag = i
                };
                nav.Click += (s, e) => SelectTab((int)((NavSidebarItem)s).Tag);
                this.NavItems.Add(nav);
                this.PnlSidebar.Controls.Add(nav);
            }

            // Bottom pinned live vitals (3 clean read-only StatPills)
            var lblVitals = MakeLabel("LIVE VITALS", 16, 488, 208, 18, 7.6F, FontStyle.Bold, true);
            lblVitals.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            this.StatSideCpu = new StatPill {
                Label = "PROCESSOR", ValueText = "--°C • -- RPM",
                Location = new Point(S(14), S(510)), Size = new Size(S(212), S(44)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            this.StatSideGpu = new StatPill {
                Label = "GRAPHICS", ValueText = "--°C • --W • -- MHz",
                Location = new Point(S(14), S(560)), Size = new Size(S(212), S(44)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            this.StatSideWatchdog = new StatPill {
                Label = "FAN PROTECTION", ValueText = "Healthy • --\"",
                Location = new Point(S(14), S(610)), Size = new Size(S(212), S(44)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };

            // Position bottom pills accurately relative to current ClientSize height
            lblVitals.Top = baseH - S(178);
            this.StatSideCpu.Top = baseH - S(156);
            this.StatSideGpu.Top = baseH - S(106);
            this.StatSideWatchdog.Top = baseH - S(56);

            this.PnlSidebar.Controls.AddRange(new Control[] {
                pnlLogo, this.LblSideBrand, this.LblSideIdentity,
                lblVitals, this.StatSideCpu, this.StatSideGpu, this.StatSideWatchdog
            });
        }

        private void BuildMainArea(ThemePalette p) {
            int sideW = S(240);
            int mainW = Math.Max(S(680), this.ClientSize.Width - sideW);
            int mainH = this.ClientSize.Height;
            int headerH = S(68);
            int pageHostH = Math.Max(S(400), mainH - headerH);
            int pageInnerW = Math.Max(S(620), mainW - S(48));
            int pageInnerH = Math.Max(S(360), pageHostH - S(32));

            this.PnlMainArea = new Panel {
                Size = new Size(mainW, mainH),
                Dock = DockStyle.Fill,
                BackColor = p.Canvas
            };

            this.PnlPageHeader = new Panel {
                Size = new Size(mainW, headerH),
                Dock = DockStyle.Top,
                BackColor = p.Canvas
            };
            this.PnlPageHeader.Paint += (s, e) => {
                ThemePalette cur = HubTheme.Current;
                using(var pen = new Pen(cur.Border, 1f))
                    e.Graphics.DrawLine(pen, S(24), this.PnlPageHeader.Height - 1, this.PnlPageHeader.Width - S(24), this.PnlPageHeader.Height - 1);
            };

            this.LblPageTitle = MakeLabel("Dashboard", 24, 8, 254, 28, 13.5F, FontStyle.Bold, false);
            this.LblPageSubtitle = MakeLabel("1-click system modes and quick power controls", 24, 41, 412, 19, 8.3F, FontStyle.Regular, true);

            this.BtnHeaderTheme = new PillButton {
                Text = "Theme: Auto",
                Location = new Point(mainW - S(24) - S(104), S(9)),
                Size = new Size(S(104), S(28)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                CornerRadius = 7,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
            };
            this.BtnHeaderTheme.Click += (s, e) => {
                HubTheme.CyclePreference();
                UpdateSysMsg("Theme: " + Config.GuiThemeMode);
            };
            this.Tip.SetToolTip(this.BtnHeaderTheme, "Click to cycle System Auto / Light / Dark mode");

            this.BtnHeaderModeRevert = new PillButton {
                Text = "Revert",
                Location = new Point(mainW - S(24) - S(104) - S(6) - S(58), S(9)),
                Size = new Size(S(58), S(28)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                CornerRadius = 7,
                AccentColor = p.AccentAmber,
                Visible = false,
                Font = HubTheme.MakeFont(7.9F, FontStyle.Bold)
            };
            this.BtnHeaderModeRevert.Click += EventHeaderModeRevertClick;
            this.Tip.SetToolTip(this.BtnHeaderModeRevert, "Discard live tweaks and re-apply active System Mode");

            this.BtnHeaderModeSave = new PillButton {
                Text = "Save",
                Location = new Point(mainW - S(24) - S(104) - S(6) - S(58) - S(6) - S(52), S(9)),
                Size = new Size(S(52), S(28)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                IsPrimarySolid = true,
                CornerRadius = 7,
                AccentColor = p.AccentGreen,
                Visible = false,
                Font = HubTheme.MakeFont(7.9F, FontStyle.Bold)
            };
            this.BtnHeaderModeSave.Click += EventHeaderModeSaveClick;
            this.Tip.SetToolTip(this.BtnHeaderModeSave, "Save live tweaks permanently into the active System Mode");

            this.BtnHeaderMode = new PillButton {
                Text = "Mode: Custom",
                Location = new Point(mainW - S(24) - S(104) - S(6) - S(186), S(9)),
                Size = new Size(S(186), S(28)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                CornerRadius = 7,
                AccentColor = p.AccentBlue,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
            };
            this.BtnHeaderMode.Click += (s, e) => SelectTab(0);
            this.Tip.SetToolTip(this.BtnHeaderMode, "Active System Mode (click to jump to Dashboard)");

            this.LblStatusToast = new Label {
                Text = "Ready",
                UseMnemonic = false,
                Location = new Point(mainW - S(24) - S(256), S(41)),
                Size = new Size(S(256), S(19)),
                BackColor = Color.Transparent,
                ForeColor = p.TextMuted,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            this.MutedLabels.Add(this.LblStatusToast);

            this.PnlPageHeader.Controls.AddRange(new Control[] {
                this.LblPageTitle, this.LblPageSubtitle, this.LblStatusToast,
                this.BtnHeaderMode, this.BtnHeaderModeSave, this.BtnHeaderModeRevert, this.BtnHeaderTheme
            });

            this.PnlPageHost = new Panel {
                Size = new Size(mainW, pageHostH),
                Dock = DockStyle.Fill,
                BackColor = p.Canvas,
                Padding = new Padding(S(24), S(16), S(24), S(16))
            };

            BuildOverviewPage(p, pageInnerW, pageInnerH);
            BuildGpuOcPage(p, pageInnerW, pageInnerH);
            BuildFansPage(p, pageInnerW, pageInnerH);
            BuildRgbPage(p, pageInnerW, pageInnerH);
            BuildAdvancedPage(p, pageInnerW, pageInnerH);
            BuildSettingsPage(p, pageInnerW, pageInnerH);

            this.PnlPageHost.Controls.AddRange(new Control[] {
                this.PageOverview, this.PageGpuOc, this.PageFans, this.PageRgb, this.PageAdvanced, this.PageSettings
            });

            this.PnlMainArea.Controls.Add(this.PnlPageHost);
            this.PnlMainArea.Controls.Add(this.PnlPageHeader);
        }

        private void SelectTab(int index) {
            this.ActiveTabIndex = index;
            this.PageOverview.Visible = (index == 0);
            this.PageGpuOc.Visible    = (index == 1);
            this.PageFans.Visible     = (index == 2);
            this.PageRgb.Visible      = (index == 3);
            this.PageAdvanced.Visible = (index == 4);
            this.PageSettings.Visible = (index == 5);

            for(int i = 0; i < this.NavItems.Count; i++)
                this.NavItems[i].Selected = (i == index);

            string[] titles = {
                "Dashboard",
                "GPU Overclock",
                "Fans & Cooling",
                "Keyboard RGB",
                "Advanced Tuning",
                "Settings"
            };
            string[] subs = {
                "Switch full PC performance profiles, power limits, and display refresh rate",
                "Native NVIDIA NVAPI clock offsets, core clock cap, and max GPU temp without Afterburner",
                "Programmed fan curves, sensor monitor, and optional manual overrides",
                "Native per-key USB HID lighting with Ambient Screen and Audio Reactive sync",
                "BIOS CPU power limits, Windows scheduler & timer, NVAPI DRS, and platform audit",
                "Appearance, startup behavior, Keep Awake, and Windows power plan cleanup"
            };
            if(index >= 0 && index < titles.Length) {
                this.LblPageTitle.Text = titles[index];
                this.LblPageSubtitle.Text = subs[index];
            }

            if(index == 0) UpdateOverviewTab();
            else if(index == 1) UpdateGpuOcTab();
            else if(index == 2) { UpdateFan(); UpdateFanCtl(); UpdateTmp(); }
            else if(index == 3) UpdateRgbTab();
            else if(index == 4) UpdateAdvancedTab();
            else if(index == 5) UpdateSettingsTab(forceHeavy: true);

            UpdateRgbPreviewTimerState();
        }
#endregion

#region Page 1: Dashboard
        private void BuildOverviewPage(ThemePalette p, int initW, int initH) {
            this.PageOverview = CreateScrollPage(p, initW, initH);
            this.PageOverview.Visible = true;

            var cardProfiles = CreateCard("System Modes", "Click a card to apply Mode • Gear icon to edit • + New Mode to create", 0, 0, 792, 214);
            cardProfiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.BtnOvNewProfile = new PillButton {
                Text = "+ New Mode",
                Location = new Point(S(670), S(9)),
                Size = new Size(S(108), S(26)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                CornerRadius = 7,
                AccentColor = p.AccentCyan,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
            };
            this.BtnOvNewProfile.Click += EventOvNewProfileClick;

            this.FlowProfiles = new FlowLayoutPanel {
                Location = new Point(S(14), S(42)),
                Size = new Size(S(764), S(160)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                AutoScroll = false,
                WrapContents = false
            };
            cardProfiles.Controls.AddRange(new Control[] { this.BtnOvNewProfile, this.FlowProfiles });

            // Bottom Left: Processor & Power Plan
            var cardCpu = CreateCard("Processor & Power Plan", "", 0, 228, 389, 286);

            this.LblOvCpuSummary = MakeLabel("CPU --°C • Fan -- RPM", 16, 42, 357, 22, 8.8F, FontStyle.Bold, false);
            var lblPl = MakeLabel("CPU Power Limit (PL1)", 16, 74, 300, 18, 8.4F, FontStyle.Regular, true);

            int[] plPresets = { 45, 65, 90, 120, 150 };
            for(int i = 0; i < plPresets.Length; i++) {
                int w = plPresets[i];
                var pill = new PillButton {
                    Text = w + "W",
                    Location = new Point(S(16 + i * 72), S(98)),
                    Size = new Size(S(67), S(32)),
                    CornerRadius = 7,
                    Tag = w,
                    Font = HubTheme.MakeFont(8.5F, FontStyle.Bold)
                };
                pill.Click += EventOvCpuPl1Click;
                this.Pl1Pills.Add(pill);
                cardCpu.Controls.Add(pill);
            }

            var lblPlan = MakeLabel("Windows Power Plan (Live Override)", 16, 144, 357, 20, 8.4F, FontStyle.Regular, true);
            this.FlowOvPowerPlans = new FlowLayoutPanel {
                Location = new Point(S(16), S(170)),
                Size = new Size(S(360), S(98)),
                BackColor = Color.Transparent,
                WrapContents = true
            };

            cardCpu.Controls.AddRange(new Control[] {
                this.LblOvCpuSummary, lblPl, lblPlan, this.FlowOvPowerPlans
            });

            // Bottom Right: Graphics & Display
            var cardGpu = CreateCard("Graphics & Display", "", 403, 228, 389, 286);
            cardGpu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblOvGpuSummary = MakeLabel("GPU --°C • --W • -- MHz", 16, 42, 357, 22, 8.8F, FontStyle.Bold, false);
            var lblGpCap  = MakeLabel("BIOS GPU Power", 16, 74, 190, 18, 8.4F, FontStyle.Regular, true);
            var lblNvpCap = MakeLabel("Nvpwr TDP", 214, 74, 160, 18, 8.4F, FontStyle.Regular, true);

            string[] gpNames = { "Minimum", "Medium", "Maximum" };
            string[] gpShort = { "Min", "Med", "Max" };
            string[] gpDesc  = { "Minimum (Quiet)", "Medium (Balanced)", "Maximum (Full)" };
            int[] gpX = { 16, 74, 136 };
            int[] gpW = { 54, 58, 64 };
            for(int i = 0; i < gpNames.Length; i++) {
                var b = new PillButton {
                    Text = gpShort[i],
                    Location = new Point(S(gpX[i]), S(98)),
                    Size = new Size(S(gpW[i]), S(32)),
                    CornerRadius = 7,
                    Tag = gpNames[i],
                    Font = HubTheme.MakeFont(7.8F, FontStyle.Bold)
                };
                b.Click += EventOvGpuPowerClick;
                this.Tip.SetToolTip(b, gpDesc[i]);
                this.GpuPowerPills.Add(b);
                cardGpu.Controls.Add(b);
            }

            int[] nvpTargets = { 175, 200, 225 };
            for(int i = 0; i < nvpTargets.Length; i++) {
                int w = nvpTargets[i];
                var b = new PillButton {
                    Text = w + "W",
                    Location = new Point(S(214 + i * 54), S(98)),
                    Size = new Size(S(51), S(32)),
                    CornerRadius = 7,
                    Tag = w,
                    AccentColor = p.AccentCyan,
                    Font = HubTheme.MakeFont(8.2F, FontStyle.Bold)
                };
                b.Click += EventOvNvpwrClick;
                this.NvpwrPills.Add(b);
                cardGpu.Controls.Add(b);
            }

            this.BtnOvAntiCheatNote = new PillButton {
                Text = "Anti-Cheat: 175W Max",
                Location = new Point(S(214), S(98)),
                Size = new Size(S(160), S(32)),
                CornerRadius = 7,
                AccentColor = p.AccentAmber,
                Visible = false,
                Font = HubTheme.MakeFont(7.8F, FontStyle.Bold)
            };
            this.BtnOvAntiCheatNote.Click += (s, e) => SelectTab(4);
            this.Tip.SetToolTip(this.BtnOvAntiCheatNote, "Nvpwr 225W unlock unavailable (e.g. Anti-Cheat test-signing OFF). Click to open Advanced Kernel Switch.");

            var lblRef = MakeLabel("Display Refresh Rate & Screen", 16, 144, 357, 20, 8.4F, FontStyle.Regular, true);
            this.FlowOvRefresh = new FlowLayoutPanel {
                Location = new Point(S(16), S(170)),
                Size = new Size(S(216), S(84)),
                BackColor = Color.Transparent,
                WrapContents = true
            };

            this.BtnOvDisplayOff = new PillButton {
                Text = "Turn Display Off",
                Location = new Point(S(236), S(170)),
                Size = new Size(S(138), S(34)),
                CornerRadius = 8
            };
            this.BtnOvDisplayOff.Click += (s, e) => Os.SetDisplayOff();

            cardGpu.Controls.AddRange(new Control[] {
                this.LblOvGpuSummary, lblGpCap, lblNvpCap, this.BtnOvAntiCheatNote, lblRef, this.FlowOvRefresh, this.BtnOvDisplayOff
            });

            this.PageOverview.Controls.AddRange(new Control[] { cardProfiles, cardCpu, cardGpu });
        }
#endregion

#region Page 2: GPU Overclock & Thermal Limits
        private void BuildGpuOcPage(ThemePalette p, int initW, int initH) {
            this.PageGpuOc = CreateScrollPage(p, initW, initH);

            var cardLive = CreateCard("Live NVIDIA Telemetry", "Read via NVAPI / NVML", 0, 0, 792, 104);
            cardLive.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            this.LblOcBanner = new Label {
                Text = "Detecting NVIDIA GPU...",
                UseMnemonic = false,
                Location = new Point(S(16), S(36)),
                Size = new Size(S(760), S(22)),
                BackColor = Color.Transparent,
                ForeColor = p.AccentCyan,
                Font = HubTheme.MakeFont(9.0F, FontStyle.Bold)
            };
            this.LblOcBannerSub = MakeLabel("Load --% • VRAM --/-- GB • Enforced TDP --W • PCIe -- • Throttle: --", 16, 64, 760, 20, 8.2F, FontStyle.Regular, true);
            cardLive.Controls.AddRange(new Control[] { this.LblOcBanner, this.LblOcBannerSub });

            var cardSliders = CreateCard("Clock, Memory & Thermal Limits", "75-87°C uses NVIDIA hardware PMU • 60-74°C uses closed-loop clock guard", 0, 118, 792, 316);
            cardSliders.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            var lblCore = MakeLabel("Core Clock Offset", 16, 52, 166, 22, 9.2F, FontStyle.Bold, false);
            this.SldOcCore = new ModernSlider {
                Location = new Point(S(186), S(48)), Size = new Size(S(424), S(28)),
                Minimum = GpuOcLogic.CoreOffsetMin, Maximum = GpuOcLogic.CoreOffsetMax,
                SmallChange = 5, AccentColor = p.AccentBlue
            };
            this.StpOcCore = MakeStepper(620, 46, 156, GpuOcLogic.CoreOffsetMin, GpuOcLogic.CoreOffsetMax, 5, " MHz");
            this.SldOcCore.ValueChanged += (s, e) => { this.StpOcCore.SetValueSilent(this.SldOcCore.Value); UpdateOcDirtyIndicator(); };
            this.StpOcCore.ValueChanged += (s, e) => { this.SldOcCore.SetValueSilent(this.StpOcCore.Value); UpdateOcDirtyIndicator(); };

            var lblMem = MakeLabel("Memory Clock Offset", 16, 104, 166, 22, 9.2F, FontStyle.Bold, false);
            this.SldOcMem = new ModernSlider {
                Location = new Point(S(186), S(100)), Size = new Size(S(424), S(28)),
                Minimum = GpuOcLogic.MemOffsetMin, Maximum = GpuOcLogic.MemOffsetMax,
                SmallChange = 25, AccentColor = p.AccentCyan
            };
            this.StpOcMem = MakeStepper(620, 98, 156, GpuOcLogic.MemOffsetMin, GpuOcLogic.MemOffsetMax, 25, " MHz");
            this.SldOcMem.ValueChanged += (s, e) => { this.StpOcMem.SetValueSilent(this.SldOcMem.Value); UpdateOcDirtyIndicator(); };
            this.StpOcMem.ValueChanged += (s, e) => { this.SldOcMem.SetValueSilent(this.StpOcMem.Value); UpdateOcDirtyIndicator(); };

            this.SwOcCapEnable = new ModernToggleSwitch {
                Location = new Point(S(16), S(152)), Size = new Size(S(46), S(26))
            };
            this.LblOcCapText = MakeLabel("Max Core Cap", 68, 155, 114, 22, 9F, FontStyle.Bold, false);
            this.SldOcCap = new ModernSlider {
                Location = new Point(S(186), S(152)), Size = new Size(S(424), S(28)),
                Minimum = GpuOcLogic.ClockCapMin, Maximum = GpuOcLogic.ClockCapMax,
                Value = 2600, SmallChange = 15, AccentColor = p.AccentAmber, Enabled = false
            };
            this.StpOcCap = MakeStepper(620, 150, 156, GpuOcLogic.ClockCapMin, GpuOcLogic.ClockCapMax, 15, " MHz");
            this.StpOcCap.SetValueSilent(2600);
            this.StpOcCap.Enabled = false;
            this.SwOcCapEnable.CheckedChanged += (s, e) => {
                this.SldOcCap.Enabled = this.SwOcCapEnable.Checked;
                this.StpOcCap.Enabled = this.SwOcCapEnable.Checked;
                UpdateOcDirtyIndicator();
            };
            this.SldOcCap.ValueChanged += (s, e) => { this.StpOcCap.SetValueSilent(this.SldOcCap.Value); UpdateOcDirtyIndicator(); };
            this.StpOcCap.ValueChanged += (s, e) => { this.SldOcCap.SetValueSilent(this.StpOcCap.Value); UpdateOcDirtyIndicator(); };

            this.SwOcTempEnable = new ModernToggleSwitch {
                Location = new Point(S(16), S(204)), Size = new Size(S(46), S(26))
            };
            this.LblOcTempText = MakeLabel("Max GPU Temp", 68, 207, 114, 22, 9F, FontStyle.Bold, false);
            this.SldOcTemp = new ModernSlider {
                Location = new Point(S(186), S(204)), Size = new Size(S(424), S(28)),
                Minimum = GpuOcLogic.TempLimitMin, Maximum = GpuOcLogic.TempLimitMax,
                Value = 78, SmallChange = 1, AccentColor = p.AccentRose, Enabled = false
            };
            this.StpOcTemp = MakeStepper(620, 202, 156, GpuOcLogic.TempLimitMin, GpuOcLogic.TempLimitMax, 1, " °C");
            this.StpOcTemp.SetValueSilent(78);
            this.StpOcTemp.Enabled = false;
            this.SwOcTempEnable.CheckedChanged += (s, e) => {
                this.SldOcTemp.Enabled = this.SwOcTempEnable.Checked;
                this.StpOcTemp.Enabled = this.SwOcTempEnable.Checked;
                UpdateOcDirtyIndicator();
            };
            this.SldOcTemp.ValueChanged += (s, e) => { this.StpOcTemp.SetValueSilent(this.SldOcTemp.Value); UpdateOcDirtyIndicator(); };
            this.StpOcTemp.ValueChanged += (s, e) => { this.SldOcTemp.SetValueSilent(this.StpOcTemp.Value); UpdateOcDirtyIndicator(); };

            var lblPres = MakeLabel("Quick Presets:", 16, 265, 96, 22, 8.6F, FontStyle.Regular, true);
            this.BtnOcPresetStock = new PillButton {
                Text = "Stock (0 / 0)", Location = new Point(S(116), S(260)), Size = new Size(S(122), S(34)), CornerRadius = 8
            };
            this.BtnOcPresetStock.Click += (s, e) => SetOcInputs(0, 0, 0, 0);

            this.BtnOcPresetDaily = new PillButton {
                Text = "Mining 78°C (+252/+347)", Location = new Point(S(246), S(260)), Size = new Size(S(198), S(34)), CornerRadius = 8, AccentColor = p.AccentCyan
            };
            this.BtnOcPresetDaily.Click += (s, e) => SetOcInputs(252, 347, 0, 78);

            this.BtnOcPresetCool = new PillButton {
                Text = "Cool Mining 72°C", Location = new Point(S(452), S(260)), Size = new Size(S(152), S(34)), CornerRadius = 8, AccentColor = p.AccentViolet
            };
            this.BtnOcPresetCool.Click += (s, e) => SetOcInputs(252, 347, 0, 72);

            this.BtnOcPresetMax = new PillButton {
                Text = "Max OC (+295/+925)", Location = new Point(S(612), S(260)), Size = new Size(S(164), S(34)), CornerRadius = 8, AccentColor = p.AccentAmber
            };
            this.BtnOcPresetMax.Click += (s, e) => SetOcInputs(295, 925, 0, 0);

            cardSliders.Controls.AddRange(new Control[] {
                lblCore, this.SldOcCore, this.StpOcCore,
                lblMem, this.SldOcMem, this.StpOcMem,
                this.SwOcCapEnable, this.LblOcCapText, this.SldOcCap, this.StpOcCap,
                this.SwOcTempEnable, this.LblOcTempText, this.SldOcTemp, this.StpOcTemp,
                lblPres, this.BtnOcPresetStock, this.BtnOcPresetDaily, this.BtnOcPresetCool, this.BtnOcPresetMax
            });

            var cardActions = CreateCard("Apply Live, Save to Mode & Startup Crash-Guard", "", 0, 448, 792, 206);
            cardActions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.SwOcStartup = new ModernToggleSwitch {
                Location = new Point(S(16), S(40)), Size = new Size(S(46), S(26)),
                Checked = Config.GpuOcApplyOnStartup
            };
            this.SwOcStartup.CheckedChanged += EventOcStartupToggled;
            this.LblOcStartupText = MakeLabel("Enable crash-safe GPU OC on startup (90s boot crash-loop guard; Modes override fallback OC)", 70, 43, 706, 22, 8.8F, FontStyle.Regular, false);

            this.BtnOcApply = new PillButton {
                Text = "Apply Now", Location = new Point(S(16), S(76)), Size = new Size(S(120), S(36)),
                IsPrimarySolid = true, AccentColor = p.AccentBlue, CornerRadius = 8
            };
            this.BtnOcApply.Click += EventOcApplyClick;

            this.BtnOcReset = new PillButton {
                Text = "Reset to Stock", Location = new Point(S(144), S(76)), Size = new Size(S(134), S(36)),
                AccentColor = p.AccentRose, CornerRadius = 8
            };
            this.BtnOcReset.Click += EventOcResetClick;

            this.CmbOcSaveProfile = new ComboBox {
                Location = new Point(S(298), S(80)), Size = new Size(S(204), S(28)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = p.Surface, ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.6F)
            };
            this.CmbOcSaveProfile.SelectedIndexChanged += (s, e) => UpdateOcModePreview();

            this.BtnOcLoadMode = new PillButton {
                Text = "Load", Location = new Point(S(508), S(76)), Size = new Size(S(74), S(36)),
                AccentColor = p.AccentCyan, CornerRadius = 8
            };
            this.BtnOcLoadMode.Click += EventOcLoadModeClick;
            this.Tip.SetToolTip(this.BtnOcLoadMode, "Load the selected Mode's saved GPU OC into these sliders without applying yet.");

            this.BtnOcSaveMode = new PillButton {
                Text = "Save OC to Mode", Location = new Point(S(590), S(76)), Size = new Size(S(186), S(36)),
                IsPrimarySolid = true, AccentColor = p.AccentViolet, CornerRadius = 8
            };
            this.BtnOcSaveMode.Click += EventOcSaveModeClick;

            this.LblOcModePreview = MakeLabel("Saved in Mode: --", 16, 120, 760, 20, 8.2F, FontStyle.Regular, true);
            this.LblOcDirty = MakeLabel("● Matches live GPU state", 16, 144, 760, 18, 8.3F, FontStyle.Bold, false);
            this.LblOcDirty.ForeColor = p.AccentGreen;
            this.LblOcStatus = MakeLabel("Select a Mode to inspect its saved OC, Load it into sliders, or Save current sliders into that Mode.", 16, 166, 760, 24, 8.3F, FontStyle.Regular, true);

            cardActions.Controls.AddRange(new Control[] {
                this.SwOcStartup, this.LblOcStartupText,
                this.BtnOcApply, this.BtnOcReset,
                this.CmbOcSaveProfile, this.BtnOcLoadMode, this.BtnOcSaveMode,
                this.LblOcModePreview, this.LblOcDirty, this.LblOcStatus
            });

            var ocSpacer = new Panel {
                Location = new Point(0, S(658)),
                Size = new Size(S(10), S(16)),
                BackColor = Color.Transparent
            };

            this.PageGpuOc.Controls.AddRange(new Control[] { cardLive, cardSliders, cardActions, ocSpacer });
        }

        private void SetOcInputs(int coreMHz, int memMHz, int capMHz, int maxTempC) {
            var c = GpuOcLogic.Clamp(new GpuOcSettings(coreMHz, memMHz, capMHz, maxTempC));
            this.StpOcCore.SetValueSilent(c.CoreOffsetMHz);
            this.SldOcCore.SetValueSilent(c.CoreOffsetMHz);
            this.StpOcMem.SetValueSilent(c.MemOffsetMHz);
            this.SldOcMem.SetValueSilent(c.MemOffsetMHz);
            this.SwOcCapEnable.SetCheckedSilent(c.MaxClockMHz > 0);
            this.SldOcCap.Enabled = c.MaxClockMHz > 0;
            this.StpOcCap.Enabled = c.MaxClockMHz > 0;
            if(c.MaxClockMHz > 0) {
                this.StpOcCap.SetValueSilent(c.MaxClockMHz);
                this.SldOcCap.SetValueSilent(c.MaxClockMHz);
            }
            this.SwOcTempEnable.SetCheckedSilent(c.MaxTempC > 0);
            this.SldOcTemp.Enabled = c.MaxTempC > 0;
            this.StpOcTemp.Enabled = c.MaxTempC > 0;
            if(c.MaxTempC > 0) {
                this.StpOcTemp.SetValueSilent(c.MaxTempC);
                this.SldOcTemp.SetValueSilent(c.MaxTempC);
            }
            UpdateOcDirtyIndicator();
        }
#endregion

#region Page 3: Fans & Cooling (Prog-First + Clean Temp Grid)
        private void BuildFansPage(ThemePalette p, int initW, int initH) {
            this.PageFans = CreateScrollPage(p, initW, initH);

            // Top side-by-side fan gauges
            var cardFan0 = CreateCard("CPU Fan", "", 0, 0, 389, 114);
            this.LblFan0Cap = new Label { Visible = false, UseMnemonic = false };
            this.LblFan0Val = new Label {
                Font = this.FigureFont, UseMnemonic = false, Location = new Point(S(16), S(38)), Size = new Size(S(190), S(30)),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_VAL,
                BackColor = Color.Transparent, ForeColor = p.AccentCyan, TextAlign = ContentAlignment.MiddleLeft
            };
            this.LblFan0Rte = new Label {
                Font = HubTheme.MakeFont(11F, FontStyle.Bold), UseMnemonic = false, Location = new Point(S(283), S(42)), Size = new Size(S(90), S(24)),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_RTE,
                BackColor = Color.Transparent, ForeColor = p.Text, TextAlign = ContentAlignment.MiddleRight
            };
            this.BarFan0Rte = new ModernProgressBar {
                Location = new Point(S(16), S(80)), Size = new Size(S(357), S(12)),
                GradientStart = p.AccentCyan, GradientEnd = p.AccentBlue
            };
            cardFan0.Controls.AddRange(new Control[] { this.LblFan0Val, this.LblFan0Rte, this.BarFan0Rte });

            var cardFan1 = CreateCard("GPU Fan", "", 403, 0, 389, 114);
            this.LblFan1Cap = new Label { Visible = false, UseMnemonic = false };
            this.LblFan1Val = new Label {
                Font = this.FigureFont, UseMnemonic = false, Location = new Point(S(16), S(38)), Size = new Size(S(190), S(30)),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_VAL,
                BackColor = Color.Transparent, ForeColor = p.AccentAmber, TextAlign = ContentAlignment.MiddleLeft
            };
            this.LblFan1Rte = new Label {
                Font = HubTheme.MakeFont(11F, FontStyle.Bold), UseMnemonic = false, Location = new Point(S(283), S(42)), Size = new Size(S(90), S(24)),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_RTE,
                BackColor = Color.Transparent, ForeColor = p.Text, TextAlign = ContentAlignment.MiddleRight
            };
            this.BarFan1Rte = new ModernProgressBar {
                Location = new Point(S(16), S(80)), Size = new Size(S(357), S(12)),
                GradientStart = p.AccentAmber, GradientEnd = p.AccentRose
            };
            cardFan1.Controls.AddRange(new Control[] { this.LblFan1Val, this.LblFan1Rte, this.BarFan1Rte });

            this.LblFanUnitVal = new Label { Text = "RPM", Visible = false, UseMnemonic = false };
            this.LblFanUnitRte = new Label { Text = "%", Visible = false, UseMnemonic = false };

            // Middle: Fan Curve Programs (Prog-first, dynamic multi-row height + collapsible manual override)
            this.GrpFan = CreateCard("Fan Curve Profiles", "Click a curve to activate (updates linked Power Plan if set) • Edit curves to configure", 0, 128, 792, 204);
            this.GrpFan.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblFanCountdown = MakeLabel("EC Hold: --", 590, 12, 186, 20, 8.5F, FontStyle.Bold, false);
            this.LblFanCountdown.ForeColor = p.AccentGreen;
            this.LblFanCountdown.TextAlign = ContentAlignment.MiddleRight;
            this.LblFanCountdown.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            this.FlowFanProgs = new FlowLayoutPanel {
                Location = new Point(S(16), S(44)),
                Size = new Size(S(760), S(86)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                WrapContents = true
            };

            this.BtnFanEditCurves = new PillButton {
                Text = "Edit Fan Curves...",
                Location = new Point(S(16), S(140)),
                Size = new Size(S(184), S(36)),
                CornerRadius = 8,
                AccentColor = p.AccentCyan
            };
            this.BtnFanEditCurves.Click += (s, e) => {
                try {
                    using(var dlg = new GuiFormFanCurve(Context.Op?.Program, Context.Op?.Platform, Context.Monitor, Context.Op?.HardwareLock))
                        dlg.ShowDialog(this);
                    Context.Menu.Create();
                    SetupFanCtl();
                    Context.Monitor?.SampleNow();
                    UpdateFanCtl();
                } catch(Exception ex) {
                    MessageBox.Show("Could not open fan curve editor: " + ex.Message, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            this.BtnFanToggleManual = new PillButton {
                Text = "Manual / BIOS Override ▸",
                Location = new Point(S(214), S(140)),
                Size = new Size(S(246), S(36)),
                CornerRadius = 8
            };
            this.BtnFanToggleManual.Click += (s, e) => {
                this.ManualOverrideExpanded = !this.ManualOverrideExpanded;
                this.PnlFanManualOverride.Visible = this.ManualOverrideExpanded;
                this.BtnFanToggleManual.Text = this.ManualOverrideExpanded
                    ? "Manual / BIOS Override ▾"
                    : "Manual / BIOS Override ▸";
                ReflowFansCards();
            };

            this.PnlFanManualOverride = new Panel {
                Location = new Point(S(16), S(188)),
                Size = new Size(S(760), S(162)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                Visible = false
            };

            this.BtnManAuto = new PillButton {
                Text = "BIOS Auto", Location = new Point(S(4), S(6)), Size = new Size(S(112), S(30)),
                CornerRadius = 7, Tag = "Auto", AccentColor = p.AccentBlue, Font = HubTheme.MakeFont(8.1F, FontStyle.Bold)
            };
            this.CmbFanMode = new ComboBox {
                Location = new Point(S(124), S(8)), Size = new Size(S(166), S(26)),
                DropDownStyle = ComboBoxStyle.DropDownList, BackColor = p.Surface, ForeColor = p.Text,
                Name = Gui.T_CMB + Gui.G_FAN + "Mode", Enabled = false
            };
            this.BtnManConst = new PillButton {
                Text = "Constant Speed", Location = new Point(S(304), S(6)), Size = new Size(S(142), S(30)),
                CornerRadius = 7, Tag = "Const", AccentColor = p.AccentCyan, Font = HubTheme.MakeFont(8.1F, FontStyle.Bold)
            };
            this.BtnManMax = new PillButton {
                Text = "Max Fans", Location = new Point(S(454), S(6)), Size = new Size(S(102), S(30)),
                CornerRadius = 7, Tag = "Max", AccentColor = p.AccentAmber, Font = HubTheme.MakeFont(8.1F, FontStyle.Bold)
            };
            this.BtnManOff = new PillButton {
                Text = "Fans Off", Location = new Point(S(564), S(6)), Size = new Size(S(100), S(30)),
                CornerRadius = 7, Tag = "Off", AccentColor = p.AccentRose, Font = HubTheme.MakeFont(8.1F, FontStyle.Bold)
            };
            this.FanManualModePills.AddRange(new[] { this.BtnManAuto, this.BtnManConst, this.BtnManMax, this.BtnManOff });
            foreach(var mp in this.FanManualModePills)
                mp.Click += EventFanManualPillClick;

            var lblManCpu = MakeLabel("CPU Speed", 4, 52, 86, 22, 8.5F, FontStyle.Regular, true);
            this.SldFan0Lvl = new ModernSlider {
                Location = new Point(S(94), S(48)), Size = new Size(S(418), S(28)),
                Minimum = Config.FanLevelMin, Maximum = Config.FanLevelMax, SmallChange = 1,
                AccentColor = p.AccentCyan, Enabled = false
            };
            this.LblFan0SetVal = MakeLabel("0", 518, 52, 46, 22, 8.5F, FontStyle.Bold, false);
            this.LblFan0SetVal.TextAlign = ContentAlignment.MiddleRight;

            var lblManGpu = MakeLabel("GPU Speed", 4, 90, 86, 22, 8.5F, FontStyle.Regular, true);
            this.SldFan1Lvl = new ModernSlider {
                Location = new Point(S(94), S(86)), Size = new Size(S(418), S(28)),
                Minimum = Config.FanLevelMin, Maximum = Config.FanLevelMax, SmallChange = 1,
                AccentColor = p.AccentAmber, Enabled = false
            };
            this.LblFan1SetVal = MakeLabel("0", 518, 90, 46, 22, 8.5F, FontStyle.Bold, false);
            this.LblFan1SetVal.TextAlign = ContentAlignment.MiddleRight;

            this.BtnFanSet = new PillButton {
                Location = new Point(S(582), S(64)), Size = new Size(S(164), S(38)),
                IsPrimarySolid = true, AccentColor = p.AccentBlue, CornerRadius = 8,
                Name = Gui.T_BTN + Gui.G_FAN + "Set", Text = "Apply Override",
                Font = HubTheme.MakeFont(8.8F, FontStyle.Bold)
            };

            this.LblFanManualNotice = MakeLabel("Applying a manual override pauses the active fan curve.", 4, 126, 742, 20, 8.2F, FontStyle.Regular, true);

            this.PnlFanManualOverride.Controls.AddRange(new Control[] {
                this.BtnManAuto, this.CmbFanMode, this.BtnManConst, this.BtnManMax, this.BtnManOff,
                lblManCpu, this.SldFan0Lvl, this.LblFan0SetVal,
                lblManGpu, this.SldFan1Lvl, this.LblFan1SetVal,
                this.BtnFanSet, this.LblFanManualNotice
            });

            this.CmbFanMode.SelectionChangeCommitted += EventFanModeChanged;
            this.SldFan0Lvl.ValueChanged += EventFanTrkChanged;
            this.SldFan1Lvl.ValueChanged += EventFanTrkChanged;
            this.BtnFanSet.Click += EventActionFanSet;

            this.GrpFan.Controls.AddRange(new Control[] {
                this.LblFanCountdown, this.FlowFanProgs, this.BtnFanEditCurves, this.BtnFanToggleManual, this.PnlFanManualOverride
            });

            // Bottom: Temperature Sensors (5 cols x 2 rows — spacious rounded tiles)
            this.GrpTmp = CreateCard("Temperature Sensors", "● Blue dot = drives fan curve", 0, 346, 792, 224);
            this.GrpTmp.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Label[] caps = {
                this.LblTmp0Cap = new Label(), this.LblTmp1Cap = new Label(), this.LblTmp2Cap = new Label(),
                this.LblTmp3Cap = new Label(), this.LblTmp4Cap = new Label(), this.LblTmp5Cap = new Label(),
                this.LblTmp6Cap = new Label(), this.LblTmp7Cap = new Label(), this.LblTmp8Cap = new Label()
            };
            Label[] vals = {
                this.LblTmp0Val = new Label(), this.LblTmp1Val = new Label(), this.LblTmp2Val = new Label(),
                this.LblTmp3Val = new Label(), this.LblTmp4Val = new Label(), this.LblTmp5Val = new Label(),
                this.LblTmp6Val = new Label(), this.LblTmp7Val = new Label(), this.LblTmp8Val = new Label()
            };

            for(int i = 0; i < 9; i++) {
                int col = i % 5;
                int row = i / 5;
                int tx = 16 + col * 152;
                int ty = 44 + row * 86;

                var tile = new RoundedCard {
                    Location = new Point(S(tx), S(ty)),
                    Size = new Size(S(144), S(76)),
                    CornerRadius = 9,
                    UseSurfaceFill = true
                };
                this.TempTileCards.Add(tile);
                this.AllCards.Add(tile);

                caps[i].Location = new Point(S(6), S(8));
                caps[i].Size = new Size(S(132), S(20));
                caps[i].Name = Gui.T_LBL + Gui.G_TMP + i.ToString() + Gui.S_CAP;
                caps[i].UseMnemonic = false;
                caps[i].BackColor = Color.Transparent;
                caps[i].ForeColor = p.TextMuted;
                caps[i].Font = HubTheme.MakeFont(8.2F, FontStyle.Bold);
                caps[i].TextAlign = ContentAlignment.MiddleCenter;

                vals[i].Location = new Point(S(6), S(30));
                vals[i].Size = new Size(S(132), S(38));
                vals[i].Name = Gui.T_LBL + Gui.G_TMP + i.ToString() + Gui.S_VAL;
                vals[i].UseMnemonic = false;
                vals[i].Font = this.FigureFont;
                vals[i].BackColor = Color.Transparent;
                vals[i].ForeColor = p.Text;
                vals[i].TextAlign = ContentAlignment.MiddleCenter;

                tile.Controls.Add(caps[i]);
                tile.Controls.Add(vals[i]);
                this.GrpTmp.Controls.Add(tile);
            }

            this.GrpFanSafety = CreateCard(
                "EC Thermal & Cooling Safety",
                "Emergency max-fan protection, shared heatpipe sensor, EC watchdog hold interval, and AC/battery behavior",
                0, 584, 792, 266);
            this.GrpFanSafety.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.SwFanPanic = new ModernToggleSwitch {
                Location = new Point(S(16), S(44)), Size = new Size(S(46), S(26))
            };
            this.SwFanPanic.CheckedChanged += EventFanSafetyChanged;
            var lblPanic = MakeLabel("Thermal Panic Protection", 70, 40, 200, 19, 9.0F, FontStyle.Bold, false);
            var lblPanicDesc = MakeLabel("Forces both fans to 100% if max temp hits trigger until hysteresis clears", 70, 58, 380, 17, 7.8F, FontStyle.Regular, true);

            var lblPanicT = MakeLabel("Trigger", 456, 46, 48, 20, 8.2F, FontStyle.Bold, true);
            this.StpFanPanicTemp = MakeStepper(506, 41, 114, 65, 98, 1, "°C");
            this.StpFanPanicTemp.ValueChanged += EventFanSafetyChanged;

            var lblPanicH = MakeLabel("Hyst", 628, 46, 34, 20, 8.2F, FontStyle.Bold, true);
            this.StpFanPanicHyst = MakeStepper(664, 41, 112, 1, 20, 1, "°C");
            this.StpFanPanicHyst.ValueChanged += EventFanSafetyChanged;

            this.SwFanSharedTemp = new ModernToggleSwitch {
                Location = new Point(S(16), S(86)), Size = new Size(S(46), S(26))
            };
            this.SwFanSharedTemp.CheckedChanged += EventFanSafetyChanged;
            var lblShared = MakeLabel("Shared CPU/GPU Heatpipe Temp", 70, 83, 250, 19, 9.0F, FontStyle.Bold, false);
            var lblSharedDesc = MakeLabel("Drives both fans using max(CPU, GPU)", 70, 101, 250, 17, 7.8F, FontStyle.Regular, true);

            var lblHold = MakeLabel("EC Watchdog Hold", 456, 91, 146, 20, 8.4F, FontStyle.Bold, false);
            this.StpFanCountdown = MakeStepper(610, 86, 166, 30, 120, 10, " s");
            this.StpFanCountdown.ValueChanged += EventFanSafetyChanged;

            this.SwFanSuspend = AddToggleRow(
                this.GrpFanSafety, 130,
                "Pause Fan Curve During Sleep / Hibernate",
                "Suspends software curve cleanly before sleep and restores it on wake",
                Config.FanProgramSuspend);
            this.SwFanSuspend.CheckedChanged += EventFanSafetyChanged;

            this.SwFanHbBat = AddToggleRow(
                this.GrpFanSafety, 172,
                "Pause BIOS Heartbeat on Battery",
                "Saves battery power by letting firmware manage fans when unplugged without an active override",
                Config.BiosHeartbeatPauseOnBattery);
            this.SwFanHbBat.CheckedChanged += EventFanSafetyChanged;

            this.SwFanExtendAlways = AddToggleRow(
                this.GrpFanSafety, 214,
                "Always Extend Manual EC Hold",
                "Keeps manual or constant fan speeds held even with no curve active and window minimized",
                Config.FanCountdownExtendAlways);
            this.SwFanExtendAlways.CheckedChanged += EventFanSafetyChanged;

            this.GrpFanSafety.Controls.AddRange(new Control[] {
                this.SwFanPanic, lblPanic, lblPanicDesc, lblPanicT, this.StpFanPanicTemp, lblPanicH, this.StpFanPanicHyst,
                this.SwFanSharedTemp, lblShared, lblSharedDesc, lblHold, this.StpFanCountdown
            });

            this.PnlFansBottomSpacer = new Panel {
                Location = new Point(0, S(858)),
                Size = new Size(S(10), S(16)),
                BackColor = Color.Transparent
            };

            this.PageFans.Controls.AddRange(new Control[] {
                cardFan0, cardFan1, this.GrpFan, this.GrpTmp, this.GrpFanSafety, this.PnlFansBottomSpacer
            });
        }
#endregion

#region Page 4: Keyboard RGB (Per-Key + Zero-CPU-Idle)
        private void BuildRgbPage(ThemePalette p, int initW, int initH) {
            this.PageRgb = CreateScrollPage(p, initW, initH);

            this.GrpKbd = CreateCard("Per-Key Keyboard Preview", "Detecting lighting controller...", 0, 0, 792, 232);
            this.GrpKbd.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.KbdPreview = new KeyboardPreviewControl {
                Location = new Point(S(16), S(42)),
                Size = new Size(S(760), S(156)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            this.LblRgbStatus = MakeLabel("Ready", 16, 204, 760, 20, 8.3F, FontStyle.Regular, true);
            this.GrpKbd.Controls.AddRange(new Control[] { this.KbdPreview, this.LblRgbStatus });

            // Preserved dummy contract fields
            this.PicKbd = new PictureBox { Size = new Size(464, 175), Visible = false };
            this.ChkKbdBacklight = new CheckBox { Visible = false };

            // Bottom Left: Lighting Mode
            var cardMode = CreateCard("Lighting Mode", "0% CPU when Off / Static", 0, 246, 389, 298);
            RgbMode[] modes = {
                RgbMode.Off, RgbMode.Static, RgbMode.Breathing,
                RgbMode.Ambient, RgbMode.Audio, RgbMode.Hybrid
            };
            string[] modeNames = {
                "Off", "Static Color", "Breathing",
                "Ambient Screen", "Audio Reactive", "Ambient + Audio"
            };
            for(int i = 0; i < modes.Length; i++) {
                int col = i % 2;
                int row = i / 2;
                var pill = new PillButton {
                    Text = modeNames[i],
                    Location = new Point(S(16 + col * 182), S(46 + row * 50)),
                    Size = new Size(S(174), S(42)),
                    CornerRadius = 8,
                    Tag = modes[i],
                    Font = HubTheme.MakeFont(8.8F, FontStyle.Bold)
                };
                pill.Click += EventRgbModeClick;
                this.RgbModePills.Add(pill);
                cardMode.Controls.Add(pill);
            }

            this.LblRgbCpuBadge = MakeLabel("Worker: Stopped (0% CPU Idle)", 16, 204, 357, 22, 8.8F, FontStyle.Bold, false);
            var lblRgbDesc = MakeLabel(
                "Mode, color, brightness & vibrance save automatically across restarts.",
                16, 232, 357, 46, 8.3F, FontStyle.Regular, true);
            cardMode.Controls.AddRange(new Control[] { this.LblRgbCpuBadge, lblRgbDesc });

            // Bottom Right: Tuning & Controls
            var cardOpt = CreateCard("Effect Tuning", "Instant hardware sync", 403, 246, 389, 298);
            cardOpt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblRgbAudioCap = MakeLabel("Audio Reactive Style", 16, 42, 260, 18, 8.4F, FontStyle.Regular, true);
            RgbAudioStyle[] styles = { RgbAudioStyle.VuBar, RgbAudioStyle.BeatPulse, RgbAudioStyle.Spectrum };
            string[] styleNames = { "VU Bar", "Beat Pulse", "Spectrum" };
            for(int i = 0; i < styles.Length; i++) {
                var pill = new PillButton {
                    Text = styleNames[i],
                    Location = new Point(S(16 + i * 120), S(64)),
                    Size = new Size(S(114), S(32)),
                    CornerRadius = 7,
                    Tag = styles[i],
                    AccentColor = p.AccentCyan
                };
                pill.Click += EventRgbAudioStyleClick;
                this.RgbAudioPills.Add(pill);
                cardOpt.Controls.Add(pill);
            }

            this.LblRgbColorCap = MakeLabel("Static / Accent Color", 16, 108, 260, 18, 8.4F, FontStyle.Regular, true);
            string[] swatches = { "06B6D4", "3B82F6", "8B5CF6", "10B981", "F59E0B", "EF4444" };
            for(int i = 0; i < swatches.Length; i++) {
                RgbColor sc = RgbColor.ParseHexOrDefault(swatches[i], RgbColor.Black);
                var sw = new PillButton {
                    Text = "",
                    Location = new Point(S(16 + i * 38), S(130)),
                    Size = new Size(S(34), S(28)),
                    CornerRadius = 7,
                    IsPrimarySolid = true,
                    AccentColor = Color.FromArgb(sc.R, sc.G, sc.B),
                    Tag = swatches[i]
                };
                sw.Click += EventRgbSwatchClick;
                this.RgbSwatchPills.Add(sw);
                cardOpt.Controls.Add(sw);
            }
            this.BtnRgbPickColor = new PillButton {
                Text = "Custom",
                Location = new Point(S(248), S(130)),
                Size = new Size(S(124), S(28)),
                CornerRadius = 7
            };
            this.BtnRgbPickColor.Click += EventRgbCustomColorClick;

            var lblBri = MakeLabel("Brightness", 16, 174, 86, 20, 8.6F, FontStyle.Bold, false);
            this.SldRgbBright = new ModernSlider {
                Location = new Point(S(104), S(170)), Size = new Size(S(214), S(28)),
                Minimum = 10, Maximum = 100, SmallChange = 5, AccentColor = p.AccentBlue
            };
            this.SldRgbBright.Value = Math.Max(10, Math.Min(100, Config.KbdRgbBrightness));
            this.LblRgbBrightVal = MakeLabel(this.SldRgbBright.Value + "%", 324, 174, 48, 20, 8.6F, FontStyle.Bold, true);
            this.LblRgbBrightVal.TextAlign = ContentAlignment.MiddleRight;
            this.SldRgbBright.ValueChanged += EventRgbSliderChanged;

            var lblVib = MakeLabel("Vibrance", 16, 210, 86, 20, 8.6F, FontStyle.Bold, false);
            this.SldRgbVibrance = new ModernSlider {
                Location = new Point(S(104), S(206)), Size = new Size(S(214), S(28)),
                Minimum = 0, Maximum = 100, SmallChange = 5, AccentColor = p.AccentViolet
            };
            this.SldRgbVibrance.Value = Math.Max(0, Math.Min(100, Config.KbdRgbVibrance));
            this.LblRgbVibranceVal = MakeLabel(this.SldRgbVibrance.Value + "%", 324, 210, 48, 20, 8.6F, FontStyle.Bold, true);
            this.LblRgbVibranceVal.TextAlign = ContentAlignment.MiddleRight;
            this.SldRgbVibrance.ValueChanged += EventRgbSliderChanged;

            this.SwRgbPauseSleep = new ModernToggleSwitch {
                Location = new Point(S(16), S(250)), Size = new Size(S(46), S(26)),
                Checked = Config.KbdRgbPauseOnDisplayOff
            };
            var lblPause = MakeLabel("Pause & turn off LEDs when display sleeps", 70, 253, 300, 22, 8.6F, FontStyle.Regular, false);
            this.SwRgbPauseSleep.CheckedChanged += (s, e) => {
                Config.KbdRgbPauseOnDisplayOff = this.SwRgbPauseSleep.Checked;
                Config.Save();
            };

            cardOpt.Controls.AddRange(new Control[] {
                this.LblRgbAudioCap, this.LblRgbColorCap, this.BtnRgbPickColor,
                lblBri, this.SldRgbBright, this.LblRgbBrightVal,
                lblVib, this.SldRgbVibrance, this.LblRgbVibranceVal,
                this.SwRgbPauseSleep, lblPause
            });

            this.PageRgb.Controls.AddRange(new Control[] { this.GrpKbd, cardMode, cardOpt });
        }
#endregion

#region Page 5: Advanced Tuning
        private void BuildAdvancedPage(ThemePalette p, int initW, int initH) {
            this.PageAdvanced = CreateScrollPage(p, initW, initH);
            const int cardW = 768;

            // Card 1: BIOS CPU Power Limits (WMI 0x29)
            var cardCpu = CreateCard("BIOS CPU Power Limits (WMI 0x29)", "Split sustained PL1, short boost PL2, electrical PL4, and concurrent CPU+GPU cap", 0, 0, cardW, 234);
            cardCpu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblAdvBiosInfo = MakeLabel("BIOS Defaults: PL4 --W • CPU+GPU --W • Thermal Policy: --", 16, 40, 736, 20, 8.5F, FontStyle.Regular, true);

            var lblPl1 = MakeLabel("PL1 Sustained", 16, 77, 170, 22, 8.8F, FontStyle.Bold, false);
            this.StpAdvCpuPl1 = MakeStepper(190, 72, 168, BiosCpuPowerLimits.Pl1Min, BiosCpuPowerLimits.Pl1Max, 5, " W");
            this.StpAdvCpuPl1.SetValueSilent(150);

            var lblPl2 = MakeLabel("PL2 Short Boost", 392, 77, 170, 22, 8.8F, FontStyle.Bold, false);
            this.StpAdvCpuPl2 = MakeStepper(566, 72, 168, BiosCpuPowerLimits.Pl2Min, BiosCpuPowerLimits.Pl2Max, 5, " W");
            this.StpAdvCpuPl2.SetValueSilent(200);

            var lblPl4 = MakeLabel("PL4 Peak Electrical", 16, 119, 170, 22, 8.8F, FontStyle.Bold, false);
            this.StpAdvCpuPl4 = MakeStepper(190, 114, 168, BiosCpuPowerLimits.Pl4Min, BiosCpuPowerLimits.Pl4Max, 5, " W");
            this.StpAdvCpuPl4.SetValueSilent(254);

            var lblPlGpu = MakeLabel("CPU + GPU Shared", 392, 119, 170, 22, 8.8F, FontStyle.Bold, false);
            this.StpAdvCpuGpu = MakeStepper(566, 114, 168, BiosCpuPowerLimits.PlGpuMin, BiosCpuPowerLimits.PlGpuMax, 5, " W");
            this.StpAdvCpuGpu.SetValueSilent(150);

            this.BtnAdvCpuApply = new PillButton {
                Text = "Apply CPU Limits", Location = new Point(S(16), S(158)), Size = new Size(S(138), S(34)),
                IsPrimarySolid = true, AccentColor = p.AccentBlue, CornerRadius = 8
            };
            this.BtnAdvCpuApply.Click += EventAdvCpuApplyClick;

            this.BtnAdvCpuMax = new PillButton {
                Text = "Max (150/200/254/150)", Location = new Point(S(160), S(158)), Size = new Size(S(176), S(34)),
                IsPrimarySolid = true, AccentColor = p.AccentGreen, CornerRadius = 8
            };
            this.BtnAdvCpuMax.Click += EventAdvCpuMaxClick;

            this.CmbAdvSaveProfile = new ComboBox {
                Location = new Point(S(344), S(161)), Size = new Size(S(146), S(28)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = p.Surface, ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5F)
            };
            this.CmbAdvSaveProfile.SelectedIndexChanged += (s, e) => UpdateAdvModePreview();

            this.BtnAdvLoadMode = new PillButton {
                Text = "Load", Location = new Point(S(496), S(158)), Size = new Size(S(62), S(34)),
                AccentColor = p.AccentCyan, CornerRadius = 8
            };
            this.BtnAdvLoadMode.Click += EventAdvLoadModeClick;
            this.Tip.SetToolTip(this.BtnAdvLoadMode, "Load the selected Mode's saved CPU PL1/PL2/PL4/Shared limits into the steppers above.");

            this.BtnAdvSaveMode = new PillButton {
                Text = "Save Limits to Mode", Location = new Point(S(564), S(158)), Size = new Size(S(188), S(34)),
                IsPrimarySolid = true, AccentColor = p.AccentViolet, CornerRadius = 8
            };
            this.BtnAdvSaveMode.Click += EventAdvSaveModeClick;

            this.LblAdvModePreview = MakeLabel("Saved in Mode: --", 16, 200, 736, 20, 8.2F, FontStyle.Regular, true);

            cardCpu.Controls.AddRange(new Control[] {
                this.LblAdvBiosInfo, lblPl1, this.StpAdvCpuPl1, lblPl2, this.StpAdvCpuPl2,
                lblPl4, this.StpAdvCpuPl4, lblPlGpu, this.StpAdvCpuGpu,
                this.BtnAdvCpuApply, this.BtnAdvCpuMax, this.CmbAdvSaveProfile, this.BtnAdvLoadMode, this.BtnAdvSaveMode,
                this.LblAdvModePreview
            });

            // Card 2: Combined CPU+GPU & Hybrid Battery-Drain Manager
            var cardPwrMgr = CreateCard(
                "Hybrid Battery-Drain Protection",
                "100% unlimited above your battery floor — only throttles if battery drops to floor and keeps draining",
                0, 246, cardW, 192);
            cardPwrMgr.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.SwAdvPwrMgr = new ModernToggleSwitch {
                Location = new Point(S(16), S(42)), Size = new Size(S(46), S(26))
            };
            this.SwAdvPwrMgr.CheckedChanged += EventAdvPwrMgrConfigChanged;
            var lblPwrMgrTitle = MakeLabel("Enable Hybrid Battery-Drain Protection", 70, 45, 360, 20, 9.0F, FontStyle.Bold, false);
            this.LblAdvPwrMgrStatus = MakeLabel("Status: Inactive — hybrid battery drain unmanaged", 16, 72, 736, 20, 8.2F, FontStyle.Regular, true);

            var lblPwrFloor = MakeLabel("Min Battery Floor", 16, 105, 114, 20, 8.3F, FontStyle.Bold, false);
            this.StpAdvPwrFloor = MakeStepper(132, 100, 110, HybridPowerManager.MinFloorPct, HybridPowerManager.MaxFloorPct, 5, " %");
            this.StpAdvPwrFloor.ValueChanged += EventAdvPwrMgrConfigChanged;
            this.Tip.SetToolTip(this.StpAdvPwrFloor, "Above this battery %, CPU & GPU stay 100% unlimited. Protection engages only at or below this floor while draining.");

            var lblPwrHyst = MakeLabel("Restore At (+%)", 254, 105, 104, 20, 8.3F, FontStyle.Bold, false);
            this.StpAdvPwrHyst = MakeStepper(360, 100, 106, HybridPowerManager.MinHysteresisPct, HybridPowerManager.MaxHysteresisPct, 1, " %");
            this.StpAdvPwrHyst.ValueChanged += EventAdvPwrMgrConfigChanged;
            this.Tip.SetToolTip(this.StpAdvPwrHyst, "Buffer above Min Battery Floor required to restore full unlimited clocks (restores at Floor + Restore At %).");

            var lblPwrMinCpu = MakeLabel("CPU Throttle Floor", 478, 105, 128, 20, 8.3F, FontStyle.Bold, false);
            this.StpAdvPwrMinCpu = MakeStepper(608, 100, 144, HybridPowerManager.MinCpuFloorW, HybridPowerManager.MaxCpuFloorW, 5, " W");
            this.StpAdvPwrMinCpu.ValueChanged += EventAdvPwrMgrConfigChanged;
            this.Tip.SetToolTip(this.StpAdvPwrMinCpu, "Lowest sustained CPU PL1 OmenMon will step down to ONLY after battery hits your floor and keeps draining. Never limits CPU above the floor.");

            var lblPwrPrio = MakeLabel("Throttle Priority", 16, 148, 170, 22, 8.8F, FontStyle.Bold, false);
            cardPwrMgr.Controls.AddRange(new Control[] {
                this.SwAdvPwrMgr, lblPwrMgrTitle, this.LblAdvPwrMgrStatus,
                lblPwrFloor, this.StpAdvPwrFloor, lblPwrHyst, this.StpAdvPwrHyst, lblPwrMinCpu, this.StpAdvPwrMinCpu,
                lblPwrPrio
            });

            var pwrPrioDefs = new[] {
                ("GPU Priority (CS/Game)", HybridPowerPriority.GpuPriority, 184),
                ("Balanced (CPU+GPU)", HybridPowerPriority.Balanced, 162),
                ("CPU Priority", HybridPowerPriority.CpuPriority, 124)
            };
            int px = 190;
            for(int i = 0; i < pwrPrioDefs.Length; i++) {
                var pill = new PillButton {
                    Text = pwrPrioDefs[i].Item1,
                    Location = new Point(S(px), S(144)),
                    Size = new Size(S(pwrPrioDefs[i].Item3), S(30)),
                    CornerRadius = 7,
                    Tag = pwrPrioDefs[i].Item2,
                    AccentColor = p.AccentCyan,
                    Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
                };
                pill.Click += EventAdvPwrPrioClick;
                this.AdvPwrPrioPills.Add(pill);
                cardPwrMgr.Controls.Add(pill);
                px += pwrPrioDefs[i].Item3 + 8;
            }

            // Card 3: Windows Power Plan, Scheduler & Timer
            var cardPlan = CreateCard("Windows Power Plan & Scheduler Tuning", "Choose the target plan below — lets you tune any plan without switching away from Mining", 0, 450, cardW, 308);
            cardPlan.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblAdvPlanInfo = MakeLabel("Active OS Plan: Detecting... • Kernel Timer: -- ms", 16, 36, 736, 18, 8.3F, FontStyle.Regular, true);

            var lblTargetPlan = MakeLabel("Target Power Plan", 16, 65, 170, 22, 8.8F, FontStyle.Bold, false);
            this.CmbAdvTargetPlan = new ComboBox {
                Location = new Point(S(190), S(61)),
                Size = new Size(S(290), S(26)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = p.Surface, ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5F)
            };
            this.CmbAdvTargetPlan.SelectedIndexChanged += EventAdvTargetPlanChanged;
            this.LblAdvTargetTuningSummary = MakeLabel("Live: --", 488, 65, 266, 20, 8.0F, FontStyle.Regular, true);

            AddAdvPillRow(cardPlan, 98, "Min Active Cores",
                new[] { ("All Awake (100%)", 100, 134), ("Half Awake (50%)", 50, 132), ("Low Awake (10%)", 10, 124), ("Allow Full Park (0%)", 0, 154) },
                this.AdvParkPills, p.AccentBlue, EventAdvParkPillClick);
            string[] parkTips = {
                "All Awake (100%): keeps 100% of CPU cores unparked for minimum game/CS2 latency (CPMINCORES=100).",
                "Half Awake (50%): keeps at least 50% of cores unparked (CPMINCORES=50).",
                "Low Awake (10%): allows Windows to park up to 90% of idle cores (CPMINCORES=10).",
                "Allow Full Park (0%): minimum active cores = 0%, lets Windows park all idle cores for mining/battery (CPMINCORES=0)."
            };
            for(int i = 0; i < this.AdvParkPills.Count && i < parkTips.Length; i++)
                this.Tip.SetToolTip(this.AdvParkPills[i], parkTips[i]);

            AddAdvPillRow(cardPlan, 136, "Intel HWP EPP",
                new[] { ("Max (0)", 0, 90), ("Fast (33)", 33, 94), ("Mid (50)", 50, 90), ("Eco (80)", 80, 90), ("Min (100)", 100, 96) },
                this.AdvEppPills, p.AccentCyan, EventAdvEppPillClick);

            AddAdvPillRow(cardPlan, 174, "Hybrid P/E Sched",
                new[] { ("Prefer P-Cores", 2, 134), ("P-Cores Only", 1, 122), ("Auto", 5, 86), ("Prefer E-Cores", 4, 126) },
                this.AdvHeteroPills, p.AccentViolet, EventAdvHeteroPillClick);

            var lblBoost = MakeLabel("CPU Boost & PCIe", 16, 216, 170, 22, 8.8F, FontStyle.Bold, false);
            cardPlan.Controls.Add(lblBoost);
            int bx = 190;
            var boostDefs = new[] { ("Aggressive", 2, 110), ("Eff. Agg", 4, 100), ("Off", 0, 84) };
            for(int i = 0; i < boostDefs.Length; i++) {
                var pill = new PillButton {
                    Text = boostDefs[i].Item1,
                    Location = new Point(S(bx), S(212)),
                    Size = new Size(S(boostDefs[i].Item3), S(30)),
                    CornerRadius = 7, Tag = boostDefs[i].Item2, AccentColor = p.AccentGreen,
                    Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
                };
                pill.Click += EventAdvBoostPillClick;
                this.AdvBoostPills.Add(pill);
                cardPlan.Controls.Add(pill);
                bx += boostDefs[i].Item3 + 8;
            }
            var aspmDefs = new[] { ("ASPM Off", 0, 104), ("ASPM Max", 2, 106) };
            for(int i = 0; i < aspmDefs.Length; i++) {
                var pill = new PillButton {
                    Text = aspmDefs[i].Item1,
                    Location = new Point(S(bx + 10), S(212)),
                    Size = new Size(S(aspmDefs[i].Item3), S(30)),
                    CornerRadius = 7, Tag = aspmDefs[i].Item2, AccentColor = p.AccentAmber,
                    Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
                };
                pill.Click += EventAdvAspmPillClick;
                this.AdvAspmPills.Add(pill);
                cardPlan.Controls.Add(pill);
                bx += aspmDefs[i].Item3 + 8;
            }

            this.SwAdvTimer = new ModernToggleSwitch {
                Location = new Point(S(16), S(258)), Size = new Size(S(46), S(26))
            };
            this.SwAdvTimer.CheckedChanged += EventAdvTimerToggled;
            var lblTimer = MakeLabel("0.5 ms High-Res Timer", 70, 261, 182, 22, 8.8F, FontStyle.Bold, false);

            this.BtnAdvPresetGaming = new PillButton {
                Text = "Apply Max Gaming Tweaks", Location = new Point(S(266), S(254)), Size = new Size(S(230), S(34)),
                IsPrimarySolid = true, AccentColor = p.AccentGreen, CornerRadius = 8
            };
            this.BtnAdvPresetGaming.Click += EventAdvPresetGamingClick;

            this.BtnAdvPresetEco = new PillButton {
                Text = "Apply Cool / Eco Tweaks", Location = new Point(S(504), S(254)), Size = new Size(S(216), S(34)),
                AccentColor = p.AccentAmber, CornerRadius = 8
            };
            this.BtnAdvPresetEco.Click += EventAdvPresetEcoClick;

            cardPlan.Controls.AddRange(new Control[] {
                this.LblAdvPlanInfo, lblTargetPlan, this.CmbAdvTargetPlan, this.LblAdvTargetTuningSummary,
                this.SwAdvTimer, lblTimer, this.BtnAdvPresetGaming, this.BtnAdvPresetEco
            });

            // Card 4: NVIDIA Driver (NVAPI DRS), Kernel Mode & BIOS MUX
            var cardNv = CreateCard("NVIDIA Driver (NVAPI DRS), Kernel Mode & BIOS MUX", "Driver power/P2 state, Anti-Cheat test-signing switch, and hardware MUX (requires reboot)", 0, 770, cardW, 258);
            cardNv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.SwAdvCudaP2Off = new ModernToggleSwitch {
                Location = new Point(S(16), S(46)), Size = new Size(S(46), S(26))
            };
            this.SwAdvCudaP2Off.CheckedChanged += EventAdvCudaP2Toggled;
            var lblCudaTitle = MakeLabel("CUDA Force P2 State = Off", 70, 42, 230, 20, 8.9F, FontStyle.Bold, false);
            var lblCudaSub   = MakeLabel("Prevents VRAM P2 downclocking (-400 MHz) during CUDA / mining", 70, 62, 560, 18, 7.9F, FontStyle.Regular, true);

            AddAdvPillRow(cardNv, 92, "NVIDIA Power Mode",
                new[] {
                    ("Prefer Max Perf", (int) NvDrsState.PowerModeMaxPerf, 160),
                    ("Normal", (int) NvDrsState.PowerModeNormal, 114),
                    ("Adaptive", (int) NvDrsState.PowerModeAdaptive, 114)
                },
                this.AdvNvPowerPills, p.AccentCyan, EventAdvNvPowerClick);

            var lblKernel = MakeLabel("Kernel Anti-Cheat", 16, 138, 170, 22, 8.8F, FontStyle.Bold, false);
            this.LblAdvKernelStatus = MakeLabel("Test-Signing: Checking...", 190, 138, 562, 20, 8.4F, FontStyle.Bold, false);
            this.BtnAdvAntiCheatMode = new PillButton {
                Text = "Anti-Cheat Mode (175W)",
                Location = new Point(S(190), S(166)),
                Size = new Size(S(204), S(30)),
                CornerRadius = 7,
                AccentColor = p.AccentGreen,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
            };
            this.BtnAdvAntiCheatMode.Click += EventAdvAntiCheatModeClick;
            this.Tip.SetToolTip(this.BtnAdvAntiCheatMode, "Disables Windows test-signing & stops Nvpwr driver so FACEIT AC / Vanguard work (175W stock GPU). Prompts reboot.");

            this.BtnAdvUnlockMode = new PillButton {
                Text = "Nvpwr Unlock (225W)",
                Location = new Point(S(402), S(166)),
                Size = new Size(S(204), S(30)),
                CornerRadius = 7,
                AccentColor = p.AccentCyan,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
            };
            this.BtnAdvUnlockMode.Click += EventAdvUnlockModeClick;
            this.Tip.SetToolTip(this.BtnAdvUnlockMode, "Enables Windows test-signing & restores Nvpwr auto-start so GPU TDP 200W/225W works. Prompts reboot.");

            var lblMux = MakeLabel("BIOS Graphics MUX", 16, 212, 170, 22, 8.8F, FontStyle.Bold, false);
            cardNv.Controls.Add(lblMux);
            var muxDefs = new[] {
                ("Hybrid", Hardware.Bios.BiosData.GpuMode.Hybrid, 108),
                ("Discrete (Reboot)", Hardware.Bios.BiosData.GpuMode.Discrete, 154),
                ("Optimus (Reboot)", Hardware.Bios.BiosData.GpuMode.Optimus, 154)
            };
            int mx = 190;
            for(int i = 0; i < muxDefs.Length; i++) {
                var pill = new PillButton {
                    Text = muxDefs[i].Item1,
                    Location = new Point(S(mx), S(208)),
                    Size = new Size(S(muxDefs[i].Item3), S(30)),
                    CornerRadius = 7, Tag = muxDefs[i].Item2, AccentColor = p.AccentRose,
                    Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
                };
                pill.Click += EventAdvMuxClick;
                this.AdvMuxPills.Add(pill);
                cardNv.Controls.Add(pill);
                mx += muxDefs[i].Item3 + 8;
            }

            cardNv.Controls.AddRange(new Control[] {
                this.SwAdvCudaP2Off, lblCudaTitle, lblCudaSub,
                lblKernel, this.LblAdvKernelStatus, this.BtnAdvAntiCheatMode, this.BtnAdvUnlockMode
            });

            // Card 5: Hardware EC / BIOS Controls & Platform Audit
            var cardAudit = CreateCard("Hardware EC / BIOS Controls & Platform Audit", "Live EC PL1/PL2/PL4, Battery Health, Smart AC, EC HID hotkey, EC inspector, VBS & ThrottleStop audit", 0, 1040, cardW, 284);
            cardAudit.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblAdvHwHealth = MakeLabel("EC Telemetry: Reading registers...", 16, 38, 736, 20, 8.3F, FontStyle.Regular, true);
            this.LblAdvBatHealth = MakeLabel("Battery Health: Reading EC battery registers...", 16, 62, 736, 19, 8.2F, FontStyle.Regular, true);

            this.SwAdvBiosIdle = new ModernToggleSwitch {
                Location = new Point(S(16), S(94)), Size = new Size(S(46), S(26))
            };
            this.SwAdvBiosIdle.CheckedChanged += EventAdvBiosIdleToggled;
            var lblBiosIdle = MakeLabel("BIOS Idle Mode", 70, 97, 118, 20, 8.5F, FontStyle.Bold, false);
            this.Tip.SetToolTip(this.SwAdvBiosIdle, "Sends HP BIOS Idle Mode command (WMI 0x31) to lower platform power state when idle.");

            this.SwAdvEcHid = new ModernToggleSwitch {
                Location = new Point(S(210), S(94)), Size = new Size(S(46), S(26))
            };
            this.SwAdvEcHid.CheckedChanged += EventAdvEcHidToggled;
            var lblEcHid = MakeLabel("Disable EC HID / OMEN Key", 264, 97, 226, 20, 8.5F, FontStyle.Bold, false);
            this.Tip.SetToolTip(this.SwAdvEcHid, "Writes EC register 0x5F (XHID) to suppress firmware HID/OMEN key presses in game.");

            this.BtnAdvEcInspect = new PillButton {
                Text = "Inspect EC Registers...",
                Location = new Point(S(552), S(92)), Size = new Size(S(200), S(30)),
                CornerRadius = 7, AccentColor = p.AccentCyan, Font = HubTheme.MakeFont(8.2F, FontStyle.Bold)
            };
            this.BtnAdvEcInspect.Click += EventAdvEcInspectClick;

            this.LblAdvVbs = MakeLabel("VBS / Core Isolation: Checking...", 16, 140, 558, 22, 8.6F, FontStyle.Bold, false);
            this.BtnAdvOpenVbs = new PillButton {
                Text = "Core Isolation", Location = new Point(S(596), S(135)), Size = new Size(S(156), S(30)),
                CornerRadius = 7
            };
            this.BtnAdvOpenVbs.Click += EventAdvOpenVbsClick;

            this.LblAdvPcie = MakeLabel("GPU Link: Checking NVML PCIe Gen/Width & P-State...", 16, 176, 736, 22, 8.5F, FontStyle.Regular, true);
            this.LblAdvTsAudit = MakeLabel("ThrottleStop.ini: Scanning...", 16, 210, 488, 44, 8.2F, FontStyle.Regular, true);

            this.BtnAdvOpenTs = new PillButton {
                Text = "Open TS Folder", Location = new Point(S(516), S(216)), Size = new Size(S(136), S(32)),
                AccentColor = p.AccentCyan, CornerRadius = 8
            };
            this.BtnAdvOpenTs.Click += EventAdvOpenTsClick;

            this.BtnAdvRefreshAudit = new PillButton {
                Text = "Refresh", Location = new Point(S(660), S(216)), Size = new Size(S(92), S(32)),
                CornerRadius = 8
            };
            this.BtnAdvRefreshAudit.Click += (s, e) => RefreshAdvancedAudit(forceQuery: true);

            cardAudit.Controls.AddRange(new Control[] {
                this.LblAdvHwHealth, this.LblAdvBatHealth,
                this.SwAdvBiosIdle, lblBiosIdle, this.SwAdvEcHid, lblEcHid, this.BtnAdvEcInspect,
                this.LblAdvVbs, this.BtnAdvOpenVbs, this.LblAdvPcie, this.LblAdvTsAudit,
                this.BtnAdvOpenTs, this.BtnAdvRefreshAudit
            });

            var spacer = new Panel {
                Location = new Point(0, S(1332)),
                Size = new Size(S(10), S(16)),
                BackColor = Color.Transparent
            };

            this.PageAdvanced.Controls.AddRange(new Control[] {
                cardCpu, cardPwrMgr, cardPlan, cardNv, cardAudit, spacer
            });
        }

        private void AddAdvPillRow(RoundedCard card, int y, string label, (string Text, int Val, int Width)[] defs, List<PillButton> bucket, Color accent, EventHandler onClick) {
            var lbl = MakeLabel(label, 16, y + 4, 170, 22, 8.8F, FontStyle.Bold, false);
            card.Controls.Add(lbl);
            int x = 190;
            for(int i = 0; i < defs.Length; i++) {
                var pill = new PillButton {
                    Text = defs[i].Text,
                    Location = new Point(S(x), S(y)),
                    Size = new Size(S(defs[i].Width), S(30)),
                    CornerRadius = 7,
                    Tag = defs[i].Val,
                    AccentColor = accent,
                    Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
                };
                pill.Click += onClick;
                bucket.Add(pill);
                card.Controls.Add(pill);
                x += defs[i].Width + 8;
            }
        }
#endregion

#region Page 6: Settings & Maintenance
        private void BuildSettingsPage(ThemePalette p, int initW, int initH) {
            this.PageSettings = CreateScrollPage(p, initW, initH);

            var cardTheme = CreateCard("Appearance", "Live sync with Windows 11 Light & Dark mode", 0, 0, 792, 98);
            cardTheme.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            ThemeModePreference[] prefs = {
                ThemeModePreference.System, ThemeModePreference.Light, ThemeModePreference.Dark
            };
            string[] prefNames = { "Follow Windows (Auto)", "Light Mode", "Dark Mode" };
            for(int i = 0; i < prefs.Length; i++) {
                var pill = new PillButton {
                    Text = prefNames[i],
                    Location = new Point(S(16 + i * 256), S(46)),
                    Size = new Size(S(244), S(36)),
                    CornerRadius = 8,
                    Tag = prefs[i]
                };
                pill.Click += (s, e) => HubTheme.SetModePreference((ThemeModePreference)((PillButton)s).Tag);
                this.ThemePills.Add(pill);
                cardTheme.Controls.Add(pill);
            }

            var cardBeh = CreateCard("General, Startup & Fallback Curves", "", 0, 112, 792, 458);
            cardBeh.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.SwSetCaffeine   = AddToggleRow(cardBeh, 44, "Keep Screen & PC Awake (Caffeine)", "Prevents Windows from sleeping or blanking your display while mining/working", Os.IsCaffeineEnabled);
            this.SwSetStayTop    = AddToggleRow(cardBeh, 84, "Always stay on top", "Keep the OmenMon window above other windows", Config.GuiStayOnTop);
            this.SwSetDynIcon    = AddToggleRow(cardBeh, 124, "Dynamic temperature tray icon", "Show live max sensor temperature directly on the taskbar tray icon", Config.GuiDynamicIcon);
            this.SwSetDynBg      = AddToggleRow(cardBeh, 164, "Colored tray icon background", "Color the tray icon background based on cool/warm fan mode", Config.GuiDynamicIconHasBackground);
            this.SwSetStartup    = AddToggleRow(cardBeh, 204, "Start automatically with Windows", "Register OmenMon startup scheduled task (runs elevated without UAC)", Hw.TaskGet(Config.TaskId.Gui));
            Label autoDesc;
            this.SwSetAutoConfig = AddToggleRow(cardBeh, 244, "Restore last active Mode & cooling on startup", "Restores active System Mode on AC or fallback cooling curve on battery", Config.AutoConfig, out autoDesc);
            this.LblSetStartupSummary = autoDesc;
            this.SwSetStartupGpuOc = AddToggleRow(cardBeh, 284, "Apply crash-safe GPU OC on startup", "Protected by 90s boot crash-loop guard (used by active Mode or fallback OC)", Config.GpuOcApplyOnStartup);
            this.SwSetFahrenheit = AddToggleRow(cardBeh, 324, "Display temperatures in Fahrenheit (°F)", "Convert Celsius readings across the UI and tray tooltip", Config.TemperatureUseFahrenheit);
            this.SwSetCloseExit  = AddToggleRow(cardBeh, 364, "Closing window exits OmenMon", "Exit the application completely instead of minimizing to the notification tray", Config.GuiCloseWindowExit);

            var lblDefAc = MakeLabel("AC Fallback Curve", 16, 415, 126, 20, 8.5F, FontStyle.Bold, false);
            this.CmbSetDefaultAc = new ComboBox {
                Location = new Point(S(146), S(411)), Size = new Size(S(232), S(26)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = p.Surface, ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5F)
            };
            this.CmbSetDefaultAc.SelectedIndexChanged += EventSetFallbackCurveChanged;

            var lblDefBat = MakeLabel("Battery Curve", 398, 415, 108, 20, 8.5F, FontStyle.Bold, false);
            this.CmbSetDefaultBat = new ComboBox {
                Location = new Point(S(510), S(411)), Size = new Size(S(262), S(26)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = p.Surface, ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5F)
            };
            this.CmbSetDefaultBat.SelectedIndexChanged += EventSetFallbackCurveChanged;

            cardBeh.Controls.AddRange(new Control[] { lblDefAc, this.CmbSetDefaultAc, lblDefBat, this.CmbSetDefaultBat });

            this.SwSetCaffeine.CheckedChanged += (s, e) => {
                Os.SetCaffeine(this.SwSetCaffeine.Checked);
                this.SwSetCaffeine.SetCheckedSilent(Os.IsCaffeineEnabled);
                UpdateSysMsg("Keep Awake: " + (Os.IsCaffeineEnabled ? "ON" : "OFF"));
            };
            this.SwSetStayTop.CheckedChanged += (s, e) => {
                Config.GuiStayOnTop = this.SwSetStayTop.Checked;
                this.TopMost = Config.GuiStayOnTop;
                Config.Save();
            };
            this.SwSetDynIcon.CheckedChanged += (s, e) => {
                Config.GuiDynamicIcon = this.SwSetDynIcon.Checked;
                Context.Icon.SetDynamic(Config.GuiDynamicIcon);
                Context.UpdateIconTick = 0;
                this.SwSetDynBg.Enabled = Config.GuiDynamicIcon;
                Config.Save();
            };
            this.SwSetDynBg.CheckedChanged += (s, e) => {
                Config.GuiDynamicIconHasBackground = this.SwSetDynBg.Checked;
                Context.Icon.SetDynamicBackground(Config.GuiDynamicIconHasBackground);
                Context.UpdateIconTick = 0;
                Config.Save();
            };
            this.SwSetStartup.CheckedChanged += (s, e) => {
                Hw.TaskSet(Config.TaskId.Gui, this.SwSetStartup.Checked);
                this.SwSetStartup.SetCheckedSilent(Hw.TaskGet(Config.TaskId.Gui));
            };
            this.SwSetAutoConfig.CheckedChanged += (s, e) => {
                Config.AutoConfig = this.SwSetAutoConfig.Checked;
                Config.Save();
            };
            this.SwSetStartupGpuOc.CheckedChanged += (s, e) => {
                Config.GpuOcApplyOnStartup = this.SwSetStartupGpuOc.Checked;
                this.SwOcStartup?.SetCheckedSilent(Config.GpuOcApplyOnStartup);
                Config.Save();
            };
            this.SwSetFahrenheit.CheckedChanged += (s, e) => {
                Config.TemperatureUseFahrenheit = this.SwSetFahrenheit.Checked;
                Config.Save();
                UpdateTmp();
                UpdateHeaderBar();
            };
            this.SwSetCloseExit.CheckedChanged += (s, e) => {
                if(this.SuppressSettingsEvents) return;
                Config.GuiCloseWindowExit = this.SwSetCloseExit.Checked;
                Config.Save();
                UpdateSysMsg(Config.GuiCloseWindowExit ? "Window close button now exits OmenMon" : "Window close button minimizes to tray");
            };

            var cardGuards = CreateCard(
                "Hardware Guards, IPC Pipes & OMEN Key Action",
                "AC flicker filter, battery glitch protection, Modern Standby awake guard, local pipes, and OMEN hotkey",
                0, 584, 792, 312);
            cardGuards.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.SwSetAcFlicker = AddToggleRow(cardGuards, 42, "AC Flicker Guard (10s Debounce)", "Ignores brief AC offline drops under heavy load so OmenMon won't swap to battery mode mid-game", Config.AcFlickerGuard);
            this.SwSetAcFlicker.CheckedChanged += EventSetGuardToggled;
            this.SwSetBatGlitch = AddToggleRow(cardGuards, 80, "Battery Glitch Hibernate Guard", "Blocks spurious Windows 0% battery critical-hibernate triggers on HP Omen firmware glitches", Config.BatteryGlitchGuard);
            this.SwSetBatGlitch.CheckedChanged += EventSetGuardToggled;
            this.SwSetDispAwake = AddToggleRow(cardGuards, 118, "Keep Awake When Turning Display Off", "Prevents Modern Standby (S0) from sleeping the whole laptop when blanking the screen", Config.DisplayOffKeepAwake);
            this.SwSetDispAwake.CheckedChanged += EventSetGuardToggled;
            this.SwSetFanPipe = AddToggleRow(cardGuards, 156, "Publish Fan RPM Pipe (HWiNFO / DeltaT)", "Streams live fan RPM via \\\\.\\pipe\\OmenMon_FanData to avoid shared PawnIO EC lock conflicts", Config.FanDataPipeServer);
            this.SwSetFanPipe.CheckedChanged += EventSetGuardToggled;
            this.SwSetCtrlPipe = AddToggleRow(cardGuards, 194, "Enable Local Control Pipe (Schedulers)", "Allows Performance Scheduler & local scripts to switch Modes via \\\\.\\pipe\\OmenMon_Control", Config.ControlPipeEnabled);
            this.SwSetCtrlPipe.CheckedChanged += EventSetGuardToggled;

            var lblOmenKey = MakeLabel("OMEN Key Action", 16, 236, 166, 22, 8.8F, FontStyle.Bold, false);
            cardGuards.Controls.Add(lblOmenKey);
            var keyDefs = new[] {
                ("Toggle Hub", "ToggleGui", 122),
                ("Cycle Fan Curve", "CycleFan", 142),
                ("Cycle RGB Preset", "CycleRgb", 148),
                ("Launch App", "CustomApp", 118)
            };
            int kx = 190;
            for(int i = 0; i < keyDefs.Length; i++) {
                var pill = new PillButton {
                    Text = keyDefs[i].Item1,
                    Location = new Point(S(kx), S(232)),
                    Size = new Size(S(keyDefs[i].Item3), S(30)),
                    CornerRadius = 7,
                    Tag = keyDefs[i].Item2,
                    AccentColor = p.AccentCyan,
                    Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
                };
                pill.Click += EventSetOmenKeyActionClick;
                this.AdvOmenKeyPills.Add(pill);
                cardGuards.Controls.Add(pill);
                kx += keyDefs[i].Item3 + 8;
            }

            var lblKeyCmd = MakeLabel("Custom App Path", 16, 274, 166, 20, 8.3F, FontStyle.Regular, true);
            this.TxtSetOmenKeyCmd = new TextBox {
                Location = new Point(S(190), S(270)),
                Size = new Size(S(376), S(26)),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = p.InputBg,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.4F)
            };
            this.TxtSetOmenKeyCmd.Leave += EventSetOmenKeyCustomChanged;

            this.BtnSetOmenKeyBrowse = new PillButton {
                Text = "Browse...",
                Location = new Point(S(574), S(268)),
                Size = new Size(S(96), S(28)),
                CornerRadius = 7,
                Font = HubTheme.MakeFont(8.0F, FontStyle.Bold)
            };
            this.BtnSetOmenKeyBrowse.Click += EventSetOmenKeyBrowseClick;

            this.ChkSetOmenKeyMin = new CheckBox {
                Text = "Minimized",
                Location = new Point(S(680), S(272)),
                Size = new Size(S(96), S(22)),
                BackColor = Color.Transparent,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.2F)
            };
            this.ChkSetOmenKeyMin.CheckedChanged += EventSetOmenKeyCustomChanged;

            cardGuards.Controls.AddRange(new Control[] {
                lblKeyCmd, this.TxtSetOmenKeyCmd, this.BtnSetOmenKeyBrowse, this.ChkSetOmenKeyMin
            });

            var cardMaint = CreateCard("Maintenance, Automation & Diagnostics", "", 0, 910, 792, 180);
            cardMaint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblSetPlanCleanupInfo = MakeLabel("Checking Windows power plans...", 16, 42, 760, 22, 8.8F, FontStyle.Regular, true);

            this.BtnSetCleanPlans = new PillButton {
                Text = "Clean Up Duplicate Power Plans",
                Location = new Point(S(16), S(76)), Size = new Size(S(274), S(38)),
                CornerRadius = 8, AccentColor = p.AccentAmber
            };
            this.BtnSetCleanPlans.Click += EventCleanPowerPlansClick;

            this.BtnSetCalibrate = new PillButton {
                Text = "Auto-Calibrate Fans Wizard",
                Location = new Point(S(302), S(76)), Size = new Size(S(238), S(38)),
                CornerRadius = 8, AccentColor = p.AccentCyan
            };
            this.BtnSetCalibrate.Click += (s, e) => {
                using(var dlg = new GuiFormCalibration(Context.Op?.Platform?.Fans, Context.Op?.Program))
                    dlg.ShowDialog(this);
            };

            this.BtnSetCopyDiag = new PillButton {
                Text = "Copy Diagnostic Report",
                Location = new Point(S(552), S(76)), Size = new Size(S(224), S(38)),
                CornerRadius = 8
            };
            this.BtnSetCopyDiag.Click += EventActionCopyDiag;

            this.BtnSetScheduler = new PillButton {
                Text = "Performance Scheduler GUI",
                Location = new Point(S(16), S(124)), Size = new Size(S(274), S(38)),
                CornerRadius = 8, AccentColor = p.AccentBlue
            };
            this.BtnSetScheduler.Click += EventSetSchedulerClick;

            this.BtnSetOpenCfg = new PillButton {
                Text = "Open Config Folder (XML)",
                Location = new Point(S(302), S(124)), Size = new Size(S(238), S(38)),
                CornerRadius = 8
            };
            this.BtnSetOpenCfg.Click += EventSetOpenCfgClick;

            cardMaint.Controls.AddRange(new Control[] {
                this.LblSetPlanCleanupInfo, this.BtnSetCleanPlans, this.BtnSetCalibrate, this.BtnSetCopyDiag,
                this.BtnSetScheduler, this.BtnSetOpenCfg
            });

            var setSpacer = new Panel {
                Location = new Point(0, S(1096)),
                Size = new Size(S(10), S(16)),
                BackColor = Color.Transparent
            };

            this.PageSettings.Controls.AddRange(new Control[] { cardTheme, cardBeh, cardGuards, cardMaint, setSpacer });
        }

        private ModernToggleSwitch AddToggleRow(RoundedCard card, int y, string title, string desc, bool initial) {
            Label unused;
            return AddToggleRow(card, y, title, desc, initial, out unused);
        }

        private ModernToggleSwitch AddToggleRow(RoundedCard card, int y, string title, string desc, bool initial, out Label descLabel) {
            var lblTitle = MakeLabel(title, 16, y, 690, 19, 9.2F, FontStyle.Bold, false);
            var lblDesc  = MakeLabel(desc, 16, y + 18, 690, 17, 7.9F, FontStyle.Regular, true);
            descLabel = lblDesc;
            var sw = new ModernToggleSwitch {
                Location = new Point(S(726), S(y + 5)),
                Size = new Size(S(46), S(26)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Checked = initial
            };
            card.Controls.AddRange(new Control[] { lblTitle, lblDesc, sw });
            return sw;
        }
#endregion

    }

}
