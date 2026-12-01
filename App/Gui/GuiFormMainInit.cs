  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Dark-Mode Control Hub & Native GPU OC UI © 2026 AntoineSakkalis

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OmenMon.Hardware.Gpu;
using OmenMon.Library;

namespace OmenMon.AppGui {

    // The main GUI form — Dark-Mode 4-Tab PC Control Hub
    public partial class GuiFormMain : Form {

#region Dark Theme Palette
        internal static readonly Color ThemeCanvas      = Color.FromArgb(18, 22, 30);   // #12161E
        internal static readonly Color ThemeCard        = Color.FromArgb(26, 32, 44);   // #1A202C
        internal static readonly Color ThemeSurface     = Color.FromArgb(34, 41, 56);   // #222938
        internal static readonly Color ThemeHeaderBg    = Color.FromArgb(22, 27, 38);   // #161B26
        internal static readonly Color ThemeBorder      = Color.FromArgb(45, 55, 72);   // #2D3748
        internal static readonly Color ThemeText        = Color.FromArgb(241, 245, 249);// #F1F5F9
        internal static readonly Color ThemeMuted       = Color.FromArgb(148, 163, 184);// #94A3B8
        internal static readonly Color ThemeDim         = Color.FromArgb(100, 116, 139);// #64748B
        internal static readonly Color ThemeAccentBlue  = Color.FromArgb(59, 130, 246); // #3B82F6
        internal static readonly Color ThemeAccentCyan  = Color.FromArgb(6, 182, 212);  // #06B6D4
        internal static readonly Color ThemeAccentGreen = Color.FromArgb(16, 185, 129); // #10B981
        internal static readonly Color ThemeAccentAmber = Color.FromArgb(245, 158, 11); // #F59E0B
        internal static readonly Color ThemeAccentRose  = Color.FromArgb(239, 68, 68);  // #EF4444
#endregion

#region Existing Contract Fields (preserved for GuiKbd / UpdateAll / UpdateTmp)
        private ButtonEx BtnFanSet;
        private Button BtnKbdColorPresetDel;
        private Button BtnKbdColorPresetSet;
        private CheckBox ChkKbdBacklight;
        private ComboBox CmbFanMode;
        private ComboBox CmbFanProg;
        private ComboBox CmbKbdColorPreset;
        private Panel GrpFan;
        private Panel GrpKbd;
        private Panel GrpSys;
        private Panel GrpTmp;
        private Label LblFan0Cap;
        private Label LblFan0Rte;
        private Label LblFan0Val;
        private Label LblFan1Cap;
        private Label LblFan1Rte;
        private Label LblFan1Val;
        private Label LblFanCountdown;
        private Label LblFanUnitRte;
        private Label LblFanUnitVal;
        private Label LblTmp0Cap, LblTmp0Val;
        private Label LblTmp1Cap, LblTmp1Val;
        private Label LblTmp2Cap, LblTmp2Val;
        private Label LblTmp3Cap, LblTmp3Val;
        private Label LblTmp4Cap, LblTmp4Val;
        private Label LblTmp5Cap, LblTmp5Val;
        private Label LblTmp6Cap, LblTmp6Val;
        private Label LblTmp7Cap, LblTmp7Val;
        private Label LblTmp8Cap, LblTmp8Val;
        internal PictureBox PicKbd;
        private ProgressBarEx BarFan0Rte;
        private ProgressBarEx BarFan1Rte;
        private RadioButton RdoFanAuto;
        private RadioButton RdoFanConst;
        private RadioButton RdoFanMax;
        private RadioButton RdoFanOff;
        private RadioButton RdoFanProg;
        private RichTextBox RtfSysInfo;
        private TextBox TxtKbdColorVal;
        private ToolTip Tip;
        private TrackBar TrkFan0Lvl;
        private TrackBar TrkFan1Lvl;
#endregion

#region Control Hub Shell & Tab Fields
        private Panel PnlTopBar;
        private Label LblHeaderIdentity;
        private Label LblHeaderCpuPill;
        private Label LblHeaderGpuPill;
        private Label LblHeaderCdPill;
        private Button BtnHeaderCaffeine;
        private Button BtnHeaderDiag;

        private Panel PnlTabStrip;
        private Button BtnTabOverview;
        private Button BtnTabGpuOc;
        private Button BtnTabFans;
        private Button BtnTabKbdSet;
        private Panel PnlTabContent;

        private Panel PageOverview;
        private Panel PageGpuOc;
        private Panel PageFans;
        private Panel PageKbdSet;

        // Overview tab controls
        private FlowLayoutPanel FlowProfiles;
        private readonly List<Panel> ProfileCards = new List<Panel>();
        private ComboBox CmbOvPowerPlan;
        private Button BtnOvPowerPlanApply;
        private readonly List<Button> Pl1Buttons = new List<Button>();
        private Label LblOvCpuSummary;
        private Label LblOvGpuSummary;
        private readonly List<Button> NvpwrButtons = new List<Button>();
        private readonly List<Button> GpuPowerButtons = new List<Button>();
        private ComboBox CmbOvRefresh;
        private Button BtnOvDisplayOff;

        // GPU OC tab controls
        private Label LblOcBanner;
        private Label LblOcStatus;
        private TrackBar TrkOcCore;
        private NumericUpDown NumOcCore;
        private TrackBar TrkOcMem;
        private NumericUpDown NumOcMem;
        private CheckBox ChkOcCapEnable;
        private TrackBar TrkOcCap;
        private NumericUpDown NumOcCap;
        private CheckBox ChkOcStartup;
        private Button BtnOcPresetStock;
        private Button BtnOcPresetDaily;
        private Button BtnOcPresetMax;
        private Button BtnOcApply;
        private Button BtnOcSaveStartup;
        private Button BtnOcReset;

        // Fans tab extra controls
        private Button BtnFanEditCurves;

        // Keyboard & Settings tab controls
        private CheckBox ChkSetStayTop;
        private CheckBox ChkSetDynIcon;
        private CheckBox ChkSetDynBg;
        private CheckBox ChkSetStartup;
        private CheckBox ChkSetAutoConfig;
        private CheckBox ChkSetFahrenheit;
        private Button BtnSetCalibrate;
        private Button BtnSetCopyDiag;
#endregion

#region Initialization
        private void Initialize() {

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
                InitialDelay = 150,
                ReshowDelay = 50,
                AutoPopDelay = 6000
            };

            this.SuspendLayout();

            this.AutoScaleMode = AutoScaleMode.Font;
            this.BackColor = ThemeCanvas;
            this.ForeColor = ThemeText;
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.ClientSize = new Size(860, 560);
            this.MinimumSize = new Size(820, 520);
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Icon = OmenMon.Resources.IconTray;
            this.Name = Gui.T_FRM + "Main";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Text = "OmenMon Control Hub";
            this.DoubleBuffered = true;

            BuildTopBar();
            BuildTabStrip();

            this.PnlTabContent = new Panel {
                Dock = DockStyle.Fill,
                BackColor = ThemeCanvas,
                Padding = new Padding(12, 10, 12, 12)
            };

            BuildOverviewPage();
            BuildGpuOcPage();
            BuildFansPage();
            BuildKbdSetPage();

            this.PnlTabContent.Controls.Add(this.PageOverview);
            this.PnlTabContent.Controls.Add(this.PageGpuOc);
            this.PnlTabContent.Controls.Add(this.PageFans);
            this.PnlTabContent.Controls.Add(this.PageKbdSet);

            // Add in reverse Dock order (Fill first, then Top strips)
            this.Controls.Add(this.PnlTabContent);
            this.Controls.Add(this.PnlTabStrip);
            this.Controls.Add(this.PnlTopBar);

            SelectTab(0);
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private Panel CreateCard(string title, int x, int y, int w, int h) {
            var card = new Panel {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = ThemeCard,
                Padding = new Padding(12, 28, 12, 10)
            };
            card.Paint += (s, e) => {
                using(var pen = new Pen(ThemeBorder, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            if(!string.IsNullOrEmpty(title)) {
                var hdr = new Label {
                    Text = title.ToUpperInvariant(),
                    Location = new Point(12, 8),
                    AutoSize = true,
                    ForeColor = ThemeMuted,
                    Font = new Font("Segoe UI", 8F, FontStyle.Bold)
                };
                card.Controls.Add(hdr);
            }
            return card;
        }

        private Button CreateDarkButton(string text, int x, int y, int w, int h, Color bg, Color border) {
            var btn = new Button {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            btn.FlatAppearance.BorderColor = border;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(bg, 0.12f);
            return btn;
        }

        private void BuildTopBar() {
            this.PnlTopBar = new Panel {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = ThemeHeaderBg,
                Padding = new Padding(12, 8, 12, 8)
            };
            this.PnlTopBar.Paint += (s, e) => {
                using(var pen = new Pen(ThemeBorder, 1))
                    e.Graphics.DrawLine(pen, 0, this.PnlTopBar.Height - 1, this.PnlTopBar.Width, this.PnlTopBar.Height - 1);
            };

            var lblBrand = new Label {
                Text = "OMENMON HUB",
                Location = new Point(14, 7),
                AutoSize = true,
                ForeColor = ThemeAccentCyan,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold)
            };
            this.LblHeaderIdentity = new Label {
                Text = "HP OMEN • Detecting hardware...",
                Location = new Point(14, 29),
                Size = new Size(310, 18),
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8F)
            };

            this.LblHeaderCpuPill = MakeTelemetryPill(330, 11, 140, "CPU --°C • -- RPM");
            this.LblHeaderGpuPill = MakeTelemetryPill(478, 11, 175, "GPU --°C • -- W • -- MHz");
            this.LblHeaderCdPill  = MakeTelemetryPill(661, 11, 52,  "--\"");
            this.LblHeaderCdPill.TextAlign = ContentAlignment.MiddleCenter;

            this.BtnHeaderCaffeine = CreateDarkButton("Awake: OFF", 720, 11, 78, 32, ThemeSurface, ThemeBorder);
            this.BtnHeaderCaffeine.Font = new Font("Segoe UI", 8F, FontStyle.Bold);
            this.BtnHeaderCaffeine.Click += (s, e) => {
                Os.SetCaffeine(!Os.IsCaffeineEnabled);
                UpdateHeaderBar();
                UpdateSysMsg("Keep Awake " + (Os.IsCaffeineEnabled ? "enabled" : "disabled"));
            };

            this.BtnHeaderDiag = CreateDarkButton("Diag", 804, 11, 44, 32, ThemeSurface, ThemeBorder);
            this.BtnHeaderDiag.Font = new Font("Segoe UI", 8F, FontStyle.Bold);
            this.BtnHeaderDiag.Click += EventActionCopyDiag;
            this.Tip.SetToolTip(this.BtnHeaderDiag, "Copy full Diagnostic & Fan-Drop Watchdog report to clipboard");

            this.PnlTopBar.Controls.AddRange(new Control[] {
                lblBrand, this.LblHeaderIdentity,
                this.LblHeaderCpuPill, this.LblHeaderGpuPill, this.LblHeaderCdPill,
                this.BtnHeaderCaffeine, this.BtnHeaderDiag
            });
        }

        private Label MakeTelemetryPill(int x, int y, int w, string text) {
            return new Label {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 32),
                BackColor = ThemeSurface,
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private void BuildTabStrip() {
            this.PnlTabStrip = new Panel {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = ThemeHeaderBg,
                Padding = new Padding(12, 4, 12, 0)
            };
            this.PnlTabStrip.Paint += (s, e) => {
                using(var pen = new Pen(ThemeBorder, 1))
                    e.Graphics.DrawLine(pen, 0, this.PnlTabStrip.Height - 1, this.PnlTabStrip.Width, this.PnlTabStrip.Height - 1);
            };

            this.BtnTabOverview = MakeTabButton("Overview & Profiles", 12, 156, 0);
            this.BtnTabGpuOc    = MakeTabButton("GPU OC", 174, 110, 1);
            this.BtnTabFans     = MakeTabButton("Fans & Temps", 290, 130, 2);
            this.BtnTabKbdSet   = MakeTabButton("Keyboard & Settings", 426, 160, 3);

            this.PnlTabStrip.Controls.AddRange(new Control[] {
                this.BtnTabOverview, this.BtnTabGpuOc, this.BtnTabFans, this.BtnTabKbdSet
            });
        }

        private Button MakeTabButton(string text, int x, int w, int index) {
            var btn = new Button {
                Text = text,
                Location = new Point(x, 4),
                Size = new Size(w, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeSurface,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Tag = index
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (s, e) => SelectTab((int) ((Button) s).Tag);
            return btn;
        }

        private void SelectTab(int index) {
            this.PageOverview.Visible = (index == 0);
            this.PageGpuOc.Visible    = (index == 1);
            this.PageFans.Visible     = (index == 2);
            this.PageKbdSet.Visible   = (index == 3);

            Button[] tabs = { this.BtnTabOverview, this.BtnTabGpuOc, this.BtnTabFans, this.BtnTabKbdSet };
            for(int i = 0; i < tabs.Length; i++) {
                bool sel = (i == index);
                tabs[i].BackColor = sel ? ThemeAccentBlue : ThemeSurface;
                tabs[i].ForeColor = sel ? Color.White : ThemeMuted;
            }
        }
#endregion

#region Page 1: Overview & Profiles
        private void BuildOverviewPage() {
            this.PageOverview = new Panel { Dock = DockStyle.Fill, BackColor = ThemeCanvas };

            var cardProfiles = CreateCard("1-Click System Profiles (Live Switch — Zero Restart, Zero Fan Drop)", 0, 0, 832, 178);
            cardProfiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            this.FlowProfiles = new FlowLayoutPanel {
                Location = new Point(10, 28),
                Size = new Size(810, 142),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                AutoScroll = true,
                WrapContents = true
            };
            cardProfiles.Controls.Add(this.FlowProfiles);

            // Left card: CPU & Windows Power Plan
            var cardCpu = CreateCard("CPU & Windows Power Plan", 0, 186, 410, 176);
            cardCpu.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            this.LblOvCpuSummary = new Label {
                Text = "CPU --°C • Fan -- RPM",
                Location = new Point(12, 30),
                Size = new Size(384, 20),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };

            var lblPlCap = new Label {
                Text = "CPU Power Limit (PL1):",
                Location = new Point(12, 58),
                AutoSize = true,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };
            int[] plPresets = { 45, 65, 90, 120, 150 };
            for(int i = 0; i < plPresets.Length; i++) {
                int w = plPresets[i];
                var b = CreateDarkButton(w + "W", 12 + i * 76, 80, 70, 28, ThemeSurface, ThemeBorder);
                b.Tag = w;
                b.Click += EventOvCpuPl1Click;
                this.Pl1Buttons.Add(b);
                cardCpu.Controls.Add(b);
            }

            var lblPlanCap = new Label {
                Text = "Windows Power Plan:",
                Location = new Point(12, 118),
                AutoSize = true,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };
            this.CmbOvPowerPlan = new ComboBox {
                Location = new Point(12, 138),
                Size = new Size(304, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = ThemeSurface,
                ForeColor = ThemeText,
                FlatStyle = FlatStyle.Flat
            };
            this.BtnOvPowerPlanApply = CreateDarkButton("Apply", 324, 137, 72, 26, ThemeAccentBlue, ThemeAccentBlue);
            this.BtnOvPowerPlanApply.Click += EventOvPowerPlanApply;

            cardCpu.Controls.AddRange(new Control[] {
                this.LblOvCpuSummary, lblPlCap, lblPlanCap, this.CmbOvPowerPlan, this.BtnOvPowerPlanApply
            });

            // Right card: GPU, Nvpwr TDP & Display
            var cardGpu = CreateCard("GPU, TDP & Display", 420, 186, 412, 176);
            cardGpu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.LblOvGpuSummary = new Label {
                Text = "GPU --°C • -- W • -- MHz",
                Location = new Point(12, 30),
                Size = new Size(388, 20),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };

            var lblGpuPwrCap = new Label {
                Text = "BIOS GPU Power:",
                Location = new Point(12, 58),
                AutoSize = true,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };
            string[] gpNames = { "Minimum", "Medium", "Maximum" };
            for(int i = 0; i < gpNames.Length; i++) {
                string lvl = gpNames[i];
                var b = CreateDarkButton(lvl == "Minimum" ? "Min" : lvl == "Medium" ? "Med" : "Max",
                    12 + i * 62, 78, 56, 26, ThemeSurface, ThemeBorder);
                b.Tag = lvl;
                b.Click += EventOvGpuPowerClick;
                this.GpuPowerButtons.Add(b);
                cardGpu.Controls.Add(b);
            }

            var lblNvpCap = new Label {
                Text = "Nvpwr TDP:",
                Location = new Point(208, 58),
                AutoSize = true,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };
            int[] nvpTargets = { 175, 200, 225 };
            for(int i = 0; i < nvpTargets.Length; i++) {
                int w = nvpTargets[i];
                var b = CreateDarkButton(w == 175 ? "175W" : w + "W", 208 + i * 64, 78, 58, 26, ThemeSurface, ThemeBorder);
                b.Tag = w;
                b.Click += EventOvNvpwrClick;
                this.NvpwrButtons.Add(b);
                cardGpu.Controls.Add(b);
            }

            var lblRefCap = new Label {
                Text = "Refresh Rate:",
                Location = new Point(12, 118),
                AutoSize = true,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };
            this.CmbOvRefresh = new ComboBox {
                Location = new Point(12, 138),
                Size = new Size(140, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = ThemeSurface,
                ForeColor = ThemeText,
                FlatStyle = FlatStyle.Flat
            };
            this.CmbOvRefresh.SelectionChangeCommitted += EventOvRefreshChanged;

            var btnToOc = CreateDarkButton("GPU OC Tab...", 164, 137, 114, 26, ThemeSurface, ThemeAccentCyan);
            btnToOc.Click += (s, e) => SelectTab(1);

            this.BtnOvDisplayOff = CreateDarkButton("Display Off", 286, 137, 112, 26, ThemeSurface, ThemeBorder);
            this.BtnOvDisplayOff.Click += (s, e) => Os.SetDisplayOff();

            cardGpu.Controls.AddRange(new Control[] {
                this.LblOvGpuSummary, lblGpuPwrCap, lblNvpCap, lblRefCap,
                this.CmbOvRefresh, btnToOc, this.BtnOvDisplayOff
            });

            // Bottom System Status Log footer (replaces old GrpSys / RtfSysInfo cleanly)
            this.GrpSys = CreateCard("System Status & Live Log", 0, 370, 832, 82);
            this.GrpSys.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            this.RtfSysInfo = new RichTextBox {
                Location = new Point(12, 26),
                Size = new Size(808, 48),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = ThemeCard,
                ForeColor = ThemeText,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                TabStop = false
            };
            this.GrpSys.Controls.Add(this.RtfSysInfo);

            this.PageOverview.Controls.AddRange(new Control[] { cardProfiles, cardCpu, cardGpu, this.GrpSys });
        }
#endregion

#region Page 2: GPU OC (Native NVAPI / NVML — Afterburner Replacement)
        private void BuildGpuOcPage() {
            this.PageGpuOc = new Panel { Dock = DockStyle.Fill, BackColor = ThemeCanvas, Visible = false };

            var cardLive = CreateCard("Live NVIDIA GPU Telemetry", 0, 0, 832, 68);
            cardLive.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            this.LblOcBanner = new Label {
                Text = "Detecting NVIDIA GPU via NVAPI/NVML...",
                Location = new Point(14, 28),
                Size = new Size(804, 26),
                ForeColor = ThemeAccentCyan,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold)
            };
            cardLive.Controls.Add(this.LblOcBanner);

            var cardSliders = CreateCard("Clocks & Voltage-Frequency Offsets (Native NVAPI — No Afterburner Required)", 0, 76, 832, 236);
            cardSliders.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            // Core Offset row
            var lblCore = new Label {
                Text = "Core Clock Offset (MHz)",
                Location = new Point(14, 34),
                Size = new Size(190, 22),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            this.TrkOcCore = new TrackBar {
                Location = new Point(210, 28),
                Size = new Size(490, 42),
                Minimum = GpuOcLogic.CoreOffsetMin,
                Maximum = GpuOcLogic.CoreOffsetMax,
                TickFrequency = 50,
                SmallChange = 5,
                LargeChange = 25,
                BackColor = ThemeCard
            };
            this.NumOcCore = new NumericUpDown {
                Location = new Point(712, 32),
                Size = new Size(102, 26),
                Minimum = GpuOcLogic.CoreOffsetMin,
                Maximum = GpuOcLogic.CoreOffsetMax,
                Increment = 5,
                BackColor = ThemeSurface,
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Right
            };
            this.TrkOcCore.ValueChanged += (s, e) => {
                if(this.NumOcCore.Value != this.TrkOcCore.Value)
                    this.NumOcCore.Value = this.TrkOcCore.Value;
            };
            this.NumOcCore.ValueChanged += (s, e) => {
                if(this.TrkOcCore.Value != (int) this.NumOcCore.Value)
                    this.TrkOcCore.Value = (int) this.NumOcCore.Value;
            };

            // Memory Offset row
            var lblMem = new Label {
                Text = "Memory Clock Offset (MHz)",
                Location = new Point(14, 92),
                Size = new Size(190, 22),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            this.TrkOcMem = new TrackBar {
                Location = new Point(210, 86),
                Size = new Size(490, 42),
                Minimum = GpuOcLogic.MemOffsetMin,
                Maximum = GpuOcLogic.MemOffsetMax,
                TickFrequency = 100,
                SmallChange = 25,
                LargeChange = 100,
                BackColor = ThemeCard
            };
            this.NumOcMem = new NumericUpDown {
                Location = new Point(712, 90),
                Size = new Size(102, 26),
                Minimum = GpuOcLogic.MemOffsetMin,
                Maximum = GpuOcLogic.MemOffsetMax,
                Increment = 25,
                BackColor = ThemeSurface,
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Right
            };
            this.TrkOcMem.ValueChanged += (s, e) => {
                if(this.NumOcMem.Value != this.TrkOcMem.Value)
                    this.NumOcMem.Value = this.TrkOcMem.Value;
            };
            this.NumOcMem.ValueChanged += (s, e) => {
                if(this.TrkOcMem.Value != (int) this.NumOcMem.Value)
                    this.TrkOcMem.Value = (int) this.NumOcMem.Value;
            };

            // Core Clock Cap row
            this.ChkOcCapEnable = new CheckBox {
                Text = "Max Core Clock Cap (MHz)",
                Location = new Point(14, 150),
                Size = new Size(192, 24),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            this.TrkOcCap = new TrackBar {
                Location = new Point(210, 144),
                Size = new Size(490, 42),
                Minimum = GpuOcLogic.ClockCapMin,
                Maximum = GpuOcLogic.ClockCapMax,
                Value = 2600,
                TickFrequency = 150,
                SmallChange = 15,
                LargeChange = 75,
                BackColor = ThemeCard,
                Enabled = false
            };
            this.NumOcCap = new NumericUpDown {
                Location = new Point(712, 148),
                Size = new Size(102, 26),
                Minimum = GpuOcLogic.ClockCapMin,
                Maximum = GpuOcLogic.ClockCapMax,
                Value = 2600,
                Increment = 15,
                BackColor = ThemeSurface,
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Right,
                Enabled = false
            };
            this.ChkOcCapEnable.CheckedChanged += (s, e) => {
                this.TrkOcCap.Enabled = this.ChkOcCapEnable.Checked;
                this.NumOcCap.Enabled = this.ChkOcCapEnable.Checked;
            };
            this.TrkOcCap.ValueChanged += (s, e) => {
                if(this.NumOcCap.Value != this.TrkOcCap.Value)
                    this.NumOcCap.Value = this.TrkOcCap.Value;
            };
            this.NumOcCap.ValueChanged += (s, e) => {
                if(this.TrkOcCap.Value != (int) this.NumOcCap.Value)
                    this.TrkOcCap.Value = (int) this.NumOcCap.Value;
            };

            // Quick presets inside slider card
            var lblPres = new Label {
                Text = "Quick Presets:",
                Location = new Point(14, 200),
                AutoSize = true,
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };
            this.BtnOcPresetStock = CreateDarkButton("Stock (0 / 0)", 114, 194, 130, 28, ThemeSurface, ThemeBorder);
            this.BtnOcPresetStock.Click += (s, e) => SetOcInputs(0, 0, 0);

            this.BtnOcPresetDaily = CreateDarkButton("Daily / Mining (+252 / +347)", 252, 194, 220, 28, ThemeSurface, ThemeAccentCyan);
            this.BtnOcPresetDaily.Click += (s, e) => SetOcInputs(252, 347, 0);

            this.BtnOcPresetMax = CreateDarkButton("Max OC (+295 / +925)", 480, 194, 190, 28, ThemeSurface, ThemeAccentAmber);
            this.BtnOcPresetMax.Click += (s, e) => SetOcInputs(295, 925, 0);

            cardSliders.Controls.AddRange(new Control[] {
                lblCore, this.TrkOcCore, this.NumOcCore,
                lblMem, this.TrkOcMem, this.NumOcMem,
                this.ChkOcCapEnable, this.TrkOcCap, this.NumOcCap,
                lblPres, this.BtnOcPresetStock, this.BtnOcPresetDaily, this.BtnOcPresetMax
            });

            var cardActions = CreateCard("Apply & Startup Crash-Guard", 0, 320, 832, 132);
            cardActions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.ChkOcStartup = new CheckBox {
                Text = "Apply saved GPU OC automatically on startup (with 90s crash-loop guard)",
                Location = new Point(14, 30),
                Size = new Size(560, 24),
                ForeColor = ThemeText,
                Checked = Config.GpuOcApplyOnStartup
            };
            this.BtnOcApply = CreateDarkButton("Apply OC Now", 14, 62, 160, 34, ThemeAccentBlue, ThemeAccentBlue);
            this.BtnOcApply.Click += EventOcApplyClick;

            this.BtnOcSaveStartup = CreateDarkButton("Save as Startup OC", 184, 62, 180, 34, ThemeAccentGreen, ThemeAccentGreen);
            this.BtnOcSaveStartup.Click += EventOcSaveStartupClick;

            this.BtnOcReset = CreateDarkButton("Reset Stock (0 / 0)", 374, 62, 170, 34, ThemeSurface, ThemeAccentRose);
            this.BtnOcReset.Click += EventOcResetClick;

            this.LblOcStatus = new Label {
                Text = "Note: NVIDIA holds offsets in driver memory without MSI Afterburner running. Values persist until reset or reboot.",
                Location = new Point(14, 104),
                Size = new Size(804, 20),
                ForeColor = ThemeMuted,
                Font = new Font("Segoe UI", 8.5F)
            };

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

#region Page 3: Fans & Temps
        private void BuildFansPage() {
            this.PageFans = new Panel { Dock = DockStyle.Fill, BackColor = ThemeCanvas, Visible = false };

            // Left: Fan Monitor & Controls card (preserving exact GrpFan control contract)
            this.GrpFan = CreateCard("Fan Monitoring & Control", 0, 0, 468, 452);
            this.GrpFan.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

            this.LblFan0Cap = new Label {
                Location = new Point(10, 30), Size = new Size(44, 18),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_CAP,
                Text = "CPU", ForeColor = ThemeMuted, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };
            this.LblFan1Cap = new Label {
                Location = new Point(414, 30), Size = new Size(44, 18),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_CAP,
                Text = "GPU", ForeColor = ThemeMuted, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };

            this.LblFan0Val = new Label {
                Font = this.FigureFont, Location = new Point(62, 28), Size = new Size(124, 32),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_VAL,
                ForeColor = ThemeAccentCyan, TextAlign = ContentAlignment.MiddleCenter
            };
            this.LblFanUnitVal = new Label {
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Location = new Point(196, 32), Size = new Size(76, 24),
                Name = Gui.T_LBL + Gui.G_FAN + Gui.X_UNIT + Gui.S_VAL,
                Text = "RPM", ForeColor = ThemeMuted, TextAlign = ContentAlignment.MiddleCenter
            };
            this.LblFan1Val = new Label {
                Font = this.FigureFont, Location = new Point(282, 28), Size = new Size(124, 32),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_VAL,
                ForeColor = ThemeAccentAmber, TextAlign = ContentAlignment.MiddleCenter
            };

            this.LblFan0Rte = new Label {
                Font = this.FigureFont, Location = new Point(62, 62), Size = new Size(124, 28),
                Name = Gui.T_LBL + Gui.G_FAN + "0" + Gui.S_RTE,
                ForeColor = ThemeText, TextAlign = ContentAlignment.MiddleCenter
            };
            this.LblFanUnitRte = new Label {
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Location = new Point(196, 66), Size = new Size(76, 22),
                Name = Gui.T_LBL + Gui.G_FAN + Gui.X_UNIT + Gui.S_RTE,
                Text = "%", ForeColor = ThemeMuted, TextAlign = ContentAlignment.MiddleCenter
            };
            this.LblFan1Rte = new Label {
                Font = this.FigureFont, Location = new Point(282, 62), Size = new Size(124, 28),
                Name = Gui.T_LBL + Gui.G_FAN + "1" + Gui.S_RTE,
                ForeColor = ThemeText, TextAlign = ContentAlignment.MiddleCenter
            };

            this.BarFan0Rte = new ProgressBarEx {
                BackColor = Color.FromArgb(Config.GuiColorCoolLite),
                ForeColor = Color.FromArgb(Config.GuiColorWarmLite),
                LinearGradientMode = LinearGradientMode.ForwardDiagonal,
                Location = new Point(66, 98), Size = new Size(336, 12),
                Name = Gui.T_BAR + Gui.G_FAN + "0" + Gui.S_RTE,
                Style = ProgressBarStyle.Continuous
            };
            this.BarFan1Rte = new ProgressBarEx {
                BackColor = Color.FromArgb(Config.GuiColorCoolDark),
                ForeColor = Color.FromArgb(Config.GuiColorWarmDark),
                LinearGradientMode = LinearGradientMode.ForwardDiagonal,
                Location = new Point(66, 116), Size = new Size(336, 12),
                Name = Gui.T_BAR + Gui.G_FAN + "1" + Gui.S_RTE,
                RightToLeft = RightToLeft.Yes, RightToLeftLayout = true,
                Style = ProgressBarStyle.Continuous
            };

            this.TrkFan0Lvl = new TrackBar {
                AutoSize = false, Cursor = Cursors.SizeNS, Location = new Point(12, 52), Size = new Size(40, 280),
                Minimum = Config.FanLevelMin, Maximum = Config.FanLevelMax, Orientation = Orientation.Vertical,
                TickFrequency = 5, BackColor = ThemeCard, Name = Gui.T_TRK + Gui.G_FAN + "0" + Gui.S_LVL
            };
            this.TrkFan1Lvl = new TrackBar {
                AutoSize = false, Cursor = Cursors.SizeNS, Location = new Point(416, 52), Size = new Size(40, 280),
                Minimum = Config.FanLevelMin, Maximum = Config.FanLevelMax, Orientation = Orientation.Vertical,
                TickFrequency = 5, TickStyle = TickStyle.TopLeft, BackColor = ThemeCard, Name = Gui.T_TRK + Gui.G_FAN + "1" + Gui.S_LVL
            };

            this.LblFanCountdown = new Label {
                Font = this.FigureFont, Location = new Point(306, 134), Size = new Size(96, 30),
                Name = Gui.T_LBL + Gui.G_FAN + "Countdown",
                ForeColor = ThemeAccentGreen, TextAlign = ContentAlignment.MiddleRight
            };

            this.RdoFanProg = new RadioButton {
                Location = new Point(66, 146), Size = new Size(76, 24),
                Name = Gui.T_RDO + Gui.G_FAN + "Prog", Text = "Prog", ForeColor = ThemeText
            };
            this.CmbFanProg = new ComboBox {
                Location = new Point(146, 145), Size = new Size(150, 24),
                DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemeSurface, ForeColor = ThemeText,
                Name = Gui.T_CMB + Gui.G_FAN + "Prog"
            };

            this.RdoFanAuto = new RadioButton {
                Location = new Point(66, 184), Size = new Size(76, 24),
                Name = "RdoFanAuto", Text = "Auto", ForeColor = ThemeText
            };
            this.CmbFanMode = new ComboBox {
                Location = new Point(146, 183), Size = new Size(256, 24),
                DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemeSurface, ForeColor = ThemeText,
                Name = Gui.T_CMB + Gui.G_FAN + "Mode"
            };

            this.RdoFanMax = new RadioButton {
                Location = new Point(66, 224), Size = new Size(72, 24),
                Name = Gui.T_RDO + Gui.G_FAN + "Max", Text = "Max", ForeColor = ThemeText
            };
            this.RdoFanConst = new RadioButton {
                Location = new Point(146, 224), Size = new Size(94, 24),
                Name = Gui.T_RDO + Gui.G_FAN + "Const", Text = "Const", ForeColor = ThemeText
            };
            this.RdoFanOff = new RadioButton {
                Location = new Point(250, 224), Size = new Size(72, 24),
                Name = Gui.T_RDO + Gui.G_FAN + "Off", Text = "Off", ForeColor = ThemeText
            };

            this.BtnFanSet = new ButtonEx {
                Location = new Point(66, 268), Size = new Size(162, 34),
                FlatStyle = FlatStyle.Flat, BackColor = ThemeAccentBlue, ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Name = Gui.T_BTN + Gui.G_FAN + "Set", Text = "Apply Fan Mode", Cursor = Cursors.Hand
            };
            this.BtnFanSet.FlatAppearance.BorderColor = ThemeAccentBlue;

            this.BtnFanEditCurves = CreateDarkButton("Edit Fan Curves...", 238, 268, 164, 34, ThemeSurface, ThemeAccentCyan);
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

            this.GrpFan.Controls.AddRange(new Control[] {
                this.LblFan0Cap, this.LblFan1Cap,
                this.LblFan0Val, this.LblFanUnitVal, this.LblFan1Val,
                this.LblFan0Rte, this.LblFanUnitRte, this.LblFan1Rte,
                this.BarFan0Rte, this.BarFan1Rte,
                this.TrkFan0Lvl, this.TrkFan1Lvl, this.LblFanCountdown,
                this.RdoFanProg, this.CmbFanProg,
                this.RdoFanAuto, this.CmbFanMode,
                this.RdoFanMax, this.RdoFanConst, this.RdoFanOff,
                this.BtnFanSet, this.BtnFanEditCurves
            });

            // Events for Fan group
            this.CmbFanProg.SelectionChangeCommitted += EventFanProgramChanged;
            this.CmbFanMode.SelectionChangeCommitted += EventFanModeChanged;
            this.RdoFanAuto.CheckedChanged += EventFanRdoChanged;
            this.RdoFanConst.CheckedChanged += EventFanRdoChanged;
            this.RdoFanOff.CheckedChanged += EventFanRdoChanged;
            this.RdoFanMax.CheckedChanged += EventFanRdoChanged;
            this.RdoFanProg.CheckedChanged += EventFanRdoChanged;
            this.TrkFan0Lvl.ValueChanged += EventFanTrkChanged;
            this.TrkFan1Lvl.ValueChanged += EventFanTrkChanged;
            this.BtnFanSet.Click += EventActionFanSet;

            // Right: Temperature Sensors card (preserves LblTmp{i}Cap -> LblTmp{i}Val consecutive order in GrpTmp)
            this.GrpTmp = CreateCard("Temperature Sensors (Strikethrough = Use=false / Ignored by Curves)", 478, 0, 354, 452);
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
                int tx = 14 + col * 112;
                int ty = 38 + row * 124;

                caps[i].Location = new Point(tx, ty);
                caps[i].Size = new Size(102, 22);
                caps[i].Name = Gui.T_LBL + Gui.G_TMP + i.ToString() + Gui.S_CAP;
                caps[i].ForeColor = ThemeMuted;
                caps[i].Font = new Font("Segoe UI", 9F, FontStyle.Bold);
                caps[i].TextAlign = ContentAlignment.MiddleCenter;

                vals[i].Location = new Point(tx, ty + 26);
                vals[i].Size = new Size(102, 62);
                vals[i].Name = Gui.T_LBL + Gui.G_TMP + i.ToString() + Gui.S_VAL;
                vals[i].Font = this.FigureFont;
                vals[i].ForeColor = ThemeText;
                vals[i].BackColor = ThemeSurface;
                vals[i].BorderStyle = BorderStyle.FixedSingle;
                vals[i].TextAlign = ContentAlignment.MiddleCenter;

                this.GrpTmp.Controls.Add(caps[i]);
                this.GrpTmp.Controls.Add(vals[i]); // Strictly right after cap so UpdateTmpItem IndexOf+1 works!
            }

            this.PageFans.Controls.AddRange(new Control[] { this.GrpFan, this.GrpTmp });
        }
#endregion

#region Page 4: Keyboard & Settings
        private void BuildKbdSetPage() {
            this.PageKbdSet = new Panel { Dock = DockStyle.Fill, BackColor = ThemeCanvas, Visible = false };

            // Left: 4-Zone Keyboard Backlight card (exact GuiKbd field names preserved)
            this.GrpKbd = CreateCard("Keyboard Backlight & 4-Zone RGB", 0, 0, 492, 452);
            this.GrpKbd.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

            this.ChkKbdBacklight = new CheckBox {
                Location = new Point(14, 34), Size = new Size(22, 22),
                Name = Gui.T_CHK + Gui.G_KBD + "Backlight"
            };
            this.CmbKbdColorPreset = new ComboBox {
                Location = new Point(42, 33), Size = new Size(190, 24),
                DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemeSurface, ForeColor = ThemeText,
                Name = Gui.T_CMB + Gui.G_KBD + "ColorPreset"
            };
            this.TxtKbdColorVal = new TextBox {
                Location = new Point(238, 33), Size = new Size(176, 24),
                BackColor = ThemeSurface, ForeColor = ThemeText, BorderStyle = BorderStyle.FixedSingle,
                Name = Gui.T_TXT + Gui.G_KBD + "ColorVal"
            };
            this.BtnKbdColorPresetDel = CreateDarkButton("X", 420, 32, 26, 25, ThemeSurface, ThemeBorder);
            this.BtnKbdColorPresetDel.Name = Gui.T_BTN + Gui.G_KBD + "ColorPresetDel";
            this.BtnKbdColorPresetSet = CreateDarkButton("Save", 450, 32, 30, 25, ThemeAccentBlue, ThemeAccentBlue);
            this.BtnKbdColorPresetSet.Name = Gui.T_BTN + Gui.G_KBD + "ColorPresetSet";
            this.BtnKbdColorPresetSet.Text = "+";

            this.PicKbd = new PictureBox {
                Location = new Point(14, 72), Size = new Size(464, 210),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = ThemeSurface,
                Name = Gui.T_PIC + Gui.G_KBD
            };
            ((System.ComponentModel.ISupportInitialize) this.PicKbd).BeginInit();

            var lblKbdHint = new Label {
                Text = "Tip: Click Left / Middle / Right / WASD zones above to pick custom colors.",
                Location = new Point(14, 294), Size = new Size(464, 20),
                ForeColor = ThemeMuted, Font = new Font("Segoe UI", 8.5F)
            };

            this.GrpKbd.Controls.AddRange(new Control[] {
                this.ChkKbdBacklight, this.CmbKbdColorPreset, this.TxtKbdColorVal,
                this.BtnKbdColorPresetDel, this.BtnKbdColorPresetSet, this.PicKbd, lblKbdHint
            });
            ((System.ComponentModel.ISupportInitialize) this.PicKbd).EndInit();

            this.ChkKbdBacklight.Click += EventActionBacklight;
            this.CmbKbdColorPreset.SelectionChangeCommitted += EventColorPreset;
            this.TxtKbdColorVal.TextChanged += EventColorInput;
            this.BtnKbdColorPresetDel.Click += EventActionColorPresetDel;
            this.BtnKbdColorPresetSet.Click += EventActionColorPresetSet;
            this.PicKbd.MouseClick += EventColorPick;

            // Right: Settings & Tools card
            var cardSet = CreateCard("Hub Settings & Diagnostics", 502, 0, 330, 452);
            cardSet.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            this.ChkSetStayTop    = MakeSettingCheck("Always stay on top", 36);
            this.ChkSetDynIcon    = MakeSettingCheck("Dynamic temperature tray icon", 68);
            this.ChkSetDynBg      = MakeSettingCheck("Dynamic tray icon background color", 100);
            this.ChkSetStartup    = MakeSettingCheck("Start automatically with Windows (Task)", 132);
            this.ChkSetAutoConfig = MakeSettingCheck("Apply default fan program & GPU OC on start", 164);
            this.ChkSetFahrenheit = MakeSettingCheck("Display temperatures in Fahrenheit (°F)", 196);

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
            };

            this.BtnSetCalibrate = CreateDarkButton("Auto-Calibrate Fans Wizard...", 16, 252, 296, 34, ThemeSurface, ThemeAccentCyan);
            this.BtnSetCalibrate.Click += (s, e) => {
                using(var dlg = new GuiFormCalibration(Context.Op?.Platform?.Fans, Context.Op?.Program))
                    dlg.ShowDialog(this);
            };

            this.BtnSetCopyDiag = CreateDarkButton("Copy Diagnostic & Watchdog Report", 16, 296, 296, 34, ThemeSurface, ThemeBorder);
            this.BtnSetCopyDiag.Click += EventActionCopyDiag;

            cardSet.Controls.AddRange(new Control[] {
                this.ChkSetStayTop, this.ChkSetDynIcon, this.ChkSetDynBg,
                this.ChkSetStartup, this.ChkSetAutoConfig, this.ChkSetFahrenheit,
                this.BtnSetCalibrate, this.BtnSetCopyDiag
            });

            this.PageKbdSet.Controls.AddRange(new Control[] { this.GrpKbd, cardSet });
        }

        private CheckBox MakeSettingCheck(string text, int y) {
            return new CheckBox {
                Text = text,
                Location = new Point(16, y),
                Size = new Size(300, 24),
                ForeColor = ThemeText,
                Font = new Font("Segoe UI", 9F)
            };
        }
#endregion

    }

}
