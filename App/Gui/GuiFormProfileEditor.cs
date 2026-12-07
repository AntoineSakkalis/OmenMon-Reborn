  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OmenMon.Hardware.Gpu;
using OmenMon.Library;
using OmenMon.Library.Gui;

namespace OmenMon.AppGui {

    // Full System Mode editor dialog: create, edit, rename, or delete a unified SystemProfile
    // (Fan Curve + Windows Power Plan + BIOS CPU Limits + GPU Power/OC/MaxTemp + Timer + App).
    public class GuiFormProfileEditor : Form {

        private readonly GuiOp Op;
        private readonly SystemProfileData SourceProfile;
        private readonly string OriginalName;
        private readonly bool IsNew;

        public string SavedProfileName { get; private set; } = "";
        public bool ShouldApplyNow { get; private set; }
        public bool WasDeleted { get; private set; }

        private TextBox TxtName;
        private ComboBox CmbFanProg;
        private ComboBox CmbPowerPlan;
        private ComboBox CmbGpuPower;
        private ComboBox CmbNvpwr;
        private ComboBox CmbRefresh;

        private CheckBox ChkPl1, ChkPl2, ChkPl4, ChkPlGpu;
        private NumericUpDown NumPl1, NumPl2, NumPl4, NumPlGpu;

        private CheckBox ChkOcOffsets, ChkMaxClock, ChkMaxTemp;
        private NumericUpDown NumCoreOff, NumMemOff, NumMaxClock, NumMaxTemp;

        private ComboBox CmbTimer;
        private ComboBox CmbGamingTweaks;
        private TextBox TxtLaunchExe;
        private CheckBox ChkLaunchMin;

        private PillButton BtnFillLive, BtnDelete, BtnSave, BtnSaveApply, BtnCancel;
        private Label LblStatus;

        private float UiScale => DpiHelper.ScaleOf(this);
        private int S(int px) => (int)Math.Round(px * this.UiScale);

        private const string Unchanged = "(Unchanged)";

        public GuiFormProfileEditor(GuiOp op, SystemProfileData existing = null) {
            this.Op = op;
            this.SourceProfile = existing;
            this.IsNew = existing == null;
            this.OriginalName = existing != null ? (existing.Name ?? "") : "";

            BuildUi();
            PopulateCombos(existing);
            LoadData(existing);
        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            Gui.ApplyTitleBarTheme(this.Handle, HubTheme.Current.IsDark);
        }

        private Label MakeLabel(string text, int x, int y, int w, int h, bool bold = false, bool muted = false) {
            ThemePalette p = HubTheme.Current;
            return new Label {
                Text = text,
                UseMnemonic = false,
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(h)),
                BackColor = Color.Transparent,
                ForeColor = muted ? p.TextMuted : p.Text,
                Font = HubTheme.MakeFont(8.5F, bold ? FontStyle.Bold : FontStyle.Regular)
            };
        }

        private ComboBox MakeCombo(int x, int y, int w) {
            ThemePalette p = HubTheme.Current;
            return new ComboBox {
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(26)),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = p.Surface,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5F)
            };
        }

        private NumericUpDown MakeNum(int x, int y, int w, int min, int max, int val, int inc = 1) {
            ThemePalette p = HubTheme.Current;
            return new NumericUpDown {
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(24)),
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, val)),
                Increment = inc,
                BackColor = p.InputBg,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.6F)
            };
        }

        private CheckBox MakeCheck(string text, int x, int y, int w) {
            ThemePalette p = HubTheme.Current;
            return new CheckBox {
                Text = text,
                UseMnemonic = false,
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(24)),
                BackColor = Color.Transparent,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5F, FontStyle.Bold)
            };
        }

        private RoundedCard MakeCard(string title, string sub, int x, int y, int w, int h) {
            return new RoundedCard {
                Title = title,
                Subtitle = sub,
                Location = new Point(S(x), S(y)),
                Size = new Size(S(w), S(h)),
                CornerRadius = 10
            };
        }

        private void BuildUi() {
            ThemePalette p = HubTheme.Current;
            this.AutoScaleMode = AutoScaleMode.None;
            this.BackColor = p.Canvas;
            this.ForeColor = p.Text;
            this.Font = HubTheme.MakeFont(8.8F);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(S(740), S(596));
            this.Text = this.IsNew ? "Create System Mode" : ("Edit System Mode — " + this.OriginalName);

            // Card 1: Core Identity, Fan Curve & Power
            var cardCore = MakeCard("Mode Identity, Cooling & Power", "Links fan curve, Windows Power Plan, GPU power budget, TDP and refresh rate", 16, 12, 708, 152);

            this.TxtName = new TextBox {
                Location = new Point(S(112), S(44)),
                Size = new Size(S(230), S(24)),
                BackColor = p.InputBg,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.8F, FontStyle.Bold)
            };
            this.CmbFanProg = MakeCombo(466, 43, 224);
            this.CmbPowerPlan = MakeCombo(112, 79, 230);
            this.CmbGpuPower = MakeCombo(466, 79, 224);
            this.CmbNvpwr = MakeCombo(112, 114, 230);
            this.CmbRefresh = MakeCombo(466, 114, 224);

            cardCore.Controls.AddRange(new Control[] {
                MakeLabel("Mode Name", 16, 47, 92, 20, true), this.TxtName,
                MakeLabel("Fan Curve", 364, 47, 98, 20, true), this.CmbFanProg,
                MakeLabel("Power Plan", 16, 82, 92, 20, true), this.CmbPowerPlan,
                MakeLabel("BIOS GPU Pwr", 364, 82, 98, 20, true), this.CmbGpuPower,
                MakeLabel("Nvpwr TDP", 16, 117, 92, 20, true), this.CmbNvpwr,
                MakeLabel("Refresh Rate", 364, 117, 98, 20, true), this.CmbRefresh
            });

            // Card 2 (Left): BIOS CPU Power Limits
            var cardCpu = MakeCard("BIOS CPU Limits (WMI 0x29)", "Unchecked = leave current limit untouched", 16, 174, 346, 198);

            this.ChkPl1   = MakeCheck("PL1 Sustained (W)", 16, 48, 176);
            this.NumPl1   = MakeNum(202, 47, 126, BiosCpuPowerLimits.Pl1Min, BiosCpuPowerLimits.Pl1Max, 150, 5);
            this.ChkPl2   = MakeCheck("PL2 Short Boost (W)", 16, 84, 176);
            this.NumPl2   = MakeNum(202, 83, 126, BiosCpuPowerLimits.Pl2Min, BiosCpuPowerLimits.Pl2Max, 200, 5);
            this.ChkPl4   = MakeCheck("PL4 Peak Elec. (W)", 16, 120, 176);
            this.NumPl4   = MakeNum(202, 119, 126, BiosCpuPowerLimits.Pl4Min, BiosCpuPowerLimits.Pl4Max, 254, 5);
            this.ChkPlGpu = MakeCheck("CPU + GPU Shared (W)", 16, 156, 176);
            this.NumPlGpu = MakeNum(202, 155, 126, BiosCpuPowerLimits.PlGpuMin, BiosCpuPowerLimits.PlGpuMax, 150, 5);

            this.ChkPl1.CheckedChanged   += (s, e) => this.NumPl1.Enabled   = this.ChkPl1.Checked;
            this.ChkPl2.CheckedChanged   += (s, e) => this.NumPl2.Enabled   = this.ChkPl2.Checked;
            this.ChkPl4.CheckedChanged   += (s, e) => this.NumPl4.Enabled   = this.ChkPl4.Checked;
            this.ChkPlGpu.CheckedChanged += (s, e) => this.NumPlGpu.Enabled = this.ChkPlGpu.Checked;

            cardCpu.Controls.AddRange(new Control[] {
                this.ChkPl1, this.NumPl1, this.ChkPl2, this.NumPl2,
                this.ChkPl4, this.NumPl4, this.ChkPlGpu, this.NumPlGpu
            });

            // Card 3 (Right): NVIDIA GPU OC & Max Temp
            var cardGpu = MakeCard("GPU OC & Thermal Ceiling", "Set Core/Mem offsets, clock cap & Max Temp (0°C = Stock)", 378, 174, 346, 198);

            this.ChkOcOffsets = MakeCheck("Set Core / Mem OC (MHz)", 16, 46, 300);
            var lblCore = MakeLabel("Core:", 36, 78, 46, 20, false, true);
            this.NumCoreOff = MakeNum(84, 75, 86, GpuOcLogic.CoreOffsetMin, GpuOcLogic.CoreOffsetMax, 252, 5);
            var lblMem  = MakeLabel("Mem:", 184, 78, 42, 20, false, true);
            this.NumMemOff  = MakeNum(228, 75, 98, GpuOcLogic.MemOffsetMin, GpuOcLogic.MemOffsetMax, 347, 25);

            this.ChkMaxClock = MakeCheck("Max Core Cap (0=Off)", 16, 114, 182);
            this.NumMaxClock = MakeNum(204, 113, 122, 0, GpuOcLogic.ClockCapMax, 0, 15);

            this.ChkMaxTemp  = MakeCheck("Max GPU Temp (°C, 0=Stock)", 16, 152, 184);
            this.NumMaxTemp  = MakeNum(204, 151, 122, 0, GpuOcLogic.TempLimitMax, 82, 1);

            this.ChkOcOffsets.CheckedChanged += (s, e) => {
                this.NumCoreOff.Enabled = this.ChkOcOffsets.Checked;
                this.NumMemOff.Enabled  = this.ChkOcOffsets.Checked;
            };
            this.ChkMaxClock.CheckedChanged += (s, e) => this.NumMaxClock.Enabled = this.ChkMaxClock.Checked;
            this.ChkMaxTemp.CheckedChanged  += (s, e) => this.NumMaxTemp.Enabled  = this.ChkMaxTemp.Checked;

            cardGpu.Controls.AddRange(new Control[] {
                this.ChkOcOffsets, lblCore, this.NumCoreOff, lblMem, this.NumMemOff,
                this.ChkMaxClock, this.NumMaxClock, this.ChkMaxTemp, this.NumMaxTemp
            });

            // Card 4: Windows Scheduler Tweaks & Companion App
            var cardOs = MakeCard("OS Latency Tweaks & Companion App", "Optional 0.5 ms kernel timer, power tweaks on apply, or auto-launch app (e.g. ThrottleStop)", 16, 382, 708, 132);

            this.CmbTimer = MakeCombo(134, 44, 202);
            this.CmbGamingTweaks = MakeCombo(486, 44, 204);
            this.TxtLaunchExe = new TextBox {
                Location = new Point(S(134), S(84)),
                Size = new Size(S(350), S(24)),
                BackColor = p.InputBg,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.4F)
            };
            var btnBrowse = new PillButton {
                Text = "Browse...", Location = new Point(S(492), S(81)), Size = new Size(S(88), S(28)), CornerRadius = 7
            };
            btnBrowse.Click += (s, e) => {
                using(var dlg = new OpenFileDialog { Filter = "Executables (*.exe)|*.exe|All Files (*.*)|*.*" }) {
                    if(dlg.ShowDialog(this) == DialogResult.OK)
                        this.TxtLaunchExe.Text = dlg.FileName;
                }
            };
            this.ChkLaunchMin = MakeCheck("Minimized", 590, 84, 104);

            cardOs.Controls.AddRange(new Control[] {
                MakeLabel("Kernel Timer", 16, 47, 114, 20, true), this.CmbTimer,
                MakeLabel("Power Tweaks", 364, 47, 118, 20, true), this.CmbGamingTweaks,
                MakeLabel("Launch Exe", 16, 87, 114, 20, true), this.TxtLaunchExe, btnBrowse, this.ChkLaunchMin
            });

            // Bottom Action Bar
            this.BtnFillLive = new PillButton {
                Text = "Fill From Live", Location = new Point(S(16), S(528)), Size = new Size(S(132), S(36)),
                CornerRadius = 8, AccentColor = p.AccentCyan
            };
            this.BtnFillLive.Click += EventFillLiveClick;

            int profCount = Config.SystemProfiles != null ? Config.SystemProfiles.Count : 0;
            this.BtnDelete = new PillButton {
                Text = "Delete Mode", Location = new Point(S(156), S(528)), Size = new Size(S(120), S(36)),
                CornerRadius = 8, AccentColor = p.AccentRose,
                Enabled = !this.IsNew && profCount > 1
            };
            this.BtnDelete.Click += EventDeleteClick;

            this.BtnCancel = new PillButton {
                Text = "Cancel", Location = new Point(S(392), S(528)), Size = new Size(S(96), S(36)),
                CornerRadius = 8
            };
            this.BtnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; Close(); };

            this.BtnSave = new PillButton {
                Text = "Save Mode", Location = new Point(S(496), S(528)), Size = new Size(S(106), S(36)),
                IsPrimarySolid = true, AccentColor = p.AccentBlue, CornerRadius = 8
            };
            this.BtnSave.Click += (s, e) => SaveAndClose(applyNow: false);

            this.BtnSaveApply = new PillButton {
                Text = "Save & Apply", Location = new Point(S(610), S(528)), Size = new Size(S(114), S(36)),
                IsPrimarySolid = true, AccentColor = p.AccentGreen, CornerRadius = 8
            };
            this.BtnSaveApply.Click += (s, e) => SaveAndClose(applyNow: true);

            this.LblStatus = MakeLabel("", 16, 568, 708, 20, false, true);

            this.Controls.AddRange(new Control[] {
                cardCore, cardCpu, cardGpu, cardOs,
                this.BtnFillLive, this.BtnDelete, this.BtnCancel, this.BtnSave, this.BtnSaveApply,
                this.LblStatus
            });
        }

        private void PopulateCombos(SystemProfileData existing) {
            this.CmbFanProg.Items.Add(Unchanged);
            foreach(string k in Config.FanProgram.Keys)
                this.CmbFanProg.Items.Add(k);
            if(existing != null && !string.IsNullOrWhiteSpace(existing.FanProgram) && !this.CmbFanProg.Items.Contains(existing.FanProgram))
                this.CmbFanProg.Items.Add(existing.FanProgram);

            this.CmbPowerPlan.Items.Add(Unchanged);
            try {
                foreach(var pl in Os.GetCuratedPowerPlans()) {
                    if(!string.IsNullOrWhiteSpace(pl.Name) && !this.CmbPowerPlan.Items.Contains(pl.Name))
                        this.CmbPowerPlan.Items.Add(pl.Name);
                }
            } catch { }
            if(existing != null && !string.IsNullOrWhiteSpace(existing.PowerPlan) && !this.CmbPowerPlan.Items.Contains(existing.PowerPlan))
                this.CmbPowerPlan.Items.Add(existing.PowerPlan);

            this.CmbGpuPower.Items.AddRange(new object[] { Unchanged, "Minimum", "Medium", "Maximum" });
            this.CmbNvpwr.Items.AddRange(new object[] { Unchanged, "Stock (175W)", "150W", "175W", "200W", "225W" });

            this.CmbRefresh.Items.Add(Unchanged);
            try {
                foreach(int hz in Os.GetAvailableRefreshRates())
                    this.CmbRefresh.Items.Add(hz + " Hz");
            } catch { }

            this.CmbTimer.Items.AddRange(new object[] { Unchanged, "ON (0.5 ms)", "OFF (Default)" });
            this.CmbGamingTweaks.Items.AddRange(new object[] { Unchanged, "Apply Gaming Tweaks" });
        }

        private static void SelectOrDefault(ComboBox cmb, string value) {
            int idx = !string.IsNullOrEmpty(value) ? cmb.FindStringExact(value) : -1;
            cmb.SelectedIndex = idx >= 0 ? idx : 0;
        }

        private void LoadData(SystemProfileData p) {
            if(p == null) {
                this.TxtName.Text = "Custom Mode";
                this.CmbFanProg.SelectedIndex = 0;
                this.CmbPowerPlan.SelectedIndex = 0;
                this.CmbGpuPower.SelectedIndex = 0;
                this.CmbNvpwr.SelectedIndex = 0;
                this.CmbRefresh.SelectedIndex = 0;
                this.CmbTimer.SelectedIndex = 0;
                this.CmbGamingTweaks.SelectedIndex = 0;
                this.ChkPl1.Checked = this.ChkPl2.Checked = this.ChkPl4.Checked = this.ChkPlGpu.Checked = false;
                this.NumPl1.Enabled = this.NumPl2.Enabled = this.NumPl4.Enabled = this.NumPlGpu.Enabled = false;
                this.ChkOcOffsets.Checked = this.ChkMaxClock.Checked = this.ChkMaxTemp.Checked = false;
                this.NumCoreOff.Enabled = this.NumMemOff.Enabled = this.NumMaxClock.Enabled = this.NumMaxTemp.Enabled = false;
                this.ChkLaunchMin.Checked = true;
                return;
            }

            this.TxtName.Text = p.Name ?? "";
            SelectOrDefault(this.CmbFanProg, string.IsNullOrWhiteSpace(p.FanProgram) ? Unchanged : p.FanProgram);
            SelectOrDefault(this.CmbPowerPlan, string.IsNullOrWhiteSpace(p.PowerPlan) ? Unchanged : p.PowerPlan);
            SelectOrDefault(this.CmbGpuPower, string.IsNullOrWhiteSpace(p.GpuPower) ? Unchanged : p.GpuPower);

            if(p.NvpwrWatts < 0) SelectOrDefault(this.CmbNvpwr, "Stock (175W)");
            else if(p.NvpwrWatts > 0) SelectOrDefault(this.CmbNvpwr, p.NvpwrWatts + "W");
            else this.CmbNvpwr.SelectedIndex = 0;

            if(p.RefreshRate > 0) {
                string hzTxt = p.RefreshRate + " Hz";
                if(!this.CmbRefresh.Items.Contains(hzTxt))
                    this.CmbRefresh.Items.Add(hzTxt);
                SelectOrDefault(this.CmbRefresh, hzTxt);
            } else {
                this.CmbRefresh.SelectedIndex = 0;
            }

            this.ChkPl1.Checked = p.CpuPl1 > 0;
            this.NumPl1.Enabled = this.ChkPl1.Checked;
            if(p.CpuPl1 > 0) this.NumPl1.Value = BiosCpuPowerLimits.ClampPl1(p.CpuPl1);

            this.ChkPl2.Checked = p.CpuPl2.HasValue && p.CpuPl2.Value > 0;
            this.NumPl2.Enabled = this.ChkPl2.Checked;
            if(this.ChkPl2.Checked) this.NumPl2.Value = BiosCpuPowerLimits.ClampPl2(p.CpuPl2.Value);

            this.ChkPl4.Checked = p.CpuPl4.HasValue && p.CpuPl4.Value > 0;
            this.NumPl4.Enabled = this.ChkPl4.Checked;
            if(this.ChkPl4.Checked) this.NumPl4.Value = BiosCpuPowerLimits.ClampPl4(p.CpuPl4.Value);

            this.ChkPlGpu.Checked = p.CpuPlWithGpu.HasValue && p.CpuPlWithGpu.Value > 0;
            this.NumPlGpu.Enabled = this.ChkPlGpu.Checked;
            if(this.ChkPlGpu.Checked) this.NumPlGpu.Value = BiosCpuPowerLimits.ClampPlWithGpu(p.CpuPlWithGpu.Value);

            this.ChkOcOffsets.Checked = p.GpuCoreOffset.HasValue || p.GpuMemOffset.HasValue;
            this.NumCoreOff.Enabled = this.NumMemOff.Enabled = this.ChkOcOffsets.Checked;
            if(this.ChkOcOffsets.Checked) {
                var c = GpuOcLogic.Clamp(new GpuOcSettings(p.GpuCoreOffset ?? 0, p.GpuMemOffset ?? 0, 0, 0));
                this.NumCoreOff.Value = c.CoreOffsetMHz;
                this.NumMemOff.Value = c.MemOffsetMHz;
            }

            this.ChkMaxClock.Checked = p.GpuMaxClock.HasValue;
            this.NumMaxClock.Enabled = this.ChkMaxClock.Checked;
            if(p.GpuMaxClock.HasValue)
                this.NumMaxClock.Value = Math.Max(0, Math.Min(GpuOcLogic.ClockCapMax, p.GpuMaxClock.Value));

            this.ChkMaxTemp.Checked = p.GpuMaxTemp.HasValue;
            this.NumMaxTemp.Enabled = this.ChkMaxTemp.Checked;
            if(p.GpuMaxTemp.HasValue)
                this.NumMaxTemp.Value = Math.Max(0, Math.Min(GpuOcLogic.TempLimitMax, GpuOcLogic.ClampMaxTemp(p.GpuMaxTemp.Value)));

            this.CmbTimer.SelectedIndex = p.HighResTimer.HasValue ? (p.HighResTimer.Value ? 1 : 2) : 0;
            this.CmbGamingTweaks.SelectedIndex = p.GamingPowerTweaks == true ? 1 : 0;
            this.TxtLaunchExe.Text = p.LaunchExe ?? "";
            this.ChkLaunchMin.Checked = p.LaunchMinimized;
        }

        private void EventFillLiveClick(object sender, EventArgs e) {
            if(this.Op == null)
                return;

            if(this.Op.Program != null && this.Op.Program.IsEnabled)
                SelectOrDefault(this.CmbFanProg, this.Op.Program.GetName());

            string plan = Os.GetActivePowerPlanName();
            if(!string.IsNullOrWhiteSpace(plan)) {
                if(!this.CmbPowerPlan.Items.Contains(plan))
                    this.CmbPowerPlan.Items.Add(plan);
                SelectOrDefault(this.CmbPowerPlan, plan);
            }

            var snap = GuiTray.Context?.Monitor?.Current;
            var lim = this.Op.LastCpuPowerLimits;
            int pl1 = lim.Pl1 > 0 ? lim.Pl1 : (this.Op.LastCpuPl1Watts > 0 ? this.Op.LastCpuPl1Watts : (snap != null && snap.EcEnforcedPl1 > 0 ? snap.EcEnforcedPl1 : (snap != null ? snap.EcCpuPl1 : 0)));
            int pl2 = lim.Pl2 > 0 ? lim.Pl2 : (snap != null && snap.EcEnforcedPl2 > 0 ? snap.EcEnforcedPl2 : (snap != null ? snap.EcCpuPl2 : 0));
            int pl4 = lim.Pl4 > 0 ? lim.Pl4 : (snap != null && snap.EcEnforcedPl4 > 0 ? snap.EcEnforcedPl4 : (snap != null ? snap.EcCpuPl4 : 0));
            if(pl1 > 0) { this.ChkPl1.Checked = true; this.NumPl1.Value = BiosCpuPowerLimits.ClampPl1(pl1); }
            if(pl2 > 0) { this.ChkPl2.Checked = true; this.NumPl2.Value = BiosCpuPowerLimits.ClampPl2(pl2); }
            if(pl4 > 0) { this.ChkPl4.Checked = true; this.NumPl4.Value = BiosCpuPowerLimits.ClampPl4(pl4); }
            if(lim.PlWithGpu > 0) { this.ChkPlGpu.Checked = true; this.NumPlGpu.Value = BiosCpuPowerLimits.ClampPlWithGpu(lim.PlWithGpu); }

            if(snap != null) {
                string gpuLvl = snap.GpuCustomTgp == OmenMon.Hardware.Bios.BiosData.GpuCustomTgp.Off ? "Minimum"
                    : (snap.GpuPpab == OmenMon.Hardware.Bios.BiosData.GpuPpab.On ? "Maximum" : "Medium");
                SelectOrDefault(this.CmbGpuPower, gpuLvl);
            }

            int liveTdp = (snap != null && snap.GpuTelemetry.Available && snap.GpuTelemetry.EnforcedPowerLimitWatts > 0)
                ? ((snap.GpuTelemetry.EnforcedPowerLimitWatts + 2) / 5) * 5
                : this.Op.LastNvpwrWatts;
            if(liveTdp > 0)
                SelectOrDefault(this.CmbNvpwr, liveTdp == 175 ? "Stock (175W)" : (liveTdp + "W"));

            int hz = Os.GetRefreshRate();
            if(hz > 0) {
                string hzTxt = hz + " Hz";
                if(!this.CmbRefresh.Items.Contains(hzTxt))
                    this.CmbRefresh.Items.Add(hzTxt);
                SelectOrDefault(this.CmbRefresh, hzTxt);
            }

            if(NvApiOc.IsAvailable) {
                var oc = GpuOcLogic.Clamp(NvApiOc.GetAppliedSettings());
                this.ChkOcOffsets.Checked = true;
                this.NumCoreOff.Value = Math.Max(this.NumCoreOff.Minimum, Math.Min(this.NumCoreOff.Maximum, oc.CoreOffsetMHz));
                this.NumMemOff.Value = Math.Max(this.NumMemOff.Minimum, Math.Min(this.NumMemOff.Maximum, oc.MemOffsetMHz));
                this.ChkMaxClock.Checked = oc.MaxClockMHz > 0;
                if(oc.MaxClockMHz > 0)
                    this.NumMaxClock.Value = Math.Max(this.NumMaxClock.Minimum, Math.Min(this.NumMaxClock.Maximum, oc.MaxClockMHz));
                this.ChkMaxTemp.Checked = oc.MaxTempC > 0;
                if(oc.MaxTempC > 0)
                    this.NumMaxTemp.Value = Math.Max(this.NumMaxTemp.Minimum, Math.Min(this.NumMaxTemp.Maximum, oc.MaxTempC));
            }

            this.CmbTimer.SelectedIndex = Os.IsHighResTimerEnabled ? 1 : 2;
            this.LblStatus.ForeColor = HubTheme.Current.AccentCyan;
            this.LblStatus.Text = "Captured live settings into editor. Review and click Save Mode.";
        }

        private SystemProfileData BuildProfileFromInputs() {
            var sp = new SystemProfileData {
                Name = (this.TxtName.Text ?? "").Trim(),
                FanProgram = this.CmbFanProg.SelectedIndex > 0 ? (string)this.CmbFanProg.SelectedItem : "",
                PowerPlan = this.CmbPowerPlan.SelectedIndex > 0 ? (string)this.CmbPowerPlan.SelectedItem : "",
                GpuPower = this.CmbGpuPower.SelectedIndex > 0 ? (string)this.CmbGpuPower.SelectedItem : "",
                LaunchExe = (this.TxtLaunchExe.Text ?? "").Trim(),
                LaunchMinimized = this.ChkLaunchMin.Checked,
                GpuSmartVramLockMHz = this.SourceProfile != null ? this.SourceProfile.GpuSmartVramLockMHz : null,
                Caffeine            = this.SourceProfile != null ? this.SourceProfile.Caffeine : null,
                CudaForceP2Off      = this.SourceProfile != null ? this.SourceProfile.CudaForceP2Off : null,
                BiosIdleMode        = this.SourceProfile != null ? this.SourceProfile.BiosIdleMode : null
            };

            string nvp = this.CmbNvpwr.SelectedItem as string;
            if(!string.IsNullOrEmpty(nvp) && nvp != Unchanged) {
                if(nvp.StartsWith("Stock", StringComparison.OrdinalIgnoreCase))
                    sp.NvpwrWatts = -1;
                else {
                    int w;
                    if(int.TryParse(nvp.Replace("W", "").Trim(), out w))
                        sp.NvpwrWatts = w;
                }
            }

            string hzTxt = this.CmbRefresh.SelectedItem as string;
            if(!string.IsNullOrEmpty(hzTxt) && hzTxt != Unchanged) {
                int hz;
                if(int.TryParse(hzTxt.Replace("Hz", "").Trim(), out hz))
                    sp.RefreshRate = hz;
            }

            if(this.ChkPl1.Checked)   sp.CpuPl1 = (int)this.NumPl1.Value;
            if(this.ChkPl2.Checked)   sp.CpuPl2 = (int)this.NumPl2.Value;
            if(this.ChkPl4.Checked)   sp.CpuPl4 = (int)this.NumPl4.Value;
            if(this.ChkPlGpu.Checked) sp.CpuPlWithGpu = (int)this.NumPlGpu.Value;

            if(this.ChkOcOffsets.Checked) {
                var c = GpuOcLogic.Clamp(new GpuOcSettings((int)this.NumCoreOff.Value, (int)this.NumMemOff.Value, 0, 0));
                sp.GpuCoreOffset = c.CoreOffsetMHz;
                sp.GpuMemOffset  = c.MemOffsetMHz;
            }
            if(this.ChkMaxClock.Checked) {
                int rawCap = (int)this.NumMaxClock.Value;
                sp.GpuMaxClock = rawCap <= 0 ? 0 : GpuOcLogic.Clamp(new GpuOcSettings(0, 0, rawCap, 0)).MaxClockMHz;
            }
            if(this.ChkMaxTemp.Checked) {
                sp.GpuMaxTemp = GpuOcLogic.ClampMaxTemp((int)this.NumMaxTemp.Value);
            }

            if(this.CmbTimer.SelectedIndex == 1) sp.HighResTimer = true;
            else if(this.CmbTimer.SelectedIndex == 2) sp.HighResTimer = false;

            if(this.CmbGamingTweaks.SelectedIndex == 1)
                sp.GamingPowerTweaks = true;

            return sp;
        }

        private void SaveAndClose(bool applyNow) {
            if(this.Op == null)
                return;

            var model = BuildProfileFromInputs();
            string msg;
            if(!this.Op.SaveOrUpdateSystemProfile(model, this.IsNew ? "" : this.OriginalName, out msg)) {
                this.LblStatus.ForeColor = HubTheme.Current.AccentRose;
                this.LblStatus.Text = msg;
                return;
            }

            this.SavedProfileName = model.Name;
            this.ShouldApplyNow = applyNow;
            this.DialogResult = DialogResult.OK;
            Close();
        }

        private void EventDeleteClick(object sender, EventArgs e) {
            if(this.Op == null || this.IsNew)
                return;

            DialogResult ans = MessageBox.Show(this,
                "Delete System Mode '" + this.OriginalName + "'?",
                Config.AppName + " — Delete Mode",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if(ans != DialogResult.Yes)
                return;

            string msg;
            if(!this.Op.DeleteSystemProfile(this.OriginalName, out msg)) {
                this.LblStatus.ForeColor = HubTheme.Current.AccentRose;
                this.LblStatus.Text = msg;
                return;
            }

            this.WasDeleted = true;
            this.DialogResult = DialogResult.OK;
            Close();
        }
    }

}
