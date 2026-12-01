  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OmenMon.Hardware;
using OmenMon.Hardware.Gpu;
using OmenMon.Library;
using OmenMon.Library.Gui;

namespace OmenMon.AppGui {

    // Main Control Hub Window — Fluent-inspired layout with live System Light/Dark Mode
    public partial class GuiFormMain : Form {

#region Preserved Internal Contract Fields
        private ButtonEx BtnFanSet;
        private CheckBox ChkKbdBacklight;
        private ComboBox CmbFanMode;
        private ComboBox CmbFanProg;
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
        private RadioButton RdoFanAuto, RdoFanConst, RdoFanMax, RdoFanOff, RdoFanProg;
        private ModernSlider SldFan0Lvl, SldFan1Lvl;
        private ToolTip Tip;
#endregion

#region Shell, Tabs & Control Hub Fields
        private Panel PnlTopBar;
        private Label LblHeaderBrand;
        private Label LblHeaderIdentity;
        private PillButton BadgeHeaderCpu;
        private PillButton BadgeHeaderGpu;
        private PillButton BadgeHeaderCd;
        private PillButton BtnHeaderTheme;

        private Panel PnlTabStrip;
        private PillButton BtnTabOverview;
        private PillButton BtnTabGpuOc;
        private PillButton BtnTabFans;
        private PillButton BtnTabRgb;
        private PillButton BtnTabSettings;
        private Panel PnlTabContent;

        private Panel PageOverview;
        private Panel PageGpuOc;
        private Panel PageFans;
        private Panel PageRgb;
        private Panel PageSettings;

        // Overview tab
        private FlowLayoutPanel FlowProfiles;
        private readonly List<RoundedCard> ProfileCards = new List<RoundedCard>();
        private Label LblOvCpuSummary;
        private readonly List<PillButton> Pl1Pills = new List<PillButton>();
        private FlowLayoutPanel FlowOvPowerPlans;
        private readonly List<PillButton> PowerPlanPills = new List<PillButton>();
        private Label LblOvGpuSummary;
        private readonly List<PillButton> GpuPowerPills = new List<PillButton>();
        private readonly List<PillButton> NvpwrPills = new List<PillButton>();
        private FlowLayoutPanel FlowOvRefresh;
        private readonly List<PillButton> RefreshPills = new List<PillButton>();
        private PillButton BtnOvDisplayOff;
        private RoundedCard CardSysFooter;
        private Label LblSysFooter;

        // GPU OC tab
        private Label LblOcBanner;
        private Label LblOcStatus;
        private ModernSlider SldOcCore;
        private NumericUpDown NumOcCore;
        private ModernSlider SldOcMem;
        private NumericUpDown NumOcMem;
        private CheckBox ChkOcCapEnable;
        private ModernSlider SldOcCap;
        private NumericUpDown NumOcCap;
        private CheckBox ChkOcStartup;
        private PillButton BtnOcPresetStock, BtnOcPresetDaily, BtnOcPresetMax;
        private PillButton BtnOcApply, BtnOcSaveStartup, BtnOcReset;

        // Fans & Temps tab (Prog-first + collapsible override)
        private FlowLayoutPanel FlowFanProgs;
        private readonly List<PillButton> FanProgPills = new List<PillButton>();
        private PillButton BtnFanEditCurves;
        private PillButton BtnFanToggleManual;
        private Panel PnlFanManualOverride;
        private bool ManualOverrideExpanded;
        private readonly List<RoundedCard> TempTileCards = new List<RoundedCard>();

        // Keyboard RGB tab
        private KeyboardPreviewControl KbdPreview;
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
        private CheckBox ChkRgbPauseSleep;
        private System.Windows.Forms.Timer RgbPreviewTimer;

        // Settings tab
        private readonly List<PillButton> ThemePills = new List<PillButton>();
        private CheckBox ChkSetCaffeine;
        private CheckBox ChkSetStayTop;
        private CheckBox ChkSetDynIcon;
        private CheckBox ChkSetDynBg;
        private CheckBox ChkSetStartup;
        private CheckBox ChkSetAutoConfig;
        private CheckBox ChkSetFahrenheit;
        private Label LblSetPlanCleanupInfo;
        private PillButton BtnSetCleanPlans;
        private PillButton BtnSetCalibrate;
        private PillButton BtnSetCopyDiag;

        private readonly List<RoundedCard> AllCards = new List<RoundedCard>();
        private readonly List<Label> PrimaryLabels = new List<Label>();
        private readonly List<Label> MutedLabels = new List<Label>();
        private readonly List<CheckBox> ThemeCheckBoxes = new List<CheckBox>();
        private readonly List<NumericUpDown> ThemeNumerics = new List<NumericUpDown>();
        private int ActiveTabIndex;
#endregion

#region Initialization
        private void Initialize() {
            ThemePalette p = HubTheme.Current;

            this.FormClosing += Config.GuiCloseWindowExit ?
                Context.Menu.EventActionExit : new FormClosingEventHandler(EventFormClosing);
            this.VisibleChanged += EventFormVisibleChanged;
            this.Shown += EventFormShown;
            this.HelpButtonClicked += EventActionHelp;

            this.FigureFont = new Font(
                GdiFont.Get(0),
                Config.GuiFigureFontSize,
                FontStyle.Regular,
                GraphicsUnit.Pixel);

            this.Tip = new ToolTip(this.Components) {
                InitialDelay = 180,
                ReshowDelay = 60,
                AutoPopDelay = 6500
            };

            this.SuspendLayout();

            this.AutoScaleMode = AutoScaleMode.Font;
            this.BackColor = p.Canvas;
            this.ForeColor = p.Text;
            this.Font = HubTheme.MakeFont(9F);
            this.ClientSize = new Size(900, 610);
            this.MinimumSize = new Size(880, 580);
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Icon = OmenMon.Resources.IconTray;
            this.Name = Gui.T_FRM + "Main";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Text = "OmenMon Control Hub";
            this.DoubleBuffered = true;

            BuildTopBar(p);
            BuildTabStrip(p);

            this.PnlTabContent = new Panel {
                Dock = DockStyle.Fill,
                BackColor = p.Canvas,
                Padding = new Padding(16, 12, 16, 12)
            };

            BuildOverviewPage(p);
            BuildGpuOcPage(p);
            BuildFansPage(p);
            BuildRgbPage(p);
            BuildSettingsPage(p);

            this.PnlTabContent.Controls.Add(this.PageOverview);
            this.PnlTabContent.Controls.Add(this.PageGpuOc);
            this.PnlTabContent.Controls.Add(this.PageFans);
            this.PnlTabContent.Controls.Add(this.PageRgb);
            this.PnlTabContent.Controls.Add(this.PageSettings);

            this.Controls.Add(this.PnlTabContent);
            this.Controls.Add(this.PnlTabStrip);
            this.Controls.Add(this.PnlTopBar);

            this.RgbPreviewTimer = new System.Windows.Forms.Timer(this.Components) {
                Interval = 75,
                Enabled = false
            };
            this.RgbPreviewTimer.Tick += EventRgbPreviewTick;

            SelectTab(0);
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private RoundedCard CreateCard(string title, string subtitle, int x, int y, int w, int h) {
            var card = new RoundedCard {
                Title = title ?? "",
                Subtitle = subtitle ?? "",
                Location = new Point(x, y),
                Size = new Size(w, h)
            };
            this.AllCards.Add(card);
            return card;
        }

        private Label MakeLabel(string text, int x, int y, int w, int h, float size, FontStyle style, bool muted) {
            ThemePalette p = HubTheme.Current;
            var lbl = new Label {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = Color.Transparent,
                ForeColor = muted ? p.TextMuted : p.Text,
                Font = HubTheme.MakeFont(size, style)
            };
            if(muted) this.MutedLabels.Add(lbl);
            else this.PrimaryLabels.Add(lbl);
            return lbl;
        }

        private CheckBox MakeCheck(string text, int x, int y, int w, bool checkedVal = false, bool bold = false) {
            ThemePalette p = HubTheme.Current;
            var chk = new CheckBox {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 24),
                BackColor = Color.Transparent,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(9F, bold ? FontStyle.Bold : FontStyle.Regular),
                Checked = checkedVal,
                Cursor = Cursors.Hand
            };
            this.ThemeCheckBoxes.Add(chk);
            return chk;
        }

        private NumericUpDown MakeNumeric(int x, int y, int w, int min, int max, int inc) {
            ThemePalette p = HubTheme.Current;
            var num = new NumericUpDown {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                Minimum = min,
                Maximum = max,
                Increment = inc,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = p.InputBg,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(9.5F, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Right
            };
            this.ThemeNumerics.Add(num);
            return num;
        }

        private void BuildTopBar(ThemePalette p) {
            this.PnlTopBar = new Panel {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = p.HeaderBg,
                Padding = new Padding(16, 8, 16, 8)
            };

            this.LblHeaderBrand = new Label {
                Text = "OmenMon",
                Location = new Point(16, 10),
                AutoSize = true,
                ForeColor = p.AccentBlue,
                BackColor = Color.Transparent,
                Font = HubTheme.MakeFont(12F, FontStyle.Bold)
            };
            this.LblHeaderIdentity = new Label {
                Text = "Detecting HP OMEN hardware...",
                Location = new Point(16, 35),
                Size = new Size(340, 18),
                ForeColor = p.TextMuted,
                BackColor = Color.Transparent,
                Font = HubTheme.MakeFont(8.3F)
            };

            this.BadgeHeaderCpu = MakeHeaderBadge(364, 14, 152, "CPU --°C • -- RPM");
            this.BadgeHeaderGpu = MakeHeaderBadge(524, 14, 192, "GPU --°C • --W • -- MHz");
            this.BadgeHeaderCd  = MakeHeaderBadge(724, 14, 48, "--\"");

            this.BtnHeaderTheme = new PillButton {
                Text = "Theme: Auto",
                Location = new Point(780, 14),
                Size = new Size(104, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                CornerRadius = 8,
                Font = HubTheme.MakeFont(8.2F, FontStyle.Bold)
            };
            this.BtnHeaderTheme.Click += (s, e) => {
                HubTheme.CyclePreference();
                this.UpdateSysMsg("Theme set to " + Config.GuiThemeMode);
            };
            this.Tip.SetToolTip(this.BtnHeaderTheme, "Click to switch between System Auto, Light Mode, and Dark Mode");

            this.PnlTopBar.Controls.AddRange(new Control[] {
                this.LblHeaderBrand, this.LblHeaderIdentity,
                this.BadgeHeaderCpu, this.BadgeHeaderGpu, this.BadgeHeaderCd,
                this.BtnHeaderTheme
            });
        }

        private PillButton MakeHeaderBadge(int x, int y, int w, string text) {
            var b = new PillButton {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                CornerRadius = 8,
                Font = HubTheme.MakeFont(8.2F, FontStyle.Bold),
                Cursor = Cursors.Default
            };
            return b;
        }

        private void BuildTabStrip(ThemePalette p) {
            this.PnlTabStrip = new Panel {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = p.HeaderBg
            };
            this.PnlTabStrip.Paint += (s, e) => {
                ThemePalette cur = HubTheme.Current;
                using(var pen = new Pen(cur.Border, 1))
                    e.Graphics.DrawLine(pen, 0, this.PnlTabStrip.Height - 1, this.PnlTabStrip.Width, this.PnlTabStrip.Height - 1);
            };

            this.BtnTabOverview = MakeTabPill("Overview", 16, 110, 0);
            this.BtnTabGpuOc    = MakeTabPill("GPU OC", 134, 108, 1);
            this.BtnTabFans     = MakeTabPill("Fans & Temps", 250, 134, 2);
            this.BtnTabRgb      = MakeTabPill("Keyboard RGB", 392, 136, 3);
            this.BtnTabSettings = MakeTabPill("Settings", 536, 108, 4);

            this.PnlTabStrip.Controls.AddRange(new Control[] {
                this.BtnTabOverview, this.BtnTabGpuOc, this.BtnTabFans, this.BtnTabRgb, this.BtnTabSettings
            });
        }

        private PillButton MakeTabPill(string text, int x, int w, int index) {
            var btn = new PillButton {
                Text = text,
                Location = new Point(x, 6),
                Size = new Size(w, 31),
                CornerRadius = 8,
                Tag = index,
                Font = HubTheme.MakeFont(8.8F, FontStyle.Bold)
            };
            btn.Click += (s, e) => SelectTab((int)((PillButton)s).Tag);
            return btn;
        }

        private void SelectTab(int index) {
            this.ActiveTabIndex = index;
            this.PageOverview.Visible = (index == 0);
            this.PageGpuOc.Visible    = (index == 1);
            this.PageFans.Visible     = (index == 2);
            this.PageRgb.Visible      = (index == 3);
            this.PageSettings.Visible = (index == 4);

            PillButton[] tabs = {
                this.BtnTabOverview, this.BtnTabGpuOc, this.BtnTabFans, this.BtnTabRgb, this.BtnTabSettings
            };
            ThemePalette p = HubTheme.Current;
            for(int i = 0; i < tabs.Length; i++) {
                tabs[i].Selected = (i == index);
                tabs[i].AccentColor = p.AccentBlue;
            }

            if(index == 0) UpdateOverviewTab();
            else if(index == 1) UpdateGpuOcTab();
            else if(index == 2) { UpdateFan(); UpdateFanCtl(); UpdateTmp(); }
            else if(index == 3) UpdateRgbTab();
            else if(index == 4) UpdateSettingsTab();

            UpdateRgbPreviewTimerState();
        }
#endregion

#region Tab 1: Overview
        private void BuildOverviewPage(ThemePalette p) {
            this.PageOverview = new Panel { Dock = DockStyle.Fill, BackColor = p.Canvas };

            var cardProfiles = CreateCard(
                "System Profiles",
                "1-click live switch (fan curve + power plan + GPU OC + TDP)",
                0, 0, 868, 200);
            cardProfiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.FlowProfiles = new FlowLayoutPanel {
                Location = new Point(12, 38),
                Size = new Size(844, 152),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                AutoScroll = true,
                WrapContents = true
            };
            cardProfiles.Controls.Add(this.FlowProfiles);

            // Left Card: CPU & Curated Power Plans
            var cardCpu = CreateCard("CPU & Windows Power Plan", "Managed automatically by Profile / Prog", 0, 210, 428, 224);
            cardCpu.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            this.LblOvCpuSummary = MakeLabel("CPU --°C • Fan -- RPM", 14, 38, 400, 20, 9.2F, FontStyle.Bold, false);
            var lblPl = MakeLabel("CPU Power Limit (PL1)", 14, 68, 220, 18, 8.3F, FontStyle.Regular, true);

            int[] plPresets = { 45, 65, 90, 120, 150 };
            for(int i = 0; i < plPresets.Length; i++) {
                int w = plPresets[i];
                var pill = new PillButton {
                    Text = w + "W",
                    Location = new Point(14 + i * 81, 90),
                    Size = new Size(74, 30),
                    CornerRadius = 7,
                    Tag = w,
                    Font = HubTheme.MakeFont(8.5F, FontStyle.Bold)
                };
                pill.Click += EventOvCpuPl1Click;
                this.Pl1Pills.Add(pill);
                cardCpu.Controls.Add(pill);
            }

            var lblPlan = MakeLabel("Windows Power Plan (Quick Switch)", 14, 130, 380, 18, 8.3F, FontStyle.Regular, true);
            this.FlowOvPowerPlans = new FlowLayoutPanel {
                Location = new Point(14, 152),
                Size = new Size(402, 64),
                BackColor = Color.Transparent,
                WrapContents = true,
                AutoScroll = false
            };

            cardCpu.Controls.AddRange(new Control[] {
                this.LblOvCpuSummary, lblPl, lblPlan, this.FlowOvPowerPlans
            });

            // Right Card: GPU Power, Nvpwr TDP & Refresh Rate
            var cardGpu = CreateCard("GPU Power & Display", "", 440, 210, 428, 224);
            cardGpu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblOvGpuSummary = MakeLabel("GPU --°C • --W • -- MHz", 14, 38, 400, 20, 9.2F, FontStyle.Bold, false);
            var lblGpCap  = MakeLabel("BIOS GPU Power", 14, 68, 160, 18, 8.3F, FontStyle.Regular, true);
            var lblNvpCap = MakeLabel("Nvpwr TDP", 218, 68, 160, 18, 8.3F, FontStyle.Regular, true);

            string[] gpNames = { "Minimum", "Medium", "Maximum" };
            string[] gpShort = { "Min", "Med", "Max" };
            for(int i = 0; i < gpNames.Length; i++) {
                var b = new PillButton {
                    Text = gpShort[i],
                    Location = new Point(14 + i * 64, 90),
                    Size = new Size(58, 30),
                    CornerRadius = 7,
                    Tag = gpNames[i]
                };
                b.Click += EventOvGpuPowerClick;
                this.GpuPowerPills.Add(b);
                cardGpu.Controls.Add(b);
            }

            int[] nvpTargets = { 175, 200, 225 };
            for(int i = 0; i < nvpTargets.Length; i++) {
                int w = nvpTargets[i];
                var b = new PillButton {
                    Text = w + "W",
                    Location = new Point(218 + i * 66, 90),
                    Size = new Size(60, 30),
                    CornerRadius = 7,
                    Tag = w,
                    AccentColor = p.AccentCyan
                };
                b.Click += EventOvNvpwrClick;
                this.NvpwrPills.Add(b);
                cardGpu.Controls.Add(b);
            }

            var lblRef = MakeLabel("Display Refresh Rate", 14, 130, 200, 18, 8.3F, FontStyle.Regular, true);
            this.FlowOvRefresh = new FlowLayoutPanel {
                Location = new Point(14, 152),
                Size = new Size(256, 36),
                BackColor = Color.Transparent,
                WrapContents = false
            };

            this.BtnOvDisplayOff = new PillButton {
                Text = "Display Off",
                Location = new Point(282, 152),
                Size = new Size(132, 34),
                CornerRadius = 8
            };
            this.BtnOvDisplayOff.Click += (s, e) => Os.SetDisplayOff();

            cardGpu.Controls.AddRange(new Control[] {
                this.LblOvGpuSummary, lblGpCap, lblNvpCap, lblRef, this.FlowOvRefresh, this.BtnOvDisplayOff
            });

            // Clean 1-line footer strip replacing old clunky RichTextBox card
            this.CardSysFooter = CreateCard("", "", 0, 444, 868, 34);
            this.CardSysFooter.UseSurfaceFill = true;
            this.CardSysFooter.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            this.LblSysFooter = MakeLabel("Ready", 14, 7, 840, 20, 8.4F, FontStyle.Regular, true);
            this.LblSysFooter.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            this.CardSysFooter.Controls.Add(this.LblSysFooter);

            this.PageOverview.Controls.AddRange(new Control[] {
                cardProfiles, cardCpu, cardGpu, this.CardSysFooter
            });
        }
#endregion

#region Tab 2: GPU OC
        private void BuildGpuOcPage(ThemePalette p) {
            this.PageGpuOc = new Panel { Dock = DockStyle.Fill, BackColor = p.Canvas, Visible = false };

            var cardLive = CreateCard("Live NVIDIA GPU Telemetry", "Direct NVAPI / NVML (MSI Afterburner replacement)", 0, 0, 868, 72);
            cardLive.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            this.LblOcBanner = new Label {
                Text = "Detecting NVIDIA GPU...",
                Location = new Point(14, 36),
                Size = new Size(840, 24),
                BackColor = Color.Transparent,
                ForeColor = p.AccentCyan,
                Font = HubTheme.MakeFont(10F, FontStyle.Bold)
            };
            cardLive.Controls.Add(this.LblOcBanner);

            var cardSliders = CreateCard("Clock & Memory Offsets", "1× native kHz scale (matches NVML & Afterburner)", 0, 82, 868, 248);
            cardSliders.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            var lblCore = MakeLabel("Core Clock Offset (MHz)", 14, 48, 194, 22, 9.2F, FontStyle.Bold, false);
            this.SldOcCore = new ModernSlider {
                Location = new Point(214, 44),
                Size = new Size(510, 28),
                Minimum = GpuOcLogic.CoreOffsetMin,
                Maximum = GpuOcLogic.CoreOffsetMax,
                SmallChange = 5,
                AccentColor = p.AccentBlue
            };
            this.NumOcCore = MakeNumeric(736, 45, 114, GpuOcLogic.CoreOffsetMin, GpuOcLogic.CoreOffsetMax, 5);
            this.SldOcCore.ValueChanged += (s, e) => {
                if(this.NumOcCore.Value != this.SldOcCore.Value)
                    this.NumOcCore.Value = this.SldOcCore.Value;
            };
            this.NumOcCore.ValueChanged += (s, e) => {
                this.SldOcCore.SetValueSilent((int)this.NumOcCore.Value);
            };

            var lblMem = MakeLabel("Memory Clock Offset (MHz)", 14, 98, 194, 22, 9.2F, FontStyle.Bold, false);
            this.SldOcMem = new ModernSlider {
                Location = new Point(214, 94),
                Size = new Size(510, 28),
                Minimum = GpuOcLogic.MemOffsetMin,
                Maximum = GpuOcLogic.MemOffsetMax,
                SmallChange = 25,
                AccentColor = p.AccentCyan
            };
            this.NumOcMem = MakeNumeric(736, 95, 114, GpuOcLogic.MemOffsetMin, GpuOcLogic.MemOffsetMax, 25);
            this.SldOcMem.ValueChanged += (s, e) => {
                if(this.NumOcMem.Value != this.SldOcMem.Value)
                    this.NumOcMem.Value = this.SldOcMem.Value;
            };
            this.NumOcMem.ValueChanged += (s, e) => {
                this.SldOcMem.SetValueSilent((int)this.NumOcMem.Value);
            };

            this.ChkOcCapEnable = MakeCheck("Max Core Clock Cap (MHz)", 14, 148, 196, false, true);
            this.SldOcCap = new ModernSlider {
                Location = new Point(214, 144),
                Size = new Size(510, 28),
                Minimum = GpuOcLogic.ClockCapMin,
                Maximum = GpuOcLogic.ClockCapMax,
                Value = 2600,
                SmallChange = 15,
                AccentColor = p.AccentAmber,
                Enabled = false
            };
            this.NumOcCap = MakeNumeric(736, 145, 114, GpuOcLogic.ClockCapMin, GpuOcLogic.ClockCapMax, 15);
            this.NumOcCap.Value = 2600;
            this.NumOcCap.Enabled = false;
            this.ChkOcCapEnable.CheckedChanged += (s, e) => {
                this.SldOcCap.Enabled = this.ChkOcCapEnable.Checked;
                this.NumOcCap.Enabled = this.ChkOcCapEnable.Checked;
            };
            this.SldOcCap.ValueChanged += (s, e) => {
                if(this.NumOcCap.Value != this.SldOcCap.Value)
                    this.NumOcCap.Value = this.SldOcCap.Value;
            };
            this.NumOcCap.ValueChanged += (s, e) => {
                this.SldOcCap.SetValueSilent((int)this.NumOcCap.Value);
            };

            var lblPres = MakeLabel("Presets:", 14, 200, 80, 20, 8.8F, FontStyle.Regular, true);
            this.BtnOcPresetStock = new PillButton {
                Text = "Stock (0 / 0)", Location = new Point(98, 194), Size = new Size(134, 32), CornerRadius = 8
            };
            this.BtnOcPresetStock.Click += (s, e) => SetOcInputs(0, 0, 0);

            this.BtnOcPresetDaily = new PillButton {
                Text = "Daily / Mining (+252 / +347)", Location = new Point(242, 194), Size = new Size(216, 32), CornerRadius = 8, AccentColor = p.AccentCyan
            };
            this.BtnOcPresetDaily.Click += (s, e) => SetOcInputs(252, 347, 0);

            this.BtnOcPresetMax = new PillButton {
                Text = "Max OC (+295 / +925)", Location = new Point(468, 194), Size = new Size(192, 32), CornerRadius = 8, AccentColor = p.AccentAmber
            };
            this.BtnOcPresetMax.Click += (s, e) => SetOcInputs(295, 925, 0);

            cardSliders.Controls.AddRange(new Control[] {
                lblCore, this.SldOcCore, this.NumOcCore,
                lblMem, this.SldOcMem, this.NumOcMem,
                this.ChkOcCapEnable, this.SldOcCap, this.NumOcCap,
                lblPres, this.BtnOcPresetStock, this.BtnOcPresetDaily, this.BtnOcPresetMax
            });

            var cardActions = CreateCard("Apply & Startup Crash-Guard", "", 0, 340, 868, 138);
            cardActions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.ChkOcStartup = MakeCheck("Apply saved GPU OC automatically at startup (90s crash-loop guard)", 14, 36, 620, Config.GpuOcApplyOnStartup);
            this.BtnOcApply = new PillButton {
                Text = "Apply OC Now", Location = new Point(14, 68), Size = new Size(158, 36),
                IsPrimarySolid = true, AccentColor = p.AccentBlue, CornerRadius = 8
            };
            this.BtnOcApply.Click += EventOcApplyClick;

            this.BtnOcSaveStartup = new PillButton {
                Text = "Save as Startup OC", Location = new Point(182, 68), Size = new Size(182, 36),
                IsPrimarySolid = true, AccentColor = p.AccentGreen, CornerRadius = 8
            };
            this.BtnOcSaveStartup.Click += EventOcSaveStartupClick;

            this.BtnOcReset = new PillButton {
                Text = "Reset Stock (0 / 0)", Location = new Point(374, 68), Size = new Size(164, 36),
                AccentColor = p.AccentRose, CornerRadius = 8
            };
            this.BtnOcReset.Click += EventOcResetClick;

            this.LblOcStatus = MakeLabel("Driver holds offsets in memory without MSI Afterburner running.", 14, 110, 840, 20, 8.4F, FontStyle.Regular, true);

            cardActions.Controls.AddRange(new Control[] {
                this.ChkOcStartup, this.BtnOcApply, this.BtnOcSaveStartup, this.BtnOcReset, this.LblOcStatus
            });

            this.PageGpuOc.Controls.AddRange(new Control[] { cardLive, cardSliders, cardActions });
        }

        private void SetOcInputs(int coreMHz, int memMHz, int capMHz) {
            var c = GpuOcLogic.Clamp(new GpuOcSettings(coreMHz, memMHz, capMHz));
            this.NumOcCore.Value = c.CoreOffsetMHz;
            this.NumOcMem.Value  = c.MemOffsetMHz;
            this.ChkOcCapEnable.Checked = c.MaxClockMHz > 0;
            if(c.MaxClockMHz > 0)
                this.NumOcCap.Value = c.MaxClockMHz;
        }
#endregion

#region Tab 3: Fans & Temps (Prog-First, No Auto Clutter)
        private void BuildFansPage(ThemePalette p) {
            this.PageFans = new Panel { Dock = DockStyle.Fill, BackColor = p.Canvas, Visible = false };

            // Left: Fan Monitoring + Prog-First Selector + Collapsible Override
            this.GrpFan = CreateCard("Fan Control", "Prog-first curve management (no Auto clutter)", 0, 0, 480, 478);
            this.GrpFan.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

            this.LblFan0Cap = MakeLabel("CPU FAN", 16, 42, 120, 18, 8F, FontStyle.Bold, true);
            this.LblFan1Cap = MakeLabel("GPU FAN", 252, 42, 120, 18, 8F, FontStyle.Bold, true);
            this.LblFanCountdown = MakeLabel("--\"", 396, 40, 68, 22, 9F, FontStyle.Bold, false);
            this.LblFanCountdown.ForeColor = p.AccentGreen;
            this.LblFanCountdown.TextAlign = ContentAlignment.MiddleRight;

            this.LblFan0Val = new Label {
                Font = this.FigureFont, Location = new Point(16, 62), Size = new Size(124, 30),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_VAL,
                BackColor = Color.Transparent, ForeColor = p.AccentCyan, TextAlign = ContentAlignment.MiddleLeft
            };
            this.LblFan0Rte = new Label {
                Font = HubTheme.MakeFont(11F, FontStyle.Bold), Location = new Point(146, 68), Size = new Size(70, 22),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_RTE,
                BackColor = Color.Transparent, ForeColor = p.Text, TextAlign = ContentAlignment.MiddleRight
            };
            this.LblFan1Val = new Label {
                Font = this.FigureFont, Location = new Point(252, 62), Size = new Size(124, 30),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_VAL,
                BackColor = Color.Transparent, ForeColor = p.AccentAmber, TextAlign = ContentAlignment.MiddleLeft
            };
            this.LblFan1Rte = new Label {
                Font = HubTheme.MakeFont(11F, FontStyle.Bold), Location = new Point(382, 68), Size = new Size(80, 22),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_RTE,
                BackColor = Color.Transparent, ForeColor = p.Text, TextAlign = ContentAlignment.MiddleRight
            };

            this.LblFanUnitVal = new Label { Text = "RPM", Visible = false };
            this.LblFanUnitRte = new Label { Text = "%", Visible = false };

            this.BarFan0Rte = new ModernProgressBar {
                Location = new Point(16, 98), Size = new Size(200, 10),
                GradientStart = p.AccentCyan, GradientEnd = p.AccentBlue
            };
            this.BarFan1Rte = new ModernProgressBar {
                Location = new Point(252, 98), Size = new Size(210, 10),
                GradientStart = p.AccentAmber, GradientEnd = p.AccentRose
            };

            var lblProgSec = MakeLabel("Active Fan Program (switches linked Power Plan automatically)", 16, 124, 446, 18, 8.5F, FontStyle.Bold, false);
            this.FlowFanProgs = new FlowLayoutPanel {
                Location = new Point(16, 148),
                Size = new Size(448, 84),
                BackColor = Color.Transparent,
                WrapContents = true,
                AutoScroll = true
            };

            this.BtnFanEditCurves = new PillButton {
                Text = "Edit Fan Curves...",
                Location = new Point(16, 240),
                Size = new Size(176, 34),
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

            // Collapsible Manual / BIOS Override section (collapsed by default — no Auto clutter!)
            this.BtnFanToggleManual = new PillButton {
                Text = "Manual / BIOS Override ▸",
                Location = new Point(204, 240),
                Size = new Size(260, 34),
                CornerRadius = 8
            };
            this.BtnFanToggleManual.Click += (s, e) => {
                this.ManualOverrideExpanded = !this.ManualOverrideExpanded;
                this.PnlFanManualOverride.Visible = this.ManualOverrideExpanded;
                this.BtnFanToggleManual.Text = this.ManualOverrideExpanded
                    ? "Manual / BIOS Override ▾"
                    : "Manual / BIOS Override ▸";
            };

            this.PnlFanManualOverride = new Panel {
                Location = new Point(14, 284),
                Size = new Size(452, 184),
                BackColor = Color.Transparent,
                Visible = false
            };

            this.RdoFanProg = new RadioButton { Location = new Point(4, 6), Size = new Size(68, 22), Name = Gui.T_RDO + Gui.G_FAN + "Prog", Text = "Prog", ForeColor = p.Text, BackColor = Color.Transparent };
            this.CmbFanProg = new ComboBox { Location = new Point(76, 5), Size = new Size(124, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = p.Surface, ForeColor = p.Text, Name = Gui.T_CMB + Gui.G_FAN + "Prog" };
            this.RdoFanAuto = new RadioButton { Location = new Point(214, 6), Size = new Size(64, 22), Name = "RdoFanAuto", Text = "Auto", ForeColor = p.Text, BackColor = Color.Transparent };
            this.CmbFanMode = new ComboBox { Location = new Point(280, 5), Size = new Size(166, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = p.Surface, ForeColor = p.Text, Name = Gui.T_CMB + Gui.G_FAN + "Mode" };

            this.RdoFanConst = new RadioButton { Location = new Point(4, 38), Size = new Size(92, 22), Name = Gui.T_RDO + Gui.G_FAN + "Const", Text = "Constant", ForeColor = p.Text, BackColor = Color.Transparent };
            this.RdoFanMax   = new RadioButton { Location = new Point(108, 38), Size = new Size(68, 22), Name = Gui.T_RDO + Gui.G_FAN + "Max", Text = "Max", ForeColor = p.Text, BackColor = Color.Transparent };
            this.RdoFanOff   = new RadioButton { Location = new Point(188, 38), Size = new Size(68, 22), Name = Gui.T_RDO + Gui.G_FAN + "Off", Text = "Off", ForeColor = p.Text, BackColor = Color.Transparent };

            var lblManCpu = MakeLabel("CPU Level", 4, 70, 74, 20, 8.2F, FontStyle.Regular, true);
            this.SldFan0Lvl = new ModernSlider {
                Location = new Point(82, 66), Size = new Size(364, 26),
                Minimum = Config.FanLevelMin, Maximum = Config.FanLevelMax, SmallChange = 1,
                AccentColor = p.AccentCyan, Enabled = false
            };
            var lblManGpu = MakeLabel("GPU Level", 4, 102, 74, 20, 8.2F, FontStyle.Regular, true);
            this.SldFan1Lvl = new ModernSlider {
                Location = new Point(82, 98), Size = new Size(364, 26),
                Minimum = Config.FanLevelMin, Maximum = Config.FanLevelMax, SmallChange = 1,
                AccentColor = p.AccentAmber, Enabled = false
            };

            this.BtnFanSet = new ButtonEx {
                Location = new Point(4, 136), Size = new Size(180, 34),
                FlatStyle = FlatStyle.Flat, BackColor = p.AccentBlue, ForeColor = Color.White,
                Font = HubTheme.MakeFont(9F, FontStyle.Bold),
                Name = Gui.T_BTN + Gui.G_FAN + "Set", Text = "Apply Override", Cursor = Cursors.Hand
            };
            this.BtnFanSet.FlatAppearance.BorderColor = p.AccentBlue;

            this.PnlFanManualOverride.Controls.AddRange(new Control[] {
                this.RdoFanProg, this.CmbFanProg, this.RdoFanAuto, this.CmbFanMode,
                this.RdoFanConst, this.RdoFanMax, this.RdoFanOff,
                lblManCpu, this.SldFan0Lvl, lblManGpu, this.SldFan1Lvl, this.BtnFanSet
            });

            this.CmbFanProg.SelectionChangeCommitted += EventFanProgramChanged;
            this.CmbFanMode.SelectionChangeCommitted += EventFanModeChanged;
            this.RdoFanAuto.CheckedChanged  += EventFanRdoChanged;
            this.RdoFanConst.CheckedChanged += EventFanRdoChanged;
            this.RdoFanOff.CheckedChanged   += EventFanRdoChanged;
            this.RdoFanMax.CheckedChanged   += EventFanRdoChanged;
            this.RdoFanProg.CheckedChanged  += EventFanRdoChanged;
            this.SldFan0Lvl.ValueChanged    += EventFanTrkChanged;
            this.SldFan1Lvl.ValueChanged    += EventFanTrkChanged;
            this.BtnFanSet.Click            += EventActionFanSet;

            this.GrpFan.Controls.AddRange(new Control[] {
                this.LblFan0Cap, this.LblFan1Cap, this.LblFanCountdown,
                this.LblFan0Val, this.LblFan0Rte, this.LblFan1Val, this.LblFan1Rte,
                this.BarFan0Rte, this.BarFan1Rte,
                lblProgSec, this.FlowFanProgs,
                this.BtnFanEditCurves, this.BtnFanToggleManual, this.PnlFanManualOverride
            });

            // Right: Temperature Sensors (sleek rounded tiles — no FixedSingle or strikethrough!)
            this.GrpTmp = CreateCard("Temperature Sensors", "Blue dot = active in curve", 492, 0, 376, 478);
            this.GrpTmp.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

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
                int col = i % 3;
                int row = i / 3;
                int tx = 14 + col * 118;
                int ty = 42 + row * 140;

                var tile = new RoundedCard {
                    Location = new Point(tx, ty),
                    Size = new Size(108, 126),
                    CornerRadius = 9,
                    UseSurfaceFill = true
                };
                this.TempTileCards.Add(tile);
                this.AllCards.Add(tile);

                caps[i].Location = new Point(6, 12);
                caps[i].Size = new Size(96, 22);
                caps[i].Name = Gui.T_LBL + Gui.G_TMP + i.ToString() + Gui.S_CAP;
                caps[i].BackColor = Color.Transparent;
                caps[i].ForeColor = p.TextMuted;
                caps[i].Font = HubTheme.MakeFont(8.5F, FontStyle.Bold);
                caps[i].TextAlign = ContentAlignment.MiddleCenter;

                vals[i].Location = new Point(6, 44);
                vals[i].Size = new Size(96, 62);
                vals[i].Name = Gui.T_LBL + Gui.G_TMP + i.ToString() + Gui.S_VAL;
                vals[i].Font = this.FigureFont;
                vals[i].BackColor = Color.Transparent;
                vals[i].ForeColor = p.Text;
                vals[i].TextAlign = ContentAlignment.MiddleCenter;

                tile.Controls.Add(caps[i]);
                tile.Controls.Add(vals[i]); // Strictly adjacent index inside tile
                this.GrpTmp.Controls.Add(tile);
            }

            this.PageFans.Controls.AddRange(new Control[] { this.GrpFan, this.GrpTmp });
        }
#endregion

#region Tab 4: Keyboard RGB (Per-Key Ambient / Audio / Hybrid)
        private void BuildRgbPage(ThemePalette p) {
            this.PageRgb = new Panel { Dock = DockStyle.Fill, BackColor = p.Canvas, Visible = false };

            this.GrpKbd = CreateCard("Keyboard RGB", "Detecting lighting controller...", 0, 0, 868, 224);
            this.GrpKbd.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.KbdPreview = new KeyboardPreviewControl {
                Location = new Point(14, 38),
                Size = new Size(840, 174),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            this.GrpKbd.Controls.Add(this.KbdPreview);

            // Preserved hidden GuiKbd backing fields (prevent null references if legacy path ever checks them)
            this.PicKbd = new PictureBox { Size = new Size(464, 175), Visible = false };
            this.ChkKbdBacklight = new CheckBox { Visible = false };

            // Bottom Left: Lighting Modes
            var cardMode = CreateCard("Lighting Mode", "", 0, 234, 428, 242);
            cardMode.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

            RgbMode[] modes = {
                RgbMode.Off, RgbMode.Static, RgbMode.Breathing,
                RgbMode.Ambient, RgbMode.Audio, RgbMode.Hybrid
            };
            string[] modeNames = {
                "Off", "Static Color", "Breathing",
                "Ambient Screen", "Audio Reactive", "Ambient + Audio"
            };
            for(int i = 0; i < modes.Length; i++) {
                int col = i % 3;
                int row = i / 3;
                var pill = new PillButton {
                    Text = modeNames[i],
                    Location = new Point(14 + col * 134, 42 + row * 48),
                    Size = new Size(128, 40),
                    CornerRadius = 8,
                    Tag = modes[i],
                    Font = HubTheme.MakeFont(8.5F, FontStyle.Bold)
                };
                pill.Click += EventRgbModeClick;
                this.RgbModePills.Add(pill);
                cardMode.Controls.Add(pill);
            }

            this.LblRgbCpuBadge = MakeLabel("Worker: Stopped (0% CPU)", 14, 148, 396, 22, 8.8F, FontStyle.Bold, false);
            var lblRgbDesc = MakeLabel(
                "Off & Static write once and terminate all threads/samplers (0% CPU).\r\nSaved automatically across restarts.",
                14, 176, 400, 48, 8.3F, FontStyle.Regular, true);
            cardMode.Controls.AddRange(new Control[] { this.LblRgbCpuBadge, lblRgbDesc });

            // Bottom Right: Audio Styles, Color & Sliders
            var cardOpt = CreateCard("Effect Tuning", "Instant live preview & save", 440, 234, 428, 242);
            cardOpt.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            this.LblRgbAudioCap = MakeLabel("Audio Reactive Style", 14, 38, 200, 18, 8.3F, FontStyle.Regular, true);
            RgbAudioStyle[] styles = { RgbAudioStyle.VuBar, RgbAudioStyle.BeatPulse, RgbAudioStyle.Spectrum };
            string[] styleNames = { "VU Bar", "Beat Pulse", "Spectrum" };
            for(int i = 0; i < styles.Length; i++) {
                var pill = new PillButton {
                    Text = styleNames[i],
                    Location = new Point(14 + i * 134, 58),
                    Size = new Size(126, 30),
                    CornerRadius = 7,
                    Tag = styles[i],
                    AccentColor = p.AccentCyan
                };
                pill.Click += EventRgbAudioStyleClick;
                this.RgbAudioPills.Add(pill);
                cardOpt.Controls.Add(pill);
            }

            this.LblRgbColorCap = MakeLabel("Static / Accent Color", 14, 96, 200, 18, 8.3F, FontStyle.Regular, true);
            string[] swatches = { "06B6D4", "3B82F6", "8B5CF6", "10B981", "F59E0B", "EF4444" };
            for(int i = 0; i < swatches.Length; i++) {
                RgbColor sc = RgbColor.ParseHexOrDefault(swatches[i], RgbColor.Black);
                var sw = new PillButton {
                    Text = "",
                    Location = new Point(14 + i * 44, 116),
                    Size = new Size(38, 26),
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
                Text = "Custom...",
                Location = new Point(284, 116),
                Size = new Size(128, 26),
                CornerRadius = 7
            };
            this.BtnRgbPickColor.Click += EventRgbCustomColorClick;

            var lblBri = MakeLabel("Brightness", 14, 152, 86, 20, 8.5F, FontStyle.Bold, false);
            this.SldRgbBright = new ModernSlider {
                Location = new Point(106, 148), Size = new Size(256, 26),
                Minimum = 10, Maximum = 100, SmallChange = 5, AccentColor = p.AccentBlue
            };
            this.SldRgbBright.Value = Math.Max(10, Math.Min(100, Config.KbdRgbBrightness));
            this.LblRgbBrightVal = MakeLabel(this.SldRgbBright.Value + "%", 366, 152, 46, 20, 8.5F, FontStyle.Bold, true);
            this.LblRgbBrightVal.TextAlign = ContentAlignment.MiddleRight;
            this.SldRgbBright.ValueChanged += EventRgbSliderChanged;

            var lblVib = MakeLabel("Vibrance", 14, 182, 86, 20, 8.5F, FontStyle.Bold, false);
            this.SldRgbVibrance = new ModernSlider {
                Location = new Point(106, 178), Size = new Size(256, 26),
                Minimum = 0, Maximum = 100, SmallChange = 5, AccentColor = p.AccentViolet
            };
            this.SldRgbVibrance.Value = Math.Max(0, Math.Min(100, Config.KbdRgbVibrance));
            this.LblRgbVibranceVal = MakeLabel(this.SldRgbVibrance.Value + "%", 366, 182, 46, 20, 8.5F, FontStyle.Bold, true);
            this.LblRgbVibranceVal.TextAlign = ContentAlignment.MiddleRight;
            this.SldRgbVibrance.ValueChanged += EventRgbSliderChanged;

            this.ChkRgbPauseSleep = MakeCheck("Pause & turn off LEDs when display sleeps", 14, 210, 396, Config.KbdRgbPauseOnDisplayOff);
            this.ChkRgbPauseSleep.Click += (s, e) => {
                Config.KbdRgbPauseOnDisplayOff = this.ChkRgbPauseSleep.Checked;
                Config.Save();
            };

            cardOpt.Controls.AddRange(new Control[] {
                this.LblRgbAudioCap, this.LblRgbColorCap, this.BtnRgbPickColor,
                lblBri, this.SldRgbBright, this.LblRgbBrightVal,
                lblVib, this.SldRgbVibrance, this.LblRgbVibranceVal,
                this.ChkRgbPauseSleep
            });

            this.PageRgb.Controls.AddRange(new Control[] { this.GrpKbd, cardMode, cardOpt });
        }
#endregion

#region Tab 5: Settings & Maintenance
        private void BuildSettingsPage(ThemePalette p) {
            this.PageSettings = new Panel { Dock = DockStyle.Fill, BackColor = p.Canvas, Visible = false };

            var cardTheme = CreateCard("Appearance & Theme", "Switches immediately across Light & Dark mode", 0, 0, 868, 92);
            cardTheme.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            ThemeModePreference[] prefs = {
                ThemeModePreference.System, ThemeModePreference.Light, ThemeModePreference.Dark
            };
            string[] prefNames = { "System (Follow Windows)", "Light Mode", "Dark Mode" };
            for(int i = 0; i < prefs.Length; i++) {
                var pill = new PillButton {
                    Text = prefNames[i],
                    Location = new Point(14 + i * 212, 42),
                    Size = new Size(200, 34),
                    CornerRadius = 8,
                    Tag = prefs[i]
                };
                pill.Click += (s, e) => {
                    HubTheme.SetModePreference((ThemeModePreference)((PillButton)s).Tag);
                };
                this.ThemePills.Add(pill);
                cardTheme.Controls.Add(pill);
            }

            var cardBeh = CreateCard("Behavior & Startup", "", 0, 102, 428, 374);
            cardBeh.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

            this.ChkSetCaffeine   = MakeCheck("Keep Screen & PC Awake (Caffeine)", 16, 44, 390, Os.IsCaffeineEnabled, true);
            this.ChkSetStayTop    = MakeCheck("Always stay on top of other windows", 16, 80, 390);
            this.ChkSetDynIcon    = MakeCheck("Dynamic temperature tray icon", 16, 116, 390);
            this.ChkSetDynBg      = MakeCheck("Dynamic tray icon background color", 16, 152, 390);
            this.ChkSetStartup    = MakeCheck("Start automatically with Windows", 16, 188, 390);
            this.ChkSetAutoConfig = MakeCheck("Apply default fan program & GPU OC on startup", 16, 224, 390);
            this.ChkSetFahrenheit = MakeCheck("Display temperatures in Fahrenheit (°F)", 16, 260, 390);

            this.ChkSetCaffeine.Click += (s, e) => {
                Os.SetCaffeine(this.ChkSetCaffeine.Checked);
                this.ChkSetCaffeine.Checked = Os.IsCaffeineEnabled;
                UpdateSysMsg("Keep Awake (Caffeine) " + (Os.IsCaffeineEnabled ? "enabled" : "disabled"));
            };
            this.ChkSetStayTop.Click += (s, e) => {
                Config.GuiStayOnTop = this.ChkSetStayTop.Checked;
                this.TopMost = Config.GuiStayOnTop;
                Config.Save();
            };
            this.ChkSetDynIcon.Click += (s, e) => {
                Config.GuiDynamicIcon = this.ChkSetDynIcon.Checked;
                Context.Icon.SetDynamic(Config.GuiDynamicIcon);
                Context.UpdateIconTick = 0;
                this.ChkSetDynBg.Enabled = Config.GuiDynamicIcon;
                Config.Save();
            };
            this.ChkSetDynBg.Click += (s, e) => {
                Config.GuiDynamicIconHasBackground = this.ChkSetDynBg.Checked;
                Context.Icon.SetDynamicBackground(Config.GuiDynamicIconHasBackground);
                Context.UpdateIconTick = 0;
                Config.Save();
            };
            this.ChkSetStartup.Click += (s, e) => {
                Hw.TaskSet(Config.TaskId.Gui, this.ChkSetStartup.Checked);
                this.ChkSetStartup.Checked = Hw.TaskGet(Config.TaskId.Gui);
            };
            this.ChkSetAutoConfig.Click += (s, e) => {
                Config.AutoConfig = this.ChkSetAutoConfig.Checked;
                Config.Save();
            };
            this.ChkSetFahrenheit.Click += (s, e) => {
                Config.TemperatureUseFahrenheit = this.ChkSetFahrenheit.Checked;
                Config.Save();
                UpdateTmp();
                UpdateHeaderBar();
            };

            cardBeh.Controls.AddRange(new Control[] {
                this.ChkSetCaffeine, this.ChkSetStayTop, this.ChkSetDynIcon, this.ChkSetDynBg,
                this.ChkSetStartup, this.ChkSetAutoConfig, this.ChkSetFahrenheit
            });

            var cardMaint = CreateCard("System Maintenance & Diagnostics", "", 440, 102, 428, 374);
            cardMaint.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            this.LblSetPlanCleanupInfo = MakeLabel(
                "Windows Power Plans: checking for duplicate clones...",
                16, 44, 396, 44, 8.8F, FontStyle.Regular, true);

            this.BtnSetCleanPlans = new PillButton {
                Text = "Clean Up Duplicate Windows Power Plans...",
                Location = new Point(16, 98),
                Size = new Size(396, 36),
                CornerRadius = 8,
                AccentColor = p.AccentAmber
            };
            this.BtnSetCleanPlans.Click += EventCleanPowerPlansClick;

            this.BtnSetCalibrate = new PillButton {
                Text = "Auto-Calibrate Fans Wizard...",
                Location = new Point(16, 152),
                Size = new Size(396, 36),
                CornerRadius = 8,
                AccentColor = p.AccentCyan
            };
            this.BtnSetCalibrate.Click += (s, e) => {
                using(var dlg = new GuiFormCalibration(Context.Op?.Platform?.Fans, Context.Op?.Program))
                    dlg.ShowDialog(this);
            };

            this.BtnSetCopyDiag = new PillButton {
                Text = "Copy Diagnostic & Watchdog Report",
                Location = new Point(16, 200),
                Size = new Size(396, 36),
                CornerRadius = 8
            };
            this.BtnSetCopyDiag.Click += EventActionCopyDiag;

            cardMaint.Controls.AddRange(new Control[] {
                this.LblSetPlanCleanupInfo, this.BtnSetCleanPlans, this.BtnSetCalibrate, this.BtnSetCopyDiag
            });

            this.PageSettings.Controls.AddRange(new Control[] { cardTheme, cardBeh, cardMaint });
        }
#endregion

    }

}
