  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;
using OmenMon.AppCli;
using OmenMon.Hardware.Bios;
using OmenMon.Hardware.Ec;
using OmenMon.Hardware.Gpu;
using OmenMon.Hardware.Platform;
using OmenMon.Library;

namespace OmenMon.AppGui {

#region Renderer Override
    // Overrides the menu renderer
    public class GuiMenuCustomRenderer : ToolStripProfessionalRenderer {

        // Checks if an item is tagged as not selectable
        private bool IsNoSelect(object item) {
            try {
                if(((string) item).Contains(GuiMenu.MENU_TAG_NO_SELECT))
                    return true;
            } catch { }
            return false;
        }

        // Overrides the default renderer to disable menu header selection
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {

            // Skip highlighting of menu items tagged not to be selectable
            if(!IsNoSelect(e.Item.Tag))
               base.OnRenderMenuItemBackground(e);

        }

    }
#endregion

    // Handles the notification icon context menu
    public class GuiMenu {

#region Constants
        // Menu item prefixes, interfixes, and suffixes
        private const string P_PROFILE = Gui.M_ACT + "Profile";
        private const string P_CPU_PL1 = Gui.M_ACT + "CpuPl1";
        private const string P_POWER_PLAN = Gui.M_ACT + "PowerPlan";
        private const string P_NVPWR = Gui.M_ACT + "Nvpwr";
        private const string P_GPU_REFRESH_VAL = Gui.M_ACT + Gui.G_GPU + "RefreshVal";

        private const string P_FAN_MODE = Gui.M_ACT + Gui.G_FAN + "Mode";
        private const string X_FAN_MODE_LEGACY = "L";

        private const string P_FAN_PROG = Gui.M_ACT + Gui.G_FAN + "Prog";

        private const string P_GPU_POWER = Gui.M_ACT + Gui.G_GPU + "Power";
        private const string S_GPU_POWER_MAX = "Max";
        private const string S_GPU_POWER_MED = "Med";
        private const string S_GPU_POWER_MIN = "Min";

        private const string P_GPU_REFRESH = Gui.M_ACT + Gui.G_GPU + "Refresh";
        private const string S_GPU_REFRESH_HIGH = "High";
        private const string S_GPU_REFRESH_LOW = "Low";

        private const string P_GPU_MODE = Gui.M_ACT + Gui.G_GPU + "Mode";
        private const string S_GPU_MODE_DISCRETE = "Discrete";
        private const string S_GPU_MODE_OPTIMUS = "Optimus";

        private const string P_KBD_COLOR_PRESET = Gui.M_ACT + Gui.G_KBD + "ColorPreset";
        private const string X_KBD_COLOR_PRESET_DEFAULT = Config.ColorPresetDefaultPrefix;

        private const string P_SET_TASK = Gui.M_ACT + Gui.G_SET + "Task";
        private const string S_SET_TASK_GUI = "Gui";
        private const string S_SET_TASK_KEY = "Key";
        private const string S_SET_TASK_MUX = "Mux";

        private const string S_TOGGLE_FORM_MAIN_HIDE = "Hide";

        private const string I_SET_TEMP_UNIT    = Gui.M_ACT + Gui.G_SET + "TempUnit";
        private const string I_FAN_EXPORT       = Gui.M_ACT + Gui.G_FAN + "Export";
        private const string I_FAN_IMPORT       = Gui.M_ACT + Gui.G_FAN + "Import";
        private const string I_FAN_EDITOR       = Gui.M_ACT + Gui.G_FAN + "Editor";

        // Menu item identifiers
        private const string I_APPNAME = Gui.M_HDR + "App";
        private const string I_APPLANG = Gui.M_HDR + "AppLang";

        private const string I_PROFILES = Gui.M_SUB + "Profiles";
        private const string I_POWER = Gui.M_SUB + "PowerControls";
        private const string I_POWER_CPU_PL1 = Gui.M_SUB + "CpuPl1";
        private const string I_POWER_PLANS = Gui.M_SUB + "PowerPlans";
        private const string I_POWER_NVPWR = Gui.M_SUB + "Nvpwr";
        private const string I_POWER_GPU_OC = Gui.M_SUB + "GpuOc";
        private const string I_POWER_GPU_OC_STARTUP = Gui.M_ACT + "GpuOcApplyStartup";
        private const string I_POWER_GPU_OC_RESET = Gui.M_ACT + "GpuOcResetStock";
        private const string I_POWER_CAFFEINE = Gui.M_ACT + "PowerCaffeine";
        private const string I_POWER_WATCHDOG = Gui.M_HDR + "PowerWatchdog";

        private const string I_FAN = Gui.M_SUB + Gui.G_FAN;
        private const string I_FAN_MAX = Gui.M_ACT + Gui.G_FAN + "Max";
        private const string I_FAN_OFF = Gui.M_ACT + Gui.G_FAN + "Off";

        private const string I_GPU = Gui.M_SUB + Gui.G_GPU;
        private const string I_GPU_DISPLAY_COLOR = Gui.M_ACT + Gui.G_GPU + "DisplayColor";
        private const string I_GPU_DISPLAY_OFF = Gui.M_ACT + Gui.G_GPU + "DisplayOff";
        private const string I_GPU_POWER_MAX = P_GPU_POWER + S_GPU_POWER_MAX;
        private const string I_GPU_POWER_MED = P_GPU_POWER + S_GPU_POWER_MED;
        private const string I_GPU_POWER_MIN = P_GPU_POWER + S_GPU_POWER_MIN;
        private const string I_GPU_REFRESH_HIGH = P_GPU_REFRESH + S_GPU_REFRESH_HIGH;
        private const string I_GPU_REFRESH_LOW = P_GPU_REFRESH + S_GPU_REFRESH_LOW;
        private const string I_GPU_MODE_DISCRETE = P_GPU_MODE + S_GPU_MODE_DISCRETE;
        private const string I_GPU_MODE_OPTIMUS = P_GPU_MODE + S_GPU_MODE_OPTIMUS;

        private const string I_KBD = Gui.M_SUB + Gui.G_KBD;
        private const string I_KBD_BACKLIGHT = Gui.M_ACT + Gui.G_KBD + "Backlight";

        private const string I_SET = Gui.M_SUB + Gui.G_SET;
        private const string I_SET_STAY_TOP = Gui.M_ACT + Gui.G_SET + "StayTop";
        private const string I_SET_ICON_DYN = Gui.M_ACT + Gui.G_SET + "IconDyn";
        private const string I_SET_ICON_DYN_BG = Gui.M_ACT + Gui.G_SET + "IconDynBg";
        private const string I_SET_TASK_GUI = P_SET_TASK + S_SET_TASK_GUI;
        private const string I_SET_AUTOCONFIG = Gui.M_ACT + Gui.G_SET + "Autoconfig";
        private const string I_SET_TASK_KEY = P_SET_TASK + S_SET_TASK_KEY;
        private const string I_SET_TASK_MUX = P_SET_TASK + S_SET_TASK_MUX;

        private const string I_TOGGLE_FORM_MAIN = Gui.M_ACT + "ToggleFormMain";
        private const string I_EXIT = Gui.M_ACT + "Exit";
        private const string I_CONTRIBUTE = Gui.M_ACT + "ContributeHwData";
        private const string I_COPY_DIAG = Gui.M_ACT + "CopyDiag";

        // Menu tag identifiers
        internal const string MENU_TAG_PERSIST = "Persist";
        internal const string MENU_TAG_NO_SELECT = "NoSelect";
#endregion

#region Data & Initialization
        // Parent class reference
        private GuiTray Context;

        // Flag that marks the menu not to be closed due to the last-clicked item
        private bool IsPersistent;

        // Sub-menu branch data
        private ToolStripMenuItem MenuProfiles, MenuFan, MenuGpu, MenuPower, MenuCpuPl1, MenuPowerPlans, MenuNvpwr, MenuGpuOc, MenuKbd, MenuSettings;

        // Constructs the menu class
        public GuiMenu(GuiTray context) {

            // Initialize the parent class reference
            this.Context = context;

            // Create the menu
            Create();

        }
#endregion

#region Menu Action Events
        // Launches the Auto-Calibration Wizard. The wizard runs the fans through a
        // multi-step profile, dumps the EC at each step, and identifies the RPM tach
        // registers heuristically — replacing the old manual "paste a dump on GitHub"
        // workflow on boards where HP has shuffled the EC layout.
        private void EventActionAutoCalibrate(object sender, EventArgs e) {
            try {
                var fans = Context.Op?.Platform?.Fans;
                var program = Context.Op?.Program;
                using(var dlg = new GuiFormCalibration(fans, program)) {
                    dlg.ShowDialog();
                }
            } catch(Exception ex) {
                MessageBox.Show(
                    "Could not start Auto-Calibration: " + ex.Message,
                    Config.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        // Generates the full -Diag diagnostic report (probe + environment +
        // driver status + AutoCal sidecar + EC trace + crash log inventory)
        // and copies it to the clipboard so the user can paste it straight
        // into a GitHub issue. The browser is intentionally not opened here
        // — this is the "I'm already filing an issue, help me describe it"
        // entry point, not the discovery one.
        private void EventActionCopyDiag(object sender, EventArgs e) {
            try {
                string markdown = CliOp.DiagGetMarkdown();
                Clipboard.SetText(markdown);
                MessageBox.Show(
                    "Diagnostic report copied to the clipboard.\n\n" +
                    "Paste it into a new GitHub issue at:\n" +
                    "https://github.com/seakyy/OmenMon-Reborn/issues\n\n" +
                    "Nothing has been uploaded — the report only leaves this machine when you paste it yourself.",
                    Config.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            } catch(Exception ex) {
                MessageBox.Show(
                    "Could not generate diagnostic report: " + ex.Message,
                    Config.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        // Generates a hardware dump, copies it to the clipboard, and opens the GitHub issues page
        private void EventActionContribute(object sender, EventArgs e) {
            try {
                string markdown = CliOp.ProbeGetMarkdown(includeEcDiff: false);
                Clipboard.SetText(markdown);
                Process.Start("https://github.com/seakyy/OmenMon-Reborn/issues/new");
                MessageBox.Show(
                    "Hardware dump copied to clipboard!\n\nThe GitHub new-issue page is opening in your browser.\nPaste the clipboard content into the issue body to help support your device.",
                    Config.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            } catch(Exception ex) {
                MessageBox.Show(
                    "Could not generate hardware dump: " + ex.Message,
                    Config.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        // Shows the about dialog
        private void EventActionAbout(object sender, EventArgs e) {

            // Show the dialog
            GuiOp.About();

        }

        // Safely notifies GuiFormMain of an external state/profile change on the UI thread
        private void NotifyFormMainExternalUpdate() {
            try {
                var frm = Context.FormMain;
                if(frm == null || frm.IsDisposed || !frm.IsHandleCreated)
                    return;
                if(frm.InvokeRequired)
                    frm.BeginInvoke((Action)(() => frm.OnExternalProfileApplied()));
                else
                    frm.OnExternalProfileApplied();
            } catch { }
        }

        // Applies a 1-click System Profile on a background thread so UI never blocks
        private void EventActionSystemProfile(object sender, EventArgs e) {
            string name = ((ToolStripMenuItem) sender).Name.Substring(P_PROFILE.Length);
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                if(!Context.Op.ApplySystemProfile(name, out msg))
                    Context.Monitor?.EnqueueBalloon(msg, Config.AppName, ToolTipIcon.Warning);
                try {
                    var frm = Context.FormMain;
                    if(frm != null && !frm.IsDisposed && frm.IsHandleCreated)
                        frm.BeginInvoke((Action)(() => frm.OnExternalProfileApplied()));
                } catch { }
            });
        }

        // Sets BIOS CPU PL1/PL2 limit [W] on a background thread
        private void EventActionCpuPl1(object sender, EventArgs e) {
            int watts;
            if(!int.TryParse(((ToolStripMenuItem) sender).Name.Substring(P_CPU_PL1.Length), out watts))
                return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string err;
                if(Context.Op.SetCpuPowerLimit1(watts, out err))
                    Context.Monitor?.EnqueueBalloon("CPU Power Limit (PL1) set to " + watts + " W", Config.AppName, ToolTipIcon.Info);
                else
                    Context.Monitor?.EnqueueBalloon("Failed to set CPU PL1: " + err, Config.AppName, ToolTipIcon.Warning);
            });
        }

        // Switches the Windows power plan natively via PowrProf.dll
        private void EventActionPowerPlan(object sender, EventArgs e) {
            string guidStr = ((ToolStripMenuItem) sender).Name.Substring(P_POWER_PLAN.Length);
            string rName; Guid rGuid;
            if(Os.SetPowerPlan(guidStr, out rName, out rGuid)) {
                Context.Op.MarkProfileModified();
                Context.Monitor?.RequestSample();
                NotifyFormMainExternalUpdate();
            }
        }

        // Applies Nvpwr GPU TDP target [W] asynchronously
        private void EventActionNvpwr(object sender, EventArgs e) {
            int watts;
            if(!int.TryParse(((ToolStripMenuItem) sender).Name.Substring(P_NVPWR.Length), out watts))
                return;
            Guid activeGuid = Os.GetActivePowerPlanGuid();
            NvpwrBridge.ApplyTargetAsync(watts, activeGuid, (ok, msg) => {
                if(ok) {
                    Context.Op.LastNvpwrWatts = watts <= 0 ? 175 : watts;
                    Context.Op.MarkProfileModified();
                }
                Context.Monitor?.EnqueueBalloon(msg, Config.AppName + " — GPU TDP", ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
            });
        }

        // Toggles Keep-Awake (Caffeine) mode
        private void EventActionCaffeine(object sender, EventArgs e) {
            Os.SetCaffeine(!Os.IsCaffeineEnabled);
            UpdatePowerMenu();
        }

        // Sets a dynamically enumerated display refresh rate [Hz]
        private void EventActionDynamicRefresh(object sender, EventArgs e) {
            int hz;
            if(int.TryParse(((ToolStripMenuItem) sender).Name.Substring(P_GPU_REFRESH_VAL.Length), out hz)) {
                Os.SetRefreshRate(hz);
                Context.Op.MarkProfileModified();
                NotifyFormMainExternalUpdate();
            }
        }

        // Applies startup GPU OC settings directly from tray menu
        private void EventActionGpuOcStartup(object sender, EventArgs e) {
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = Context.Op.ApplyGpuOc(
                    new GpuOcSettings(Config.GpuOcCoreOffset, Config.GpuOcMemOffset, Config.GpuOcMaxClock, Config.GpuOcMaxTemp),
                    false,
                    out msg);
                if(ok)
                    NotifyFormMainExternalUpdate();
                Context.Monitor?.EnqueueBalloon(msg, Config.AppName + " — GPU OC", ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
            });
        }

        // Resets GPU OC back to Stock (0 / 0) directly from tray menu
        private void EventActionGpuOcReset(object sender, EventArgs e) {
            System.Threading.ThreadPool.QueueUserWorkItem(_ => {
                string msg;
                bool ok = NvApiOc.ResetToStock(out msg);
                if(ok) {
                    Context.Op.SyncThermalGovernorConfig(0, 0);
                    Context.Op.MarkProfileModified();
                    NotifyFormMainExternalUpdate();
                }
                Context.Monitor?.RequestSample();
                Context.Monitor?.EnqueueBalloon(msg, Config.AppName + " — GPU OC", ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
            });
        }

        // Toggles the keyboard backlight on or off
        private void EventActionBacklight(object sender, EventArgs e) {

            // If the main form and the keyboard class have been initialized
            if(Context.FormMain != null && Context.FormMain.Kbd != null) {

                // Use the main form routine to update
                Context.FormMain.Kbd.SetBacklight(!((ToolStripMenuItem) sender).Checked);

                // Update the main form
                Context.FormMain.UpdateKbd();

            } else

                // Make a platform call otherwise
                Context.Op.Platform.System.SetKbdBacklight(!((ToolStripMenuItem) sender).Checked);

            // Update the menu section
            UpdateKbdBacklight();

        }

        // Changes the keyboard backlight color
        private void EventActionBacklightColor(object sender, EventArgs e) {

            // If the main form and the keyboard class have been initialized
            if(Context.FormMain != null && Context.FormMain.Kbd != null) {

                // Use the main form routine to update
                Context.FormMain.Kbd.SetColors(
                    Config.ColorPreset[((ToolStripMenuItem) sender).Name.Remove(0, P_KBD_COLOR_PRESET.Length)]);

                // Update the main form
                Context.FormMain.UpdateKbd();

            } else

                // Make a platform call otherwise
                Context.Op.Platform.System.SetKbdColor(
                    Config.ColorPreset[((ToolStripMenuItem) sender).Name.Remove(0, P_KBD_COLOR_PRESET.Length)]);

            // Update the menu section
            UpdateKbdColorPreset();

        }

        // Switches the display off
        internal void EventActionDisplayOff(object sender, EventArgs e) {

            // Make the system call
            Os.SetDisplayOff();

            // Close the menu
            ((ToolStripDropDownItem) ((ToolStripMenuItem) sender).OwnerItem).DropDown.AutoClose = true;
            Context.Notification.ContextMenuStrip.Hide();

        }

        // Exits the application
        internal void EventActionExit(object sender, EventArgs e) {

            // Make the exit call
            Application.Exit();

        }

        // Toggles the maximum fan speed on and off
        private void EventActionFanMax(object sender, EventArgs e) {
            bool enableMax = !((ToolStripMenuItem) sender).Checked;

            // Show a safety warning for models where 100% max fan can freeze the EC.
            // Centralised in GuiOp.ConfirmMaxFanIfRisky so the wording / title /
            // default button stay in sync across every entry point. Kept OUTSIDE the
            // hardware lock so the dialog never blocks the monitor (and its thermal-panic
            // safety net) while it is open.
            if(enableMax && !GuiOp.ConfirmMaxFanIfRisky(Context.Op.Platform.System.GetProduct()))
                return;

            // Serialise the fan-control writes with the monitor thread
            lock(Context.Op.HardwareLock) {

                // Clear fan-off latch before enabling max so the BIOS will honour SetMax
                if(enableMax && Context.Op.Platform.Fans.GetOff())
                    Context.Op.Platform.Fans.SetOff(false);

                // Toggle the maximum fan speed
                Context.Op.Platform.Fans.SetMax(enableMax);

            }

            // Publish a fresh snapshot so the open form + menu reflect the change at once
            Context.Op.MarkProfileModified();
            Context.Monitor?.SampleNow();

            // Update the main form, if available
            NotifyFormMainExternalUpdate();

            // Update the menu section
            UpdateFan();

        }

        // Toggles the fan on and off entirely
        private void EventActionFanOff(object sender, EventArgs e) {

            // Toggle the fan on or off
            lock(Context.Op.HardwareLock)
                Context.Op.Platform.Fans.SetOff(!((ToolStripMenuItem) sender).Checked);

            // Publish a fresh snapshot so the open form + menu reflect the change at once
            Context.Op.MarkProfileModified();
            Context.Monitor?.SampleNow();

            // Update the main form, if available
            NotifyFormMainExternalUpdate();

            // Update the menu section
            UpdateFan();

        }

        // Switches the fan mode
        private void EventActionFanMode(object sender, EventArgs e) {

            // Retrieve the requested fan mode
            BiosData.FanMode fanModeAsk = (BiosData.FanMode) Enum.Parse(
                typeof(BiosData.FanMode),
                ((ToolStripMenuItem) sender).Name.Remove(0, P_FAN_MODE.Length));

            bool applied = false;

            // Serialise the read-modify-write with the monitor thread
            lock(Context.Op.HardwareLock) {

                // Retrieve the current fan mode
                BiosData.FanMode fanModeNow = Context.Op.Platform.Fans.GetMode();

                // "Max Fan" is a separate BIOS toggle (SetMaxFan) from the fan mode
                // (SetFanMode), and SetMode does not clear it — so choosing Auto/Default
                // (or any mode) while Max Fan was engaged left the fans pinned at maximum
                // (issue #77, reported by @AbhinavGenos on 8BCD). Release a *manually*
                // engaged Max Fan when the user picks a mode. This has to run even when the
                // requested mode equals the current one, because Max Fan sits on top of any
                // mode — the common "already in Default, toggled Max Fan, now click Default
                // to go back" case, where SetMode alone is a no-op. An active Thermal Panic
                // is deliberately left alone: that is a safety feature with its own max-fan
                // state machine, and clearing it from a menu click would just make it
                // re-assert on the next hot tick. Releasing Max Fan only ever lowers fan
                // speed, so it cannot trigger the 100%-fan EC-freeze quirk on
                // FanArray.HasMaxFanFreeze boards.
                bool manualMaxReleased = !Context.Op.IsThermalPanic
                    && Context.Op.Platform.Fans.GetMax();
                if(manualMaxReleased)
                    Context.Op.Platform.Fans.SetMax(false);

                // Apply the requested mode if it differs, or re-assert it when Max Fan was
                // just released, so the fans actually return to the automatic curve
                // (mirrors the main-window "Automatic" path in GuiFormMain).
                if(fanModeAsk != fanModeNow || manualMaxReleased || fanModeAsk == BiosData.FanMode.Eco) {
                    Context.Op.Platform.Fans.SetMode(fanModeAsk);
                    applied = true;

                    // OMEN Gaming Hub Performance Options & Presets (#102):
                    // ECO mode: Quiet thermal policy + GPU Min power + Low Refresh Rate (60Hz) + ~2800 RPM cap
                    // Quiet mode: Quiet thermal policy + GPU Min power + ~3200 RPM cap
                    // Default mode: Default thermal policy + GPU Med power + ~4000 RPM cap
                    // Performance mode: Performance thermal policy + GPU Max power + Uncapped full RPM
                    // Custom mode: Load saved custom parameters from OmenMon.xml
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
                            if(Enum.TryParse(Config.CustomPresetGpuPower, true, out BiosData.GpuPowerLevel customGpu))
                                Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(customGpu));
                            if(Config.CustomPresetCpuLevel > 0 && Config.CustomPresetGpuLevel > 0)
                                Context.Op.Platform.Fans.SetLevels(new byte[] { Config.CustomPresetCpuLevel, Config.CustomPresetGpuLevel });
                        }
                    } catch { }
                }

            }

            if(applied) {

                // Publish a fresh snapshot so the open form + menu reflect the change at once
                Context.Op.MarkProfileModified();
                Context.Monitor?.SampleNow();

                // Update the main form, if available
                NotifyFormMainExternalUpdate();

                // Update the menu section
                UpdateFan();

            }

        }

        // Switches the fan program
        private void EventActionFanProg(object sender, EventArgs e) {

            // Retrieve the requested fan program
            string fanProgNameAsk =
                ((ToolStripMenuItem) sender).Name.Remove(0, P_FAN_PROG.Length);

            // Serialise with the monitor's fan-program tick — FanProgram state is mutated
            // here and on the monitor thread, so start/stop must be mutually exclusive.
            bool switchedOn = false;
            lock(Context.Op.HardwareLock) {

                // If the requested program is the same as the running one, toggle it off;
                // otherwise start the requested program.
                if(fanProgNameAsk == Context.Op.Program.GetName()
                    && Context.Op.Program.IsEnabled)
                    Context.Op.Program.Terminate();
                else
                    switchedOn = Context.Op.Program.Run(fanProgNameAsk);

            }

            if(switchedOn) {
                string explicitPlan = Config.FanProgram.ContainsKey(fanProgNameAsk)
                    ? Config.FanProgram[fanProgNameAsk].PowerPlan
                    : "";
                string linkedPlan = ControlProtocol.ResolveFanProgramPowerPlan(
                    explicitPlan, Config.SystemProfiles, fanProgNameAsk);
                if(!string.IsNullOrEmpty(linkedPlan)) {
                    string rName; Guid rGuid;
                    Os.SetPowerPlan(linkedPlan, out rName, out rGuid);
                }
            }
            Context.Op.MarkProfileModified();

            // Delay the monitor's next program tick — Run() has already applied the curve
            Context.Monitor?.ResetProgramTick();

            // Publish a fresh snapshot, then refresh the form + menu
            Context.Monitor?.SampleNow();
            if(Context.FormMain != null)
                Context.FormMain.OnExternalProfileApplied();
            UpdateFan();

        }

        // Reloads the display color profile
        private void EventActionDisplayColor(object sender, EventArgs e) {

            // Call the native method
            Os.ReloadColorSettings();

        }

        // Switches the GPU mode
        private void EventActionGpuMode(object sender, EventArgs e) {

            bool changed = false;

            // Serialise the GPU read/write with the monitor (shared Settings caches)
            lock(Context.Op.HardwareLock) {

                // Retrieve the current GPU mode
                BiosData.GpuMode gpuModeNow = Context.Op.Platform.System.GetGpuMode(true);
                BiosData.GpuMode gpuModeAsk =
                    ((ToolStripMenuItem) sender).Name.EndsWith(S_GPU_MODE_DISCRETE) ?
                        BiosData.GpuMode.Discrete :
                           Context.Op.Platform.System.GetSystemData()
                           .GpuModeSwitch.HasFlag(BiosData.SysGpuModeSwitch.Supported8) ?
                               BiosData.GpuMode.Optimus : BiosData.GpuMode.Hybrid;

                // Proceed only if the mode is different than now
                if(gpuModeAsk != gpuModeNow) {

                    // Set the requested GPU mode
                    Context.Op.Platform.System.SetGpuMode(gpuModeAsk);

                    changed = true;

                }

            }

            if(changed) {

                // Publish a fresh snapshot (re-reads the GPU mode), then refresh the
                // menu checkmarks from it
                Context.Monitor?.SampleNow();
                UpdateGpuMode();

                // A restart is needed for the change to take effect (dialog kept
                // outside the hardware lock so it never blocks the monitor while open)
                Gui.ShowPromptReboot();

            }

        }

        // Changes the GPU power settings
        private void EventActionGpuPower(object sender, EventArgs e) {

            // Determine the requested preset from the selected menu option
            BiosData.GpuPowerLevel requested =
                ((ToolStripMenuItem) sender).Name.EndsWith(S_GPU_POWER_MAX) ? BiosData.GpuPowerLevel.Maximum :
                ((ToolStripMenuItem) sender).Name.EndsWith(S_GPU_POWER_MED) ? BiosData.GpuPowerLevel.Medium :
                BiosData.GpuPowerLevel.Minimum;

            BiosData.GpuPowerData applied;

            // Serialise the GPU read/write with the monitor (shared Settings caches)
            lock(Context.Op.HardwareLock) {

                // Set the requested GPU power and sync any active fan program cache
                Context.Op.Platform.System.SetGpuPower(new BiosData.GpuPowerData(requested));
                Context.Op.Program.OverrideGpuPower(requested);

                // Read the live state straight back. SetGpuPower waits Config.GpuPowerSetInterval
                // after the BIOS write, so this reflects what the firmware actually stored.
                applied = Context.Op.Platform.System.GetGpuPower(true);

            }
            Context.Op.MarkProfileModified();
            Context.FormMain?.OnExternalProfileApplied();

            // Refresh the menu checkmarks from the value we just read (pure UI work,
            // kept outside the hardware lock)
            UpdateGpuPower(applied);

            // If the firmware did not honour the request, the menu just snaps back to
            // Base Power with no explanation. On entry-level SKUs (HP Victus 15-fb1xxx /
            // 8C30, issue #79) the BIOS accepts the 0x22 write but the GPU has no
            // custom-TGP / PPAB support, so the setting never takes — "does nothing".
            // Surface a balloon so the user understands why instead of guessing.
            if(!GpuPowerMatches(applied, requested))
                Context.ShowBalloonTip(
                    Config.Locale.Get(Config.L_GUI_MENU + P_GPU_POWER + "Unsupported"),
                    Config.Locale.Get(Config.L_GUI_MENU + P_GPU_POWER + "UnsupportedTitle"),
                    ToolTipIcon.Warning);

        }

        // True when the live GPU power state matches the requested preset. Mirrors the
        // CustomTgp/Ppab mapping in GpuPowerData(GpuPowerLevel) and UpdateGpuPower():
        // Minimum = cTGP off; Medium = cTGP on + PPAB off; Maximum = cTGP on + PPAB on.
        private static bool GpuPowerMatches(BiosData.GpuPowerData data, BiosData.GpuPowerLevel level) {
            switch(level) {
                case BiosData.GpuPowerLevel.Minimum:
                    return data.CustomTgp == BiosData.GpuCustomTgp.Off;
                case BiosData.GpuPowerLevel.Medium:
                    return data.CustomTgp == BiosData.GpuCustomTgp.On && data.Ppab == BiosData.GpuPpab.Off;
                case BiosData.GpuPowerLevel.Maximum:
                    return data.CustomTgp == BiosData.GpuCustomTgp.On && data.Ppab == BiosData.GpuPpab.On;
                default:
                    return true;
            }
        }

        // Changes the display refresh rate
        private void EventActionGpuRefresh(object sender, EventArgs e) {

            // Set the requested refresh rate
            Os.SetRefreshRate(
                ((ToolStripMenuItem) sender).Name.Remove(0, P_GPU_REFRESH.Length)
                == S_GPU_REFRESH_HIGH ?
                    Config.PresetRefreshRateHigh : Config.PresetRefreshRateLow);

            Context.Op.MarkProfileModified();
            NotifyFormMainExternalUpdate();

            // Update the menu section
            UpdateGpuRefresh();

        }

        // Toggles the main GUI form
        internal void EventActionShowFormMain(object sender, EventArgs e) {

            // Show the form if it's hidden,
            // hide it otherwise
            Context.ToggleFormMain();
 
       }

        // Toggles temperature display between °C and °F
        private void EventActionToggleTempUnit(object sender, EventArgs e) {

            Config.TemperatureUseFahrenheit = !Config.TemperatureUseFahrenheit;
            ((ToolStripMenuItem) sender).Checked = Config.TemperatureUseFahrenheit;
            Config.Save();

            // Immediately refresh the main form if visible
            if(Context.FormMain != null && Context.FormMain.Visible)
                Context.FormMain.UpdateTmp();

        }

        // Exports the selected fan program to a file
        private void EventActionFanExport(object sender, EventArgs e) {

            // Pick which program to export from the item name
            string progName = ((ToolStripMenuItem) sender).Name.Remove(0, I_FAN_EXPORT.Length);
            if(!Config.FanProgram.ContainsKey(progName)) return;

            string safeFileName = string.Concat(progName.Split(
                System.IO.Path.GetInvalidFileNameChars())).Replace(" ", "_") + "_FanProfile.xml";
            using var dlg = new SaveFileDialog {
                Title = "Export Fan Profile — " + progName,
                Filter = "OmenMon Fan Profile (*.xml)|*.xml",
                FileName = safeFileName,
                DefaultExt = "xml"
            };
            if(dlg.ShowDialog() != DialogResult.OK) return;

            bool ok = Config.ExportFanProgram(progName, dlg.FileName);
            MessageBox.Show(
                ok ? "Fan profile \"" + progName + "\" exported successfully."
                   : "Export failed.",
                Config.AppName,
                MessageBoxButtons.OK,
                ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

        }

        // Imports a fan program from a file
        private void EventActionFanImport(object sender, EventArgs e) {

            using var dlg = new OpenFileDialog {
                Title = "Import Fan Profile",
                Filter = "OmenMon Fan Profile (*.xml)|*.xml",
                DefaultExt = "xml"
            };
            if(dlg.ShowDialog() != DialogResult.OK) return;

            string imported = Config.ImportFanProgram(dlg.FileName);
            if(imported == null) {
                MessageBox.Show(
                    "Import failed — the file is not a valid OmenMon fan profile.",
                    Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Persist and rebuild menu so the new program appears immediately
            Config.Save();
            Context.Menu.Create();

            MessageBox.Show(
                "Fan profile \"" + imported + "\" imported successfully.\nYou can now select it from the Fan menu.",
                Config.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);

        }

        // Opens the graphical fan-curve editor.
        //
        // Deliberately outside Context.Op.HardwareLock: the editor stays open for as
        // long as the user likes, and the lock has to stay available to the monitor
        // thread and the menu during that time. The dialog takes the lock itself,
        // briefly, around each individual hardware operation.
        private void EventActionFanEditor(object sender, EventArgs e) {
            try {
                using(var dlg = new GuiFormFanCurve(
                    Context.Op?.Program,
                    Context.Op?.Platform,
                    Context.Monitor,
                    Context.Op?.HardwareLock)) {
                    dlg.ShowDialog();
                }
            } catch(Exception ex) {
                MessageBox.Show(
                    "Could not open the fan curve editor: " + ex.Message,
                    Config.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            // The editor may have added, renamed or deleted profiles, and possibly
            // restarted the running program - rebuild the menu and refresh the state
            Context.Menu.Create();
            Context.Monitor?.ResetProgramTick();
            Context.Monitor?.SampleNow();
            if(Context.FormMain != null)
                Context.FormMain.UpdateFanCtl();
            UpdateFan();

        }

        // Toggles whether to stay on top of other windows or not
        private void EventActionToggleStayOnTop(object sender, EventArgs e) {

            // Toggle between the two options
            Config.GuiStayOnTop = !Config.GuiStayOnTop;

            // Update the form, if available
            if(Context.FormMain != null && Context.FormMain.Visible)
                Context.FormMain.TopMost = Config.GuiStayOnTop;

            // Save the settings
            Config.Save();

            // Update the menu
            ((ToolStripMenuItem) sender).Checked = Config.GuiStayOnTop;

        }

        // Toggles the dynamic notification icon on or off
        private void EventActionToggleIconDynamic(object sender, EventArgs e) {

            // Toggle between the dynamic and static icon
            Config.GuiDynamicIcon = !Config.GuiDynamicIcon;
            Context.Icon.SetDynamic(Config.GuiDynamicIcon);

            // Reset the icon tick counter,
            // the change takes effect immediately
            Context.UpdateIconTick = 0;

            // Save the settings
            Config.Save();

            // Update the menu
            ((ToolStripMenuItem) sender).Checked = Context.Icon.IsDynamic;

            // Toggle the setting for dynamic icon background
            // so that it is disabled if the icon is static
            ((ToolStripDropDownItem) ((ToolStripItem) sender).OwnerItem)
                .DropDownItems[I_SET_ICON_DYN_BG].Enabled = Context.Icon.IsDynamic;

        }

        // Toggles the dynamic background for the dynamic notification icon on or off
        private void EventActionToggleIconDynamicBackground(object sender, EventArgs e) {

            // Toggle the dynamic icon background on or off
            Config.GuiDynamicIconHasBackground = !Config.GuiDynamicIconHasBackground;
            Context.Icon.SetDynamicBackground(Config.GuiDynamicIconHasBackground);

            // Reset the icon tick counter,
            // the change takes effect immediately
            Context.UpdateIconTick = 0;

            // Save the settings
            Config.Save();

            // Update the menu
            ((ToolStripMenuItem) sender).Checked = Context.Icon.IsDynamicBackground;

        }

        // Toggles whether the application will automatically apply the configuration on startup
        private void EventActionToggleAutoConfig(object sender, EventArgs e) {

            // Toggle the setting
            Config.AutoConfig = !((ToolStripMenuItem) sender).Checked;

            // Save the settings
            Config.Save();

            // Update the menu
            ((ToolStripMenuItem) sender).Checked = Config.AutoConfig;

        }

        // Toggles whether the application will start automatically on Windows startup
        private void EventActionToggleTask(object sender, EventArgs e) {

            // Retrieve the requested task identifier
            Config.TaskId taskId = (Config.TaskId) Enum.Parse(
                typeof(Config.TaskId), 
                ((ToolStripMenuItem) sender).Name.Remove(0, P_SET_TASK.Length));

            // Make the change
            Hw.TaskSet(taskId, !((ToolStripMenuItem) sender).Checked);

            // Update the menu
            ((ToolStripMenuItem) sender).Checked = Hw.TaskGet(taskId);

        }
#endregion

#region Menu Handling Events
        // Sets the cursor to hand when it's over the application name header
        private void EventAppHeaderMouseEnter(object sender, EventArgs e) {
            Context.Notification.ContextMenuStrip.Cursor = Cursors.Hand;
        }

        // Sets the cursor back to default when it's no longer over the application name header
        private void EventAppHeaderMouseLeave(object sender, EventArgs e) {
            Context.Notification.ContextMenuStrip.Cursor = Cursors.Default;
        }

        // Prevents the menu from closing automatically (as long as the cursor is over it)
        private void EventDropDownMouseEnter(object sender, EventArgs e) {
            ((ToolStripDropDown) sender).AutoClose = false;
        }

        // Lets the menu close automatically (as soon as the cursor is no longer over it)
        private void EventDropDownMouseLeave(object sender, EventArgs e) {
            ((ToolStripDropDown) sender).AutoClose = true;
        }

        // Dynamically updates only the submenu that is just about to be opened
        private void EventDropDownOpening(object sender, CancelEventArgs e) {

            switch(((ToolStripDropDown) sender).OwnerItem.Name) {

                case I_PROFILES:
                    UpdateProfiles();
                    break;

                case I_FAN:
                    // Update the fan menu
                    UpdateFan();
                    break;

                case I_GPU:
                    // Update the graphics menu
                    UpdateGpuMode();
                    UpdateGpuPower();
                    UpdateGpuRefresh();
                    break;

                case I_POWER:
                    UpdatePowerMenu();
                    break;

                case I_KBD:
                    // Update the keyboard menu
                    UpdateKbdBacklight();
                    UpdateKbdColorPreset();
                    break;

                case I_SET:
                    // Update the settings menu
                    UpdateSettings();
                    break;

            }

        }

        // Handles the menu closing event, refuses to close it for items tagged persistent
        internal void EventClosing(object sender, ToolStripDropDownClosingEventArgs e) {

            // Only if the reason for closing the menu is an item click
            if(e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) {

                // If the last-clicked item marked it as persistent
                if(IsPersistent) {

                    // Hold the menu open
                    e.Cancel = true;

                    // Reset the persistence flag
                    IsPersistent = false;

                }

            }

        }

        // Handles a menu item click event
        // Sets the menu to stay open if the item is tagged as persistent
        internal void EventItemClicked(object sender, ToolStripItemClickedEventArgs e) {

            try {

                // The clicked item is tagged with a persistent flag
                if(((string) e.ClickedItem.Tag).Contains(MENU_TAG_PERSIST))

                    // Set the persistence flag
                    IsPersistent = true;

            } catch { }

        }

        // Dynamically updates the menu just before it is about to be opened
        internal void EventOpening(object sender, CancelEventArgs e) {

            // Since we populate the menu dynamically, it might be empty the first time,
            // in which case the system "optimizes" its cancel flag to true, overriden here
            e.Cancel = false;

            // Ask the monitor for one fresh full sample, off-thread: by the time the
            // user reaches a submenu, the published snapshot reflects current hardware,
            // and the menu render itself never touches the EC/BIOS on the UI thread
            // (issue #98 — the right-click → seconds-long stall).
            Context.Monitor?.RequestSample();

            // Update the main menu
            UpdateMain();

        }
#endregion

#region Menu Setup
        // Generates the initial menu
        public void Create() {
            Delete();

            // Set a custom renderer override
            Context.Notification.ContextMenuStrip.Renderer = new GuiMenuCustomRenderer();

            // Define the fan menu
            MenuFan = new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_FAN), null, null, I_FAN);
            MenuFan.DropDown.MouseEnter += EventDropDownMouseEnter;
            MenuFan.DropDown.MouseLeave += EventDropDownMouseLeave;
            MenuFan.DropDown.Opening += EventDropDownOpening;
            MenuFan.DropDownItems.AddRange(new ToolStripItem[] {
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_FAN_MAX), null, EventActionFanMax, I_FAN_MAX),
                new ToolStripSeparator(),
            });

            // Add fan programs only if the list is not empty,
            // and end the section with an extra separator
            if(Config.FanProgram.Keys.Count > 0) {
                foreach(string name in Config.FanProgram.Keys) {
                    MenuFan.DropDownItems.Add(new ToolStripMenuItem(
                        name,
                        null, EventActionFanProg, P_FAN_PROG + name));
                }
                MenuFan.DropDownItems.Add(new ToolStripSeparator());
            }

            // Continue with the remaining part of the fan menu: only clean OMEN presets (Eco, Quiet, Default, Performance, Custom)
            List<string> cleanModes = new List<string> { "Eco", "Quiet", "Default", "Performance", "Custom" };
            foreach(string name in cleanModes) {
                MenuFan.DropDownItems.Add(new ToolStripMenuItem(
                    Config.Locale.Get(Config.L_GUI_MENU + P_FAN_MODE + name),
                    null, EventActionFanMode, P_FAN_MODE + name));
            }
            MenuFan.DropDownItems.AddRange(new ToolStripItem[] {
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_FAN_OFF), null, EventActionFanOff, I_FAN_OFF),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_FAN_EDITOR), null, EventActionFanEditor, I_FAN_EDITOR),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_FAN_IMPORT), null, EventActionFanImport, I_FAN_IMPORT),
            });

            // Add localised "Export <Name>..." sub-items for each defined fan program
            if(Config.FanProgram.Keys.Count > 0) {
                string exportPrefix = Config.Locale.Get(Config.L_GUI_MENU + I_FAN_EXPORT);
                foreach(string name in Config.FanProgram.Keys) {
                    MenuFan.DropDownItems.Add(new ToolStripMenuItem(
                        exportPrefix + " \"" + name + "\"...",
                        null, EventActionFanExport, I_FAN_EXPORT + name));
                }
            }

            // Define the graphics menu
            MenuGpu = new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU), null, null, I_GPU);
            MenuGpu.DropDown.MouseEnter += EventDropDownMouseEnter;
            MenuGpu.DropDown.MouseLeave += EventDropDownMouseLeave;
            MenuGpu.DropDown.Opening += EventDropDownOpening;

            List<int> availRates = null;
            try { availRates = Os.GetAvailableRefreshRates(); } catch { }
            if(availRates != null && availRates.Count > 0) {
                for(int r = availRates.Count - 1; r >= 0; r--) {
                    int hz = availRates[r];
                    MenuGpu.DropDownItems.Add(new ToolStripMenuItem(
                        hz.ToString() + " " + Config.Locale.Get(Config.L_UNIT + "Frequency"),
                        null, EventActionDynamicRefresh, P_GPU_REFRESH_VAL + hz));
                }
            } else {
                MenuGpu.DropDownItems.Add(new ToolStripMenuItem(Config.PresetRefreshRateHigh.ToString() + " " + Config.Locale.Get(Config.L_UNIT + "Frequency") + " "
                    + Config.Locale.Get(Config.L_GUI_MENU + I_GPU_REFRESH_HIGH), null, EventActionGpuRefresh, I_GPU_REFRESH_HIGH));
                MenuGpu.DropDownItems.Add(new ToolStripMenuItem(Config.PresetRefreshRateLow.ToString() + " " + Config.Locale.Get(Config.L_UNIT + "Frequency") + " "
                    + Config.Locale.Get(Config.L_GUI_MENU + I_GPU_REFRESH_LOW), null, EventActionGpuRefresh, I_GPU_REFRESH_LOW));
            }
            MenuGpu.DropDownItems.AddRange(new ToolStripItem[] {
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_POWER_MIN), null, EventActionGpuPower, I_GPU_POWER_MIN),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_POWER_MED), null, EventActionGpuPower, I_GPU_POWER_MED),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_POWER_MAX), null, EventActionGpuPower, I_GPU_POWER_MAX),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_DISPLAY_COLOR), null, EventActionDisplayColor, I_GPU_DISPLAY_COLOR),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_DISPLAY_OFF), null, EventActionDisplayOff, I_GPU_DISPLAY_OFF),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_MODE_DISCRETE), null, EventActionGpuMode, I_GPU_MODE_DISCRETE),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_GPU_MODE_OPTIMUS), null, EventActionGpuMode, I_GPU_MODE_OPTIMUS),
            });

            // Define 1-click System Profiles menu (visible whenever SystemProfiles are configured)
            MenuProfiles = new ToolStripMenuItem("Profiles", null, null, I_PROFILES);
            MenuProfiles.DropDown.MouseEnter += EventDropDownMouseEnter;
            MenuProfiles.DropDown.MouseLeave += EventDropDownMouseLeave;
            MenuProfiles.DropDown.Opening += EventDropDownOpening;
            if(Config.SystemProfiles != null && Config.SystemProfiles.Count > 0) {
                foreach(var prof in Config.SystemProfiles) {
                    if(prof == null || string.IsNullOrWhiteSpace(prof.Name))
                        continue;
                    MenuProfiles.DropDownItems.Add(new ToolStripMenuItem(
                        prof.Name, null, EventActionSystemProfile, P_PROFILE + prof.Name));
                }
            }
            MenuProfiles.Visible = MenuProfiles.DropDownItems.Count > 0;

            // Define Power & Controls menu (CPU PL1, native Windows Power Plans, Nvpwr TDP, Caffeine, Watchdog)
            MenuPower = new ToolStripMenuItem("Power && Controls", null, null, I_POWER);
            MenuPower.DropDown.MouseEnter += EventDropDownMouseEnter;
            MenuPower.DropDown.MouseLeave += EventDropDownMouseLeave;
            MenuPower.DropDown.Opening += EventDropDownOpening;

            MenuCpuPl1 = new ToolStripMenuItem("CPU Power Limit (PL1)", null, null, I_POWER_CPU_PL1);
            foreach(int plWatts in new int[] { 35, 45, 65, 90, 120, 150 }) {
                MenuCpuPl1.DropDownItems.Add(new ToolStripMenuItem(
                    plWatts + " W", null, EventActionCpuPl1, P_CPU_PL1 + plWatts));
            }
            MenuPowerPlans = new ToolStripMenuItem("Windows Power Plan", null, null, I_POWER_PLANS);
            MenuNvpwr = new ToolStripMenuItem("GPU TDP (Nvpwr)", null, null, I_POWER_NVPWR);
            foreach(int nvpWatts in new int[] { 175, 200, 225 }) {
                string label = nvpWatts == 175 ? "Stock (175 W)" : (nvpWatts + " W");
                MenuNvpwr.DropDownItems.Add(new ToolStripMenuItem(label, null, EventActionNvpwr, P_NVPWR + nvpWatts));
            }
            MenuNvpwr.Visible = NvpwrBridge.IsAvailable();

            MenuGpuOc = new ToolStripMenuItem("GPU OC (NVAPI)", null, null, I_POWER_GPU_OC);
            MenuGpuOc.DropDownItems.Add(new ToolStripMenuItem("Apply Startup OC", null, EventActionGpuOcStartup, I_POWER_GPU_OC_STARTUP));
            MenuGpuOc.DropDownItems.Add(new ToolStripMenuItem("Reset to Stock (0 / 0)", null, EventActionGpuOcReset, I_POWER_GPU_OC_RESET));
            MenuGpuOc.Visible = NvApiOc.IsAvailable;

            var watchdogItem = new ToolStripMenuItem("Watchdog: OK", null, null, I_POWER_WATCHDOG);
            watchdogItem.Enabled = false;

            MenuPower.DropDownItems.AddRange(new ToolStripItem[] {
                MenuCpuPl1,
                MenuPowerPlans,
                MenuNvpwr,
                MenuGpuOc,
                new ToolStripMenuItem("Keep Awake (Caffeine)", null, EventActionCaffeine, I_POWER_CAFFEINE),
                new ToolStripSeparator(),
                watchdogItem
            });

            // Define the keyboard menu
            MenuKbd = new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_KBD), null, null, I_KBD);
            MenuKbd.DropDown.MouseEnter += EventDropDownMouseEnter;
            MenuKbd.DropDown.MouseLeave += EventDropDownMouseLeave;
            MenuKbd.DropDown.Opening += EventDropDownOpening;
            MenuKbd.DropDownItems.AddRange(new ToolStripItem[] {
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_KBD_BACKLIGHT), null, EventActionBacklight, I_KBD_BACKLIGHT),
                new ToolStripSeparator(),
            });

            // Add keyboard color presets
            foreach(string name in Config.ColorPreset.Keys)
                MenuKbd.DropDownItems.Add(new ToolStripMenuItem(
                    name.StartsWith(X_KBD_COLOR_PRESET_DEFAULT) ? Config.Locale.Get(Config.L_GUI_MENU + P_KBD_COLOR_PRESET + name) : name,
                    null, EventActionBacklightColor, P_KBD_COLOR_PRESET + name));

            // Define the settings menu
            MenuSettings = new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET), null, null, I_SET);
            MenuSettings.DropDown.MouseEnter += EventDropDownMouseEnter;
            MenuSettings.DropDown.MouseLeave += EventDropDownMouseLeave;
            MenuSettings.DropDown.Opening += EventDropDownOpening;
            MenuSettings.DropDownItems.AddRange(new ToolStripItem[] {
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_STAY_TOP), null, EventActionToggleStayOnTop, I_SET_STAY_TOP),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_ICON_DYN), null, EventActionToggleIconDynamic, I_SET_ICON_DYN),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_ICON_DYN_BG), null, EventActionToggleIconDynamicBackground, I_SET_ICON_DYN_BG),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_TASK_GUI), null, EventActionToggleTask, I_SET_TASK_GUI),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_AUTOCONFIG), null, EventActionToggleAutoConfig, I_SET_AUTOCONFIG),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_TASK_KEY), null, EventActionToggleTask, I_SET_TASK_KEY),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_TASK_MUX), null, EventActionToggleTask, I_SET_TASK_MUX),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_SET_TEMP_UNIT), null, EventActionToggleTempUnit, I_SET_TEMP_UNIT) {
                    Checked = Config.TemperatureUseFahrenheit, CheckOnClick = false }
            });

            // Define the top-level menu items
            Context.Notification.ContextMenuStrip.Items.AddRange(new ToolStripItem[] {
                new ToolStripMenuItem(Config.AppName, OmenMon.Resources.Icon.ToBitmap(), EventActionAbout, I_APPNAME),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI + "Translated"), null, null, I_APPLANG),
                new ToolStripSeparator(),
                MenuProfiles,
                MenuFan,
                MenuGpu,
                MenuPower,
                MenuKbd,
                MenuSettings,
                new ToolStripSeparator(),
                new ToolStripMenuItem("Auto-Calibrate && Diagnose...", null, EventActionAutoCalibrate, I_CONTRIBUTE),
                new ToolStripMenuItem("Copy Diagnostic Info", null, EventActionCopyDiag, I_COPY_DIAG),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_TOGGLE_FORM_MAIN), null, EventActionShowFormMain, I_TOGGLE_FORM_MAIN),
                new ToolStripMenuItem(Config.Locale.Get(Config.L_GUI_MENU + I_EXIT), null, EventActionExit, I_EXIT)
            });

            // Define the top-level menu settings
            ((ToolStripMenuItem) Context.Notification.ContextMenuStrip.Items[I_APPNAME]).ShortcutKeyDisplayString = Config.AppVersion;
            Context.Notification.ContextMenuStrip.Items[I_APPNAME].MouseEnter += EventAppHeaderMouseEnter;
            Context.Notification.ContextMenuStrip.Items[I_APPNAME].MouseLeave += EventAppHeaderMouseLeave;
            Context.Notification.ContextMenuStrip.Items[I_APPNAME].Tag = MENU_TAG_NO_SELECT;
            Context.Notification.ContextMenuStrip.Items[I_APPLANG].Tag = MENU_TAG_NO_SELECT + MENU_TAG_PERSIST;
            Context.Notification.ContextMenuStrip.Items[I_APPLANG].Enabled = false;
            Context.Notification.ContextMenuStrip.Items[I_APPLANG].Visible = Config.Locale.Get(Config.L_GUI + "Translated") == "" ? false : true;

        }

        // Resets the menu
        public void Delete() {

            // Re-create the sub-menu data
            MenuProfiles = null;
            MenuFan = null;
            MenuGpu = null;
            MenuPower = null;
            MenuCpuPl1 = null;
            MenuPowerPlans = null;
            MenuNvpwr = null;
            MenuGpuOc = null;
            MenuKbd = null;
            MenuSettings = null;

            // Purge the main menu
            Context.Notification.ContextMenuStrip.Items.Clear();

        }
#endregion

#region Menu Update
        // Updates checkmarks in the 1-click System Profiles submenu
        public void UpdateProfiles() {
            if(MenuProfiles == null)
                return;
            string active = Context.Op.ActiveProfileName ?? "";
            foreach(ToolStripItem item in MenuProfiles.DropDownItems) {
                if(item is ToolStripMenuItem mi && mi.Name.StartsWith(P_PROFILE)) {
                    string name = mi.Name.Substring(P_PROFILE.Length);
                    mi.Checked = !string.IsNullOrEmpty(active) && string.Equals(name, active, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        // Updates the Power & Controls submenu (CPU PL1, native deduplicated Power Plans, Nvpwr TDP, Caffeine, Watchdog)
        public void UpdatePowerMenu() {
            if(MenuPower == null)
                return;

            int activePl1 = Context.Op.LastCpuPl1Watts;
            if(MenuCpuPl1 != null) {
                foreach(ToolStripItem item in MenuCpuPl1.DropDownItems) {
                    if(item is ToolStripMenuItem mi && mi.Name.StartsWith(P_CPU_PL1)) {
                        int w;
                        mi.Checked = int.TryParse(mi.Name.Substring(P_CPU_PL1.Length), out w) && w == activePl1;
                    }
                }
            }

            if(MenuPowerPlans != null) {
                MenuPowerPlans.DropDownItems.Clear();
                foreach(var plan in Os.GetCuratedPowerPlans()) {
                    var item = new ToolStripMenuItem(
                        plan.Name,
                        null,
                        EventActionPowerPlan,
                        P_POWER_PLAN + plan.Guid.ToString());
                    item.Checked = plan.IsActive;
                    MenuPowerPlans.DropDownItems.Add(item);
                }
            }

            if(MenuNvpwr != null) {
                bool avail = NvpwrBridge.IsAvailable();
                MenuNvpwr.Visible = avail;
                if(avail) {
                    int nvp = Context.Op.LastNvpwrWatts > 0 ? Context.Op.LastNvpwrWatts : NvpwrBridge.GetSavedTargetWatts();
                    foreach(ToolStripItem item in MenuNvpwr.DropDownItems) {
                        if(item is ToolStripMenuItem mi && mi.Name.StartsWith(P_NVPWR)) {
                            int w;
                            mi.Checked = int.TryParse(mi.Name.Substring(P_NVPWR.Length), out w) && w == nvp;
                        }
                    }
                }
            }

            var cafItem = MenuPower.DropDownItems[I_POWER_CAFFEINE] as ToolStripMenuItem;
            if(cafItem != null)
                cafItem.Checked = Os.IsCaffeineEnabled;

            if(MenuGpuOc != null) {
                bool ocAvail = NvApiOc.IsAvailable;
                MenuGpuOc.Visible = ocAvail;
                if(ocAvail) {
                    var curOc = NvApiOc.GetAppliedSettings();
                    MenuGpuOc.Text = GpuOcLogic.IsStock(curOc)
                        ? "GPU OC (Stock)"
                        : string.Format("GPU OC ({0:+#;-#;0}/{1:+#;-#;0})", curOc.CoreOffsetMHz, curOc.MemOffsetMHz);
                    if(MenuGpuOc.DropDownItems[I_POWER_GPU_OC_STARTUP] is ToolStripMenuItem stItem) {
                        stItem.Text = string.Format("Apply Startup OC ({0:+#;-#;0} / {1:+#;-#;0} MHz)",
                            Config.GpuOcCoreOffset, Config.GpuOcMemOffset);
                    }
                }
            }

            var wdItem = MenuPower.DropDownItems[I_POWER_WATCHDOG] as ToolStripMenuItem;
            if(wdItem != null) {
                int drops = FanDropTracker.Instance.TotalRecoveries;
                int holds = FanDropTracker.Instance.TotalZeroTempHolds;
                wdItem.Text = drops == 0 && holds == 0
                    ? "Watchdog: OK (0 drops)"
                    : string.Format("Watchdog: {0} rec / {1} hold", drops, holds);
            }
        }

        // Updates the checkboxes in the fan mode section. Renders from the monitor
        // snapshot — the EC/BIOS reads run on the monitor thread (kicked off by
        // EventOpening's RequestSample), never here on the UI thread, where a
        // contended EC mutex used to stall the opening menu for seconds (issue #98).
        // Until the first sample lands, the items simply keep their previous state.
        public void UpdateFan() {

            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null)
                return;

            // Retrieve the current fan mode
            string fanModeNameNow = Enum.GetName(typeof(BiosData.FanMode), s.Mode);
            string fanProgNameNow = s.ProgramName;
            bool isFanMax = s.Max;
            bool isFanProg = s.ProgramEnabled;
            bool isFanOff = s.Off;

            // Set the checked and enabled state on individual menu items
            ((ToolStripMenuItem) MenuFan.DropDownItems[I_FAN_MAX]).Checked = isFanMax;
            ((ToolStripMenuItem) MenuFan.DropDownItems[I_FAN_OFF]).Checked = isFanOff;

            ((ToolStripMenuItem) MenuFan.DropDownItems[I_FAN_MAX]).Enabled = !isFanOff && !isFanProg;
            ((ToolStripMenuItem) MenuFan.DropDownItems[I_FAN_OFF]).Enabled = !isFanMax && !isFanProg;

            // Iterate through fan modes
            foreach(ToolStripItem item in MenuFan.DropDownItems)
            if(item is ToolStripMenuItem && item.Name.StartsWith(P_FAN_MODE)) {

                // Disable if either maximum fan mode is on
                // or the fan is off entirely
                ((ToolStripMenuItem) item).Enabled = !isFanMax && !isFanOff && !isFanProg;

                // Compare each entry to the current mode
                string fanModeName = item.Name.Remove(0, P_FAN_MODE.Length);
                if(fanModeName == fanModeNameNow) {

                    // Mark as checked if the mode names are the same
                    ((ToolStripMenuItem) item).Checked = true;
                    ((ToolStripMenuItem) item).Visible = true;

                } else {

                    // Uncheck any other fan modes
                    ((ToolStripMenuItem) item).Checked = false;

                    // Hide legacy fan modes
                    if(fanModeName.StartsWith(X_FAN_MODE_LEGACY))
                        ((ToolStripMenuItem) item).Visible = false;

                }
            }

            // Iterate through fan programs
            foreach(ToolStripItem item in MenuFan.DropDownItems)
            if(item is ToolStripMenuItem && item.Name.StartsWith(P_FAN_PROG)) {

                // Disable if either maximum fan mode is on
                // or the fan is off entirely
                ((ToolStripMenuItem) item).Enabled = !isFanMax && !isFanOff;

                // Compare each entry to the current mode
                string fanProgName = item.Name.Remove(0, P_FAN_PROG.Length);
                if(isFanProg && fanProgName == fanProgNameNow)

                    // Mark as checked if the program names are the same
                    // and the program is enabled
                    ((ToolStripMenuItem) item).Checked = true;

                else

                    // Uncheck any other fan programs
                    ((ToolStripMenuItem) item).Checked = false;

            }
        }

        // Updates the checkboxes in the GPU mode switch section. The support flag comes
        // from the BIOS system-data struct cached at startup; the current mode comes
        // from the monitor snapshot. No forced BIOS reads and no HardwareLock here on
        // the UI thread — a monitor pass holding the lock through a slow EC batch
        // would otherwise stall the opening submenu (issue #98).
        public void UpdateGpuMode() {

            bool supported = false;
            try { supported = Context.Op.Platform.System.GetGpuModeSupport(); } catch { }

            // Only if GPU mode switching is supported
            if(supported) {

                MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
                if(s == null)
                    return;

                // Set the checked status accordingly
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_MODE_DISCRETE]).Checked =
                    s.GpuMode == BiosData.GpuMode.Discrete;
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_MODE_OPTIMUS]).Checked =
                    (s.GpuMode == BiosData.GpuMode.Hybrid || s.GpuMode == BiosData.GpuMode.Optimus);

            } else {

                // Disable GPU mode switching menu items
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_MODE_DISCRETE]).Enabled = false;
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_MODE_OPTIMUS]).Enabled = false;

            }

        }

        // Updates the checkboxes in the GPU power settings section — renders the
        // monitor snapshot's cached GPU power table (refreshed by the full sample
        // EventOpening requests); no forced BIOS read on the UI thread (issue #98).
        public void UpdateGpuPower() {
            MonitorSnapshot s = Context.Monitor != null ? Context.Monitor.Current : null;
            if(s == null || !s.HasFanSys)
                return;
            UpdateGpuPower(s.GpuPower);
        }

        // Same, but reusing a GPU power reading the caller already took — avoids a
        // second forced BIOS read on the apply-then-verify path in EventActionGpuPower.
        public void UpdateGpuPower(BiosData.GpuPowerData gpuPowerData) {

            // Compare the values to presets
            if(gpuPowerData.CustomTgp == BiosData.GpuCustomTgp.On) {

                // If custom TGP is enabled, it's at least the medium setting
                // which is determined by whether PPAB is enabled or disabled
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_POWER_MAX]).Checked =
                    gpuPowerData.Ppab == BiosData.GpuPpab.On;
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_POWER_MED]).Checked =
                    gpuPowerData.Ppab == BiosData.GpuPpab.Off;
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_POWER_MIN]).Checked = false;

            } else {

                // Otherwise, consider it set to the minimum
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_POWER_MAX]).Checked = false;
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_POWER_MED]).Checked = false;
                ((ToolStripMenuItem) MenuGpu.DropDownItems[I_GPU_POWER_MIN]).Checked = true;

                // Note: this does not cover all eventualities,
                // only those that can be set through the same menu
                // It's possible to set PPAB on with custom TGP off

            }

        }

        // Updates the checkboxes in the display refresh rate section
        public void UpdateGpuRefresh() {

            // Retrieve the current refresh rate
            int refreshRate = Os.GetRefreshRate();

            bool hasDynamic = false;
            foreach(ToolStripItem item in MenuGpu.DropDownItems) {
                if(item is ToolStripMenuItem mi && mi.Name.StartsWith(P_GPU_REFRESH_VAL)) {
                    hasDynamic = true;
                    int hz;
                    mi.Checked = int.TryParse(mi.Name.Substring(P_GPU_REFRESH_VAL.Length), out hz) && hz == refreshRate;
                }
            }

            if(!hasDynamic) {
                if(MenuGpu.DropDownItems[I_GPU_REFRESH_HIGH] is ToolStripMenuItem hi)
                    hi.Checked = (refreshRate == Config.PresetRefreshRateHigh);
                if(MenuGpu.DropDownItems[I_GPU_REFRESH_LOW] is ToolStripMenuItem lo)
                    lo.Checked = (refreshRate == Config.PresetRefreshRateLow);
            }

        }

        // Updates the keyboard backlight checkbox
        public void UpdateKbdBacklight() {

            if(Context.Op.Platform.System.GetKbdBacklightSupport())

                // Set the checked status accordingly
                ((ToolStripMenuItem) MenuKbd.DropDownItems[I_KBD_BACKLIGHT]).Checked =
                    Context.Op.Platform.System.GetKbdBacklight() == BiosData.Backlight.On ? true : false;

            else

                // Disable on unsupported devices
                ((ToolStripMenuItem) MenuKbd.DropDownItems[I_KBD_BACKLIGHT]).Enabled = false;

        }

        // Updates the checkboxes in the keyboard color menu
        public void UpdateKbdColorPreset() {

            // Check for unsupported devices
            if(!Context.Op.Platform.System.GetKbdBacklightSupport()
                || !Context.Op.Platform.System.GetKbdColorSupport()) {

                // Disable all items
                foreach(ToolStripItem item in MenuKbd.DropDownItems)
                    if(item is ToolStripMenuItem && item.Name.StartsWith(P_KBD_COLOR_PRESET))
                        ((ToolStripMenuItem) item).Enabled = false;

                // Over
                return;

            }

            // Retrieve the current color table
            BiosData.ColorTable colorNow = Context.Op.Platform.System.GetKbdColor();

            // Iterate through the color presets
            foreach(ToolStripItem item in MenuKbd.DropDownItems)
            if(item is ToolStripMenuItem && item.Name.StartsWith(P_KBD_COLOR_PRESET)) {

                string presetName = item.Name.Remove(0, P_KBD_COLOR_PRESET.Length);
 
                // Compare each to the current colors
                if(colorNow.Zone[0].Value == Config.ColorPreset[presetName].Zone[0].Value
                    && colorNow.Zone[1].Value == Config.ColorPreset[presetName].Zone[1].Value
                    && colorNow.Zone[2].Value == Config.ColorPreset[presetName].Zone[2].Value
                    && colorNow.Zone[3].Value == Config.ColorPreset[presetName].Zone[3].Value)

                    // Mark as checked if the color values are the same
                    ((ToolStripMenuItem) item).Checked = true;

                else

                    // Remove the checked status from any other items
                    ((ToolStripMenuItem) item).Checked = false;

            }

        }

        // Updates the main menu
        public void UpdateMain() {

            // Set the toggle main GUI form text to say either show or hide
            // depending on whether the form is already being shown or not
            ((ToolStripMenuItem) Context.Notification.ContextMenuStrip.Items[I_TOGGLE_FORM_MAIN]).Text =
                Config.Locale.Get(Config.L_GUI_MENU + I_TOGGLE_FORM_MAIN
                + (Context.FormMain == null || !Context.FormMain.Visible ? "" : S_TOGGLE_FORM_MAIN_HIDE));

        }

        // Updates the settings menu
        public void UpdateSettings() {

            // Stay on top of other windows
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_STAY_TOP]).Checked = Config.GuiStayOnTop;

            // Dynamic icon and background
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_ICON_DYN]).Checked = Context.Icon.IsDynamic;
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_ICON_DYN_BG]).Checked = Context.Icon.IsDynamicBackground;
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_ICON_DYN_BG]).Enabled = Context.Icon.IsDynamic;

            // Automatic configuration
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_AUTOCONFIG]).Checked = Config.AutoConfig;

            // Tasks
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_TASK_GUI]).Checked = Hw.TaskGet(Config.TaskId.Gui);
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_TASK_KEY]).Checked = Hw.TaskGet(Config.TaskId.Key);
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_TASK_MUX]).Checked = Hw.TaskGet(Config.TaskId.Mux);

            // Temperature unit
            ((ToolStripMenuItem) MenuSettings.DropDownItems[I_SET_TEMP_UNIT]).Checked = Config.TemperatureUseFahrenheit;

        }
#endregion

    }

}
