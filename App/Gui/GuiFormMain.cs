  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OmenMon.External;
using OmenMon.Hardware;
using OmenMon.Hardware.Bios;
using OmenMon.Hardware.Gpu;
using OmenMon.Hardware.Platform;
using OmenMon.Library;
using OmenMon.Library.Gui;

namespace OmenMon.AppGui {

    // Backend logic, live system theme sync, and snapshot renderer for GuiFormMain
    public partial class GuiFormMain : Form {

#region Variables
        private List<Object> FanModes;
        private Font FigureFont;
        internal GuiKbd Kbd = null;
        private int LastDpi;
        private string SysInfo;
        private string SysStatus;
        private GuiTray Context;
        private System.ComponentModel.IContainer Components;
        private bool OcInputsSeeded;
        private bool RefreshPopulated;
        private DateTime LastPlansRefreshUtc = DateTime.MinValue;
        private DateTime LastSettingsHeavyRefreshUtc = DateTime.MinValue;
        private Guid LastRenderedActivePlanGuid = Guid.Empty;
        private string SelectedManualFanMode = "";
        private bool FanOverrideDirty;
        private readonly List<PowerPlanEntry> AdvTargetPlans = new List<PowerPlanEntry>();
        private Guid LastAdvTargetPlanGuid = Guid.Empty;
        private bool SuppressAdvTargetCombo;
        private bool SuppressRgbEvents;
        private bool AdvControlsSeeded;
        private bool SuppressAdvEvents;
        private int AdvAsyncProbeBusy;
        private DateTime LastAdvHeavyAuditUtc = DateTime.MinValue;
        private string CachedTsIniDir = "";
        private string CachedVbsText = "VBS / Core Isolation: Checking...";
        private int CachedVbsState = -1;
        private string CachedTsText = "ThrottleStop.ini: Scanning...";
        private string CachedTsTooltip = "";
        private int CachedTsFindingsCount = 0;
        private NvDrsState CachedDrsState;
        private BiosData.GpuMode CachedMuxMode = BiosData.GpuMode.Hybrid;
        private bool CachedTestSigningEnabled;
        private string CachedNvpwrSvcState = "Unknown";
        private string CachedBiosCapSummary = "";
        private bool SuppressFanSafetyEvents;
        private bool SuppressSettingsEvents;
        private bool SuppressAdvPwrEvents;
#endregion

#region Construction & Disposal
        public GuiFormMain() {
            this.Context = GuiTray.Context;
            this.Components = new System.ComponentModel.Container();

            FanModes = new List<Object>();

            Initialize();
            ApplyTheme(HubTheme.Current);
            HubTheme.ThemeChanged += OnHubThemeChanged;

            this.LastDpi = (int)Gui.GetDeviceContextDpi(IntPtr.Zero);

            SetupProfilesGrid();
            SetupRefreshRates();
            SetupFanProgsGrid();
            SetupFanCtl();
            SetupSys();
            SetupTmp();
            SeedGpuOcControls();
            SeedRgbControls();
            SeedAdvancedControls();
            SeedFanSafetyControls();
            SeedExtendedSettingsControls();

            UpdateAll();
            UpdateSysMsg(Config.AppName + " " + Config.AppVersion + " Ready");
        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            Gui.ApplyTitleBarTheme(this.Handle, HubTheme.Current.IsDark);
            QueueAdvancedHeavyRefresh(forceQuery: false);
        }

        protected override void Dispose(bool isDisposing) {
            if(isDisposing) {
                HubTheme.ThemeChanged -= OnHubThemeChanged;
                if(this.Components != null)
                    this.Components.Dispose();
            }
            base.Dispose(isDisposing);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if(keyData == Keys.F1) {
                GuiOp.About();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessDialogKey(Keys keyData) {
            if(Form.ModifierKeys == Keys.None && keyData == Keys.Escape) {
                this.Close();
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        protected override void WndProc(ref Message m) {
            if(m.Msg == User32.WM_DPICHANGED)
                UpdateDpi(m.WParam.ToInt32() & 0xFFFF);
            base.WndProc(ref m);
        }
#endregion

#region Live Light & Dark Theme Sync
        private void OnHubThemeChanged(ThemePalette p) {
            if(this.IsDisposed || !this.IsHandleCreated)
                return;
            try {
                if(this.InvokeRequired)
                    this.BeginInvoke((Action)(() => ApplyTheme(p)));
                else
                    ApplyTheme(p);
            } catch { }
        }

        private void ApplyTheme(ThemePalette p) {
            this.SuspendLayout();
            this.BackColor = p.Canvas;
            this.ForeColor = p.Text;
            if(this.IsHandleCreated)
                Gui.ApplyTitleBarTheme(this.Handle, p.IsDark);

            this.PnlSidebar.BackColor = p.HeaderBg;
            this.PnlMainArea.BackColor = p.Canvas;
            this.PnlPageHeader.BackColor = p.Canvas;
            this.PnlPageHost.BackColor = p.Canvas;
            this.PageOverview.BackColor = p.Canvas;
            this.PageGpuOc.BackColor = p.Canvas;
            this.PageFans.BackColor = p.Canvas;
            this.PageRgb.BackColor = p.Canvas;
            this.PageAdvanced.BackColor = p.Canvas;
            this.PageSettings.BackColor = p.Canvas;

            this.LblSideBrand.ForeColor = p.Text;
            this.LblSideIdentity.ForeColor = p.TextMuted;

            foreach(var lbl in this.PrimaryLabels)
                lbl.ForeColor = p.Text;
            foreach(var lbl in this.MutedLabels)
                lbl.ForeColor = p.TextMuted;
            foreach(var stp in this.ThemeSteppers)
                stp.ApplyThemeColors();

            if(this.CmbFanMode != null) { this.CmbFanMode.BackColor = p.Surface; this.CmbFanMode.ForeColor = p.Text; }
            if(this.CmbOcSaveProfile != null) { this.CmbOcSaveProfile.BackColor = p.Surface; this.CmbOcSaveProfile.ForeColor = p.Text; }
            if(this.CmbAdvSaveProfile != null) { this.CmbAdvSaveProfile.BackColor = p.Surface; this.CmbAdvSaveProfile.ForeColor = p.Text; }
            if(this.CmbAdvTargetPlan != null) { this.CmbAdvTargetPlan.BackColor = p.Surface; this.CmbAdvTargetPlan.ForeColor = p.Text; }
            if(this.CmbSetDefaultAc != null) { this.CmbSetDefaultAc.BackColor = p.Surface; this.CmbSetDefaultAc.ForeColor = p.Text; }
            if(this.CmbSetDefaultBat != null) { this.CmbSetDefaultBat.BackColor = p.Surface; this.CmbSetDefaultBat.ForeColor = p.Text; }
            if(this.TxtSetOmenKeyCmd != null) { this.TxtSetOmenKeyCmd.BackColor = p.InputBg; this.TxtSetOmenKeyCmd.ForeColor = p.Text; }
            if(this.ChkSetOmenKeyMin != null) { this.ChkSetOmenKeyMin.ForeColor = p.Text; }
            if(this.BtnOvAntiCheatNote != null) this.BtnOvAntiCheatNote.AccentColor = p.AccentAmber;
            if(this.BtnAdvAntiCheatMode != null) this.BtnAdvAntiCheatMode.AccentColor = p.AccentGreen;
            if(this.BtnAdvUnlockMode != null) this.BtnAdvUnlockMode.AccentColor = p.AccentCyan;
            if(this.BtnAdvEcInspect != null) this.BtnAdvEcInspect.AccentColor = p.AccentCyan;
            if(this.BtnSetScheduler != null) this.BtnSetScheduler.AccentColor = p.AccentBlue;
            this.LblOcBanner.ForeColor = p.AccentCyan;
            this.SldOcCore.AccentColor = p.AccentBlue;
            this.SldOcMem.AccentColor  = p.AccentCyan;
            this.SldOcCap.AccentColor  = p.AccentAmber;
            this.SldOcTemp.AccentColor = p.AccentRose;
            this.BtnOcApply.AccentColor       = p.AccentBlue;
            this.BtnOcReset.AccentColor       = p.AccentRose;
            if(this.BtnOcLoadMode != null) this.BtnOcLoadMode.AccentColor = p.AccentCyan;
            this.BtnOcSaveMode.AccentColor    = p.AccentViolet;
            this.BtnOvNewProfile.AccentColor  = p.AccentCyan;
            this.BtnHeaderModeSave.AccentColor   = p.AccentGreen;
            this.BtnHeaderModeRevert.AccentColor = p.AccentAmber;
            this.BtnManAuto.AccentColor  = p.AccentBlue;
            this.BtnManConst.AccentColor = p.AccentCyan;
            this.BtnManMax.AccentColor   = p.AccentAmber;
            this.BtnManOff.AccentColor   = p.AccentRose;
            if(!this.FanOverrideDirty)
                this.BtnFanSet.AccentColor = p.AccentBlue;
            this.LblFan0Val.ForeColor = p.AccentCyan;
            this.LblFan0Rte.ForeColor = p.Text;
            this.LblFan1Val.ForeColor = p.AccentAmber;
            this.LblFan1Rte.ForeColor = p.Text;
            this.LblFanCountdown.ForeColor = p.AccentGreen;

            this.BarFan0Rte.GradientStart = p.AccentCyan;
            this.BarFan0Rte.GradientEnd   = p.AccentBlue;
            this.BarFan1Rte.GradientStart = p.AccentAmber;
            this.BarFan1Rte.GradientEnd   = p.AccentRose;
            this.BtnFanEditCurves.AccentColor = p.AccentCyan;
            this.BtnAdvCpuApply.AccentColor   = p.AccentBlue;
            this.BtnAdvCpuMax.AccentColor     = p.AccentGreen;
            if(this.BtnAdvLoadMode != null) this.BtnAdvLoadMode.AccentColor = p.AccentCyan;
            this.BtnAdvSaveMode.AccentColor   = p.AccentViolet;
            this.BtnAdvPresetGaming.AccentColor = p.AccentGreen;
            this.BtnAdvPresetEco.AccentColor  = p.AccentAmber;
            this.BtnAdvOpenTs.AccentColor     = p.AccentCyan;

            ThemeModePreference pref = HubTheme.ParsePreference(Config.GuiThemeMode);
            this.BtnHeaderTheme.Text = pref == ThemeModePreference.System
                ? "Theme: Auto"
                : (pref == ThemeModePreference.Light ? "Theme: Light" : "Theme: Dark");

            foreach(var tp in this.ThemePills)
                tp.Selected = ((ThemeModePreference)tp.Tag) == pref;

            UpdateHeaderModeControls();
            UpdateOcDirtyIndicator();
            UpdateOcModePreview();
            UpdateAdvModePreview();
            UpdateProfileCardColors(p);
            UpdateTmp();
            if(this.AdvControlsSeeded) {
                this.SuppressAdvEvents = true;
                try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
            }

            this.Invalidate(true);
            foreach(var card in this.AllCards)
                card.Invalidate(true);
            this.ResumeLayout(true);
        }
#endregion

#region Dashboard Actions
        private void SetupProfilesGrid() {
            this.FlowProfiles.SuspendLayout();
            this.FlowProfiles.Controls.Clear();
            this.ProfileCards.Clear();

            var profiles = Config.SystemProfiles;
            int validCount = 0;
            if(profiles != null) {
                foreach(var pr in profiles) {
                    if(pr != null && !string.IsNullOrWhiteSpace(pr.Name))
                        validCount++;
                }
            }
            if(validCount == 0) {
                this.FlowProfiles.Controls.Add(new Label {
                    Text = "No <SystemProfiles> defined in OmenMon.xml.",
                    UseMnemonic = false,
                    AutoSize = true,
                    ForeColor = HubTheme.Current.TextMuted,
                    Margin = new Padding(6)
                });
                this.FlowProfiles.ResumeLayout();
                return;
            }

            bool singleRow = validCount <= 5;
            this.FlowProfiles.AutoScroll = !singleRow;
            this.FlowProfiles.WrapContents = !singleRow;

            int cols = Math.Max(1, Math.Min(5, validCount));
            int gap = S(8);
            int avail = Math.Max(S(600), this.FlowProfiles.Width - S(4));
            int cardW = Math.Max(S(142), (avail - (cols - 1) * gap) / cols);
            int cardH = S(146);
            int innerW = Math.Max(S(120), cardW - S(20));

            ThemePalette p = HubTheme.Current;
            int idx = 0;
            foreach(var prof in profiles) {
                if(prof == null || string.IsNullOrWhiteSpace(prof.Name))
                    continue;

                bool isLastInRow = singleRow && (idx == validCount - 1);
                var card = new RoundedCard {
                    Size = new Size(cardW, cardH),
                    Margin = new Padding(0, 0, isLastInRow ? 0 : gap, S(6)),
                    CornerRadius = 10,
                    UseSurfaceFill = true,
                    InteractiveHover = true,
                    Cursor = Cursors.Hand,
                    Tag = prof.Name
                };

                var lblName = new Label {
                    Name = "ProfName",
                    Text = prof.Name,
                    UseMnemonic = false,
                    Location = new Point(S(10), S(10)),
                    Size = new Size(Math.Max(S(60), innerW - S(26)), S(22)),
                    BackColor = Color.Transparent,
                    ForeColor = p.Text,
                    Font = HubTheme.MakeFont(9.0F, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };

                var btnEdit = new PillButton {
                    Text = "⚙",
                    Location = new Point(cardW - S(32), S(7)),
                    Size = new Size(S(24), S(22)),
                    CornerRadius = 6,
                    AccentColor = p.AccentCyan,
                    Tag = prof,
                    Font = HubTheme.MakeFont(8.2F, FontStyle.Bold)
                };
                btnEdit.Click += (s, e) => OpenProfileEditor((SystemProfileData)((PillButton)s).Tag);
                this.Tip.SetToolTip(btnEdit, "Edit '" + prof.Name + "' settings");

                var lines = new List<string>();
                if(!string.IsNullOrEmpty(prof.FanProgram)) lines.Add("Fans: " + prof.FanProgram);
                if(!string.IsNullOrEmpty(prof.PowerPlan))  lines.Add("Plan: " + (prof.PowerPlan.Length > 18 ? prof.PowerPlan.Substring(0, 18) : prof.PowerPlan));
                if(prof.CpuPl1 > 0) {
                    if(prof.CpuPl2.HasValue || prof.CpuPl4.HasValue)
                        lines.Add(string.Format("CPU: {0}/{1}W • PL4 {2}", prof.CpuPl1, prof.CpuPl2 ?? prof.CpuPl1, prof.CpuPl4 ?? 215));
                    else
                        lines.Add("CPU PL1: " + prof.CpuPl1 + "W");
                }
                if(prof.GpuCoreOffset.HasValue || prof.GpuMemOffset.HasValue)
                    lines.Add(string.Format("GPU OC: {0:+#;-#;0}/{1:+#;-#;0}", prof.GpuCoreOffset ?? 0, prof.GpuMemOffset ?? 0));
                if(prof.NvpwrWatts > 0) lines.Add("TDP: " + prof.NvpwrWatts + "W");
                if(prof.GpuMaxTemp.HasValue && prof.GpuMaxTemp.Value > 0)
                    lines.Add("Max GPU: " + prof.GpuMaxTemp.Value + "°C");

                var lblDetails = new Label {
                    Name = "ProfDetails",
                    Text = string.Join("\n", lines),
                    UseMnemonic = false,
                    Location = new Point(S(10), S(33)),
                    Size = new Size(innerW, S(86)),
                    BackColor = Color.Transparent,
                    ForeColor = p.TextMuted,
                    Font = HubTheme.MakeFont(7.6F),
                    Cursor = Cursors.Hand
                };

                var lblBadge = new Label {
                    Name = "Badge",
                    Text = "Apply",
                    UseMnemonic = false,
                    Location = new Point(S(10), S(122)),
                    Size = new Size(innerW, S(18)),
                    BackColor = Color.Transparent,
                    ForeColor = p.TextDim,
                    Font = HubTheme.MakeFont(8F, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };

                EventHandler onClick = (s, e) => {
                    string targetName = card.Tag as string;
                    UpdateSysMsg("Switching profile...");
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                        string msg;
                        Context.Op.ApplySystemProfile(targetName, out msg);
                        try {
                            if(!this.IsDisposed && this.IsHandleCreated)
                                this.BeginInvoke((Action)(() => {
                                    UpdateSysMsg(msg);
                                    OnExternalProfileApplied();
                                }));
                        } catch { }
                    });
                };

                card.Click += onClick;
                lblName.Click += onClick;
                lblDetails.Click += onClick;
                lblBadge.Click += onClick;

                card.Controls.AddRange(new Control[] { lblName, btnEdit, lblDetails, lblBadge });
                this.ProfileCards.Add(card);
                this.FlowProfiles.Controls.Add(card);
                idx++;
            }

            this.FlowProfiles.ResumeLayout();
        }

        private void UpdateProfileCardColors(ThemePalette p) {
            bool modified = Context.Op != null && Context.Op.ActiveProfileModified;
            foreach(var card in this.ProfileCards) {
                bool isActive = string.Equals(card.Tag as string, Context.Op?.ActiveProfileName, StringComparison.OrdinalIgnoreCase);
                card.Highlighted = isActive;
                card.CustomAccentColor = (isActive && modified) ? p.AccentAmber : Color.Empty;
                if(card.Controls["ProfName"] is Label ln) ln.ForeColor = p.Text;
                if(card.Controls["ProfDetails"] is Label ld) ld.ForeColor = p.TextMuted;
                if(card.Controls["Badge"] is Label lb) {
                    lb.Text = isActive ? (modified ? "● Active (Modified)" : "● Active") : "Click to apply";
                    lb.ForeColor = isActive ? (modified ? p.AccentAmber : p.AccentBlue) : p.TextDim;
                }
            }
        }

        private void UpdateHeaderModeControls() {
            if(this.BtnHeaderMode == null || this.BtnHeaderTheme == null || Context.Op == null)
                return;
            ThemePalette p = HubTheme.Current;
            string active = Context.Op.ActiveProfileName ?? "";
            bool hasMode = !string.IsNullOrEmpty(active);
            bool mod = hasMode && Context.Op.ActiveProfileModified;

            this.BtnHeaderMode.Text = !hasMode
                ? "Mode: Custom"
                : (mod ? ("Mode: " + active + " *") : ("Mode: " + active));
            this.BtnHeaderMode.Selected = hasMode;
            this.BtnHeaderMode.AccentColor = mod ? p.AccentAmber : p.AccentBlue;
            this.BtnHeaderModeSave.Visible = mod;
            this.BtnHeaderModeRevert.Visible = mod;

            int gap = S(6);
            if(mod) {
                this.BtnHeaderModeRevert.Left = this.BtnHeaderTheme.Left - gap - this.BtnHeaderModeRevert.Width;
                this.BtnHeaderModeSave.Left = this.BtnHeaderModeRevert.Left - gap - this.BtnHeaderModeSave.Width;
                this.BtnHeaderMode.Left = this.BtnHeaderModeSave.Left - gap - this.BtnHeaderMode.Width;
            } else {
                this.BtnHeaderMode.Left = this.BtnHeaderTheme.Left - gap - this.BtnHeaderMode.Width;
            }
        }

        private void EventHeaderModeSaveClick(object sender, EventArgs e) {
            if(Context.Op == null || string.IsNullOrEmpty(Context.Op.ActiveProfileName))
                return;
            string name = Context.Op.ActiveProfileName;
            var cur = ControlProtocol.FindProfile(Config.SystemProfiles, name);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Overwrite Mode '" + name + "' with your current live PC settings?");
            sb.AppendLine();
            if(cur != null) {
                sb.AppendLine("CURRENTLY SAVED IN '" + name + "':");
                sb.AppendLine("  • " + FormatProfileCpuSummary(cur));
                sb.AppendLine("  • " + FormatProfileGpuSummary(cur));
                sb.AppendLine("  • Fan: " + (string.IsNullOrWhiteSpace(cur.FanProgram) ? "(Unchanged)" : cur.FanProgram)
                    + "  |  Plan: " + (string.IsNullOrWhiteSpace(cur.PowerPlan) ? "(Unchanged)" : cur.PowerPlan));
                sb.AppendLine("  • TDP: " + (cur.NvpwrWatts > 0 ? cur.NvpwrWatts + "W" : (cur.NvpwrWatts < 0 ? "175W Stock" : "Unchanged"))
                    + "  |  Hz: " + (cur.RefreshRate > 0 ? cur.RefreshRate + " Hz" : "Unchanged"));
                sb.AppendLine();
            }
            var liveLim = Context.Op.LastCpuPowerLimits;
            var liveOc = NvApiOc.IsAvailable ? NvApiOc.GetAppliedSettings() : default(GpuOcSettings);
            sb.AppendLine("WILL SAVE LIVE STATE:");
            sb.AppendLine(string.Format("  • CPU PL1/2/4/Shared: {0}/{1}/{2}/{3}W",
                liveLim.Pl1 > 0 ? liveLim.Pl1 : Context.Op.LastCpuPl1Watts,
                liveLim.Pl2, liveLim.Pl4, liveLim.PlWithGpu));
            if(NvApiOc.IsAvailable) {
                sb.AppendLine(string.Format("  • GPU OC: {0:+#;-#;0}/{1:+#;-#;0} MHz | Clock Cap: {2} | Max Temp: {3}",
                    liveOc.CoreOffsetMHz, liveOc.MemOffsetMHz,
                    liveOc.MaxClockMHz > 0 ? liveOc.MaxClockMHz + " MHz" : "Off",
                    liveOc.MaxTempC > 0 ? liveOc.MaxTempC + "°C" : "Off"));
            }
            sb.AppendLine("  • Fan: " + (Context.Op.Program.IsEnabled ? Context.Op.Program.GetName() : "(Unchanged)")
                + "  |  Plan: " + Os.GetActivePowerPlanName());

            DialogResult ans = MessageBox.Show(this, sb.ToString(), Config.AppName + " — Confirm Save Mode",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if(ans != DialogResult.Yes)
                return;

            string msg;
            if(Context.Op.SaveCurrentLiveStateToProfile(name, out msg)) {
                Context.Menu?.Create();
                SetupProfilesGrid();
                UpdateOverviewTab(forcePlanRefresh: true);
                UpdateHeaderModeControls();
                UpdateOcModePreview();
                UpdateAdvModePreview();
            }
            UpdateSysMsg(msg);
        }

        private void EventHeaderModeRevertClick(object sender, EventArgs e) {
            string active = Context.Op?.ActiveProfileName;
            if(string.IsNullOrEmpty(active))
                return;
            UpdateSysMsg("Reverting to '" + active + "'...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                Context.Op.ApplySystemProfile(active, out msg, silent: false);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            OnExternalProfileApplied();
                        }));
                } catch { }
            });
        }

        private void EventOvNewProfileClick(object sender, EventArgs e) {
            OpenProfileEditor(null);
        }

        private void OpenProfileEditor(SystemProfileData existing) {
            if(Context.Op == null)
                return;
            try {
                using(var dlg = new GuiFormProfileEditor(Context.Op, existing)) {
                    if(dlg.ShowDialog(this) != DialogResult.OK)
                        return;

                    Context.Menu?.Create();
                    SetupProfilesGrid();
                    RefreshOcProfileCombo();
                    RefreshProfileCombo(this.CmbAdvSaveProfile);
                    UpdateOcModePreview();
                    UpdateAdvModePreview();
                    UpdateOverviewTab(forcePlanRefresh: true);
                    UpdateHeaderModeControls();

                    if(dlg.ShouldApplyNow && !string.IsNullOrEmpty(dlg.SavedProfileName)) {
                        string applyTarget = dlg.SavedProfileName;
                        UpdateSysMsg("Applying Mode '" + applyTarget + "'...");
                        System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                            string msg;
                            Context.Op.ApplySystemProfile(applyTarget, out msg);
                            try {
                                if(!this.IsDisposed && this.IsHandleCreated)
                                    this.BeginInvoke((Action)(() => {
                                        UpdateSysMsg(msg);
                                        OnExternalProfileApplied();
                                    }));
                            } catch { }
                        });
                    } else if(dlg.WasDeleted) {
                        UpdateSysMsg("Mode deleted.");
                    } else if(!string.IsNullOrEmpty(dlg.SavedProfileName)) {
                        UpdateSysMsg("Saved Mode '" + dlg.SavedProfileName + "'.");
                    }
                }
            } catch(Exception ex) {
                MessageBox.Show(this, "Could not open Mode Editor: " + ex.Message, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SetupRefreshRates() {
            if(this.RefreshPopulated)
                return;
            this.RefreshPopulated = true;
            try {
                this.FlowOvRefresh.Controls.Clear();
                this.RefreshPills.Clear();
                var rates = Os.GetAvailableRefreshRates();
                int cur = Os.GetRefreshRate();
                foreach(int hz in rates) {
                    var pill = new PillButton {
                        Text = hz + " Hz",
                        Size = new Size(S(64), S(32)),
                        Margin = new Padding(0, 0, S(6), S(6)),
                        CornerRadius = 7,
                        Tag = hz,
                        Selected = (hz == cur),
                        Font = HubTheme.MakeFont(8.2F, FontStyle.Bold)
                    };
                    pill.Click += EventOvRefreshClick;
                    this.RefreshPills.Add(pill);
                    this.FlowOvRefresh.Controls.Add(pill);
                }
            } catch { }
        }

        private void RefreshPowerPlanPills(bool force = false) {
            Guid activeGuid = Os.GetActivePowerPlanGuid();
            if(!force && activeGuid == this.LastRenderedActivePlanGuid
                && (DateTime.UtcNow - this.LastPlansRefreshUtc).TotalSeconds < 4
                && this.PowerPlanPills.Count > 0)
                return;

            this.LastPlansRefreshUtc = DateTime.UtcNow;
            this.LastRenderedActivePlanGuid = activeGuid;

            var plans = Os.GetCuratedPowerPlans();
            this.FlowOvPowerPlans.SuspendLayout();
            this.FlowOvPowerPlans.Controls.Clear();
            this.PowerPlanPills.Clear();

            ThemePalette p = HubTheme.Current;
            foreach(var plan in plans) {
                var pill = new PillButton {
                    Text = plan.Name,
                    Size = new Size(S(172), S(32)),
                    Margin = new Padding(0, 0, S(8), S(8)),
                    CornerRadius = 7,
                    Tag = plan.Guid,
                    Selected = plan.IsActive,
                    AccentColor = p.AccentBlue,
                    Font = HubTheme.MakeFont(8.3F, FontStyle.Bold)
                };
                pill.Click += EventOvPowerPlanPillClick;
                this.PowerPlanPills.Add(pill);
                this.FlowOvPowerPlans.Controls.Add(pill);
            }
            this.FlowOvPowerPlans.ResumeLayout();
        }

        private void EventOvCpuPl1Click(object sender, EventArgs e) {
            int watts = (int)((PillButton)sender).Tag;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string err;
                bool ok = Context.Op.SetCpuPowerLimit1(watts, out err);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(ok ? "CPU PL1: " + watts + "W" : err);
                            UpdateOverviewTab();
                        }));
                } catch { }
            });
        }

        private void EventOvPowerPlanPillClick(object sender, EventArgs e) {
            var pill = (PillButton)sender;
            Guid g = (Guid)pill.Tag;
            string rName; Guid rGuid;
            if(Os.SetPowerPlan(g, out rName, out rGuid, pill.Text)) {
                Context.Op.MarkProfileModified();
                UpdateSysMsg("Power Plan: " + rName);
                UpdateOverviewTab(forcePlanRefresh: true);
            }
        }

        private void EventOvGpuPowerClick(object sender, EventArgs e) {
            string lvlName = (string)((PillButton)sender).Tag;
            BiosData.GpuPowerLevel lvl;
            if(!Enum.TryParse(lvlName, true, out lvl))
                return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string err;
                bool ok = Context.Op.SetGpuPowerLive(lvl, out err);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(ok ? ("GPU Power: " + lvl) : err);
                            UpdateOverviewTab();
                        }));
                } catch { }
            });
        }

        private void EventOvNvpwrClick(object sender, EventArgs e) {
            int watts = (int)((PillButton)sender).Tag;
            Guid active = Os.GetActivePowerPlanGuid();
            UpdateSysMsg(watts == 175 ? "Restoring 175W..." : "Setting TDP " + watts + "W...");
            NvpwrBridge.ApplyTargetAsync(watts, active, (ok, msg) => {
                if(ok) {
                    Context.Op.LastNvpwrWatts = watts;
                    Context.Op.MarkProfileModified();
                }
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            UpdateOverviewTab();
                        }));
                } catch { }
            });
        }

        private void EventOvRefreshClick(object sender, EventArgs e) {
            int hz = (int)((PillButton)sender).Tag;
            Os.SetRefreshRate(hz);
            Context.Op.MarkProfileModified();
            UpdateSysMsg("Refresh Rate: " + hz + " Hz");
            UpdateOverviewTab();
        }
#endregion

#region GPU OC Tab Actions
        private void RefreshProfileCombo(ComboBox cmb, bool forceSelectActive = false) {
            if(cmb == null)
                return;

            var names = new List<string>();
            if(Config.SystemProfiles != null) {
                foreach(var pr in Config.SystemProfiles) {
                    if(pr != null && !string.IsNullOrWhiteSpace(pr.Name))
                        names.Add(pr.Name);
                }
            }

            bool same = cmb.Items.Count == names.Count;
            if(same) {
                for(int i = 0; i < names.Count; i++) {
                    if(!string.Equals(cmb.Items[i] as string, names[i], StringComparison.Ordinal)) {
                        same = false;
                        break;
                    }
                }
            }

            string active = Context.Op?.ActiveProfileName;
            if(same) {
                if(forceSelectActive && !cmb.DroppedDown && !string.IsNullOrEmpty(active)) {
                    int activeIdx = cmb.FindStringExact(active);
                    if(activeIdx >= 0 && cmb.SelectedIndex != activeIdx)
                        cmb.SelectedIndex = activeIdx;
                }
                return;
            }

            string prev = cmb.SelectedItem as string;
            cmb.BeginUpdate();
            cmb.Items.Clear();
            foreach(string n in names)
                cmb.Items.Add(n);
            if(cmb.Items.Count > 0) {
                int idx = (!forceSelectActive && !string.IsNullOrEmpty(prev)) ? cmb.FindStringExact(prev) : -1;
                if(idx < 0 && !string.IsNullOrEmpty(active))
                    idx = cmb.FindStringExact(active);
                if(idx < 0 && !string.IsNullOrEmpty(prev))
                    idx = cmb.FindStringExact(prev);
                cmb.SelectedIndex = idx >= 0 ? idx : 0;
            }
            cmb.EndUpdate();
        }

        private void RefreshOcProfileCombo(bool forceSelectActive = false) {
            RefreshProfileCombo(this.CmbOcSaveProfile, forceSelectActive);
            if(this.BtnOcLoadMode != null)
                this.BtnOcLoadMode.Enabled = this.CmbOcSaveProfile != null && this.CmbOcSaveProfile.Items.Count > 0;
            UpdateOcModePreview();
        }

        private static string FormatProfileGpuSummary(SystemProfileData pr) {
            if(pr == null)
                return "--";
            string oc = (pr.GpuCoreOffset.HasValue || pr.GpuMemOffset.HasValue)
                ? string.Format("{0:+#;-#;0} / {1:+#;-#;0} MHz", pr.GpuCoreOffset ?? 0, pr.GpuMemOffset ?? 0)
                : "Unchanged";
            string cap = pr.GpuMaxClock.HasValue
                ? (pr.GpuMaxClock.Value > 0 ? pr.GpuMaxClock.Value + " MHz" : "Off")
                : "Unchanged";
            string temp = pr.GpuMaxTemp.HasValue
                ? (pr.GpuMaxTemp.Value > 0 ? pr.GpuMaxTemp.Value + "°C" : "Off")
                : "Unchanged";
            return string.Format("OC {0} • Clock Cap {1} • Max Temp {2}", oc, cap, temp);
        }

        private static string FormatProfileCpuSummary(SystemProfileData pr) {
            if(pr == null)
                return "--";
            string pl1 = pr.CpuPl1 > 0 ? (pr.CpuPl1 + "W") : "--";
            string pl2 = (pr.CpuPl2.HasValue && pr.CpuPl2.Value > 0) ? (pr.CpuPl2.Value + "W") : "--";
            string pl4 = (pr.CpuPl4.HasValue && pr.CpuPl4.Value > 0) ? (pr.CpuPl4.Value + "W") : "--";
            string plG = (pr.CpuPlWithGpu.HasValue && pr.CpuPlWithGpu.Value > 0) ? (pr.CpuPlWithGpu.Value + "W") : "--";
            return string.Format("PL1 {0} / PL2 {1} / PL4 {2} / Shared {3}", pl1, pl2, pl4, plG);
        }

        private void UpdateOcModePreview() {
            if(this.LblOcModePreview == null || this.CmbOcSaveProfile == null)
                return;
            ThemePalette p = HubTheme.Current;
            string name = this.CmbOcSaveProfile.SelectedItem as string;
            var prof = ControlProtocol.FindProfile(Config.SystemProfiles, name);
            if(prof == null) {
                this.LblOcModePreview.Text = "Saved in Mode: No profile selected";
                this.LblOcModePreview.ForeColor = p.TextMuted;
                return;
            }
            string tdp = prof.NvpwrWatts > 0 ? (prof.NvpwrWatts + "W") : (prof.NvpwrWatts < 0 ? "175W Stock" : "--");
            string fan = string.IsNullOrWhiteSpace(prof.FanProgram) ? "--" : prof.FanProgram;
            this.LblOcModePreview.Text = string.Format("Saved in '{0}': {1}  •  Fan: {2}  •  TDP: {3}",
                prof.Name, FormatProfileGpuSummary(prof), fan, tdp);
            this.LblOcModePreview.ForeColor = p.Text;
        }

        private void EventOcLoadModeClick(object sender, EventArgs e) {
            string name = this.CmbOcSaveProfile.SelectedItem as string;
            var prof = ControlProtocol.FindProfile(Config.SystemProfiles, name);
            if(prof == null)
                return;
            int core = prof.GpuCoreOffset ?? 0;
            int mem  = prof.GpuMemOffset ?? 0;
            int cap  = prof.GpuMaxClock ?? 0;
            int maxT = prof.GpuMaxTemp ?? 0;
            SetOcInputs(core, mem, cap, maxT);
            string info = string.Format("Loaded saved OC from Mode '{0}' ({1}) into sliders — click Apply Now to activate.",
                prof.Name, FormatProfileGpuSummary(prof));
            this.LblOcStatus.Text = info;
            this.LblOcStatus.ForeColor = HubTheme.Current.AccentCyan;
            UpdateSysMsg("Loaded OC preview from '" + prof.Name + "'");
        }

        private void SeedGpuOcControls(bool force = false) {
            RefreshOcProfileCombo(force);
            if(this.OcInputsSeeded && !force)
                return;
            this.OcInputsSeeded = true;

            bool avail = NvApiOc.IsAvailable;
            this.SldOcCore.Enabled = avail;
            this.StpOcCore.Enabled = avail;
            this.SldOcMem.Enabled  = avail;
            this.StpOcMem.Enabled  = avail;
            this.SwOcCapEnable.Enabled = avail;
            this.SwOcTempEnable.Enabled = avail;
            this.BtnOcApply.Enabled = avail;
            this.BtnOcReset.Enabled = avail;
            this.BtnOcSaveMode.Enabled = this.CmbOcSaveProfile.Items.Count > 0;
            this.CmbOcSaveProfile.Enabled = this.CmbOcSaveProfile.Items.Count > 0;
            if(this.BtnOcLoadMode != null)
                this.BtnOcLoadMode.Enabled = this.CmbOcSaveProfile.Items.Count > 0;

            if(!avail) {
                this.LblOcBanner.Text = "No supported NVIDIA GPU detected via nvapi64.dll";
                return;
            }

            var live = NvApiOc.GetTelemetry();
            int core = live.AppliedCoreOffsetMHz != 0 || live.AppliedMemOffsetMHz != 0
                ? live.AppliedCoreOffsetMHz
                : Config.GpuOcCoreOffset;
            int mem = live.AppliedCoreOffsetMHz != 0 || live.AppliedMemOffsetMHz != 0
                ? live.AppliedMemOffsetMHz
                : Config.GpuOcMemOffset;
            int cap = live.AppliedMaxClockMHz > 0 ? live.AppliedMaxClockMHz : Config.GpuOcMaxClock;
            int maxT = live.TargetMaxTempC > 0 ? live.TargetMaxTempC : Config.GpuOcMaxTemp;
            SetOcInputs(core, mem, cap, maxT);
            this.SwOcStartup.SetCheckedSilent(Config.GpuOcApplyOnStartup);
            UpdateOcDirtyIndicator();
        }

        private GpuOcSettings ReadOcInputs() {
            int cap = this.SwOcCapEnable.Checked ? this.StpOcCap.Value : 0;
            int maxT = this.SwOcTempEnable.Checked ? this.StpOcTemp.Value : 0;
            return new GpuOcSettings(this.StpOcCore.Value, this.StpOcMem.Value, cap, maxT);
        }

        private void UpdateOcDirtyIndicator() {
            if(this.LblOcDirty == null || this.StpOcCore == null)
                return;
            ThemePalette p = HubTheme.Current;
            if(!NvApiOc.IsAvailable) {
                this.LblOcDirty.Text = "● NVIDIA NVAPI unavailable";
                this.LblOcDirty.ForeColor = p.TextMuted;
                return;
            }
            var input = GpuOcLogic.Clamp(ReadOcInputs());
            var applied = GpuOcLogic.Clamp(NvApiOc.GetAppliedSettings());
            bool differs = input.CoreOffsetMHz != applied.CoreOffsetMHz
                || input.MemOffsetMHz != applied.MemOffsetMHz
                || input.MaxClockMHz != applied.MaxClockMHz
                || input.MaxTempC != applied.MaxTempC;
            if(differs) {
                this.LblOcDirty.Text = "● Unapplied slider changes — click Apply Now or Save OC to Mode";
                this.LblOcDirty.ForeColor = p.AccentAmber;
            } else {
                this.LblOcDirty.Text = "● Matches live GPU state";
                this.LblOcDirty.ForeColor = p.AccentGreen;
            }
        }

        private void EventOcStartupToggled(object sender, EventArgs e) {
            Config.GpuOcApplyOnStartup = this.SwOcStartup.Checked;
            if(Config.GpuOcApplyOnStartup && NvApiOc.IsAvailable) {
                var cur = GpuOcLogic.Clamp(ReadOcInputs());
                if(Config.GpuOcCoreOffset == 0 && Config.GpuOcMemOffset == 0 && Config.GpuOcMaxTemp == 0 && !GpuOcLogic.IsStock(cur)) {
                    Config.GpuOcCoreOffset = cur.CoreOffsetMHz;
                    Config.GpuOcMemOffset  = cur.MemOffsetMHz;
                    Config.GpuOcMaxClock   = cur.MaxClockMHz;
                    Config.GpuOcMaxTemp    = cur.MaxTempC;
                }
            }
            Config.Save();
            this.SwSetStartupGpuOc?.SetCheckedSilent(Config.GpuOcApplyOnStartup);
            UpdateSysMsg("Startup GPU OC: " + (Config.GpuOcApplyOnStartup ? "Enabled" : "Disabled"));
        }

        private void EventOcApplyClick(object sender, EventArgs e) {
            var target = ReadOcInputs();
            bool saveFallback = this.SwOcStartup.Checked && string.IsNullOrEmpty(Context.Op.ActiveProfileName);
            UpdateSysMsg("Applying GPU OC...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.ApplyGpuOc(target, saveFallback, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            ThemePalette p = HubTheme.Current;
                            this.LblOcStatus.Text = msg;
                            this.LblOcStatus.ForeColor = ok ? p.AccentGreen : p.AccentRose;
                            UpdateSysMsg(msg);
                            UpdateGpuOcTab();
                        }));
                } catch { }
            });
        }

        private void EventOcSaveModeClick(object sender, EventArgs e) {
            ThemePalette p = HubTheme.Current;
            string profName = this.CmbOcSaveProfile.SelectedItem as string;
            if(string.IsNullOrWhiteSpace(profName))
                return;

            var target = ReadOcInputs();
            UpdateSysMsg("Saving GPU OC to Mode...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.SaveProfileGpuOc(profName, target, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            this.LblOcStatus.Text = msg;
                            this.LblOcStatus.ForeColor = ok ? p.AccentGreen : p.AccentRose;
                            UpdateSysMsg(msg);
                            SetupProfilesGrid();
                            UpdateOverviewTab();
                            UpdateGpuOcTab();
                        }));
                } catch { }
            });
        }

        private void EventOcResetClick(object sender, EventArgs e) {
            SetOcInputs(0, 0, 0, 0);
            bool clearFallback = string.IsNullOrEmpty(Context.Op.ActiveProfileName) && this.SwOcStartup.Checked;
            if(clearFallback)
                this.SwOcStartup.SetCheckedSilent(false);
            UpdateSysMsg("Resetting GPU OC to Stock...");

            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = NvApiOc.ResetToStock(out msg);
                if(ok) {
                    Context.Op.SyncThermalGovernorConfig(0, 0);
                    Context.Op.MarkProfileModified();
                    if(clearFallback) {
                        Config.GpuOcCoreOffset = 0;
                        Config.GpuOcMemOffset = 0;
                        Config.GpuOcMaxClock = 0;
                        Config.GpuOcMaxTemp = 0;
                        Config.GpuOcApplyOnStartup = false;
                        Config.Save();
                    }
                    Context.Monitor?.RequestSample();
                }
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            ThemePalette p = HubTheme.Current;
                            this.LblOcStatus.Text = msg;
                            this.LblOcStatus.ForeColor = ok ? p.AccentGreen : p.AccentRose;
                            this.SwSetStartupGpuOc?.SetCheckedSilent(Config.GpuOcApplyOnStartup);
                            UpdateSysMsg(msg);
                            UpdateGpuOcTab();
                        }));
                } catch { }
            });
        }
#endregion

#region Keyboard RGB Tab (With Debounced Sliders & Live Status)
        private void SeedRgbControls() {
            this.SuppressRgbEvents = true;
            try {
                var engine = Context.Op?.RgbEngine;
                engine?.EnsureDetected();

                this.KbdPreview.PerKeyBoard = engine?.PerKeyBoard;
                this.GrpKbd.Subtitle = engine != null ? engine.BackendDescription : "No RGB controller";

                RgbMode mode = RgbEngineMath.ParseMode(Config.KbdRgbMode, RgbMode.Off);
                RgbAudioStyle style = RgbEngineMath.ParseAudioStyle(Config.KbdRgbAudioStyle, RgbAudioStyle.VuBar);
                this.SldRgbBright.SetValueSilent(Math.Max(10, Math.Min(100, Config.KbdRgbBrightness)));
                this.SldRgbVibrance.SetValueSilent(Math.Max(0, Math.Min(100, Config.KbdRgbVibrance)));
                this.LblRgbBrightVal.Text = this.SldRgbBright.Value + "%";
                this.LblRgbVibranceVal.Text = this.SldRgbVibrance.Value + "%";
                this.SwRgbPauseSleep.SetCheckedSilent(Config.KbdRgbPauseOnDisplayOff);

                HighlightRgbPills(mode, style, Config.KbdRgbStaticColor);
            } finally {
                this.SuppressRgbEvents = false;
            }
        }

        private void HighlightRgbPills(RgbMode mode, RgbAudioStyle style, string colorHex) {
            ThemePalette p = HubTheme.Current;
            foreach(var pill in this.RgbModePills)
                pill.Selected = ((RgbMode)pill.Tag) == mode;

            bool audioMode = mode == RgbMode.Audio || mode == RgbMode.Hybrid;
            bool colorInteractive = mode != RgbMode.Ambient && mode != RgbMode.Hybrid;
            bool vibMode   = mode == RgbMode.Ambient || mode == RgbMode.Hybrid;

            this.LblRgbAudioCap.ForeColor = audioMode ? p.Text : p.TextDim;
            foreach(var pill in this.RgbAudioPills) {
                pill.Enabled = audioMode;
                pill.Selected = ((RgbAudioStyle)pill.Tag) == style;
            }

            this.LblRgbColorCap.ForeColor = colorInteractive ? p.Text : p.TextDim;
            foreach(var sw in this.RgbSwatchPills) {
                sw.Enabled = colorInteractive;
                sw.Selected = string.Equals((string)sw.Tag, colorHex, StringComparison.OrdinalIgnoreCase);
            }
            this.BtnRgbPickColor.Enabled = colorInteractive;
            RgbColor curColor = RgbColor.ParseHexOrDefault(colorHex, new RgbColor(6, 182, 212));
            this.BtnRgbPickColor.SwatchColor = Color.FromArgb(curColor.R, curColor.G, curColor.B);
            this.SldRgbBright.Enabled = mode != RgbMode.Off;
            this.SldRgbVibrance.Enabled = vibMode;

            bool dynamic = RgbEngineMath.IsDynamicMode(mode);
            this.LblRgbCpuBadge.Text = dynamic
                ? "Worker: Active (~10 FPS live)"
                : "Worker: Stopped (0% CPU Idle)";
            this.LblRgbCpuBadge.ForeColor = dynamic ? p.AccentCyan : p.AccentGreen;
        }

        private void CommitRgbConfigImmediate() {
            if(this.SuppressRgbEvents)
                return;

            this.RgbDebounceTimer.Stop();
            Config.KbdRgbBrightness = this.SldRgbBright.Value;
            Config.KbdRgbVibrance   = this.SldRgbVibrance.Value;
            Config.KbdRgbPauseOnDisplayOff = this.SwRgbPauseSleep.Checked;
            Config.Save();

            var cfg = RgbRuntimeConfig.FromAppConfig();
            HighlightRgbPills(cfg.Mode, cfg.AudioStyle, Config.KbdRgbStaticColor);

            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                try { Context.Op?.RgbEngine?.ApplyConfig(cfg); } catch { }
            });

            UpdateRgbPreviewTimerState();
            UpdateRgbTab();
        }

        private void EventRgbModeClick(object sender, EventArgs e) {
            RgbMode mode = (RgbMode)((PillButton)sender).Tag;
            Config.KbdRgbMode = mode.ToString();
            CommitRgbConfigImmediate();
        }

        private void EventRgbAudioStyleClick(object sender, EventArgs e) {
            RgbAudioStyle style = (RgbAudioStyle)((PillButton)sender).Tag;
            Config.KbdRgbAudioStyle = style.ToString();
            CommitRgbConfigImmediate();
        }

        private void EventRgbSwatchClick(object sender, EventArgs e) {
            Config.KbdRgbStaticColor = (string)((PillButton)sender).Tag;
            if(RgbEngineMath.ParseMode(Config.KbdRgbMode) == RgbMode.Off)
                Config.KbdRgbMode = RgbMode.Static.ToString();
            CommitRgbConfigImmediate();
        }

        private void EventRgbCustomColorClick(object sender, EventArgs e) {
            RgbColor cur = RgbColor.ParseHexOrDefault(Config.KbdRgbStaticColor, new RgbColor(6, 182, 212));
            using(var dlg = new ColorDialog { Color = Color.FromArgb(cur.R, cur.G, cur.B), FullOpen = true }) {
                if(dlg.ShowDialog(this) == DialogResult.OK) {
                    Config.KbdRgbStaticColor = new RgbColor(dlg.Color.R, dlg.Color.G, dlg.Color.B).ToHex();
                    if(RgbEngineMath.ParseMode(Config.KbdRgbMode) == RgbMode.Off)
                        Config.KbdRgbMode = RgbMode.Static.ToString();
                    CommitRgbConfigImmediate();
                }
            }
        }

        private void EventRgbSliderChanged(object sender, EventArgs e) {
            this.LblRgbBrightVal.Text   = this.SldRgbBright.Value + "%";
            this.LblRgbVibranceVal.Text = this.SldRgbVibrance.Value + "%";
            if(this.SuppressRgbEvents)
                return;
            // Coalesce rapid drags into 120 ms batches instead of flooding ThreadPool / disk XML
            this.RgbDebounceTimer.Stop();
            this.RgbDebounceTimer.Start();
        }

        private void EventRgbDebounceTick(object sender, EventArgs e) {
            this.RgbDebounceTimer.Stop();
            CommitRgbConfigImmediate();
        }

        private void EventRgbPreviewTick(object sender, EventArgs e) {
            if(!this.Visible || !this.PageRgb.Visible) {
                this.RgbPreviewTimer.Enabled = false;
                return;
            }
            UpdateRgbTab();
        }

        private void UpdateRgbPreviewTimerState() {
            if(this.RgbPreviewTimer == null)
                return;
            RgbMode m = RgbEngineMath.ParseMode(Config.KbdRgbMode, RgbMode.Off);
            this.RgbPreviewTimer.Enabled = this.Visible && this.PageRgb.Visible && RgbEngineMath.IsDynamicMode(m);
        }

        private void UpdateRgbTab() {
            ThemePalette p = HubTheme.Current;
            var engine = Context.Op?.RgbEngine;
            if(engine != null) {
                this.KbdPreview.PerKeyBoard = engine.PerKeyBoard;
                this.GrpKbd.Subtitle = engine.BackendDescription;
                var snap = engine.GetPreviewSnapshot();
                if(snap != null)
                    this.KbdPreview.UpdateColors(snap);

                string err = engine.LastError;
                if(!string.IsNullOrEmpty(err)) {
                    this.LblRgbStatus.Text = "RGB Notice: " + err;
                    this.LblRgbStatus.ForeColor = p.AccentRose;
                } else {
                    RgbMode curM = RgbEngineMath.ParseMode(Config.KbdRgbMode, RgbMode.Off);
                    this.LblRgbStatus.Text = curM == RgbMode.Off
                        ? "Lighting is Off (0% CPU, 0 background threads)."
                        : "Mode: " + curM + (RgbEngineMath.IsDynamicMode(curM) ? " • Live hardware sync active" : " • Static applied cleanly (0% CPU)");
                    this.LblRgbStatus.ForeColor = p.TextMuted;
                }
            }
            HighlightRgbPills(
                RgbEngineMath.ParseMode(Config.KbdRgbMode, RgbMode.Off),
                RgbEngineMath.ParseAudioStyle(Config.KbdRgbAudioStyle, RgbAudioStyle.VuBar),
                Config.KbdRgbStaticColor);
        }
#endregion

        #region Advanced Tuning Tab Actions
        internal void OnExternalProfileApplied() {
            UpdateOverviewTab(forcePlanRefresh: true);
            UpdateFanCtl();
            SeedGpuOcControls(force: true);
            SyncAdvancedInputsFromAppliedState(forceSelectActive: true);
        }

        private void SyncAdvancedInputsFromAppliedState(bool forceSelectActive = false) {
            RefreshProfileCombo(this.CmbAdvSaveProfile, forceSelectActive);
            if(Context.Op == null)
                return;
            var lim = Context.Op.LastCpuPowerLimits;
            var sd = Context.Op.CachedSystemDesign;
            int defPl4 = (sd.HasValue && sd.Value.DefaultCpuPowerLimit4 > 0) ? sd.Value.DefaultCpuPowerLimit4 : 215;
            int defGpuPl = (sd.HasValue && sd.Value.DefaultCpuPowerLimitWithGpu > 0) ? sd.Value.DefaultCpuPowerLimitWithGpu : 150;

            MonitorSnapshot snap = Context.Monitor?.Current;
            int pl1 = lim.Pl1 > 0 ? lim.Pl1 : (Context.Op.LastCpuPl1Watts > 0 ? Context.Op.LastCpuPl1Watts
                : (snap != null && snap.EcEnforcedPl1 > 0 ? snap.EcEnforcedPl1 : (snap != null && snap.EcCpuPl1 > 0 ? snap.EcCpuPl1 : 150)));
            int pl2 = lim.Pl2 > 0 ? lim.Pl2 : (snap != null && snap.EcEnforcedPl2 > 0 ? snap.EcEnforcedPl2
                : (snap != null && snap.EcCpuPl2 > 0 ? snap.EcCpuPl2 : (lim.Pl1 > 0 ? lim.Pl1 : 200)));
            int pl4 = lim.Pl4 > 0 ? lim.Pl4 : (snap != null && snap.EcEnforcedPl4 > 0 ? snap.EcEnforcedPl4
                : (snap != null && snap.EcCpuPl4 > 0 ? snap.EcCpuPl4 : defPl4));
            int plG = lim.PlWithGpu > 0 ? lim.PlWithGpu : defGpuPl;

            this.StpAdvCpuPl1.SetValueSilent(BiosCpuPowerLimits.ClampPl1(pl1));
            this.StpAdvCpuPl2.SetValueSilent(BiosCpuPowerLimits.ClampPl2(pl2));
            this.StpAdvCpuPl4.SetValueSilent(BiosCpuPowerLimits.ClampPl4(pl4));
            this.StpAdvCpuGpu.SetValueSilent(BiosCpuPowerLimits.ClampPlWithGpu(plG));

            if(this.ActiveTabIndex == 4)
                UpdateAdvancedTab(lightOnly: false);
        }

        private static void SelectPillByIntTag(List<PillButton> pills, int value) {
            foreach(var pill in pills)
                pill.Selected = (pill.Tag is int iv) && iv == value;
        }

        private void SeedAdvancedControls() {
            RefreshProfileCombo(this.CmbAdvSaveProfile);
            this.BtnAdvSaveMode.Enabled = this.CmbAdvSaveProfile.Items.Count > 0;
            this.CmbAdvSaveProfile.Enabled = this.CmbAdvSaveProfile.Items.Count > 0;
            if(this.BtnAdvLoadMode != null)
                this.BtnAdvLoadMode.Enabled = this.CmbAdvSaveProfile.Items.Count > 0;

            if(!this.AdvControlsSeeded) {
                SyncAdvancedInputsFromAppliedState();
                this.AdvControlsSeeded = true;
            }
            ApplyCachedBiosDesignSummary();
            UpdateAdvModePreview();
            UpdateAdvancedTab(lightOnly: true);
        }

        private void UpdateAdvModePreview() {
            if(this.LblAdvModePreview == null || this.CmbAdvSaveProfile == null)
                return;
            ThemePalette p = HubTheme.Current;
            string name = this.CmbAdvSaveProfile.SelectedItem as string;
            var prof = ControlProtocol.FindProfile(Config.SystemProfiles, name);
            if(prof == null) {
                this.LblAdvModePreview.Text = "Saved in Mode: No profile selected";
                this.LblAdvModePreview.ForeColor = p.TextMuted;
                return;
            }
            string fan = string.IsNullOrWhiteSpace(prof.FanProgram) ? "--" : prof.FanProgram;
            string plan = string.IsNullOrWhiteSpace(prof.PowerPlan) ? "--" : prof.PowerPlan;
            this.LblAdvModePreview.Text = string.Format("Saved in '{0}': {1}  •  Fan: {2}  •  Plan: {3}",
                prof.Name, FormatProfileCpuSummary(prof), fan, plan);
            this.LblAdvModePreview.ForeColor = p.Text;
        }

        private void EventAdvLoadModeClick(object sender, EventArgs e) {
            string name = this.CmbAdvSaveProfile.SelectedItem as string;
            var prof = ControlProtocol.FindProfile(Config.SystemProfiles, name);
            if(prof == null)
                return;
            bool any = prof.CpuPl1 > 0 || (prof.CpuPl2 ?? 0) > 0 || (prof.CpuPl4 ?? 0) > 0 || (prof.CpuPlWithGpu ?? 0) > 0;
            if(prof.CpuPl1 > 0) this.StpAdvCpuPl1.SetValueSilent(BiosCpuPowerLimits.ClampPl1(prof.CpuPl1));
            if((prof.CpuPl2 ?? 0) > 0) this.StpAdvCpuPl2.SetValueSilent(BiosCpuPowerLimits.ClampPl2(prof.CpuPl2.Value));
            if((prof.CpuPl4 ?? 0) > 0) this.StpAdvCpuPl4.SetValueSilent(BiosCpuPowerLimits.ClampPl4(prof.CpuPl4.Value));
            if((prof.CpuPlWithGpu ?? 0) > 0) this.StpAdvCpuGpu.SetValueSilent(BiosCpuPowerLimits.ClampPlWithGpu(prof.CpuPlWithGpu.Value));
            UpdateSysMsg(any
                ? string.Format("Loaded saved CPU limits from '{0}' ({1})", prof.Name, FormatProfileCpuSummary(prof))
                : string.Format("Mode '{0}' leaves CPU power limits unchanged (--)", prof.Name));
        }

        private void ApplyCachedBiosDesignSummary() {
            var sd = Context.Op?.CachedSystemDesign;
            MonitorSnapshot snap = Context.Monitor?.Current;
            string liveStr = "";
            if(snap != null && (snap.EcEnforcedPl1 > 0 || snap.EcCpuPl1 > 0)) {
                int p1 = snap.EcEnforcedPl1 > 0 ? snap.EcEnforcedPl1 : snap.EcCpuPl1;
                int p2 = snap.EcEnforcedPl2 > 0 ? snap.EcEnforcedPl2 : snap.EcCpuPl2;
                int p4 = snap.EcEnforcedPl4 > 0 ? snap.EcEnforcedPl4 : snap.EcCpuPl4;
                liveStr = string.Format("  •  Live EC: {0}/{1}/{2}W", p1, p2, p4);
            }
            if(sd.HasValue) {
                int defPl4 = sd.Value.DefaultCpuPowerLimit4 > 0 ? sd.Value.DefaultCpuPowerLimit4 : 215;
                int defGpuPl = sd.Value.DefaultCpuPowerLimitWithGpu > 0 ? sd.Value.DefaultCpuPowerLimitWithGpu : 150;
                bool ext = sd.Value.SupportFlags.HasFlag(Hardware.Bios.BiosData.SysSupportFlags.ExtremeMode);
                this.LblAdvBiosInfo.Text = string.Format(
                    "BIOS Defaults: PL4 {0}W • Shared {1}W • Thermal {2} • Extreme {3}{4}",
                    defPl4, defGpuPl, sd.Value.ThermalPolicy, ext ? "Yes" : "No", liveStr);
                if(!string.IsNullOrEmpty(this.CachedBiosCapSummary))
                    this.Tip.SetToolTip(this.LblAdvBiosInfo, this.CachedBiosCapSummary);
            }
        }

        private void UpdateAdvancedTab(bool lightOnly = false) {
            UpdateHeaderModeControls();
            RefreshProfileCombo(this.CmbAdvSaveProfile);
            this.BtnAdvSaveMode.Enabled = this.CmbAdvSaveProfile.Items.Count > 0;
            this.CmbAdvSaveProfile.Enabled = this.CmbAdvSaveProfile.Items.Count > 0;
            if(this.BtnAdvLoadMode != null)
                this.BtnAdvLoadMode.Enabled = this.CmbAdvSaveProfile.Items.Count > 0;
            UpdateAdvModePreview();
            ThemePalette p = HubTheme.Current;

            MonitorSnapshot snap = Context.Monitor?.Current;
            if(snap != null && snap.GpuTelemetry.Available) {
                var gt = snap.GpuTelemetry;
                string gen = gt.PcieLinkGen > 0 ? "Gen" + gt.PcieLinkGen : "Gen?";
                string wid = gt.PcieLinkWidth > 0 ? "x" + gt.PcieLinkWidth : "x?";
                string ps  = gt.PState >= 0 ? "P" + gt.PState : "P?";
                this.LblAdvPcie.Text = string.Format(
                    "GPU Link: {0}  •  PCIe {1} {2}  •  P-State {3}  •  VRAM {4} MHz  •  {5:F0}W",
                    gt.Name, gen, wid, ps, gt.MemClockMHz, gt.PowerWatts);
            } else {
                this.LblAdvPcie.Text = "GPU Link: NVML PCIe/P-State telemetry unavailable";
            }

            if(this.LblAdvHwHealth != null) {
                if(snap != null) {
                    int p1 = snap.EcEnforcedPl1 > 0 ? snap.EcEnforcedPl1 : snap.EcCpuPl1;
                    int p2 = snap.EcEnforcedPl2 > 0 ? snap.EcEnforcedPl2 : snap.EcCpuPl2;
                    int p4 = snap.EcEnforcedPl4 > 0 ? snap.EcEnforcedPl4 : snap.EcCpuPl4;
                    int peakGpuC = snap.GpuPower.PeakTemperature;
                    string biosTmp = snap.BiosTempC > 0 ? (snap.BiosTempC + "°C") : "--";
                    this.LblAdvHwHealth.Text = string.Format(
                        "EC Active PL1/2/4: {0}/{1}/{2}W  •  BIOS Temp {3}  •  GPU Peak {4}°C  •  Adapter: {5}  •  {6}  •  FTHM 0x{7:X2}",
                        p1, p2, p4, biosTmp, peakGpuC, snap.AdapterStatus, snap.Throttling, snap.EcThermalFlags);
                    if(!string.IsNullOrEmpty(this.CachedBiosCapSummary))
                        this.Tip.SetToolTip(this.LblAdvHwHealth, this.CachedBiosCapSummary);
                } else {
                    this.LblAdvHwHealth.Text = "EC Telemetry: Waiting for hardware snapshot...";
                }
            }
            if(this.LblAdvBatHealth != null) {
                if(snap != null) {
                    int osPct = snap.BatteryPower.Available ? snap.BatteryPower.Percent : snap.EcBatteryPct;
                    string healthStr = (snap.EcBatDesignMah > 0 && snap.EcBatFullMah > 0)
                        ? string.Format("Health {0:F1}% ({1}/{2} mAh)", 100.0 * snap.EcBatFullMah / snap.EcBatDesignMah, snap.EcBatFullMah, snap.EcBatDesignMah)
                        : "Health --";
                    string elecStr = snap.EcBatVoltageMv > 0
                        ? string.Format("{0:F2}V • {1:+#;-#;0} mA", snap.EcBatVoltageMv / 1000.0, snap.EcBatCurrentMa)
                        : "-- V";
                    string chgState = snap.BatteryPower.DrainWatts >= 0.5
                        ? string.Format("-{0:F1}W drain", snap.BatteryPower.DrainWatts)
                        : (snap.BatteryPower.ChargeWatts >= 0.5 ? string.Format("+{0:F1}W chg", snap.BatteryPower.ChargeWatts) : "idle");
                    string capStr = !string.IsNullOrEmpty(this.CachedBiosCapSummary) ? (" • " + this.CachedBiosCapSummary) : "";
                    this.LblAdvBatHealth.Text = string.Format(
                        "EC Bat {0}% (OS {1}%, {2})  •  {3}  •  {4}{5}",
                        snap.EcBatteryPct, osPct, chgState, healthStr, elecStr, capStr);
                } else {
                    this.LblAdvBatHealth.Text = "Battery Health: Waiting for EC battery registers...";
                }
            }

            string activePlan = Os.GetActivePowerPlanName();
            double curTimer = Os.GetCurrentTimerResolutionMs();
            this.LblAdvPlanInfo.Text = string.Format("Active OS Plan: {0}  •  Current Kernel Timer: {1:0.00} ms",
                string.IsNullOrEmpty(activePlan) ? "(Unknown)" : activePlan, curTimer);

            RefreshAdvTargetPlanCombo();
            SyncPowerManagerControls();

            this.SuppressAdvEvents = true;
            try {
                this.SwAdvTimer.SetCheckedSilent(Os.IsHighResTimerEnabled);
                if(Context.Op != null && this.SwAdvBiosIdle != null)
                    this.SwAdvBiosIdle.SetCheckedSilent(Context.Op.LastBiosIdleMode);
                if(snap != null && this.SwAdvEcHid != null)
                    this.SwAdvEcHid.SetCheckedSilent(snap.EcHidDisabled);
                Guid targetGuid = GetSelectedAdvTargetPlanGuid();
                var tuning = targetGuid != Guid.Empty ? Os.ReadPowerPlanTuning(targetGuid) : Os.ReadActivePowerPlanTuning();
                SelectPillByIntTag(this.AdvParkPills, tuning.CoreParkingMinPct);
                SelectPillByIntTag(this.AdvEppPills, tuning.EppPct);
                SelectPillByIntTag(this.AdvHeteroPills, tuning.HeteroPolicy);
                SelectPillByIntTag(this.AdvBoostPills, tuning.BoostMode);
                SelectPillByIntTag(this.AdvAspmPills, tuning.PcieAspm);
                if(this.LblAdvTargetTuningSummary != null)
                    this.LblAdvTargetTuningSummary.Text = tuning.FormatSummary();
                ApplyCachedHeavyStateToControls();
            } finally {
                this.SuppressAdvEvents = false;
            }

            if(!lightOnly)
                QueueAdvancedHeavyRefresh(forceQuery: false);
        }

        private void SyncPowerManagerControls() {
            if(this.SwAdvPwrMgr == null)
                return;
            ThemePalette p = HubTheme.Current;
            this.SuppressAdvPwrEvents = true;
            try {
                this.SwAdvPwrMgr.SetCheckedSilent(Config.PowerMgrEnabled);
                this.StpAdvPwrFloor.SetValueSilent(Config.PowerMgrMinBatteryPct);
                this.StpAdvPwrHyst.SetValueSilent(Math.Max(HybridPowerManager.MinHysteresisPct, Math.Min(HybridPowerManager.MaxHysteresisPct, Config.PowerMgrHysteresisPct)));
                this.StpAdvPwrMinCpu.SetValueSilent(Config.PowerMgrMinCpuPl1);
                var prio = HybridPowerManager.ParsePriority(Config.PowerMgrPriority);
                foreach(var pill in this.AdvPwrPrioPills)
                    pill.Selected = (pill.Tag is HybridPowerPriority tp) && tp == prio;
            } finally {
                this.SuppressAdvPwrEvents = false;
            }

            var pm = Context.Op?.PowerManager;
            MonitorSnapshot snap = Context.Monitor?.Current;
            if(this.LblAdvPwrMgrStatus != null) {
                if(!Config.PowerMgrEnabled) {
                    this.LblAdvPwrMgrStatus.Text = "Status: Disabled — 100% unlimited (if enabled, still unlimited above "
                        + Config.PowerMgrMinBatteryPct + "% floor)";
                    this.LblAdvPwrMgrStatus.ForeColor = p.TextMuted;
                } else {
                    string liveTxt = pm != null ? pm.LastStatusText : "Armed";
                    string teleTxt = "";
                    if(snap != null && snap.BatteryPower.Available) {
                        double gpuW = snap.GpuTelemetry.Available ? snap.GpuTelemetry.PowerWatts : 0;
                        int restorePct = Math.Min(100, Config.PowerMgrMinBatteryPct + Config.PowerMgrHysteresisPct);
                        teleTxt = string.Format("  •  Bat {0}% ({1:F1}W drain)  •  GPU {2:F0}W  •  Restore {3}%",
                            snap.BatteryPower.Percent, snap.BatteryPower.DrainWatts, gpuW, restorePct);
                    }
                    this.LblAdvPwrMgrStatus.Text = "Status: " + liveTxt + teleTxt;
                    this.LblAdvPwrMgrStatus.ForeColor = (pm != null && pm.IsLimiting) ? p.AccentAmber : p.AccentGreen;
                }
            }
        }

        private void RefreshAdvTargetPlanCombo() {
            if(this.CmbAdvTargetPlan == null)
                return;

            var plans = Os.GetCuratedPowerPlans();
            Guid activeGuid = Os.GetActivePowerPlanGuid();

            bool same = this.AdvTargetPlans.Count == plans.Count;
            if(same) {
                for(int i = 0; i < plans.Count; i++) {
                    if(this.AdvTargetPlans[i].Guid != plans[i].Guid || this.AdvTargetPlans[i].IsActive != plans[i].IsActive) {
                        same = false;
                        break;
                    }
                }
            }
            if(same && this.CmbAdvTargetPlan.Items.Count > 0)
                return;

            Guid desiredGuid = this.LastAdvTargetPlanGuid != Guid.Empty ? this.LastAdvTargetPlanGuid : activeGuid;

            this.SuppressAdvTargetCombo = true;
            this.CmbAdvTargetPlan.BeginUpdate();
            try {
                this.AdvTargetPlans.Clear();
                this.CmbAdvTargetPlan.Items.Clear();
                int selIdx = 0;
                for(int i = 0; i < plans.Count; i++) {
                    this.AdvTargetPlans.Add(plans[i]);
                    this.CmbAdvTargetPlan.Items.Add(plans[i].IsActive ? (plans[i].Name + " (Active)") : plans[i].Name);
                    if(plans[i].Guid == desiredGuid)
                        selIdx = i;
                }
                if(this.CmbAdvTargetPlan.Items.Count > 0) {
                    this.CmbAdvTargetPlan.SelectedIndex = selIdx;
                    this.LastAdvTargetPlanGuid = this.AdvTargetPlans[selIdx].Guid;
                }
            } finally {
                this.CmbAdvTargetPlan.EndUpdate();
                this.SuppressAdvTargetCombo = false;
            }
        }

        private Guid GetSelectedAdvTargetPlanGuid() {
            if(this.CmbAdvTargetPlan != null && this.CmbAdvTargetPlan.SelectedIndex >= 0
                && this.CmbAdvTargetPlan.SelectedIndex < this.AdvTargetPlans.Count)
                return this.AdvTargetPlans[this.CmbAdvTargetPlan.SelectedIndex].Guid;
            return Os.GetActivePowerPlanGuid();
        }

        private string GetSelectedAdvTargetPlanName() {
            if(this.CmbAdvTargetPlan != null && this.CmbAdvTargetPlan.SelectedIndex >= 0
                && this.CmbAdvTargetPlan.SelectedIndex < this.AdvTargetPlans.Count)
                return this.AdvTargetPlans[this.CmbAdvTargetPlan.SelectedIndex].Name;
            return Os.GetActivePowerPlanName();
        }

        private void EventAdvTargetPlanChanged(object sender, EventArgs e) {
            if(this.SuppressAdvTargetCombo)
                return;
            this.LastAdvTargetPlanGuid = GetSelectedAdvTargetPlanGuid();
            UpdateAdvancedTab(lightOnly: true);
        }

        private void ApplyCachedHeavyStateToControls() {
            ApplyCachedBiosDesignSummary();
            ThemePalette p = HubTheme.Current;

            this.SwAdvCudaP2Off.Enabled = this.CachedDrsState.Available;
            this.SwAdvCudaP2Off.SetCheckedSilent(this.CachedDrsState.CudaForceP2Off);
            foreach(var pill in this.AdvNvPowerPills) {
                pill.Enabled = this.CachedDrsState.Available;
                pill.Selected = this.CachedDrsState.Available && (pill.Tag is int iv) && (uint) iv == this.CachedDrsState.PowerManagementMode;
            }

            foreach(var mp in this.AdvMuxPills)
                mp.Selected = (mp.Tag is Hardware.Bios.BiosData.GpuMode gm) && gm == this.CachedMuxMode;

            if(this.LblAdvKernelStatus != null) {
                if(this.CachedTestSigningEnabled) {
                    this.LblAdvKernelStatus.Text = string.Format(
                        "Test-Signing: ON  •  Nvpwr 225W active (Svc: {0}) — switch to Anti-Cheat for FACEIT / Vanguard",
                        this.CachedNvpwrSvcState);
                    this.LblAdvKernelStatus.ForeColor = p.AccentCyan;
                } else {
                    this.LblAdvKernelStatus.Text = string.Format(
                        "Test-Signing: OFF  •  Anti-Cheat READY (CS2 FACEIT / Vanguard)  •  Nvpwr {0} (175W stock)",
                        this.CachedNvpwrSvcState);
                    this.LblAdvKernelStatus.ForeColor = p.AccentGreen;
                }
            }
            if(this.BtnAdvAntiCheatMode != null)
                this.BtnAdvAntiCheatMode.Selected = !this.CachedTestSigningEnabled;
            if(this.BtnAdvUnlockMode != null)
                this.BtnAdvUnlockMode.Selected = this.CachedTestSigningEnabled;

            this.LblAdvVbs.Text = this.CachedVbsText;
            this.LblAdvVbs.ForeColor = this.CachedVbsState == 2 ? p.AccentAmber
                : (this.CachedVbsState == 0 ? p.AccentGreen : (this.CachedVbsState == 1 ? p.Text : p.TextMuted));

            this.LblAdvTsAudit.Text = this.CachedTsText;
            this.LblAdvTsAudit.ForeColor = string.IsNullOrEmpty(this.CachedTsIniDir)
                ? p.TextMuted
                : (this.CachedTsFindingsCount == 0 ? p.AccentGreen : p.AccentAmber);
            if(!string.IsNullOrEmpty(this.CachedTsTooltip))
                this.Tip.SetToolTip(this.LblAdvTsAudit, this.CachedTsTooltip);
            this.BtnAdvOpenTs.Enabled = !string.IsNullOrEmpty(this.CachedTsIniDir);
        }

        private void RefreshAdvancedAudit(bool forceQuery) {
            QueueAdvancedHeavyRefresh(forceQuery);
        }

        private void QueueAdvancedHeavyRefresh(bool forceQuery) {
            if(!forceQuery && (DateTime.UtcNow - this.LastAdvHeavyAuditUtc).TotalSeconds < 20) {
                this.SuppressAdvEvents = true;
                try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                return;
            }
            if(System.Threading.Interlocked.CompareExchange(ref this.AdvAsyncProbeBusy, 1, 0) != 0)
                return;

            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                try {
                    bool hadDesign = Context.Op?.CachedSystemDesign.HasValue == true;
                    Context.Op?.QueryBiosSystemDesign();

                    var drs = NvApiOc.ReadDrsState();
                    BiosData.GpuMode mux = this.CachedMuxMode;
                    try {
                        if(Context.Op != null) {
                            lock(Context.Op.HardwareLock) {
                                if(Hw.Bios != null && Hw.Bios.IsInitialized)
                                    mux = Hw.Bios.GetGpuMode();
                            }
                        }
                    } catch { }

                    int vbs = Os.GetVbsStatus();
                    string vbsTxt = vbs == 2 ? "VBS / Core Isolation: RUNNING (may reduce CPU gaming/bench FPS by ~3-8%)"
                        : (vbs == 1 ? "VBS / Core Isolation: Configured (Not Running)"
                        : (vbs == 0 ? "VBS / Core Isolation: OFF (zero virtualization overhead)" : "VBS / Core Isolation: Unknown"));

                    string tsDir = "";
                    string tsTxt = "ThrottleStop.ini not detected (checked profile LaunchExe & Desktop folders)";
                    string tsTip = tsTxt;
                    int tsCount = 0;
                    string iniPath = Os.FindThrottleStopIniPath(Config.SystemProfiles);
                    if(!string.IsNullOrEmpty(iniPath) && System.IO.File.Exists(iniPath)) {
                        tsDir = System.IO.Path.GetDirectoryName(iniPath) ?? "";
                        try {
                            string content = System.IO.File.ReadAllText(iniPath);
                            var audit = ThrottleStopIniAuditor.Analyze(content);
                            tsTxt = "ThrottleStop " + audit.Summary;
                            tsCount = audit.Findings.Count;
                            tsTip = iniPath + "\n" + (tsCount == 0
                                ? "Clean — no obvious ThrottleStop caps found on active profile."
                                : "• " + string.Join("\n• ", audit.Findings));
                        } catch {
                            tsTxt = "ThrottleStop.ini found but unreadable";
                            tsTip = iniPath;
                        }
                    }

                    bool tsEnabled = NvpwrBridge.IsTestSigningEnabled();
                    string nvpSvc = NvpwrBridge.GetDriverServiceState();
                    if(string.IsNullOrEmpty(this.CachedBiosCapSummary) && Context.Op != null) {
                        try {
                            lock(Context.Op.HardwareLock) {
                                if(Hw.Bios != null && Hw.Bios.IsInitialized) {
                                    byte hasOc = Hw.Bios.HasOverclock();
                                    byte hasUv = Hw.Bios.HasUndervoltBios();
                                    byte hasXmp = Hw.Bios.HasMemoryOverclock();
                                    this.CachedBiosCapSummary = string.Format("BIOS OC:{0} XMP:{1} UV:{2}",
                                        hasOc != 0 ? "Yes" : "No", hasXmp != 0 ? "Yes" : "No", hasUv != 0 ? "Yes" : "No");
                                }
                            }
                        } catch { }
                    }

                    this.CachedDrsState = drs;
                    this.CachedMuxMode = mux;
                    this.CachedVbsState = vbs;
                    this.CachedVbsText = vbsTxt;
                    this.CachedTsIniDir = tsDir;
                    this.CachedTsText = tsTxt;
                    this.CachedTsTooltip = tsTip;
                    this.CachedTsFindingsCount = tsCount;
                    this.CachedTestSigningEnabled = tsEnabled;
                    this.CachedNvpwrSvcState = nvpSvc;
                    this.LastAdvHeavyAuditUtc = DateTime.UtcNow;

                    if(!this.IsDisposed && this.IsHandleCreated) {
                        this.BeginInvoke((Action)(() => {
                            if(!hadDesign && Context.Op?.LastCpuPowerLimits.HasAny == false)
                                SyncAdvancedInputsFromAppliedState();
                            this.SuppressAdvEvents = true;
                            try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                        }));
                    }
                } catch {
                } finally {
                    System.Threading.Interlocked.Exchange(ref this.AdvAsyncProbeBusy, 0);
                }
            });
        }

        private void EventAdvCpuApplyClick(object sender, EventArgs e) {
            var limits = new BiosCpuPowerLimits(
                this.StpAdvCpuPl1.Value, this.StpAdvCpuPl2.Value,
                this.StpAdvCpuPl4.Value, this.StpAdvCpuGpu.Value);
            UpdateSysMsg("Applying BIOS CPU Power Limits...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.ApplyBiosCpuPowerLimits(limits, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            if(ok) UpdateOverviewTab();
                            UpdateSysMsg(msg);
                        }));
                } catch { }
            });
        }

        private void EventAdvCpuMaxClick(object sender, EventArgs e) {
            var max = BiosCpuPowerLimits.MaxPerformancePreset();
            this.StpAdvCpuPl1.SetValueSilent(max.Pl1);
            this.StpAdvCpuPl2.SetValueSilent(max.Pl2);
            this.StpAdvCpuPl4.SetValueSilent(max.Pl4);
            this.StpAdvCpuGpu.SetValueSilent(max.PlWithGpu);
            UpdateSysMsg("Applying Max CPU Power Limits...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.ApplyBiosCpuPowerLimits(max, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            if(ok) UpdateOverviewTab();
                            UpdateSysMsg(msg);
                        }));
                } catch { }
            });
        }

        private void EventAdvSaveModeClick(object sender, EventArgs e) {
            string profName = this.CmbAdvSaveProfile.SelectedItem as string;
            if(string.IsNullOrWhiteSpace(profName))
                return;
            var limits = new BiosCpuPowerLimits(
                this.StpAdvCpuPl1.Value, this.StpAdvCpuPl2.Value,
                this.StpAdvCpuPl4.Value, this.StpAdvCpuGpu.Value);
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.SaveProfileCpuPowerLimits(profName, limits, null, null, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            if(ok) {
                                SetupProfilesGrid();
                                UpdateOverviewTab();
                                UpdateAdvModePreview();
                            }
                            UpdateSysMsg(msg);
                        }));
                } catch { }
            });
        }

        private void ApplySinglePowerSetting(PowerPlanTuningValues partial, string statusMsg) {
            Guid target = GetSelectedAdvTargetPlanGuid();
            if(target == Guid.Empty)
                return;
            string planName = GetSelectedAdvTargetPlanName();
            if(Os.ApplyPowerPlanTuning(target, partial))
                UpdateSysMsg(string.Format("[{0}] {1}", planName, statusMsg));
            else
                UpdateSysMsg("Failed writing Windows Power Plan setting");
            UpdateAdvancedTab(lightOnly: true);
        }

        private void EventAdvParkPillClick(object sender, EventArgs e) {
            int val = (int)((PillButton)sender).Tag;
            var v = PowerPlanTuningValues.Unset();
            v.CoreParkingMinPct = val;
            ApplySinglePowerSetting(v, "Min Active Cores: " + val + "%");
        }

        private void EventAdvEppPillClick(object sender, EventArgs e) {
            int val = (int)((PillButton)sender).Tag;
            var v = PowerPlanTuningValues.Unset();
            v.EppPct = val;
            ApplySinglePowerSetting(v, "Intel HWP EPP: " + val + "%");
        }

        private void EventAdvHeteroPillClick(object sender, EventArgs e) {
            int val = (int)((PillButton)sender).Tag;
            var v = PowerPlanTuningValues.Unset();
            v.HeteroPolicy = val;
            ApplySinglePowerSetting(v, "Hybrid P/E Scheduler policy: " + ((PillButton)sender).Text);
        }

        private void EventAdvBoostPillClick(object sender, EventArgs e) {
            int val = (int)((PillButton)sender).Tag;
            var v = PowerPlanTuningValues.Unset();
            v.BoostMode = val;
            ApplySinglePowerSetting(v, "CPU Boost Mode: " + ((PillButton)sender).Text);
        }

        private void EventAdvAspmPillClick(object sender, EventArgs e) {
            int val = (int)((PillButton)sender).Tag;
            var v = PowerPlanTuningValues.Unset();
            v.PcieAspm = val;
            ApplySinglePowerSetting(v, "PCIe ASPM: " + ((PillButton)sender).Text);
        }

        private void EventAdvTimerToggled(object sender, EventArgs e) {
            if(this.SuppressAdvEvents)
                return;
            double curMs;
            bool next = this.SwAdvTimer.Checked;
            if(Os.SetHighResTimer(next, out curMs)) {
                Context.Op.MarkProfileModified();
                UpdateSysMsg(string.Format("High-Res Timer {0} ({1:0.00} ms)", next ? "ON" : "OFF", curMs));
            }
            UpdateAdvancedTab(lightOnly: true);
        }

        private void EventAdvPresetGamingClick(object sender, EventArgs e) {
            Guid target = GetSelectedAdvTargetPlanGuid();
            string targetName = GetSelectedAdvTargetPlanName() ?? "";
            if(target != Guid.Empty
                && (targetName.IndexOf("Min-CPU", StringComparison.OrdinalIgnoreCase) >= 0
                    || targetName.IndexOf("Power saver", StringComparison.OrdinalIgnoreCase) >= 0
                    || targetName.IndexOf("Eco", StringComparison.OrdinalIgnoreCase) >= 0)) {
                DialogResult ans = MessageBox.Show(this,
                    "The selected Target Power Plan is '" + targetName + "'. Applying Max Gaming tweaks will overwrite its CPU power-saving settings (unpark 100%, EPP 0%, aggressive boost).\n\nSwitch Target Power Plan to 'High performance' first, or continue anyway?",
                    Config.AppName + " — Protect Power Plan",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if(ans != DialogResult.Yes)
                    return;
            }
            if(target != Guid.Empty)
                Os.ApplyPowerPlanTuning(target, PowerPlanTuningValues.GamingPreset());
            double curMs;
            Os.SetHighResTimer(true, out curMs);
            Context.Op.MarkProfileModified();
            UpdateSysMsg(string.Format("[{0}] Applied Max Gaming tweaks + 0.50 ms Timer", targetName));
            UpdateAdvancedTab(lightOnly: true);
        }

        private void EventAdvPresetEcoClick(object sender, EventArgs e) {
            Guid target = GetSelectedAdvTargetPlanGuid();
            string targetName = GetSelectedAdvTargetPlanName() ?? "";
            if(target != Guid.Empty)
                Os.ApplyPowerPlanTuning(target, PowerPlanTuningValues.EcoPreset());
            double curMs;
            Os.SetHighResTimer(false, out curMs);
            Context.Op.MarkProfileModified();
            UpdateSysMsg(string.Format("[{0}] Applied Cool / Eco tweaks + Default Timer", targetName));
            UpdateAdvancedTab(lightOnly: true);
        }

        private void EventAdvCudaP2Toggled(object sender, EventArgs e) {
            if(this.SuppressAdvEvents)
                return;
            bool off = this.SwAdvCudaP2Off.Checked;
            UpdateSysMsg("Updating CUDA Force P2 State...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                NvApiOc.SetCudaForceP2Off(off, out msg);
                var drs = NvApiOc.ReadDrsState();
                this.CachedDrsState = drs;
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            this.SuppressAdvEvents = true;
                            try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                        }));
                } catch { }
            });
        }

        private void EventAdvNvPowerClick(object sender, EventArgs e) {
            int mode = (int)((PillButton)sender).Tag;
            UpdateSysMsg("Updating NVIDIA Power Mode...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                NvApiOc.SetPowerManagementMode((uint) mode, out msg);
                var drs = NvApiOc.ReadDrsState();
                this.CachedDrsState = drs;
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            this.SuppressAdvEvents = true;
                            try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                        }));
                } catch { }
            });
        }

        private void EventAdvMuxClick(object sender, EventArgs e) {
            var targetMode = (Hardware.Bios.BiosData.GpuMode)((PillButton)sender).Tag;
            DialogResult ans = MessageBox.Show(this,
                "Switching the BIOS Graphics MUX to '" + targetMode + "' updates the UEFI display routing setting and requires a full system reboot to take effect.\n\nProceed?",
                Config.AppName + " — BIOS Graphics MUX",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if(ans != DialogResult.Yes)
                return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                try {
                    lock(Context.Op.HardwareLock) {
                        Hw.BiosSet(Hw.Bios.SetGpuMode, targetMode);
                        this.CachedMuxMode = Hw.Bios.GetGpuMode();
                    }
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg("BIOS Graphics MUX set to " + targetMode + " (reboot required)");
                            this.SuppressAdvEvents = true;
                            try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                        }));
                } catch(Exception ex) {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => MessageBox.Show(this, ex.Message, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error)));
                }
            });
        }

        private void EventAdvOpenVbsClick(object sender, EventArgs e) {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("windowsdefender://coreisolation") { UseShellExecute = true });
            } catch {
                UpdateSysMsg("Could not open Windows Security Core Isolation");
            }
        }

        private void EventAdvOpenTsClick(object sender, EventArgs e) {
            if(string.IsNullOrEmpty(this.CachedTsIniDir) || !System.IO.Directory.Exists(this.CachedTsIniDir))
                return;
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + this.CachedTsIniDir + "\"") { UseShellExecute = true });
            } catch { }
        }

        private void EventAdvPwrMgrConfigChanged(object sender, EventArgs e) {
            if(this.SuppressAdvPwrEvents || Context.Op == null)
                return;
            SavePowerManagerConfigFromUi(HybridPowerManager.ParsePriority(Config.PowerMgrPriority));
        }

        private void EventAdvPwrPrioClick(object sender, EventArgs e) {
            if(this.SuppressAdvPwrEvents || Context.Op == null)
                return;
            var prio = (HybridPowerPriority)((PillButton)sender).Tag;
            SavePowerManagerConfigFromUi(prio);
        }

        private void SavePowerManagerConfigFromUi(HybridPowerPriority priority) {
            Config.PowerMgrEnabled = this.SwAdvPwrMgr.Checked;
            Config.PowerMgrMinBatteryPct = this.StpAdvPwrFloor.Value;
            Config.PowerMgrHysteresisPct = this.StpAdvPwrHyst.Value;
            Config.PowerMgrCombinedBudgetWatts = 0;
            Config.PowerMgrMinCpuPl1 = this.StpAdvPwrMinCpu.Value;
            Config.PowerMgrPriority = priority.ToString();
            Config.Save();
            Context.Op.SyncPowerManagerFromConfig();
            Context.Monitor?.RequestSample();
            SyncPowerManagerControls();
            UpdateSysMsg(Config.PowerMgrEnabled
                ? string.Format("Hybrid Drain Protection ON (Floor {0}%, Restore +{1}%, CPU Floor {2}W, {3})",
                    Config.PowerMgrMinBatteryPct, Config.PowerMgrHysteresisPct, Config.PowerMgrMinCpuPl1, priority)
                : "Hybrid Drain Protection disabled");
        }

        private void EventAdvAntiCheatModeClick(object sender, EventArgs e) {
            DialogResult ans = MessageBox.Show(this,
                "Switch to Kernel Anti-Cheat Mode (175W stock GPU)?\n\n"
                + "• Sets Windows 'testsigning OFF' (required for FACEIT AC & Riot Vanguard)\n"
                + "• Pauses Nvpwr kernel service & sets startup to Manual\n\n"
                + "A Windows reboot is required for test-signing changes to take effect. Proceed?",
                Config.AppName + " — Anti-Cheat Kernel Switch",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if(ans != DialogResult.Yes)
                return;

            UpdateSysMsg("Switching to Anti-Cheat Mode...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = NvpwrBridge.SwitchToAntiCheatMode(out msg);
                bool tsNow = NvpwrBridge.IsTestSigningEnabled();
                string svcNow = NvpwrBridge.GetDriverServiceState();
                this.CachedTestSigningEnabled = tsNow;
                this.CachedNvpwrSvcState = svcNow;
                if(ok) Context.Op.LastNvpwrWatts = 0;
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            UpdateOverviewTab();
                            this.SuppressAdvEvents = true;
                            try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                            if(ok) {
                                DialogResult rb = MessageBox.Show(this,
                                    msg + "\n\nReboot Windows now so FACEIT / Vanguard kernel anti-cheat can load cleanly?",
                                    Config.AppName + " — Reboot Required",
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                                if(rb == DialogResult.Yes)
                                    Os.RestartSystem();
                            } else {
                                MessageBox.Show(this, msg, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                } catch { }
            });
        }

        private void EventAdvUnlockModeClick(object sender, EventArgs e) {
            DialogResult ans = MessageBox.Show(this,
                "Switch to Nvpwr 225W Unlock Mode?\n\n"
                + "• Enables Windows 'testsigning ON' (note: FACEIT AC & Vanguard refuse test-signing mode)\n"
                + "• Restores Nvpwr driver auto-start & attempts live TDP driver start\n\n"
                + "A Windows reboot is required when changing from test-signing OFF. Proceed?",
                Config.AppName + " — Nvpwr 225W Kernel Switch",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if(ans != DialogResult.Yes)
                return;

            UpdateSysMsg("Switching to Nvpwr 225W Unlock Mode...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = NvpwrBridge.SwitchToNvpwrUnlockMode(out msg);
                bool tsNow = NvpwrBridge.IsTestSigningEnabled();
                string svcNow = NvpwrBridge.GetDriverServiceState();
                this.CachedTestSigningEnabled = tsNow;
                this.CachedNvpwrSvcState = svcNow;
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            UpdateOverviewTab();
                            this.SuppressAdvEvents = true;
                            try { ApplyCachedHeavyStateToControls(); } finally { this.SuppressAdvEvents = false; }
                            if(ok) {
                                DialogResult rb = MessageBox.Show(this,
                                    msg + "\n\nReboot Windows now to activate Windows test-signing and 225W Nvpwr driver?",
                                    Config.AppName + " — Reboot Required",
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                                if(rb == DialogResult.Yes)
                                    Os.RestartSystem();
                            } else {
                                MessageBox.Show(this, msg, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                } catch { }
            });
        }

        private void EventAdvBiosIdleToggled(object sender, EventArgs e) {
            if(this.SuppressAdvEvents || Context.Op == null)
                return;
            bool next = this.SwAdvBiosIdle.Checked;
            UpdateSysMsg("Setting BIOS Idle Mode...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.SetBiosIdleMode(next, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            if(!ok) this.SwAdvBiosIdle.SetCheckedSilent(!next);
                            UpdateSysMsg(msg);
                        }));
                } catch { }
            });
        }

        private void EventAdvEcHidToggled(object sender, EventArgs e) {
            if(this.SuppressAdvEvents || Context.Op == null)
                return;
            bool disabled = this.SwAdvEcHid.Checked;
            UpdateSysMsg("Updating EC XHID register...");
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.SetEcHidDisabled(disabled, out msg);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            if(!ok) this.SwAdvEcHid.SetCheckedSilent(!disabled);
                            UpdateSysMsg(msg);
                        }));
                } catch { }
            });
        }

        private void EventAdvEcInspectClick(object sender, EventArgs e) {
            using(var dlg = new GuiFormEcInspector(Context.Op))
                dlg.ShowDialog(this);
        }
#endregion

#region Settings & Duplicate Power Plan Cleanup
        private void EventCleanPowerPlansClick(object sender, EventArgs e) {
            var dupes = Os.GetDuplicatePowerPlans();
            if(dupes.Count == 0) {
                MessageBox.Show(this,
                    "Your Windows Power Plans are already clean! No duplicate or clutter plans were found.",
                    Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                UpdateSettingsTab(forceHeavy: true);
                return;
            }

            var previewNames = new System.Text.StringBuilder();
            int show = Math.Min(dupes.Count, 12);
            for(int i = 0; i < show; i++)
                previewNames.AppendLine(" • " + dupes[i].Name + " (" + dupes[i].Guid.ToString().Substring(0, 8) + "...)");
            if(dupes.Count > show)
                previewNames.AppendLine("   ...and " + (dupes.Count - show) + " more.");

            DialogResult ans = MessageBox.Show(this,
                "Found " + dupes.Count + " duplicate / unused Windows power plans:\n\n"
                + previewNames.ToString()
                + "\nYour active plan and your 4 core plans (Kryptex Min-CPU, High performance, Balanced, Power saver) will NOT be touched.\n\nRemove these unused copies now?",
                Config.AppName + " — Clean Power Plans",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);

            if(ans != DialogResult.Yes)
                return;

            int removed = 0;
            foreach(var d in dupes) {
                if(Os.DeletePowerPlan(d.Guid))
                    removed++;
            }

            UpdateSysMsg("Cleaned " + removed + " duplicate plan(s).");
            RefreshPowerPlanPills(force: true);
            UpdateSettingsTab(forceHeavy: true);
        }

        private void UpdateSettingsTab(bool forceHeavy = false) {
            this.SuppressSettingsEvents = true;
            try {
                this.SwSetCaffeine.SetCheckedSilent(Os.IsCaffeineEnabled);
                this.SwSetStayTop.SetCheckedSilent(Config.GuiStayOnTop);
                this.SwSetDynIcon.SetCheckedSilent(Context.Icon.IsDynamic);
                this.SwSetDynBg.SetCheckedSilent(Context.Icon.IsDynamicBackground);
                this.SwSetDynBg.Enabled = Context.Icon.IsDynamic;
                this.SwSetAutoConfig.SetCheckedSilent(Config.AutoConfig);
                this.SwSetStartupGpuOc.SetCheckedSilent(Config.GpuOcApplyOnStartup);
                this.SwSetCloseExit?.SetCheckedSilent(Config.GuiCloseWindowExit);
                this.SwSetAcFlicker?.SetCheckedSilent(Config.AcFlickerGuard);
                this.SwSetBatGlitch?.SetCheckedSilent(Config.BatteryGlitchGuard);
                this.SwSetDispAwake?.SetCheckedSilent(Config.DisplayOffKeepAwake);
                this.SwSetFanPipe?.SetCheckedSilent(Config.FanDataPipeServer);
                this.SwSetCtrlPipe?.SetCheckedSilent(Config.ControlPipeEnabled);
                if(this.LblSetStartupSummary != null) {
                    string acName = !string.IsNullOrWhiteSpace(Config.ActiveSystemProfile)
                        ? ("Mode: " + Config.ActiveSystemProfile)
                        : ("Fan Curve: " + (string.IsNullOrWhiteSpace(Config.FanProgramDefault) ? "(None)" : Config.FanProgramDefault));
                    string dcName = string.IsNullOrWhiteSpace(Config.FanProgramDefaultAlt) ? "(Same)" : Config.FanProgramDefaultAlt;
                    this.LblSetStartupSummary.Text = string.Format("AC: {0}  •  Battery fan curve: {1}", acName, dcName);
                }
                this.SwSetFahrenheit.SetCheckedSilent(Config.TemperatureUseFahrenheit);
                RefreshFallbackCurveCombos();
                SyncOmenKeyControls();
            } finally {
                this.SuppressSettingsEvents = false;
            }

            ThemeModePreference pref = HubTheme.ParsePreference(Config.GuiThemeMode);
            foreach(var tp in this.ThemePills)
                tp.Selected = ((ThemeModePreference)tp.Tag) == pref;

            if(!forceHeavy && (DateTime.UtcNow - this.LastSettingsHeavyRefreshUtc).TotalSeconds < 15)
                return;
            this.LastSettingsHeavyRefreshUtc = DateTime.UtcNow;

            try { this.SwSetStartup.SetCheckedSilent(Hw.TaskGet(Config.TaskId.Gui)); } catch { }

            try {
                int rawCount = Os.GetRawPowerPlans().Count;
                int dupCount = Os.GetDuplicatePowerPlans().Count;
                this.LblSetPlanCleanupInfo.Text = dupCount > 0
                    ? string.Format("Detected {0} total Windows power plans ({1} duplicate/unused plans can be removed safely).", rawCount, dupCount)
                    : string.Format("Detected {0} clean Windows power plans (0 duplicates found).", rawCount);
                this.BtnSetCleanPlans.Enabled = dupCount > 0;
            } catch { }
        }

        private void SeedFanSafetyControls() {
            if(this.SwFanPanic == null)
                return;
            this.SuppressFanSafetyEvents = true;
            try {
                this.SwFanPanic.SetCheckedSilent(Config.ThermalPanicEnabled);
                this.StpFanPanicTemp.SetValueSilent(Math.Max(65, Math.Min(98, (int) Config.ThermalPanicTemperature)));
                this.StpFanPanicHyst.SetValueSilent(Math.Max(1, Math.Min(20, (int) Config.ThermalPanicHysteresis)));
                this.SwFanSharedTemp.SetCheckedSilent(Config.FanProgramSharedTemperature);
                this.StpFanCountdown.SetValueSilent(Math.Max(30, Math.Min(120, Config.FanCountdownExtendInterval)));
                this.SwFanSuspend.SetCheckedSilent(Config.FanProgramSuspend);
                this.SwFanHbBat.SetCheckedSilent(Config.BiosHeartbeatPauseOnBattery);
                this.SwFanExtendAlways?.SetCheckedSilent(Config.FanCountdownExtendAlways);
            } finally {
                this.SuppressFanSafetyEvents = false;
            }
        }

        private void EventFanSafetyChanged(object sender, EventArgs e) {
            if(this.SuppressFanSafetyEvents)
                return;
            int trig = this.StpFanPanicTemp.Value;
            int hyst = this.StpFanPanicHyst.Value;
            if(hyst >= trig) {
                hyst = Math.Max(1, trig - 1);
                this.SuppressFanSafetyEvents = true;
                try { this.StpFanPanicHyst.SetValueSilent(hyst); } finally { this.SuppressFanSafetyEvents = false; }
            }
            Config.ThermalPanicEnabled = this.SwFanPanic.Checked;
            Config.ThermalPanicTemperature = (byte) trig;
            Config.ThermalPanicHysteresis = (byte) hyst;
            Config.FanProgramSharedTemperature = this.SwFanSharedTemp.Checked;
            Config.FanCountdownExtendInterval = this.StpFanCountdown.Value;
            Config.FanProgramSuspend = this.SwFanSuspend.Checked;
            Config.BiosHeartbeatPauseOnBattery = this.SwFanHbBat.Checked;
            if(this.SwFanExtendAlways != null)
                Config.FanCountdownExtendAlways = this.SwFanExtendAlways.Checked;
            Config.Save();
            Context.Monitor?.RequestSample();
            UpdateSysMsg("Saved EC Thermal & Cooling Safety settings");
        }

        private void SeedExtendedSettingsControls() {
            this.SuppressSettingsEvents = true;
            try {
                RefreshFallbackCurveCombos();
                SyncOmenKeyControls();
            } finally {
                this.SuppressSettingsEvents = false;
            }
        }

        private void RefreshFallbackCurveCombos() {
            if(this.CmbSetDefaultAc == null || this.CmbSetDefaultBat == null)
                return;
            var items = new List<string> { "(None)" };
            if(Config.FanProgram != null) {
                foreach(string k in Config.FanProgram.Keys) {
                    if(!string.IsNullOrWhiteSpace(k))
                        items.Add(k);
                }
            }
            SyncCurveCombo(this.CmbSetDefaultAc, items, Config.FanProgramDefault);
            SyncCurveCombo(this.CmbSetDefaultBat, items, Config.FanProgramDefaultAlt);
        }

        private static void SyncCurveCombo(ComboBox cmb, List<string> items, string currentVal) {
            if(cmb.DroppedDown)
                return;
            bool same = cmb.Items.Count == items.Count;
            if(same) {
                for(int i = 0; i < items.Count; i++) {
                    if(!string.Equals(cmb.Items[i] as string, items[i], StringComparison.Ordinal)) {
                        same = false;
                        break;
                    }
                }
            }
            if(!same) {
                cmb.BeginUpdate();
                try {
                    cmb.Items.Clear();
                    foreach(string s in items)
                        cmb.Items.Add(s);
                } finally {
                    cmb.EndUpdate();
                }
            }
            int idx = string.IsNullOrWhiteSpace(currentVal) ? 0 : cmb.FindStringExact(currentVal);
            if(idx < 0) idx = 0;
            if(cmb.SelectedIndex != idx)
                cmb.SelectedIndex = idx;
        }

        private void SyncOmenKeyControls() {
            string action = Config.KeyToggleColorPreset ? "CycleRgb"
                : (Config.KeyToggleFanProgram ? "CycleFan"
                : (Config.KeyCustomActionEnabled ? "CustomApp" : "ToggleGui"));
            foreach(var pill in this.AdvOmenKeyPills)
                pill.Selected = string.Equals((string)pill.Tag, action, StringComparison.Ordinal);

            if(this.TxtSetOmenKeyCmd != null && !this.TxtSetOmenKeyCmd.Focused)
                this.TxtSetOmenKeyCmd.Text = Config.KeyCustomActionExecCmd ?? "";
            if(this.ChkSetOmenKeyMin != null)
                this.ChkSetOmenKeyMin.Checked = Config.KeyCustomActionMinimized;
        }

        private void EventSetFallbackCurveChanged(object sender, EventArgs e) {
            if(this.SuppressSettingsEvents)
                return;
            string acSel = this.CmbSetDefaultAc.SelectedItem as string;
            string batSel = this.CmbSetDefaultBat.SelectedItem as string;
            Config.FanProgramDefault = (string.IsNullOrEmpty(acSel) || acSel == "(None)") ? "" : acSel;
            Config.FanProgramDefaultAlt = (string.IsNullOrEmpty(batSel) || batSel == "(None)") ? "" : batSel;
            Config.Save();
            UpdateSettingsTab(forceHeavy: false);
            UpdateSysMsg("Saved AC / Battery fallback fan curves");
        }

        private void EventSetGuardToggled(object sender, EventArgs e) {
            if(this.SuppressSettingsEvents)
                return;
            Config.AcFlickerGuard = this.SwSetAcFlicker.Checked;
            Config.BatteryGlitchGuard = this.SwSetBatGlitch.Checked;
            Config.DisplayOffKeepAwake = this.SwSetDispAwake.Checked;
            if(this.SwSetFanPipe != null) Config.FanDataPipeServer = this.SwSetFanPipe.Checked;
            if(this.SwSetCtrlPipe != null) Config.ControlPipeEnabled = this.SwSetCtrlPipe.Checked;
            Config.Save();
            UpdateSysMsg("Saved hardware guard & pipe settings");
        }

        private void EventSetOmenKeyActionClick(object sender, EventArgs e) {
            string mode = (string)((PillButton)sender).Tag;
            Config.KeyCustomActionEnabled = (mode == "CustomApp");
            Config.KeyToggleFanProgram = (mode == "CycleFan");
            Config.KeyToggleColorPreset = (mode == "CycleRgb");
            Config.Save();
            this.SuppressSettingsEvents = true;
            try { SyncOmenKeyControls(); } finally { this.SuppressSettingsEvents = false; }
            UpdateSysMsg("OMEN key action: " + ((PillButton)sender).Text);
        }

        private void EventSetOmenKeyBrowseClick(object sender, EventArgs e) {
            using(var dlg = new OpenFileDialog {
                Title = "Select Executable or Script for OMEN Key",
                Filter = "Executables & Scripts|*.exe;*.bat;*.cmd;*.ps1|All Files|*.*"
            }) {
                if(dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                this.SuppressSettingsEvents = true;
                try {
                    this.TxtSetOmenKeyCmd.Text = dlg.FileName;
                    Config.KeyCustomActionExecCmd = dlg.FileName;
                    Config.KeyCustomActionEnabled = true;
                    Config.KeyToggleFanProgram = false;
                    Config.KeyToggleColorPreset = false;
                    Config.Save();
                    SyncOmenKeyControls();
                } finally {
                    this.SuppressSettingsEvents = false;
                }
                UpdateSysMsg("OMEN key set to launch: " + System.IO.Path.GetFileName(dlg.FileName));
            }
        }

        private void EventSetOmenKeyCustomChanged(object sender, EventArgs e) {
            if(this.SuppressSettingsEvents)
                return;
            Config.KeyCustomActionExecCmd = this.TxtSetOmenKeyCmd != null ? (this.TxtSetOmenKeyCmd.Text ?? "").Trim() : "";
            Config.KeyCustomActionMinimized = this.ChkSetOmenKeyMin != null && this.ChkSetOmenKeyMin.Checked;
            Config.Save();
        }

        private void EventSetSchedulerClick(object sender, EventArgs e) {
            const string guiScript = @"C:\Users\Administrator\.gemini\antigravity\scratch\perf-scheduler\PerfScheduler-GUI.ps1";
            if(!System.IO.File.Exists(guiScript)) {
                MessageBox.Show(this,
                    "Performance Scheduler GUI was not found at:\n" + guiScript,
                    Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + guiScript + "\"",
                    UseShellExecute = true
                });
                UpdateSysMsg("Opened Performance Scheduler GUI");
            } catch(Exception ex) {
                MessageBox.Show(this, "Failed launching Performance Scheduler: " + ex.Message, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void EventSetOpenCfgClick(object sender, EventArgs e) {
            try {
                string path = Config.FilePath;
                if(!string.IsNullOrEmpty(path) && System.IO.File.Exists(path)) {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
                } else {
                    string dir = System.IO.Path.GetDirectoryName(path ?? Application.ExecutablePath);
                    if(!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir))
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
                }
            } catch { }
        }
#endregion

#region Form Lifecycle & Legacy Event Handlers
        private void EventFormShown(object sender, EventArgs e) {
            this.Shown -= EventFormShown;
            CheckUnknownModel();
        }

        private void CheckUnknownModel() {
            try {
                string product = Context.Op.Platform.System.GetProduct();
                if(product == "?" || Config.Models.ContainsKey(product))
                    return;

                var answer = MessageBox.Show(
                    $"Unknown Omen model detected ({product}).\n\nRun a safe read-only hardware scan to auto-configure sensors?",
                    Config.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if(answer != DialogResult.Yes)
                    return;

                if(Hw.Ec == null || !Hw.Ec.IsInitialized) {
                    MessageBox.Show("The Embedded Controller is not available.", Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var preset = OmenMon.Hardware.Platform.AutoDetector.DetectHeuristic(product);
                if(preset != null) {
                    Config.SaveModel(preset);
                    MessageBox.Show($"Auto-configuration saved for {product}.", Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                } else {
                    MessageBox.Show($"Could not auto-detect register layout for {product}. Use 'Auto-Calibrate & Diagnose...' from tray menu.",
                        Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            } catch { }
        }

        private void EventActionCopyDiag(object sender, EventArgs e) {
            try {
                string md = OmenMon.AppCli.CliOp.DiagGetMarkdown();
                Clipboard.SetText(md);
                UpdateSysMsg("Diag report copied.");
                MessageBox.Show("Diagnostic & Fan-Drop Watchdog report copied to clipboard.", Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            } catch(Exception ex) {
                MessageBox.Show("Failed to generate diagnostics: " + ex.Message, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void EventActionFanSet(object sender, EventArgs e) {
            Context.Op.ConstantSpeedActive = false;
            string mode = string.IsNullOrEmpty(this.SelectedManualFanMode) ? "Auto" : this.SelectedManualFanMode;

            int v0 = this.SldFan0Lvl.Value;
            int v1 = this.SldFan1Lvl.Value;
            bool bothMin = (v0 == this.SldFan0Lvl.Minimum && v1 == this.SldFan1Lvl.Minimum);
            bool bothMax = (v0 == this.SldFan0Lvl.Maximum && v1 == this.SldFan1Lvl.Maximum);

            if(mode == "Max" || (mode == "Const" && bothMax)) {
                bool isCurrentlyMax;
                string productId;
                lock(Context.Op.HardwareLock) {
                    isCurrentlyMax = Context.Op.Platform.Fans.GetMax();
                    productId = Context.Op.Platform.System.GetProduct();
                }
                if(!isCurrentlyMax && !GuiOp.ConfirmMaxFanIfRisky(productId)) {
                    if(mode == "Const") {
                        int safeMax = (int)(this.SldFan0Lvl.Maximum * 0.7);
                        this.SldFan0Lvl.Value = safeMax;
                        this.SldFan1Lvl.Value = safeMax;
                        v0 = safeMax;
                        v1 = safeMax;
                        bothMax = false;
                    } else {
                        this.FanOverrideDirty = false;
                        UpdateFanCtl();
                        return;
                    }
                }
            }

            BiosData.FanMode fanModeAsk = BiosData.FanMode.Default;
            if(mode != "Off" && mode != "Max" && mode != "Const") {
                string sel = this.CmbFanMode.SelectedValue as string;
                if(string.IsNullOrWhiteSpace(sel) || !Enum.TryParse(sel, true, out fanModeAsk))
                    fanModeAsk = BiosData.FanMode.Default;
            }

            lock(Context.Op.HardwareLock) {
                bool isFanMax = Context.Op.Platform.Fans.GetMax();
                bool isFanOff = Context.Op.Platform.Fans.GetOff();
                Context.Op.Program.Terminate();

                if(mode == "Off") {
                    if(!isFanOff) {
                        if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                        Context.Op.Platform.Fans.SetOff(true);
                    }
                } else if(mode == "Max") {
                    if(!isFanMax) {
                        if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                        Context.Op.Platform.Fans.SetMax(true);
                    }
                } else if(mode == "Const") {
                    if(bothMin) {
                        if(!isFanOff) Context.Op.Platform.Fans.SetOff(true);
                    } else if(bothMax) {
                        if(!isFanMax) {
                            if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                            Context.Op.Platform.Fans.SetMax(true);
                        }
                    } else {
                        if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                        if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                        Context.Op.Platform.Fans.SetLevels(new byte[] {
                            v0 == this.SldFan0Lvl.Minimum ? (byte)0 : (byte)v0,
                            v1 == this.SldFan1Lvl.Minimum ? (byte)0 : (byte)v1 });
                        Context.Op.Platform.Fans.SetMode(Context.Op.Platform.Fans.GetMode());
                    }
                } else {
                    if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                    if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                    Context.Op.Platform.Fans.SetLevels(new byte[] { Byte.MaxValue, Byte.MaxValue });
                    Context.Op.Platform.Fans.SetMode(fanModeAsk);
                }
            }

            Context.Op.MarkProfileModified();
            this.FanOverrideDirty = false;
            this.BtnFanSet.AccentColor = HubTheme.Current.AccentBlue;
            Context.Op.ConstantSpeedActive = (mode == "Const");
            Context.Monitor?.SampleNow();
            UpdateFanCtl();
            UpdateHeaderModeControls();
        }

        private void EventActionHelp(object sender, EventArgs e) {
            GuiOp.About();
            ((System.ComponentModel.CancelEventArgs)e).Cancel = true;
        }

        private void EventFormClosing(object sender, FormClosingEventArgs e) {
            if(e.CloseReason == CloseReason.UserClosing) {
                if(Config.GuiCloseWindowExit) {
                    Context.Menu?.EventActionExit(sender, e);
                    return;
                }
                e.Cancel = true;
                this.Hide();
            }
        }

        private void SetManualOverrideSelection(string mode, bool markDirty) {
            this.SelectedManualFanMode = mode ?? "";
            foreach(var pill in this.FanManualModePills)
                pill.Selected = string.Equals((string)pill.Tag, this.SelectedManualFanMode, StringComparison.Ordinal);

            this.CmbFanMode.Enabled = (this.SelectedManualFanMode == "Auto");
            bool isConst = (this.SelectedManualFanMode == "Const");
            this.SldFan0Lvl.Enabled = isConst;
            this.SldFan1Lvl.Enabled = isConst;

            ThemePalette p = HubTheme.Current;
            if(markDirty) {
                this.FanOverrideDirty = true;
                this.BtnFanSet.AccentColor = p.AccentAmber;
                this.LblFanManualNotice.Text = "Unapplied manual override — click Apply Override to switch.";
                this.LblFanManualNotice.ForeColor = p.AccentAmber;
            }
        }

        private void EventFanManualPillClick(object sender, EventArgs e) {
            string mode = (string)((PillButton)sender).Tag;
            SetManualOverrideSelection(mode, markDirty: true);
        }

        private void EventFanModeChanged(object sender, EventArgs e) {
            SetManualOverrideSelection("Auto", markDirty: true);
        }

        private void EventFanTrkChanged(object sender, EventArgs e) {
            this.LblFan0SetVal.Text = this.SldFan0Lvl.Value.ToString();
            this.LblFan1SetVal.Text = this.SldFan1Lvl.Value.ToString();
            if(((Control)sender).Enabled) {
                this.FanOverrideDirty = true;
                ThemePalette p = HubTheme.Current;
                this.BtnFanSet.AccentColor = p.AccentAmber;
                this.LblFanManualNotice.Text = "Unapplied manual fan speed — click Apply Override.";
                this.LblFanManualNotice.ForeColor = p.AccentAmber;
                try { this.CmbFanMode.SelectedValue = "Custom"; } catch { }
            }
        }

        private void EventFormVisibleChanged(object sender, EventArgs e) {
            Context.FormVisible = this.Visible;
            Context.UpdateMonitorTick = 0;
            if(this.Visible)
                UpdateAll();
            UpdateRgbPreviewTimerState();
        }
#endregion

#region Setup & Snapshot Renderers
        private void SetupFanProgsGrid() {
            this.FlowFanProgs.SuspendLayout();
            this.FlowFanProgs.Controls.Clear();
            this.FanProgPills.Clear();

            ThemePalette p = HubTheme.Current;
            foreach(string name in Config.FanProgram.Keys) {
                var pill = new PillButton {
                    Text = name,
                    Size = new Size(S(142), S(34)),
                    Margin = new Padding(0, 0, S(10), S(8)),
                    CornerRadius = 8,
                    Tag = name,
                    AccentColor = p.AccentBlue
                };
                var fpData = Config.FanProgram[name];
                string linkedPlan = ControlProtocol.ResolveFanProgramPowerPlan(fpData.PowerPlan, Config.SystemProfiles, name);
                this.Tip.SetToolTip(pill, string.Format(
                    "Fan Curve: {0}\nBIOS Fan Mode: {1}\nBIOS GPU Power: {2}\nLinked Power Plan: {3}",
                    name, fpData.FanMode, fpData.GpuPower,
                    string.IsNullOrEmpty(linkedPlan) ? "(Unchanged)" : linkedPlan));

                pill.Click += (s, e) => {
                    string targetProg = (string)((PillButton)s).Tag;
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                        string err;
                        Context.Op.SwitchFanProgramLive(targetProg, out err);
                        try {
                            if(!this.IsDisposed && this.IsHandleCreated)
                                this.BeginInvoke((Action)(() => {
                                    UpdateSysMsg(string.IsNullOrEmpty(err) ? "Fans: " + targetProg : err);
                                    Context.Monitor?.SampleNow();
                                    this.FanOverrideDirty = false;
                                    UpdateFanCtl();
                                    UpdateOverviewTab(forcePlanRefresh: true);
                                }));
                        } catch { }
                    });
                };
                this.FanProgPills.Add(pill);
                this.FlowFanProgs.Controls.Add(pill);
            }
            this.FlowFanProgs.ResumeLayout();
            ReflowFansCards();
        }

        private void ReflowFansCards() {
            if(this.FlowFanProgs == null || this.GrpFan == null || this.GrpTmp == null)
                return;
            int rows = Math.Max(1, (int)Math.Ceiling(this.FanProgPills.Count / 5.0));
            this.FlowFanProgs.Height = S(rows * 42 + 4);
            this.BtnFanEditCurves.Top = this.FlowFanProgs.Bottom + S(10);
            this.BtnFanToggleManual.Top = this.BtnFanEditCurves.Top;
            this.PnlFanManualOverride.Top = this.BtnFanEditCurves.Bottom + S(12);
            this.GrpFan.Height = this.ManualOverrideExpanded
                ? (this.PnlFanManualOverride.Bottom + S(14))
                : (this.BtnFanEditCurves.Bottom + S(18));
            this.GrpTmp.Top = this.GrpFan.Bottom + S(14);
            if(this.GrpFanSafety != null)
                this.GrpFanSafety.Top = this.GrpTmp.Bottom + S(14);
            if(this.PnlFansBottomSpacer != null && this.GrpFanSafety != null)
                this.PnlFansBottomSpacer.Top = this.GrpFanSafety.Bottom + S(8);
        }

        public void SetupFanCtl() {
            this.SldFan0Lvl.Enabled = false;
            this.SldFan1Lvl.Enabled = false;

            this.CmbFanMode.BeginUpdate();
            this.CmbFanMode.DataSource = null;
            FanModes.Clear();
            List<string> cleanModes = new List<string> { "Eco", "Quiet", "Default", "Performance", "Custom" };
            foreach(string name in cleanModes)
                FanModes.Add(new {
                    Text = Config.Locale.Get(Config.L_GUI_MENU + Gui.M_ACT + Gui.G_FAN + "Mode" + name),
                    Value = name
                });
            this.CmbFanMode.DataSource = FanModes;
            this.CmbFanMode.DisplayMember = "Text";
            this.CmbFanMode.ValueMember = "Value";
            this.CmbFanMode.EndUpdate();

            SetupFanProgsGrid();
        }

        public void SetupSys() {
            this.SysInfo = "";
            this.SysStatus = "";
            UpdateSysRtf();
        }

        public void SetupTmp() {
            for(int i = 0; i < Context.Op.Platform.Temperature.Length; i++)
                SetupTmpItem(i);
        }

        public void SetupTmpItem(int index) {
            string captionOriginal = Context.Op.Platform.Temperature[index].GetName();
            string captionLocaleId = Config.L_GUI_MAIN + Gui.G_TMP + captionOriginal;
            string captionLocalized = Config.Locale.Get(captionLocaleId);

            Label label = (Label)this.GrpTmp.Controls.Find(Gui.T_LBL + Gui.G_TMP + index.ToString() + Gui.S_CAP, true)[0];
            Label labelValue = (Label)label.Parent.Controls[label.Parent.Controls.IndexOf(label) + 1];

            bool isEcGpu = string.Equals(captionOriginal, "GPTM", StringComparison.OrdinalIgnoreCase);
            bool used = Context.Op.Platform.TemperatureUse[index];
            string niceName = isEcGpu
                ? "GPU (EC)"
                : (captionLocalized == captionLocaleId ? captionOriginal : captionLocalized);
            label.Text = used ? ("● " + niceName) : niceName;

            ThemePalette p = HubTheme.Current;
            label.Font = HubTheme.MakeFont(8.4F, FontStyle.Bold);
            label.ForeColor = used ? p.AccentBlue : p.TextDim;

            string toolTipLocaleId = Config.L_GUI_TIP + Gui.G_TMP + captionOriginal;
            string toolTipLocalized = Config.Locale.Get(toolTipLocaleId);
            string toolTip = toolTipLocalized != toolTipLocaleId ? toolTipLocalized : niceName;
            if(isEcGpu)
                toolTip += " — Embedded Controller GPU board sensor (typically reads 3-4 °C higher than NVIDIA GPU die)";
            if(!used)
                toolTip += " (Display only — not used to drive fan curve)";

            this.Tip.SetToolTip(label, toolTip);
            this.Tip.SetToolTip(labelValue, toolTip);
        }

        public void UpdateAll() {
            if(Context.Monitor != null) {
                if(Context.Monitor.Current == null)
                    Context.Monitor.SampleNow();
                else
                    Context.Monitor.RequestSample();
            }
            UpdateDpi(this.LastDpi);
            UpdateFan();
            UpdateFanCtl();
            UpdateKbd();
            UpdateSys();
            UpdateTmp();
        }

        private void UpdateDpi(int dpi) {
            this.LastDpi = dpi;
        }

        private void UpdateHeaderBar() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            ThemePalette p = HubTheme.Current;
            int wd = FanDropTracker.Instance.TotalRecoveries;
            int holds = FanDropTracker.Instance.TotalZeroTempHolds;

            if(s != null) {
                int batPct = s.BatteryPower.Available ? s.BatteryPower.Percent : s.EcBatteryPct;
                string powerLabel;
                if(s.IsFullPower) {
                    if(s.BatteryPower.Available && s.BatteryPower.DrainWatts >= 0.5)
                        powerLabel = string.Format("AC {0}% (-{1:F0}W)", batPct, s.BatteryPower.DrainWatts);
                    else if(batPct > 0)
                        powerLabel = string.Format("AC {0}%", batPct);
                    else
                        powerLabel = "AC OK";
                } else {
                    powerLabel = batPct > 0 ? string.Format("Bat {0}%", batPct) : "Battery";
                }
                this.LblSideIdentity.Text = string.Format("{0} {1} • {2}",
                    string.IsNullOrEmpty(s.Manufacturer) ? "HP" : s.Manufacturer,
                    string.IsNullOrEmpty(s.Product) ? "OMEN" : s.Product,
                    powerLabel);

                string unit = Config.TemperatureUseFahrenheit ? "°F" : "°C";
                int gpuDieOrEc = (s.GpuTelemetry.Available && s.GpuTelemetry.TempC > 0) ? s.GpuTelemetry.TempC : s.GpuTemp;
                int ct = Config.TemperatureUseFahrenheit && s.CpuTemp > 0 ? (s.CpuTemp * 9 / 5) + 32 : s.CpuTemp;
                int gt = Config.TemperatureUseFahrenheit && gpuDieOrEc > 0 ? (gpuDieOrEc * 9 / 5) + 32 : gpuDieOrEc;

                this.StatSideCpu.ValueText = string.Format("{0}{1} • {2:N0} RPM",
                    ct > 0 ? ct.ToString() : "--", unit, s.FanSpeed[0]);
                this.StatSideCpu.CustomAccentColor = s.CpuTemp >= 85 ? p.AccentRose : (s.CpuTemp >= 72 ? p.AccentAmber : p.AccentCyan);

                if(s.GpuTelemetry.Available) {
                    this.StatSideGpu.ValueText = string.Format("{0}{1} • {2:F0}W • {3} MHz",
                        gt > 0 ? gt.ToString() : "--",
                        unit, s.GpuTelemetry.PowerWatts, s.GpuTelemetry.CoreClockMHz);
                } else {
                    this.StatSideGpu.ValueText = string.Format("{0}{1} • {2:N0} RPM",
                        gt > 0 ? gt.ToString() : "--", unit, s.FanSpeed[1]);
                }
                this.StatSideGpu.CustomAccentColor = gpuDieOrEc >= 84 ? p.AccentRose : p.AccentBlue;

                string cdTxt = s.Countdown > 0 ? s.Countdown + "s" : "--";
                this.StatSideWatchdog.ValueText = (wd == 0 && holds == 0)
                    ? "Healthy • Hold " + cdTxt
                    : string.Format("{0} rec / {1} hold • {2}", wd, holds, cdTxt);
                this.StatSideWatchdog.CustomAccentColor = (s.Countdown > 15 || s.Countdown == 0) ? p.AccentGreen : p.AccentAmber;
            }
            UpdateHeaderModeControls();
        }

        private void UpdateOverviewTab(bool forcePlanRefresh = false) {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            ThemePalette p = HubTheme.Current;

            UpdateHeaderModeControls();
            UpdateProfileCardColors(p);
            RefreshPowerPlanPills(forcePlanRefresh);

            int pl1 = Context.Op.LastCpuPl1Watts > 0 ? Context.Op.LastCpuPl1Watts
                : (s != null && s.EcEnforcedPl1 > 0 ? s.EcEnforcedPl1 : (s != null ? s.EcCpuPl1 : 0));
            foreach(var b in this.Pl1Pills)
                b.Selected = ((int)b.Tag == pl1);

            bool nvpAvail = NvpwrBridge.IsAvailable();
            int nvpTarget = (s != null && s.GpuTelemetry.Available && s.GpuTelemetry.EnforcedPowerLimitWatts > 0)
                ? ((s.GpuTelemetry.EnforcedPowerLimitWatts + 2) / 5) * 5
                : (Context.Op.LastNvpwrWatts > 0 ? Context.Op.LastNvpwrWatts : NvpwrBridge.GetSavedTargetWatts());
            foreach(var b in this.NvpwrPills) {
                b.Visible = nvpAvail;
                b.Selected = ((int)b.Tag == nvpTarget);
            }
            if(this.BtnOvAntiCheatNote != null) {
                this.BtnOvAntiCheatNote.Visible = !nvpAvail;
                if(!nvpAvail)
                    this.BtnOvAntiCheatNote.Text = this.CachedTestSigningEnabled ? "Unlock Needs Nvpwr" : "Anti-Cheat: 175W Max";
            }

            if(s != null) {
                string unit = Config.TemperatureUseFahrenheit ? "°F" : "°C";
                int ct = Config.TemperatureUseFahrenheit && s.CpuTemp > 0 ? (s.CpuTemp * 9 / 5) + 32 : s.CpuTemp;
                int gpuDieOrEc = (s.GpuTelemetry.Available && s.GpuTelemetry.TempC > 0) ? s.GpuTelemetry.TempC : s.GpuTemp;
                int gt = Config.TemperatureUseFahrenheit && gpuDieOrEc > 0 ? (gpuDieOrEc * 9 / 5) + 32 : gpuDieOrEc;

                int ecP1 = s.EcEnforcedPl1 > 0 ? s.EcEnforcedPl1 : s.EcCpuPl1;
                string plPart = ecP1 > 0 ? (" • " + ecP1 + "W") : "";
                string loadPart = s.OsRamTotalGb > 0 ? string.Format(" • {0}% • {1:F1}G", s.OsCpuLoadPct, s.OsRamUsedGb) : "";
                this.LblOvCpuSummary.Text = string.Format("CPU {0}{1} • {2:N0} RPM{3}{4}",
                    ct, unit, s.FanSpeed[0], plPart, loadPart);

                string pwrPart = s.GpuTelemetry.EnforcedPowerLimitWatts > 0
                    ? string.Format("{0:F0}/{1}W", s.GpuTelemetry.PowerWatts, s.GpuTelemetry.EnforcedPowerLimitWatts)
                    : string.Format("{0:F0}W", s.GpuTelemetry.PowerWatts);
                this.LblOvGpuSummary.Text = s.GpuTelemetry.Available
                    ? string.Format("GPU {0}{1} • {2} • {3} MHz • {4}%",
                        gt, unit, pwrPart, s.GpuTelemetry.CoreClockMHz, s.GpuTelemetry.GpuUtilPct)
                    : string.Format("GPU {0}{1} • Fan {2:N0} RPM", gt, unit, s.FanSpeed[1]);

                string curGpuPwr = s.GpuCustomTgp == BiosData.GpuCustomTgp.Off ? "Minimum"
                    : (s.GpuPpab == BiosData.GpuPpab.On ? "Maximum" : "Medium");
                foreach(var b in this.GpuPowerPills)
                    b.Selected = string.Equals((string)b.Tag, curGpuPwr, StringComparison.OrdinalIgnoreCase);
            }

            int curHz = Os.GetRefreshRate();
            foreach(var rp in this.RefreshPills)
                rp.Selected = ((int)rp.Tag == curHz);
        }

        private void UpdateGpuOcTab() {
            RefreshOcProfileCombo();
            UpdateOcDirtyIndicator();
            UpdateHeaderModeControls();
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null || !s.GpuTelemetry.Available)
                return;

            var gt = s.GpuTelemetry;
            string capStr = gt.ThermalGuardCapMHz > 0
                ? "  •  Guard " + gt.ThermalGuardCapMHz + " MHz"
                : (gt.AppliedMaxClockMHz > 0 ? "  •  Cap " + gt.AppliedMaxClockMHz + " MHz" : "");
            string tempStr = gt.TargetMaxTempC > 0
                ? string.Format("  •  Limit {0}°C ({1})", gt.TargetMaxTempC,
                    (gt.HwTempPolicySupported && gt.TargetMaxTempC >= gt.HwTempLimitMinC) ? "HW" : "Guard")
                : "";
            this.LblOcBanner.Text = string.Format("{0}  •  {1} / {2} MHz  •  {3:F0}W  •  {4}°C  •  OC {5:+#;-#;0}/{6:+#;-#;0}{7}{8}",
                gt.Name, gt.CoreClockMHz, gt.MemClockMHz, gt.PowerWatts, gt.TempC,
                gt.AppliedCoreOffsetMHz, gt.AppliedMemOffsetMHz, capStr, tempStr);

            if(this.LblOcBannerSub != null) {
                ThemePalette p = HubTheme.Current;
                string vram = gt.VramTotalMB > 0
                    ? string.Format("{0:F1}/{1:F1} GB ({2}%)", gt.VramUsedMB / 1024.0, gt.VramTotalMB / 1024.0, gt.MemUtilPct)
                    : "--";
                string tdp = gt.EnforcedPowerLimitWatts > 0 ? (gt.EnforcedPowerLimitWatts + "W") : "--";
                string pcie = (gt.PcieLinkGen > 0 && gt.PcieLinkWidth > 0)
                    ? string.Format("Gen{0} x{1} P{2}", gt.PcieLinkGen, gt.PcieLinkWidth, gt.PState >= 0 ? gt.PState.ToString() : "?")
                    : "--";
                string throt = GpuOcLogic.FormatThrottleReasons(gt.ThrottleReasons);
                this.LblOcBannerSub.Text = string.Format(
                    "GPU Load {0}%  •  VRAM {1}  •  Enforced TDP {2}  •  PCIe {3}  •  Throttle: {4}",
                    gt.GpuUtilPct, vram, tdp, pcie, throt);
                bool serious = (gt.ThrottleReasons & ~0x01UL) != 0UL;
                this.LblOcBannerSub.ForeColor = (gt.ThrottleReasons & (0x08UL | 0x20UL | 0x40UL | 0x80UL)) != 0UL
                    ? p.AccentRose
                    : (serious ? p.AccentAmber : p.AccentGreen);
            }
        }

        public void UpdateFan() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            ThemePalette p = HubTheme.Current;
            try {
                this.LblFan0Val.Text = s.FanSpeed[0].ToString(Config.FormatFanSpeed) + " RPM";
                this.LblFan1Val.Text = s.FanSpeed[1].ToString(Config.FormatFanSpeed) + " RPM";
            } catch { }

            try {
                if(!this.SldFan0Lvl.Enabled) {
                    int v0 = Conv.GetConstrained(s.FanLevel[0], this.SldFan0Lvl.Minimum, this.SldFan0Lvl.Maximum);
                    this.SldFan0Lvl.SetValueSilent(v0);
                    this.LblFan0SetVal.Text = v0.ToString();
                }
                if(!this.SldFan1Lvl.Enabled) {
                    int v1 = Conv.GetConstrained(s.FanLevel[1], this.SldFan1Lvl.Minimum, this.SldFan1Lvl.Maximum);
                    this.SldFan1Lvl.SetValueSilent(v1);
                    this.LblFan1SetVal.Text = v1.ToString();
                }
            } catch { }

            try {
                this.BarFan0Rte.Value = s.FanRate[0];
                this.BarFan1Rte.Value = s.FanRate[1];
                this.LblFan0Rte.Text = s.FanRate[0] + "%";
                this.LblFan1Rte.Text = s.FanRate[1] + "%";
            } catch { }

            this.LblFanCountdown.Text = s.Countdown > 0 ? "EC Hold: " + s.Countdown + "s" : "EC Hold: --";
            this.LblFanCountdown.ForeColor = s.Countdown > 15 ? p.AccentGreen : p.AccentAmber;

            foreach(var fp in this.FanProgPills)
                fp.Selected = s.ProgramEnabled && string.Equals((string)fp.Tag, s.ProgramName, StringComparison.OrdinalIgnoreCase);

            if(!this.FanOverrideDirty && !this.CmbFanMode.DroppedDown)
                try { this.CmbFanMode.SelectedValue = Enum.GetName(typeof(BiosData.FanMode), s.Mode); } catch { }

            UpdateHeaderBar();
        }

        public void UpdateFanCtl() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            ThemePalette p = HubTheme.Current;
            foreach(var fp in this.FanProgPills)
                fp.Selected = s.ProgramEnabled && string.Equals((string)fp.Tag, s.ProgramName, StringComparison.OrdinalIgnoreCase);

            if(!this.FanOverrideDirty) {
                if(s.ProgramEnabled) {
                    SetManualOverrideSelection("", markDirty: false);
                    this.LblFanManualNotice.Text = "Curve '" + s.ProgramName + "' active — applying manual override pauses it.";
                    this.LblFanManualNotice.ForeColor = p.TextMuted;
                } else {
                    string liveMode = s.Off ? "Off" : (s.Max ? "Max" : (this.SelectedManualFanMode == "Const" ? "Const" : "Auto"));
                    SetManualOverrideSelection(liveMode, markDirty: false);
                    this.LblFanManualNotice.Text = "Manual override active (" + liveMode + ").";
                    this.LblFanManualNotice.ForeColor = p.AccentCyan;
                }
                this.BtnFanSet.AccentColor = p.AccentBlue;
            }
            Context.Op.ConstantSpeedActive = !s.ProgramEnabled && (this.SelectedManualFanMode == "Const");
        }

        public void UpdateKbd() {
            UpdateRgbTab();
        }

        public void UpdateSys() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            this.SysInfo = string.Format("{0} {1} | {2}", s.Manufacturer, s.Product, s.IsFullPower ? "AC OK" : "Battery");
            UpdateHeaderBar();
            if(this.ActiveTabIndex == 0) UpdateOverviewTab();
            else if(this.ActiveTabIndex == 1) UpdateGpuOcTab();
            else if(this.ActiveTabIndex == 4) UpdateAdvancedTab(lightOnly: true);
            else if(this.ActiveTabIndex == 5) UpdateSettingsTab(forceHeavy: false);
        }

        public void UpdateSysMsg(string message = "") {
            if(!string.IsNullOrEmpty(message)) {
                this.SysStatus = StripRtfTokens(message);
                UpdateSysRtf();
            }
        }

        private static string StripRtfTokens(string s) {
            if(string.IsNullOrEmpty(s)) return "";
            return s.Replace(Conv.RTF_CF1, "").Replace(Conv.RTF_CF2, "").Replace(Conv.RTF_CF3, "")
                    .Replace(Conv.RTF_CF4, "").Replace(Conv.RTF_CF5, "").Replace(Conv.RTF_CF6, "")
                    .Replace(Conv.RTF_SUB1, "").Replace(Conv.RTF_SUBSUP0, "").Replace(Conv.RTF_LINE, " ");
        }

        private void UpdateSysRtf() {
            string msg = StripRtfTokens(!string.IsNullOrEmpty(this.SysStatus) ? this.SysStatus : (this.SysInfo ?? "")).Trim();
            if(this.LblStatusToast != null)
                this.LblStatusToast.Text = msg;
        }

        public void UpdateTmp() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null || s.TempValue == null)
                return;

            for(int i = 0; i < Context.Op.Platform.Temperature.Length && i < s.TempValue.Length; i++)
                UpdateTmpItem(i, s);
        }

        private void UpdateTmpItem(int index, MonitorSnapshot s) {
            string prefix = Gui.T_LBL + Gui.G_TMP + index.ToString();
            int value = s.TempValue[index];
            PlatformData.ValueTrend valueTrend = s.TempTrend[index];

            Label labelCaption = (Label)this.GrpTmp.Controls.Find(prefix + Gui.S_CAP, true)[0];
            Label labelValue = (Label)labelCaption.Parent.Controls[labelCaption.Parent.Controls.IndexOf(labelCaption) + 1];

            ThemePalette p = HubTheme.Current;
            bool used = Context.Op.Platform.TemperatureUse[index];
            labelCaption.ForeColor = (used && value > 0) ? p.AccentBlue : p.TextDim;

            int displayValue = Config.TemperatureUseFahrenheit && value > 0
                ? (value * 9 / 5) + 32 : value;
            string tempUnit = Config.TemperatureUseFahrenheit ? "°F" : "°C";

            labelValue.Text = value == 0 ? "--" :
                displayValue.ToString() + tempUnit
                + (valueTrend == PlatformData.ValueTrend.Unchanged ? ""
                    : valueTrend == PlatformData.ValueTrend.Ascending ? " ▲" : " ▼");

            if(value >= 85)
                labelValue.ForeColor = p.AccentRose;
            else if(value >= 70)
                labelValue.ForeColor = p.AccentAmber;
            else if(used && value > 0)
                labelValue.ForeColor = p.Text;
            else
                labelValue.ForeColor = p.TextDim;
        }
#endregion

    }

}
