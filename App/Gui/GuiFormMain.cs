  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy
// Dark-Mode Control Hub & Native GPU OC UI © 2026 AntoineSakkalis

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OmenMon.External;
using OmenMon.Hardware.Bios;
using OmenMon.Hardware.Gpu;
using OmenMon.Hardware.Platform;
using OmenMon.Library;

namespace OmenMon.AppGui {

    // The main GUI form — Control Hub backend & snapshot renderer
    public partial class GuiFormMain : Form {

#region Variables
        private ColorDialogEx ColorPicker;
        private List<Object> ColorPresets;
        private List<Object> FanModes;
        private List<Object> FanPrograms;
        private Font FigureFont;
        internal GuiKbd Kbd;
        private int LastDpi;
        private string SysInfo;
        private string SysStatus;
        private GuiTray Context;
        private System.ComponentModel.IContainer Components;
        private bool OcInputsSeeded;
        private bool RefreshPopulated;
        private DateTime LastPlansRefreshUtc = DateTime.MinValue;
#endregion

#region Construction & Disposal
        public GuiFormMain() {

            this.Context = GuiTray.Context;
            this.Components = new System.ComponentModel.Container();

            ColorPresets = new List<Object>();
            FanModes = new List<Object>();
            FanPrograms = new List<Object>();

            Initialize();
            Gui.EnableDarkTitleBar(this.Handle);

            this.LastDpi = (int) Gui.GetDeviceContextDpi(IntPtr.Zero);

            if(Context.Op.Platform.System.GetKbdBacklightSupport()
                && Context.Op.Platform.System.GetKbdColorSupport()) {
                this.Kbd = new GuiKbd(this.Context);
                this.PicKbd.Image = Kbd.GetImage();
                this.ColorPicker = new ColorDialogEx(UpdateKbdCallback);
                this.ColorPicker.CustomColors = Kbd.UpdateColorPicker(Config.GuiColorPickerCustom);
            } else {
                this.PicKbd.Image = OmenMon.Resources.KeyboardOff;
            }

            SetupProfilesGrid();
            SetupRefreshRates();
            SetupFanCtl();
            SetupSys();
            SetupTmp();
            SeedGpuOcControls();

            UpdateAll();

            UpdateSysMsg(
                Conv.RTF_CF6 + Config.AppName + " "
                + Conv.RTF_CF5 + Config.AppVersion + " "
                + Conv.RTF_CF2 + "Control Hub Ready");

        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            Gui.EnableDarkTitleBar(this.Handle);
        }

        protected override void Dispose(bool isDisposing) {
            if(isDisposing && Components != null)
                Components.Dispose();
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

#region Overview, Profiles & GPU OC Actions
        private void SetupProfilesGrid() {
            this.FlowProfiles.SuspendLayout();
            this.FlowProfiles.Controls.Clear();
            this.ProfileCards.Clear();

            var profiles = Config.SystemProfiles;
            if(profiles == null || profiles.Count == 0) {
                this.FlowProfiles.Controls.Add(new Label {
                    Text = "No <SystemProfiles> defined in OmenMon.xml.",
                    AutoSize = true,
                    ForeColor = ThemeMuted,
                    Margin = new Padding(6)
                });
                this.FlowProfiles.ResumeLayout();
                return;
            }

            foreach(var prof in profiles) {
                if(prof == null || string.IsNullOrWhiteSpace(prof.Name))
                    continue;

                var card = new Panel {
                    Size = new Size(152, 122),
                    Margin = new Padding(0, 0, 8, 8),
                    BackColor = ThemeSurface,
                    Cursor = Cursors.Hand,
                    Tag = prof.Name
                };
                card.Paint += (s, e) => {
                    Panel p = (Panel) s;
                    bool isActive = string.Equals(p.Tag as string, Context.Op.ActiveProfileName, StringComparison.OrdinalIgnoreCase);
                    Color border = isActive ? ThemeAccentBlue : ThemeBorder;
                    using(var pen = new Pen(border, isActive ? 2 : 1))
                        e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                };

                var lblName = new Label {
                    Text = prof.Name,
                    Location = new Point(8, 8),
                    Size = new Size(136, 20),
                    ForeColor = ThemeText,
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };

                var lines = new List<string>();
                if(!string.IsNullOrEmpty(prof.FanProgram)) lines.Add("Fan: " + prof.FanProgram);
                if(!string.IsNullOrEmpty(prof.PowerPlan)) lines.Add("Plan: " + (prof.PowerPlan.Length > 15 ? prof.PowerPlan.Substring(0, 15) : prof.PowerPlan));
                if(prof.CpuPl1 > 0) lines.Add("PL1: " + prof.CpuPl1 + "W");
                if(prof.GpuCoreOffset.HasValue || prof.GpuMemOffset.HasValue)
                    lines.Add(string.Format("OC: {0:+#;-#;0}/{1:+#;-#;0}", prof.GpuCoreOffset ?? 0, prof.GpuMemOffset ?? 0));
                if(prof.NvpwrWatts > 0) lines.Add("TDP: " + prof.NvpwrWatts + "W");

                var lblDetails = new Label {
                    Text = string.Join("\n", lines),
                    Location = new Point(8, 30),
                    Size = new Size(136, 66),
                    ForeColor = ThemeMuted,
                    Font = new Font("Segoe UI", 7.8F),
                    Cursor = Cursors.Hand
                };

                var lblBadge = new Label {
                    Text = "CLICK TO APPLY",
                    Name = "Badge",
                    Location = new Point(8, 99),
                    Size = new Size(136, 16),
                    ForeColor = ThemeDim,
                    Font = new Font("Segoe UI", 7.2F, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };

                EventHandler onClick = (s, e) => {
                    string targetName = card.Tag as string;
                    UpdateSysMsg("Switching profile to " + targetName + "...");
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                        string msg;
                        Context.Op.ApplySystemProfile(targetName, out msg);
                        try {
                            if(!this.IsDisposed && this.IsHandleCreated)
                                this.BeginInvoke((Action)(() => {
                                    UpdateSysMsg(msg);
                                    UpdateOverviewTab();
                                    SeedGpuOcControls(force: true);
                                }));
                        } catch { }
                    });
                };

                card.Click += onClick;
                lblName.Click += onClick;
                lblDetails.Click += onClick;
                lblBadge.Click += onClick;

                card.Controls.AddRange(new Control[] { lblName, lblDetails, lblBadge });
                this.ProfileCards.Add(card);
                this.FlowProfiles.Controls.Add(card);
            }

            this.FlowProfiles.ResumeLayout();
        }

        private void SetupRefreshRates() {
            if(this.RefreshPopulated)
                return;
            this.RefreshPopulated = true;
            try {
                var rates = Os.GetAvailableRefreshRates();
                this.CmbOvRefresh.Items.Clear();
                foreach(int hz in rates)
                    this.CmbOvRefresh.Items.Add(hz + " Hz");
                int cur = Os.GetRefreshRate();
                int idx = this.CmbOvRefresh.Items.IndexOf(cur + " Hz");
                if(idx >= 0)
                    this.CmbOvRefresh.SelectedIndex = idx;
            } catch { }
        }

        private void SeedGpuOcControls(bool force = false) {
            if(this.OcInputsSeeded && !force)
                return;
            this.OcInputsSeeded = true;

            bool avail = NvApiOc.IsAvailable;
            this.TrkOcCore.Enabled = avail;
            this.NumOcCore.Enabled = avail;
            this.TrkOcMem.Enabled  = avail;
            this.NumOcMem.Enabled  = avail;
            this.ChkOcCapEnable.Enabled = avail;
            this.BtnOcApply.Enabled = avail;
            this.BtnOcSaveStartup.Enabled = avail;
            this.BtnOcReset.Enabled = avail;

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
            SetOcInputs(core, mem, cap);
            this.ChkOcStartup.Checked = Config.GpuOcApplyOnStartup;
        }

        private void EventOvCpuPl1Click(object sender, EventArgs e) {
            int watts = (int) ((Button) sender).Tag;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string err;
                bool ok = Context.Op.SetCpuPowerLimit1(watts, out err);
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(ok ? "CPU PL1 set to " + watts + " W" : "CPU PL1 error: " + err);
                            UpdateOverviewTab();
                        }));
                } catch { }
            });
        }

        private void EventOvPowerPlanApply(object sender, EventArgs e) {
            if(this.CmbOvPowerPlan.SelectedItem is PowerPlanItem item) {
                string rName; Guid rGuid;
                if(Os.SetPowerPlan(item.Guid, out rName, out rGuid, item.Name)) {
                    Context.Op.ActiveProfileName = "";
                    UpdateSysMsg("Windows Power Plan set to " + rName);
                    UpdateOverviewTab();
                }
            }
        }

        private void EventOvGpuPowerClick(object sender, EventArgs e) {
            string lvlName = (string) ((Button) sender).Tag;
            BiosData.GpuPowerLevel lvl;
            if(!Enum.TryParse(lvlName, true, out lvl))
                return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                lock(Context.Op.HardwareLock)
                    Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(lvl));
                Context.Monitor?.SampleNow();
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg("BIOS GPU Power set to " + lvl);
                            UpdateOverviewTab();
                        }));
                } catch { }
            });
        }

        private void EventOvNvpwrClick(object sender, EventArgs e) {
            int watts = (int) ((Button) sender).Tag;
            Guid active = Os.GetActivePowerPlanGuid();
            UpdateSysMsg(watts == 175 ? "Restoring Nvpwr 175W stock..." : "Applying Nvpwr " + watts + "W...");
            NvpwrBridge.ApplyTargetAsync(watts, active, (ok, msg) => {
                if(ok)
                    Context.Op.LastNvpwrWatts = watts;
                try {
                    if(!this.IsDisposed && this.IsHandleCreated)
                        this.BeginInvoke((Action)(() => {
                            UpdateSysMsg(msg);
                            UpdateOverviewTab();
                        }));
                } catch { }
            });
        }

        private void EventOvRefreshChanged(object sender, EventArgs e) {
            string txt = this.CmbOvRefresh.SelectedItem as string;
            if(string.IsNullOrEmpty(txt))
                return;
            int hz;
            if(int.TryParse(txt.Replace("Hz", "").Trim(), out hz)) {
                Os.SetRefreshRate(hz);
                UpdateSysMsg("Display refresh rate set to " + hz + " Hz");
            }
        }

        private GpuOcSettings ReadOcInputs() {
            int cap = this.ChkOcCapEnable.Checked ? (int) this.NumOcCap.Value : 0;
            return new GpuOcSettings((int) this.NumOcCore.Value, (int) this.NumOcMem.Value, cap);
        }

        private void EventOcApplyClick(object sender, EventArgs e) {
            var target = ReadOcInputs();
            string msg;
            bool ok = Context.Op.ApplyGpuOc(target, false, out msg);
            this.LblOcStatus.Text = msg;
            this.LblOcStatus.ForeColor = ok ? ThemeAccentGreen : ThemeAccentRose;
            UpdateSysMsg(msg);
            Context.Monitor?.SampleNow();
            UpdateGpuOcTab();
        }

        private void EventOcSaveStartupClick(object sender, EventArgs e) {
            var target = ReadOcInputs();
            Config.GpuOcApplyOnStartup = this.ChkOcStartup.Checked || !GpuOcLogic.IsStock(target);
            this.ChkOcStartup.Checked = Config.GpuOcApplyOnStartup;

            string msg;
            bool ok = Context.Op.ApplyGpuOc(target, true, out msg);
            this.LblOcStatus.Text = msg;
            this.LblOcStatus.ForeColor = ok ? ThemeAccentGreen : ThemeAccentRose;
            UpdateSysMsg(msg);
            Context.Monitor?.SampleNow();
            UpdateGpuOcTab();
        }

        private void EventOcResetClick(object sender, EventArgs e) {
            SetOcInputs(0, 0, 0);
            string msg;
            bool ok = NvApiOc.ResetToStock(out msg);
            if(ok && this.ChkOcStartup.Checked) {
                Config.GpuOcCoreOffset = 0;
                Config.GpuOcMemOffset = 0;
                Config.GpuOcMaxClock = 0;
                Config.GpuOcApplyOnStartup = false;
                this.ChkOcStartup.Checked = false;
                Config.Save();
            }
            this.LblOcStatus.Text = msg;
            this.LblOcStatus.ForeColor = ok ? ThemeAccentGreen : ThemeAccentRose;
            UpdateSysMsg(msg);
            Context.Monitor?.SampleNow();
            UpdateGpuOcTab();
        }

        private sealed class PowerPlanItem {
            public Guid Guid;
            public string Name;
            public override string ToString() { return this.Name; }
        }
#endregion

#region Form Lifecycle & Existing Event Actions (Preserved)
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
                UpdateSysMsg("Diagnostic & Watchdog report copied to clipboard.");
                MessageBox.Show("Diagnostic & Fan-Drop Watchdog report copied to clipboard.", Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            } catch(Exception ex) {
                MessageBox.Show("Failed to generate diagnostics: " + ex.Message, Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void EventActionBacklight(object sender, EventArgs e) {
            if(Kbd != null)
                Kbd.SetBacklight(!this.ChkKbdBacklight.Checked);
            else
                Context.Op.Platform.System.SetKbdBacklight(!this.ChkKbdBacklight.Checked);
            UpdateKbd();
        }

        private void EventActionColorPresetDel(object sender, EventArgs e) {
            if(this.CmbKbdColorPreset.SelectedValue == null || (string) this.CmbKbdColorPreset.SelectedValue == "")
                MessageBox.Show(this,
                    Config.Locale.Get(Config.L_GUI_MAIN + "KbdColorPresetDelNoSel"),
                    Config.Locale.Get(Config.L_GUI_MAIN + "KbdColorPresetDel"),
                    MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            else if(MessageBox.Show(this,
                Config.Locale.Get(Config.L_GUI_MAIN + "KbdColorPresetDelPrompt") + ": "
                    + ((object) this.CmbKbdColorPreset.SelectedItem).GetType().GetProperty("Text").GetValue(this.CmbKbdColorPreset.SelectedItem, null)
                    + Environment.NewLine + Config.Locale.Get(Config.L_GUI_MAIN + "KbdColorPresetDelConfirm"),
                Config.Locale.Get(Config.L_GUI_MAIN + "KbdColorPresetDel"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Asterisk, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                Config.ColorPreset.Remove((string) this.CmbKbdColorPreset.SelectedValue);

            Context.Menu.Create();
            this.CmbKbdColorPreset.DataSource = null;
            UpdateKbd();
            Config.Save();
        }

        private void EventActionColorPresetSet(object sender, EventArgs e) {
            string name;
            if((name = Gui.ShowPromptInputText(
                Config.Locale.Get(Config.L_GUI_MAIN + Gui.G_KBD + "ColorPresetAdd"),
                Config.Locale.Get(Config.L_GUI_MAIN + Gui.G_KBD + "ColorPresetAddValueDefault"),
                this)) != "")
                Config.ColorPreset[name] = new BiosData.ColorTable(Kbd.GetColors(), true);

            Context.Menu.Create();
            this.CmbKbdColorPreset.DataSource = null;
            UpdateKbd();
            Config.Save();
        }

        private void EventActionFanSet(object sender, EventArgs e) {
            bool isFanMax = Context.Op.Platform.Fans.GetMax();
            bool isFanOff = Context.Op.Platform.Fans.GetOff();
            Context.Op.ConstantSpeedActive = false;

            if(this.RdoFanProg.Checked) {
                if(this.CmbFanProg.SelectedValue != null
                    && (string) this.CmbFanProg.SelectedValue != ""
                    && Config.FanProgram.ContainsKey((string) this.CmbFanProg.SelectedValue)) {
                    if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                    if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                    lock(Context.Op.HardwareLock)
                        Context.Op.Program.Run((string) this.CmbFanProg.SelectedValue);
                    Context.Op.ActiveProfileName = "";
                    Context.Monitor?.ResetProgramTick();
                } else {
                    MessageBox.Show(this,
                        Config.Locale.Get(Config.L_GUI_MAIN + Gui.G_FAN + "ProgSetNoSel"),
                        Config.Locale.Get(Config.L_GUI_MAIN + Gui.G_FAN + "ProgSet"),
                        MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                }
            } else if(this.RdoFanOff.Checked) {
                lock(Context.Op.HardwareLock)
                    Context.Op.Program.Terminate();
                Context.Op.ActiveProfileName = "";
                if(!isFanOff) {
                    if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                    Context.Op.Platform.Fans.SetOff(true);
                }
            } else if(this.RdoFanMax.Checked) {
                lock(Context.Op.HardwareLock)
                    Context.Op.Program.Terminate();
                Context.Op.ActiveProfileName = "";
                if(!isFanMax) {
                    if(!GuiOp.ConfirmMaxFanIfRisky(Context.Op.Platform.System.GetProduct())) {
                        UpdateFanCtl();
                        return;
                    }
                    if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                    Context.Op.Platform.Fans.SetMax(true);
                }
            } else if(this.RdoFanConst.Checked) {
                lock(Context.Op.HardwareLock)
                    Context.Op.Program.Terminate();
                Context.Op.ActiveProfileName = "";

                if(this.TrkFan0Lvl.Value == this.TrkFan0Lvl.Minimum
                    && this.TrkFan1Lvl.Value == this.TrkFan1Lvl.Minimum) {
                    if(!isFanOff) Context.Op.Platform.Fans.SetOff(true);
                } else if(this.TrkFan0Lvl.Value == this.TrkFan0Lvl.Maximum
                    && this.TrkFan1Lvl.Value == this.TrkFan1Lvl.Maximum) {
                    if(!GuiOp.ConfirmMaxFanIfRisky(Context.Op.Platform.System.GetProduct())) {
                        int safeMax = (int) (this.TrkFan0Lvl.Maximum * 0.7);
                        this.TrkFan0Lvl.Value = safeMax;
                        this.TrkFan1Lvl.Value = safeMax;
                    }
                    if(!isFanMax && this.TrkFan0Lvl.Value == this.TrkFan0Lvl.Maximum
                        && this.TrkFan1Lvl.Value == this.TrkFan1Lvl.Maximum) {
                        Context.Op.Platform.Fans.SetMax(true);
                    } else {
                        if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                        if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                        Context.Op.Platform.Fans.SetLevels(new byte[] { (byte) this.TrkFan0Lvl.Value, (byte) this.TrkFan1Lvl.Value });
                        Context.Op.Platform.Fans.SetMode(Context.Op.Platform.Fans.GetMode());
                    }
                } else {
                    if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                    if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                    Context.Op.Platform.Fans.SetLevels(new byte[] {
                        this.TrkFan0Lvl.Value == this.TrkFan0Lvl.Minimum ? (byte) 0 : (byte) this.TrkFan0Lvl.Value,
                        this.TrkFan1Lvl.Value == this.TrkFan1Lvl.Minimum ? (byte) 0 : (byte) this.TrkFan1Lvl.Value });
                    Context.Op.Platform.Fans.SetMode(Context.Op.Platform.Fans.GetMode());
                }
            } else if(this.RdoFanAuto.Checked) {
                lock(Context.Op.HardwareLock)
                    Context.Op.Program.Terminate();
                Context.Op.ActiveProfileName = "";

                BiosData.FanMode fanModeAsk = (BiosData.FanMode) Enum.Parse(
                    typeof(BiosData.FanMode), (string) this.CmbFanMode.SelectedValue);

                if(isFanOff) Context.Op.Platform.Fans.SetOff(false);
                if(isFanMax) Context.Op.Platform.Fans.SetMax(false);
                Context.Op.Platform.Fans.SetLevels(new byte[] { Byte.MaxValue, Byte.MaxValue });
                Context.Op.Platform.Fans.SetMode(fanModeAsk);

                try {
                    if(fanModeAsk == BiosData.FanMode.Eco) {
                        Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(BiosData.GpuPowerLevel.Min));
                        Os.SetRefreshRate(Config.PresetRefreshRateLow);
                        Context.Op.Platform.Fans.SetLevels(new byte[] { 28, 28 });
                    } else if(fanModeAsk == BiosData.FanMode.Quiet || fanModeAsk == BiosData.FanMode.LegacyQuiet) {
                        Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(BiosData.GpuPowerLevel.Min));
                        Context.Op.Platform.Fans.SetLevels(new byte[] { 32, 32 });
                    } else if(fanModeAsk == BiosData.FanMode.Default || fanModeAsk == BiosData.FanMode.LegacyDefault) {
                        Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(BiosData.GpuPowerLevel.Med));
                        Context.Op.Platform.Fans.SetLevels(new byte[] { 40, 40 });
                    } else if(fanModeAsk == BiosData.FanMode.Performance || fanModeAsk == BiosData.FanMode.LegacyPerformance) {
                        Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(BiosData.GpuPowerLevel.Max));
                        Context.Op.Platform.Fans.SetLevels(new byte[] { 55, 55 });
                    } else if(fanModeAsk == BiosData.FanMode.Custom) {
                        Config.CustomPresetFanMode = "Custom";
                        Config.CustomPresetCpuLevel = (byte) this.TrkFan0Lvl.Value;
                        Config.CustomPresetGpuLevel = (byte) this.TrkFan1Lvl.Value;
                        Config.Save();
                        if(Config.CustomPresetCpuLevel > 0 && Config.CustomPresetGpuLevel > 0)
                            Context.Op.Platform.Fans.SetLevels(new byte[] { Config.CustomPresetCpuLevel, Config.CustomPresetGpuLevel });
                    }
                } catch { }
            }

            this.BtnFanSet.BackColor = ThemeAccentBlue;
            Context.Op.ConstantSpeedActive = this.RdoFanConst.Checked;
            Context.Monitor?.SampleNow();
        }

        private void EventActionHelp(object sender, EventArgs e) {
            GuiOp.About();
            ((System.ComponentModel.CancelEventArgs) e).Cancel = true;
        }
#endregion

#region Events
        private void EventColorInput(object sender, EventArgs e) {
            try {
                Kbd.SetColors(new BiosData.ColorTable(this.TxtKbdColorVal.Text));
                this.TxtKbdColorVal.ForeColor = ThemeText;
            } catch {
                this.TxtKbdColorVal.ForeColor = ThemeAccentRose;
            }
        }

        private void EventColorPick(object sender, MouseEventArgs e) {
            if(Kbd == null || !Kbd.GetBacklight())
                return;
            this.ColorPicker.Title = Config.Locale.Get(Config.L_GUI_MAIN + "KbdColorPick" + Kbd.SetZone(e.X, e.Y).ToString());
            this.ColorPicker.Color = Color.FromArgb(Kbd.GetColor());
            this.ColorPicker.CustomColors = Kbd.UpdateColorPicker(this.ColorPicker.CustomColors);
            this.ColorPicker.ShowDialog();
        }

        private void EventColorPreset(object sender, EventArgs e) {
            Context.FormMain.Kbd.SetColors(Config.ColorPreset[(string) ((ComboBox) sender).SelectedValue]);
            this.TxtKbdColorVal.Text = Kbd.GetParam();
        }

        private void EventFormClosing(object sender, FormClosingEventArgs e) {
            if(e.CloseReason == CloseReason.UserClosing) {
                e.Cancel = true;
                this.Hide();
            }
        }

        private void EventFanModeChanged(object sender, EventArgs e) {
            this.BtnFanSet.BackColor = ThemeAccentAmber;
            this.RdoFanAuto.Checked = true;
        }

        private void EventFanProgramChanged(object sender, EventArgs e) {
            this.BtnFanSet.BackColor = ThemeAccentAmber;
            this.RdoFanProg.Checked = true;
        }

        private void EventFanRdoChanged(object sender, EventArgs e) {
            if(((Control) sender).Name == Gui.T_RDO + Gui.G_FAN + "Const") {
                bool on = ((RadioButton) sender).Checked;
                this.TrkFan0Lvl.Enabled = on;
                this.TrkFan1Lvl.Enabled = on;
            }
            this.BtnFanSet.BackColor = ThemeAccentAmber;
        }

        private void EventFanTrkChanged(object sender, EventArgs e) {
            if(((Control) sender).Enabled) {
                this.BtnFanSet.BackColor = ThemeAccentAmber;
                try { this.CmbFanMode.SelectedValue = "Custom"; } catch { }
            }
        }

        private void EventFormVisibleChanged(object sender, EventArgs e) {
            Context.FormVisible = this.Visible;
            Context.UpdateMonitorTick = 0;
            if(this.Visible)
                UpdateAll();
        }
#endregion

#region Setup
        public void SetupFanCtl() {
            this.TrkFan0Lvl.Enabled = false;
            this.TrkFan1Lvl.Enabled = false;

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

            this.CmbFanProg.BeginUpdate();
            this.CmbFanProg.DataSource = null;
            FanPrograms.Clear();
            foreach(string name in Config.FanProgram.Keys)
                FanPrograms.Add(new { Text = name, Value = name });
            if(FanPrograms.Count > 0)
                this.CmbFanProg.DataSource = FanPrograms;
            this.CmbFanProg.DisplayMember = "Text";
            this.CmbFanProg.ValueMember = "Value";
            this.CmbFanProg.EndUpdate();
        }

        public void SetupSys() {
            this.SysInfo = "";
            this.SysStatus = "";
            this.UpdateSysRtf();
        }

        public void SetupTmp() {
            for(int i = 0; i < Context.Op.Platform.Temperature.Length; i++)
                SetupTmpItem(i);
        }

        public void SetupTmpItem(int index) {
            string indexString = index.ToString();
            string captionOriginal = Context.Op.Platform.Temperature[index].GetName();
            string captionLocaleId = Config.L_GUI_MAIN + Gui.G_TMP + captionOriginal;
            string captionLocalized = Config.Locale.Get(captionLocaleId);

            Label label = (Label) this.GrpTmp.Controls.Find(Gui.T_LBL + Gui.G_TMP + indexString + Gui.S_CAP, false)[0];
            Label labelValue = (Label) this.GrpTmp.Controls[this.GrpTmp.Controls.IndexOf(label) + 1];

            bool used = Context.Op.Platform.TemperatureUse[index];
            if(!used) {
                label.Font = new Font(label.Font, FontStyle.Strikeout | FontStyle.Bold);
                label.ForeColor = ThemeDim;
                labelValue.ForeColor = ThemeDim;
            }

            label.Text = captionLocalized == captionLocaleId ? captionOriginal : captionLocalized;

            string toolTipLocaleId = Config.L_GUI_TIP + Gui.G_TMP + captionOriginal;
            string toolTipLocalized = Config.Locale.Get(toolTipLocaleId);
            string toolTip = toolTipLocalized != toolTipLocaleId ? toolTipLocalized : captionOriginal;
            if(!used)
                toolTip += " (Use=\"false\" — display only, ignored by fan curves)";

            this.Tip.SetToolTip(label, toolTip);
            this.Tip.SetToolTip(labelValue, toolTip);
        }
#endregion

#region Updates (Reads Published Snapshot — Zero Passive Hardware I/O)
        public void UpdateAll() {
            Context.Monitor?.SampleNow();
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
            int wd = FanDropTracker.Instance.TotalRecoveries;
            int holds = FanDropTracker.Instance.TotalZeroTempHolds;

            if(s != null) {
                string wdStr = wd == 0 && holds == 0 ? "Watchdog OK" : string.Format("WD:{0} rec/{1} hold", wd, holds);
                this.LblHeaderIdentity.Text = string.Format("{0} • {1} • {2} • {3}",
                    string.IsNullOrEmpty(s.Manufacturer) ? "HP" : s.Manufacturer,
                    string.IsNullOrEmpty(s.Product) ? "OMEN" : s.Product,
                    s.IsFullPower ? "AC OK" : "Battery",
                    wdStr);

                string unit = Config.TemperatureUseFahrenheit ? "°F" : "°C";
                int ct = Config.TemperatureUseFahrenheit && s.CpuTemp > 0 ? (s.CpuTemp * 9 / 5) + 32 : s.CpuTemp;
                int gt = Config.TemperatureUseFahrenheit && s.GpuTemp > 0 ? (s.GpuTemp * 9 / 5) + 32 : s.GpuTemp;

                this.LblHeaderCpuPill.Text = string.Format("CPU {0}{1} • {2:N0} RPM",
                    ct > 0 ? ct.ToString() : "--", unit, s.FanSpeed[0]);

                if(s.GpuTelemetry.Available) {
                    this.LblHeaderGpuPill.Text = string.Format("GPU {0}{1} • {2:F0}W • {3} MHz",
                        gt > 0 ? gt.ToString() : s.GpuTelemetry.TempC.ToString(),
                        unit, s.GpuTelemetry.PowerWatts, s.GpuTelemetry.CoreClockMHz);
                } else {
                    this.LblHeaderGpuPill.Text = string.Format("GPU {0}{1} • {2:N0} RPM",
                        gt > 0 ? gt.ToString() : "--", unit, s.FanSpeed[1]);
                }

                this.LblHeaderCdPill.Text = s.Countdown > 0 ? s.Countdown + "\"" : "--\"";
                this.LblHeaderCdPill.ForeColor = s.Countdown > 15 ? ThemeAccentGreen : ThemeAccentAmber;
            }

            bool caf = Os.IsCaffeineEnabled;
            this.BtnHeaderCaffeine.Text = caf ? "Awake: ON" : "Awake: OFF";
            this.BtnHeaderCaffeine.BackColor = caf ? ThemeAccentGreen : ThemeSurface;
            this.BtnHeaderCaffeine.ForeColor = caf ? Color.White : ThemeText;
        }

        private void UpdateOverviewTab() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;

            foreach(var card in this.ProfileCards) {
                bool isActive = string.Equals(card.Tag as string, Context.Op.ActiveProfileName, StringComparison.OrdinalIgnoreCase);
                card.BackColor = isActive ? Color.FromArgb(30, 52, 92) : ThemeSurface;
                var badge = card.Controls["Badge"] as Label;
                if(badge != null) {
                    badge.Text = isActive ? "ACTIVE" : "CLICK TO APPLY";
                    badge.ForeColor = isActive ? ThemeAccentCyan : ThemeDim;
                }
                card.Invalidate();
            }

            // Refresh Power Plan list at most every 5 seconds while UI is open
            if(!this.CmbOvPowerPlan.DroppedDown && (DateTime.UtcNow - this.LastPlansRefreshUtc).TotalSeconds > 5) {
                this.LastPlansRefreshUtc = DateTime.UtcNow;
                var plans = Os.GetPowerPlans();
                this.CmbOvPowerPlan.BeginUpdate();
                this.CmbOvPowerPlan.Items.Clear();
                int sel = -1;
                for(int i = 0; i < plans.Count; i++) {
                    this.CmbOvPowerPlan.Items.Add(new PowerPlanItem { Guid = plans[i].Guid, Name = plans[i].Name });
                    if(plans[i].IsActive) sel = i;
                }
                if(sel >= 0) this.CmbOvPowerPlan.SelectedIndex = sel;
                this.CmbOvPowerPlan.EndUpdate();
            }

            int pl1 = Context.Op.LastCpuPl1Watts;
            foreach(var b in this.Pl1Buttons) {
                int w = (int) b.Tag;
                b.BackColor = (w == pl1) ? ThemeAccentBlue : ThemeSurface;
                b.FlatAppearance.BorderColor = (w == pl1) ? ThemeAccentBlue : ThemeBorder;
            }

            bool nvpAvail = NvpwrBridge.IsAvailable();
            int nvpTarget = Context.Op.LastNvpwrWatts > 0 ? Context.Op.LastNvpwrWatts : NvpwrBridge.GetSavedTargetWatts();
            foreach(var b in this.NvpwrButtons) {
                b.Visible = nvpAvail;
                int w = (int) b.Tag;
                b.BackColor = (w == nvpTarget) ? ThemeAccentCyan : ThemeSurface;
                b.FlatAppearance.BorderColor = (w == nvpTarget) ? ThemeAccentCyan : ThemeBorder;
            }

            if(s != null) {
                this.LblOvCpuSummary.Text = string.Format("CPU: {0}°C • Fan {1:N0} RPM • {2}",
                    s.CpuTemp, s.FanSpeed[0], s.ProgramEnabled ? "Prog: " + s.ProgramName : "Mode: " + s.Mode);

                string ocTxt = s.GpuTelemetry.Available
                    ? string.Format(" • OC {0:+#;-#;0}/{1:+#;-#;0}", s.GpuTelemetry.AppliedCoreOffsetMHz, s.GpuTelemetry.AppliedMemOffsetMHz)
                    : "";
                this.LblOvGpuSummary.Text = s.GpuTelemetry.Available
                    ? string.Format("GPU: {0}°C • {1:F0}W • {2} MHz{3}", s.GpuTemp > 0 ? s.GpuTemp : s.GpuTelemetry.TempC,
                        s.GpuTelemetry.PowerWatts, s.GpuTelemetry.CoreClockMHz, ocTxt)
                    : string.Format("GPU: {0}°C • Fan {1:N0} RPM", s.GpuTemp, s.FanSpeed[1]);

                string curGpuPwr = s.GpuCustomTgp == BiosData.GpuCustomTgp.Off ? "Minimum"
                    : (s.GpuPpab == BiosData.GpuPpab.On ? "Maximum" : "Medium");
                foreach(var b in this.GpuPowerButtons) {
                    bool match = string.Equals((string) b.Tag, curGpuPwr, StringComparison.OrdinalIgnoreCase);
                    b.BackColor = match ? ThemeAccentBlue : ThemeSurface;
                    b.FlatAppearance.BorderColor = match ? ThemeAccentBlue : ThemeBorder;
                }
            }

            if(!this.CmbOvRefresh.DroppedDown && this.CmbOvRefresh.Items.Count > 0) {
                int curHz = Os.GetRefreshRate();
                int idx = this.CmbOvRefresh.Items.IndexOf(curHz + " Hz");
                if(idx >= 0 && this.CmbOvRefresh.SelectedIndex != idx)
                    this.CmbOvRefresh.SelectedIndex = idx;
            }
        }

        private void UpdateGpuOcTab() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null || !s.GpuTelemetry.Available)
                return;

            var gt = s.GpuTelemetry;
            string capStr = gt.AppliedMaxClockMHz > 0 ? " • Cap " + gt.AppliedMaxClockMHz + " MHz" : "";
            this.LblOcBanner.Text = string.Format("{0}  |  Core {1} MHz  •  Mem {2} MHz  •  {3:F1} W  •  {4}°C  |  Applied: {5:+#;-#;0} / {6:+#;-#;0}{7}",
                gt.Name, gt.CoreClockMHz, gt.MemClockMHz, gt.PowerWatts, gt.TempC,
                gt.AppliedCoreOffsetMHz, gt.AppliedMemOffsetMHz, capStr);
        }

        private void UpdateSettingsTab() {
            this.ChkSetStayTop.Checked    = Config.GuiStayOnTop;
            this.ChkSetDynIcon.Checked    = Context.Icon.IsDynamic;
            this.ChkSetDynBg.Checked      = Context.Icon.IsDynamicBackground;
            this.ChkSetDynBg.Enabled      = Context.Icon.IsDynamic;
            this.ChkSetStartup.Checked    = Hw.TaskGet(Config.TaskId.Gui);
            this.ChkSetAutoConfig.Checked = Config.AutoConfig;
            this.ChkSetFahrenheit.Checked = Config.TemperatureUseFahrenheit;
        }

        public void UpdateFan() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            try {
                this.LblFan0Val.Text = s.FanSpeed[0].ToString(Config.FormatFanSpeed);
                this.LblFan1Val.Text = s.FanSpeed[1].ToString(Config.FormatFanSpeed);
            } catch { }

            try {
                if(!this.TrkFan0Lvl.Enabled)
                    this.TrkFan0Lvl.Value = Conv.GetConstrained(s.FanLevel[0], this.TrkFan0Lvl.Minimum, this.TrkFan0Lvl.Maximum);
                if(!this.TrkFan1Lvl.Enabled)
                    this.TrkFan1Lvl.Value = Conv.GetConstrained(s.FanLevel[1], this.TrkFan1Lvl.Minimum, this.TrkFan1Lvl.Maximum);
            } catch { }

            try {
                this.BarFan0Rte.Value = s.FanRate[0];
                this.BarFan1Rte.Value = s.FanRate[1];
                this.LblFan0Rte.Text = this.BarFan0Rte.Value.ToString();
                this.LblFan1Rte.Text = this.BarFan1Rte.Value.ToString();
            } catch { }

            this.LblFanCountdown.Text = s.Countdown > 0 ?
                s.Countdown.ToString() + Config.Locale.Get(Config.L_UNIT + "TimeSecond" + Config.LS_CUSTOM_FONT) : "";

            if(this.BtnFanSet.BackColor != ThemeAccentAmber && !this.CmbFanMode.DroppedDown)
                try { this.CmbFanMode.SelectedValue = Enum.GetName(typeof(BiosData.FanMode), s.Mode); } catch { }

            if(this.BtnFanSet.BackColor != ThemeAccentAmber && !this.CmbFanProg.DroppedDown)
                try { this.CmbFanProg.SelectedValue = s.ProgramName; } catch { }

            UpdateHeaderBar();
        }

        public void UpdateFanCtl() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            if(s.ProgramEnabled) this.RdoFanProg.Checked = true;
            else if(s.Off)       this.RdoFanOff.Checked  = true;
            else if(s.Max)       this.RdoFanMax.Checked  = true;
            else if(this.TrkFan0Lvl.Enabled) this.RdoFanConst.Checked = true;
            else this.RdoFanAuto.Checked = true;

            this.BtnFanSet.BackColor = ThemeAccentBlue;
            Context.Op.ConstantSpeedActive = this.RdoFanConst.Checked;
        }

        public void UpdateKbd() {
            this.TxtKbdColorVal.ForeColor = ThemeText;

            if(!Context.Op.Platform.System.GetKbdBacklightSupport()) {
                this.ChkKbdBacklight.Checked = false;
                this.ChkKbdBacklight.Enabled = false;
            } else if(Kbd != null) {
                this.ChkKbdBacklight.Checked = Kbd.GetBacklight();
            } else {
                this.ChkKbdBacklight.Checked =
                    Context.Op.Platform.System.GetKbdBacklight() == BiosData.Backlight.On;
            }

            if(Kbd == null || !Kbd.GetBacklight()) {
                this.CmbKbdColorPreset.DataSource = null;
                this.CmbKbdColorPreset.Enabled = false;
                this.TxtKbdColorVal.Enabled = false;
                this.TxtKbdColorVal.Text = "";
                this.BtnKbdColorPresetDel.Enabled = false;
                this.BtnKbdColorPresetSet.Enabled = false;
                this.PicKbd.Cursor = Cursors.Default;
            } else {
                this.CmbKbdColorPreset.BeginUpdate();
                ColorPresets.Clear();
                foreach(string name in Config.ColorPreset.Keys)
                    ColorPresets.Add(new {
                        Text = name.StartsWith(Config.ColorPresetDefaultPrefix) ?
                            Config.Locale.Get(Config.L_GUI_MENU + Gui.M_ACT + Gui.G_KBD + "ColorPreset" + name) : name,
                        Value = name
                    });
                this.CmbKbdColorPreset.DataSource = ColorPresets;
                this.CmbKbdColorPreset.DisplayMember = "Text";
                this.CmbKbdColorPreset.ValueMember = "Value";
                this.CmbKbdColorPreset.SelectedValue = Kbd.GetPreset();
                this.CmbKbdColorPreset.Enabled = true;
                this.CmbKbdColorPreset.EndUpdate();
                this.TxtKbdColorVal.Enabled = true;
                this.TxtKbdColorVal.Text = Kbd.GetParam();
                this.BtnKbdColorPresetDel.Enabled = true;
                this.BtnKbdColorPresetSet.Enabled = true;
                this.PicKbd.Cursor = Cursors.Hand;
            }
        }

        public void UpdateKbdCallback(int color) {
            Kbd.SetColor(ColorTranslator.FromWin32(color).ToArgb());
            this.TxtKbdColorVal.Text = Kbd.GetParam();
            this.CmbKbdColorPreset.SelectedValue = Kbd.GetPreset();
        }

        public void UpdateSys() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            this.SysInfo = ""
                + s.Manufacturer + " " + s.Product + " (" + s.BornDate + ")"
                + (s.CpuPl4 == 0 ? "" : " | PL4 " + s.CpuPl4 + "W")
                + " | " + (s.IsFullPower ? "AC: " + s.AdapterStatus : "Battery")
                + " | GPU: " + s.GpuMode + " (" + s.GpuDState + ")"
                + " | Watchdog: " + FanDropTracker.Instance.TotalRecoveries + " rec / " + FanDropTracker.Instance.TotalZeroTempHolds + " hold"
                + Environment.NewLine;

            UpdateSysRtf();
            UpdateHeaderBar();
            UpdateOverviewTab();
            UpdateGpuOcTab();
            UpdateSettingsTab();
        }

        public void UpdateSysMsg(string message = "") {
            if(!string.IsNullOrEmpty(message)) {
                string clean = StripRtfTokens(message);
                message = "[" + DateTime.Now.ToString(Config.TimestampFormat) + "] " + clean;
            }
            this.SysStatus = message;
            UpdateSysRtf();
        }

        private static string StripRtfTokens(string s) {
            if(string.IsNullOrEmpty(s)) return "";
            return s.Replace(Conv.RTF_CF1, "").Replace(Conv.RTF_CF2, "").Replace(Conv.RTF_CF3, "")
                    .Replace(Conv.RTF_CF4, "").Replace(Conv.RTF_CF5, "").Replace(Conv.RTF_CF6, "")
                    .Replace(Conv.RTF_SUB1, "").Replace(Conv.RTF_SUBSUP0, "").Replace(Conv.RTF_LINE, " ");
        }

        private void UpdateSysRtf() {
            string body = (this.SysInfo ?? "") + (this.SysStatus ?? "");
            this.RtfSysInfo.Text = StripRtfTokens(body).Trim();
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

            Label labelCaption = (Label) this.GrpTmp.Controls.Find(prefix + Gui.S_CAP, false)[0];
            Label labelValue = (Label) this.GrpTmp.Controls[this.GrpTmp.Controls.IndexOf(labelCaption) + 1];

            labelCaption.Enabled = value > 0;

            int displayValue = Config.TemperatureUseFahrenheit && value > 0
                ? (value * 9 / 5) + 32 : value;
            string tempUnit = Config.TemperatureUseFahrenheit ? "°F" : "°C";

            labelValue.Text = value == 0 ? "--" :
                displayValue.ToString() + tempUnit
                + (valueTrend == PlatformData.ValueTrend.Unchanged ? ""
                    : valueTrend == PlatformData.ValueTrend.Ascending ? " ▲" : " ▼");

            if(value >= 85)
                labelValue.ForeColor = ThemeAccentRose;
            else if(value >= 70)
                labelValue.ForeColor = ThemeAccentAmber;
            else if(Context.Op.Platform.TemperatureUse[index])
                labelValue.ForeColor = ThemeText;
            else
                labelValue.ForeColor = ThemeDim;
        }
#endregion

    }

}
