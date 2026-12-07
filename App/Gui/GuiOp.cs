  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using OmenMon.External;
using OmenMon.Hardware.Bios;
using OmenMon.Hardware.Ec;
using OmenMon.Hardware.Gpu;
using OmenMon.Hardware.Platform;
using OmenMon.Library;

namespace OmenMon.AppGui {

    // Implements a backend for GUI mode operations
    public class GuiOp {

        // Sensors class reference
        internal Platform Platform;

        // Fan program class reference
        internal FanProgram Program;

        // Native Keyboard RGB engine (Primax HID per-key + 4-zone BIOS fallback; 0% CPU when Off/Static)
        internal OmenMon.Hardware.KeyboardRgbEngine RgbEngine;

        // Parent class reference
        private GuiTray Context;

        // Serialises every multi-step hardware *control* sequence (the background monitor
        // pass AND user-initiated UI handlers) so the fan/thermal/EC-write sequences never
        // interleave across threads. The cross-process Global\Access_EC mutex still
        // serialises raw EC port I/O; this in-process lock serialises the higher-level
        // sequences that release the EC mutex between their individual steps. Always the
        // outermost lock (acquired before any EC mutex), so the ordering is consistent and
        // deadlock-free.
        internal readonly object HardwareLock = new object();

        // True while the main form's constant-speed mode is engaged. Read by the monitor
        // thread, which then maintains the fan countdown (the logic that used to live on
        // the UI thread in GuiFormMain.UpdateFan, gated on RdoFanConst.Checked).
        internal volatile bool ConstantSpeedActive;

        // Flag to indicate if running on full power.
        // Volatile: written by the monitor thread (PowerChange) / AutoConfig and read by the
        // UI thread (AC-flicker passive poll), so it needs a defined publish without a lock.
        private volatile bool _fullPower;
        public bool FullPower { get { return this._fullPower; } private set { this._fullPower = value; } }

        // Thermal panic: true while max temperature is above the configured threshold.
        // Volatile: written by the monitor thread (CheckThermalPanic) and read by the UI
        // thread (tray tooltip / snapshot) and elsewhere.
        private volatile bool _isThermalPanic;
        public bool IsThermalPanic { get { return this._isThermalPanic; } private set { this._isThermalPanic = value; } }

        // PC Control Hub state (active 1-click profile, last applied CPU PL1/PL2/PL4/GPU-shared & Nvpwr TDP)
        public volatile string ActiveProfileName = "";
        public volatile bool ActiveProfileModified = false;
        public volatile int LastCpuPl1Watts = 0;
        public volatile int LastNvpwrWatts = 0;
        public volatile bool LastBiosIdleMode = false;
        public BiosCpuPowerLimits LastCpuPowerLimits = new BiosCpuPowerLimits(0, 0, 0, 0);
        public BiosData.SystemData? CachedSystemDesign;

        // Marks the currently active System Profile as having unsaved manual overrides.
        public void MarkProfileModified() {
            if(!string.IsNullOrEmpty(this.ActiveProfileName))
                this.ActiveProfileModified = true;
        }

        // Serialises full System Profile transitions so concurrent UI/IPC clicks never interleave.
        private readonly object profileLock = new object();

        // Safely queries HP BIOS GetSystem() design capabilities once under HardwareLock.
        public BiosData.SystemData? QueryBiosSystemDesign() {
            if(this.CachedSystemDesign.HasValue)
                return this.CachedSystemDesign;
            try {
                lock(this.HardwareLock) {
                    if(Hw.Bios != null && Hw.Bios.IsInitialized)
                        this.CachedSystemDesign = Hw.Bios.GetSystem();
                }
            } catch { }
            return this.CachedSystemDesign;
        }

        // Closed-loop NVIDIA thermal governor (handles 60-74°C + safety fallback over HW thermal policy).
        internal readonly GpuThermalGovernor ThermalGovernor = new GpuThermalGovernor();

        // Combined CPU+GPU Dynamic Power & Hybrid Battery-Drain Manager (e.g. allow drain to 50%, then throttle cleanly).
        internal readonly HybridPowerManager PowerManager = new HybridPowerManager();

        // Algo-aware Smart GPU VRAM Lock Governor (locks VRAM e.g. 810 MHz only during core-only load, unlocks instantly on mem-heavy algos).
        internal readonly SmartVramGovernor VramGovernor = new SmartVramGovernor();

        // Constructs the operation-running class
        public GuiOp(GuiTray context) {

            // Initialize the parent class reference
            this.Context = context;

            // Sync HybridPowerManager from XML config
            SyncPowerManagerFromConfig();

            // Initialize the BIOS and the Embedded Controller
            Hw.BiosInit();
            Hw.EcInit();

            // Initialize the hardware platform
            this.Platform = new Platform();

            // Initialize the fan program
            this.Program = new FanProgram(this.Platform, FanProgramCallback);

            // Initialize the Keyboard RGB engine (non-blocking until applied; 0% CPU if Off/Static)
            this.RgbEngine = new OmenMon.Hardware.KeyboardRgbEngine(this.Platform, this.HardwareLock);
            Os.DisplayOffStateChanged += OnDisplayOffStateChanged;

            // Set the full power flag using the multi-source check so a boot that
            // happens to land mid-flicker (issue #70) does not load the alternate
            // fan program by mistake.
            this.FullPower = this.Platform.System.IsFullPowerConfirmed();

        }

        // Shows the about dialog
        public static void About(string title = "", string text = "") {
            (new GuiFormAbout(title, text)).ShowDialog();
        }

        // Automatically applies the configuration on startup
        public void AutoConfig() {

            // Set whether the application should start automatically with Windows
            // (Task Scheduler, not an EC/BIOS call — kept outside the hardware lock)
            Hw.TaskSet(Config.TaskId.Gui, Config.AutoStartup);

            // AutoConfig runs on its own background thread, concurrently with the monitor
            // thread, so its hardware control sequence is serialised under HardwareLock.
            lock(this.HardwareLock) {

                // Apply the default GPU power settings
                this.Platform.System.SetGpuPower(
                    new BiosData.GpuPowerData(
                        (BiosData.GpuPowerLevel)
                            Enum.Parse(typeof(BiosData.GpuPowerLevel), Config.GpuPowerDefault)));

                // Apply the default fan program, or the alternative program if no AC.
                // Re-sample FullPower with the multi-source check at this moment so the
                // startup window between the constructor and AutoConfig running on a
                // background thread cannot land on the alternate program due to a
                // transient AC-flicker (issue #70).
                this.FullPower = this.Platform.System.IsFullPowerConfirmed();
                if(this.FullPower)
                    this.Program.Run(Config.FanProgramDefault);
                else
                    this.Program.Run(Config.FanProgramDefaultAlt, true);

                // Crash-safe startup GPU Overclock & Max Temp (native NVAPI/NVML, replaces MSI Afterburner)
                if(Config.GpuOcApplyOnStartup && NvApiOc.IsAvailable
                    && (string.IsNullOrWhiteSpace(Config.ActiveSystemProfile) || !this.FullPower)) {
                    string ocMsg;
                    var startupOc = new GpuOcSettings(Config.GpuOcCoreOffset, Config.GpuOcMemOffset, Config.GpuOcMaxClock, Config.GpuOcMaxTemp);
                    if(NvApiOc.ApplyOnStartupSafe(startupOc, out ocMsg))
                        SyncThermalGovernorConfig(startupOc.MaxTempC, startupOc.MaxClockMHz);
                }

            }

            // Restore last active System Profile across restarts/reboots when on AC power
            // (runs outside HardwareLock to preserve strict profileLock -> HardwareLock ordering).
            if(this.FullPower && !string.IsNullOrWhiteSpace(Config.ActiveSystemProfile)
                && ControlProtocol.FindProfile(Config.SystemProfiles, Config.ActiveSystemProfile) != null) {
                string restoreMsg;
                ApplySystemProfile(Config.ActiveSystemProfile, out restoreMsg, silent: true, persistActive: false, startupSafeOc: true);
            }

            // Update the main form, if visible (marshaled safely to the UI thread)
            try {
                var frm = Context.FormMain;
                if(frm != null && !frm.IsDisposed && frm.IsHandleCreated)
                    frm.BeginInvoke((Action)(() => frm.OnExternalProfileApplied()));
            } catch { }

        }

        // Starts the automatic configuration in another thread
        // so as not to increase the application loading time
        public void AutoConfigRun() {

            // Quiet EC-lock handling on this thread: at logon HP's own services
            // frequently hold Global\Access_EC for a while, and AutoConfig's initial
            // fan-program application hitting that window was the once-per-startup
            // "Failed to acquire embedded controller exclusive lock" box (issue #94).
            // A skipped write self-heals — the monitor re-applies the program curve
            // within one program interval. The flag is thread-static and the thread
            // dedicated, so user-initiated actions on the UI thread stay loud.
            Thread autoConfig = new Thread(() => {
                Hw.EcLockQuiet = true;
                this.AutoConfig();
            });
            autoConfig.IsBackground = true;
            autoConfig.Start();

        }

        // Keeps updating the status as the fan program runs. The program now ticks on the
        // background monitor thread, so the status is handed to the UI thread via the
        // monitor's message queue (drained by the tray timer tick, rendered in
        // GuiTray.HandleProgramStatus) rather than touching the tray icon / main form
        // directly — an off-thread WinForms access would throw. Verbose messages are still
        // silently ignored in GUI mode (run OmenMon -Prog <Name> from the CLI to see them).
        public void FanProgramCallback(FanProgram.Severity severity, string message) {
            if(severity == FanProgram.Severity.Important
                || severity == FanProgram.Severity.Notice)
                Context.Monitor?.EnqueueProgramStatus(severity, message);
        }

        // Cycles through the keyboard color presets defined in OmenMon.xml
        // OmenMon-Reborn additions © 2026 seakyy
        public void CycleColorPresets() {

            // Nothing to do if no presets are defined
            if(Config.ColorPreset.Count == 0)
                return;

            var keys = new System.Collections.Generic.List<string>(Config.ColorPreset.Keys);

            // Determine the currently-active preset name
            string currentPreset = "";
            if(Context.FormMain != null && Context.FormMain.Kbd != null)
                currentPreset = Context.FormMain.Kbd.GetPreset();
            else {
                BiosData.ColorTable colorNow = this.Platform.System.GetKbdColor();
                foreach(string name in Config.ColorPreset.Keys)
                    if(colorNow.Zone[0].Value == Config.ColorPreset[name].Zone[0].Value
                        && colorNow.Zone[1].Value == Config.ColorPreset[name].Zone[1].Value
                        && colorNow.Zone[2].Value == Config.ColorPreset[name].Zone[2].Value
                        && colorNow.Zone[3].Value == Config.ColorPreset[name].Zone[3].Value) {
                        currentPreset = name;
                        break;
                    }
            }

            // Select the next preset, wrapping around to the first
            int idx = keys.IndexOf(currentPreset);
            string nextPreset = keys[(idx + 1) % keys.Count];

            // Apply the preset via GuiKbd when the main form is open,
            // otherwise fall back to a direct BIOS call
            if(Context.FormMain != null && Context.FormMain.Kbd != null) {
                Context.FormMain.Kbd.SetColors(Config.ColorPreset[nextPreset]);
                Context.FormMain.UpdateKbd();
            } else {
                this.Platform.System.SetKbdColor(Config.ColorPreset[nextPreset]);
            }

            // Show a balloon tip unless silent mode is on
            if(!Config.KeyToggleColorPresetSilent)
                Context.ShowBalloonTip(
                    Config.Locale.Get(Config.L_GUI_MENU + Gui.M_SUB + Gui.G_KBD) + ": " + nextPreset);

        }

        // Launches when the Omen key has been pressed
        public void KeyHandler(Gui.MessageParam lastParam) {

            // If Omen key action is set to trigger a custom action
            // (takes priority when explicitly enabled by user, issue #116)
            if(Config.KeyCustomActionEnabled) {

                // Launch the action
                Process customAction = new Process();
                customAction.StartInfo.FileName = Config.KeyCustomActionExecCmd;
                customAction.StartInfo.Arguments = Config.KeyCustomActionExecArgs;
                customAction.StartInfo.UseShellExecute = false; // Required for environment change
                customAction.StartInfo.WindowStyle = Config.KeyCustomActionMinimized ?
                    ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal;
                customAction.Start();

            // Cycle color presets
            } else if(Config.KeyToggleColorPreset) {

                // Serialise the keyboard-colour read/write with the monitor thread
                lock(this.HardwareLock)
                    CycleColorPresets();

            // If Omen key is set
            // to toggle fan program
            } else if(Config.KeyToggleFanProgram) {

                // Show the form on first press
                // if configured to do so and not already shown
                if(Config.KeyToggleFanProgramShowGuiFirst &&
                    (Context.FormMain == null || !Context.FormMain.Visible))
                    Context.ShowFormMain();

                else {

                    // Fan-program control runs under HardwareLock to serialise with the
                    // background monitor's program tick.
                    lock(this.HardwareLock) {

                        // Configured to cycle
                        // through all fan programs
                        if(Config.KeyToggleFanProgramCycleAll) {

                            // Default to the first fan program
                            string next = Config.FanProgram.Keys[0];

                            // If a program is running,
                            // cycle to the next one, if exists
                            if(this.Program.IsEnabled)
                                try {
                                    next = Config.FanProgram.Keys[
                                        Config.FanProgram.IndexOfKey(this.Program.GetName()) + 1];
                                } catch { }

                            // Run the next fan program
                            this.Program.Run(next, !this.FullPower);

                        // Configured to toggle
                        // default fan program on and off
                        } else {

                            // Terminate a program, if there is one running
                            if(this.Program.IsEnabled)
                                this.Program.Terminate();

                            // Run the default program, if no program running (or alt if on battery, issue #116)
                            else {
                                string progToRun = this.FullPower
                                    ? Config.FanProgramDefault
                                    : (string.IsNullOrEmpty(Config.FanProgramDefaultAlt) ? Config.FanProgramDefault : Config.FanProgramDefaultAlt);
                                this.Program.Run(progToRun, !this.FullPower);
                            }

                        }

                    }

                    // Update the main form fan controls (if main form is being shown),
                    // from a freshly published snapshot so the change is reflected at once
                    if(Context.FormMain != null && Context.FormMain.Visible) {
                        Context.Monitor?.SampleNow();
                        Context.FormMain.UpdateFanCtl();
                    }

                    // Otherwise, show a balloon tip notification
                    // unless configured to toggle programs silently
                    else if(!Config.KeyToggleFanProgramSilent)
                        this.FanProgramCallback(
                            FanProgram.Severity.Important,
                            this.Program.IsEnabled ?
                                Config.Locale.Get(Config.L_PROG) + ": " + this.Program.GetName()
                                : Config.Locale.Get(Config.L_PROG + "End"));

                }

            } else {

                // Just toggle the main form
                Context.ToggleFormMain();

            }

        }

        // Silently clears the Thermal Panic state and restores fan control.
        // Used when the dynamic icon is disabled while panic is active — no balloon tip is shown
        // because the trigger was a config change, not a temperature drop.
        public void ClearThermalPanic() {
            if(IsThermalPanic) {
                IsThermalPanic = false;
                Platform.Fans.SetMax(false);
            }
        }

        // Checks temperature and activates or deactivates Thermal Panic Mode
        public void CheckThermalPanic(byte maxTemp) {

            // If panic is currently active but the feature has been disabled (e.g. user toggled
            // it off at runtime or the dynamic icon was turned off), clear the stuck state so
            // fans are not left at max indefinitely.
            if(!Config.ThermalPanicEnabled) {
                if(IsThermalPanic) {
                    IsThermalPanic = false;
                    Platform.Fans.SetMax(false);
                }
                return;
            }

            if(!IsThermalPanic && maxTemp >= Config.ThermalPanicTemperature) {

                IsThermalPanic = true;
                Platform.Fans.SetMax(true);

                string tempStr = Config.TemperatureUseFahrenheit
                    ? ((maxTemp * 9 / 5) + 32) + "°F (" + maxTemp + "°C)"
                    : maxTemp + "°C";
                // Runs on the monitor thread → hand the balloon to the UI thread via the queue
                Context.Monitor?.EnqueueBalloon(
                    "⚠ " + tempStr + " — both fans forced to maximum!",
                    "OmenMon — Thermal Panic",
                    ToolTipIcon.Warning);

            } else if(IsThermalPanic) {

                // Guard against Temperature=0 underflow; clamp hysteresis below threshold.
                int maxHysteresis = Config.ThermalPanicTemperature == 0
                    ? 0 : Config.ThermalPanicTemperature - 1;
                int offThreshold = Config.ThermalPanicTemperature
                    - Math.Min((int)Config.ThermalPanicHysteresis, maxHysteresis);

                // Use <= so temperature normalized at exactly (threshold - hysteresis) clears
                if(maxTemp <= offThreshold) {

                    IsThermalPanic = false;
                    Platform.Fans.SetMax(false);

                    string tempStr = Config.TemperatureUseFahrenheit
                        ? ((maxTemp * 9 / 5) + 32) + "°F (" + maxTemp + "°C)"
                        : maxTemp + "°C";
                    // Runs on the monitor thread → hand the balloon to the UI thread via the queue
                    Context.Monitor?.EnqueueBalloon(
                        "Temperature normalized (" + tempStr + ") — fan control restored.",
                        "OmenMon — Thermal Panic",
                        ToolTipIcon.Info);

                }

            }

        }

        // Responds to power-mode status change events
        public void PowerChange() {

            // Use the multi-source check so a residual AC-flicker that escapes
            // the GuiTray confirmation gate (issue #70) does not flip the fan
            // program after the gate has decided to act. If the firmware or the
            // charging-flag still report AC, we treat the line-status reading
            // as noise and leave the program untouched.
            bool live = this.Platform.System.IsFullPowerConfirmed();
            bool changed = this.FullPower != live;

            // Always refresh the cached state so the passive poll in
            // GuiTray.EventTimerTick (which compares against Op.FullPower) does
            // not re-queue the same deferred change every tick when AutoConfig
            // is off or no fan program is active.
            this.FullPower = live;

            // Apply default or alternate fan program if configured
            if(changed && Config.AutoConfig && (this.Program.IsEnabled || !string.IsNullOrEmpty(Config.FanProgramDefaultAlt))) {

                // Apply the default fan program on AC, or alternative program if on battery
                string progToRun = this.FullPower
                    ? Config.FanProgramDefault
                    : (string.IsNullOrEmpty(Config.FanProgramDefaultAlt) ? Config.FanProgramDefault : Config.FanProgramDefaultAlt);

                if(!string.IsNullOrEmpty(progToRun))
                    this.Program.Run(progToRun, !this.FullPower);

            }

            // The system-info panel reflects the new power state via the next snapshot
            // render (this method now runs on the monitor thread under HardwareLock, so it
            // must not touch the form directly).

        }

        // Responds to the system entering and resuming from low-power state events
        public uint SuspendResumeCallback(IntPtr context, uint type, IntPtr setting) {

            // System is resuming from suspend (issue #198: quiet EC lock handling on resume)
            if(type == PowrProf.PBT_APMRESUMEAUTOMATIC) {
                Hw.NotifyResume(15);
                Hw.EcLockQuiet = true;
                // Serialise with GuiMonitor so resume never races an in-flight EC pass
                lock(this.HardwareLock)
                    this.Program.Resume();
                if(Config.KbdRgbPauseOnDisplayOff)
                    try { this.RgbEngine?.SetPaused(false); } catch { }

                // Re-apply BIOS CPU power limits & NVIDIA GPU OC / Max Temp asynchronously after
                // driver wake settle (sleep/Modern Standby resets Pstates20, ThermalPolicies & WMI 0x29).
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        Thread.Sleep(3000);
                        Hw.EcLockQuiet = true;
                        var cpuLim = this.LastCpuPowerLimits;
                        if(cpuLim.HasAny) {
                            lock(this.HardwareLock) {
                                try { Hw.BiosSet(Hw.Bios.SetCpuPower, cpuLim.ToBiosCpuPowerData()); } catch { }
                            }
                            this.PowerManager.ResetLimitingState();
                        }
                        if(NvApiOc.IsAvailable) {
                            var oc = NvApiOc.GetAppliedSettings();
                            if(!GpuOcLogic.IsStock(oc)) {
                                string m;
                                if(NvApiOc.Apply(oc, out m))
                                    SyncThermalGovernorConfig(oc.MaxTempC, oc.MaxClockMHz);
                            }
                        }
                        Context.Monitor?.RequestSample();
                    } catch { }
                });
            }

            // System is about to be suspended
            // and a fan program is running
            else if(type == PowrProf.PBT_APMSUSPEND) {
                Hw.NotifyResume(15);
                if(Config.KbdRgbPauseOnDisplayOff)
                    try { this.RgbEngine?.SetPaused(true); } catch { }
                lock(this.HardwareLock)
                    this.Program.Suspend();
            }

            return 0;

        }

        private void OnDisplayOffStateChanged(bool displayOff) {
            if(Config.KbdRgbPauseOnDisplayOff) {
                try { this.RgbEngine?.SetPaused(displayOff); } catch { }
            }
        }

        // Shows a modal "are you sure?" dialog for models whose firmware
        // freezes at 100% fan speed (FanArray.HasMaxFanFreeze), with
        // consistent wording / title across every entry point that can
        // request maximum fans (tray menu, main-form slider, anything else
        // added later). Returns true if the caller should proceed, false
        // if the user declined or no warning was needed.
        //
        // Centralised here so the message stays in sync — previously the
        // dialog text lived in two GUI files and any tweak to the wording
        // had to be made in both.
        public static bool ConfirmMaxFanIfRisky(string productId) {

            if(!FanArray.HasMaxFanFreeze(productId))
                return true;

            DialogResult result = MessageBox.Show(
                $"Warning: Model {productId} has a known firmware issue where setting fans to 100% can cause an unrecoverable EC freeze requiring a restart.\n\n" +
                "Do you want to proceed anyway?",
                "Fan Safety Warning",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            return result == DialogResult.Yes;

        }

#region PC Control Hub (System Profiles, Power/CPU/GPU/Nvpwr & IPC Handler)
        // Applies a named System Profile live without restarting OmenMon (zero fan drops).
        public bool ApplySystemProfile(
            string profileQuery,
            out string message,
            bool silent = false,
            bool persistActive = true,
            bool startupSafeOc = false) {
            var profile = ControlProtocol.FindProfile(Config.SystemProfiles, profileQuery);
            if(profile == null) {
                message = "Unknown system profile: " + (profileQuery ?? "");
                return false;
            }

            lock(this.profileLock) {
                var notes = new System.Collections.Generic.List<string>();

                // 1. Windows Power Plan (native PowrProf call, zero powercfg spawn)
                Guid targetPlanGuid = Guid.Empty;
                if(!string.IsNullOrEmpty(profile.PowerPlan)) {
                    string planName;
                    if(Os.SetPowerPlan(profile.PowerPlan, out planName, out targetPlanGuid))
                        notes.Add("Plan=" + planName);
                    else
                        notes.Add("PlanErr(" + profile.PowerPlan + ")");
                }

                // 2. Fan Program, CPU PL1 & GPU Power under HardwareLock
                lock(this.HardwareLock) {
                    if(!string.IsNullOrEmpty(profile.FanProgram) && Config.FanProgram.ContainsKey(profile.FanProgram)) {
                        if(this.Program.Run(profile.FanProgram, !this.FullPower)) {
                            Context.Monitor?.ResetProgramTick();
                            notes.Add("Fan=" + profile.FanProgram);
                        }
                    }

                    var cpuLimits = new BiosCpuPowerLimits(
                        profile.CpuPl1,
                        profile.CpuPl2 ?? 0,
                        profile.CpuPl4 ?? 0,
                        profile.CpuPlWithGpu ?? 0).Clamp();
                    this.PowerManager.ResetLimitingState();
                    if(cpuLimits.HasAny) {
                        try {
                            Hw.BiosSet(Hw.Bios.SetCpuPower, cpuLimits.ToBiosCpuPowerData());
                            this.LastCpuPowerLimits = cpuLimits;
                            if(cpuLimits.Pl1 > 0)
                                this.LastCpuPl1Watts = cpuLimits.Pl1;
                            if(cpuLimits.Pl2 > 0 || cpuLimits.Pl4 > 0 || cpuLimits.PlWithGpu > 0)
                                notes.Add(string.Format("CPU={0}/{1}/{2}W",
                                    cpuLimits.Pl1 > 0 ? cpuLimits.Pl1 : this.LastCpuPl1Watts,
                                    cpuLimits.Pl2 > 0 ? cpuLimits.Pl2 : (cpuLimits.Pl1 > 0 ? cpuLimits.Pl1 : 0),
                                    cpuLimits.Pl4));
                            else
                                notes.Add("PL1=" + cpuLimits.Pl1 + "W");
                        } catch {
                            notes.Add("PLErr");
                        }
                    }

                    if(!string.IsNullOrEmpty(profile.GpuPower)) {
                        BiosData.GpuPowerLevel gpuLevel;
                        if(Enum.TryParse(profile.GpuPower, true, out gpuLevel)) {
                            try {
                                this.Platform.System.SetGpuPower(new BiosData.GpuPowerData(gpuLevel));
                                this.Program.OverrideGpuPower(gpuLevel);
                                notes.Add("GPU=" + gpuLevel);
                            } catch { }
                        }
                    }
                }

                // 3. Optional Power Plan Gaming Tweaks & High-Res 0.5 ms Timer
                if(profile.GamingPowerTweaks == true) {
                    Guid planForTweaks = targetPlanGuid != Guid.Empty ? targetPlanGuid : Os.GetActivePowerPlanGuid();
                    if(planForTweaks != Guid.Empty && Os.ApplyPowerPlanTuning(planForTweaks, PowerPlanTuningValues.GamingPreset()))
                        notes.Add("WinGaming");
                }
                if(profile.HighResTimer.HasValue) {
                    double curResMs;
                    if(Os.SetHighResTimer(profile.HighResTimer.Value, out curResMs))
                        notes.Add(profile.HighResTimer.Value ? "Timer=0.5ms" : "Timer=Default");
                }

                // 4. Display Refresh Rate
                if(profile.RefreshRate > 0) {
                    try {
                        Os.SetRefreshRate(profile.RefreshRate);
                        notes.Add(profile.RefreshRate + "Hz");
                    } catch { }
                }

                // 4. Optional companion executable (e.g. ThrottleStop)
                if(!string.IsNullOrEmpty(profile.LaunchExe)) {
                    if(Os.EnsureProcessRunning(profile.LaunchExe, profile.LaunchMinimized))
                        notes.Add("Launched " + System.IO.Path.GetFileNameWithoutExtension(profile.LaunchExe));
                }

                // 5. Optional native NVIDIA GPU OC & Per-Mode Max GPU Temp (replaces MSI Afterburner)
                if((profile.GpuCoreOffset.HasValue || profile.GpuMemOffset.HasValue || profile.GpuMaxClock.HasValue)
                    && NvApiOc.IsAvailable) {
                    var current = NvApiOc.GetAppliedSettings();
                    var targetOc = new GpuOcSettings(
                        profile.GpuCoreOffset ?? current.CoreOffsetMHz,
                        profile.GpuMemOffset ?? current.MemOffsetMHz,
                        profile.GpuMaxClock ?? current.MaxClockMHz,
                        profile.GpuMaxTemp ?? current.MaxTempC);
                    string ocMsg;
                    bool ocApplied = startupSafeOc
                        ? NvApiOc.ApplyOnStartupSafe(targetOc, out ocMsg)
                        : NvApiOc.Apply(targetOc, out ocMsg);
                    if(ocApplied) {
                        SyncThermalGovernorConfig(targetOc.MaxTempC, targetOc.MaxClockMHz);
                        notes.Add(string.Format("OC={0:+#;-#;0}/{1:+#;-#;0}MHz", targetOc.CoreOffsetMHz, targetOc.MemOffsetMHz));
                        if(profile.GpuMaxTemp.HasValue)
                            notes.Add(targetOc.MaxTempC > 0 ? "MaxTemp=" + targetOc.MaxTempC + "°C" : "MaxTemp=Stock");
                    } else {
                        notes.Add(startupSafeOc ? "OCGuardSkip" : "OCErr");
                    }
                } else if(profile.GpuMaxTemp.HasValue && NvApiOc.IsAvailable) {
                    int nextTemp = GpuOcLogic.ClampMaxTemp(profile.GpuMaxTemp.Value);
                    string tMsg;
                    if(NvApiOc.SetMaxGpuTemp(nextTemp, out tMsg)) {
                        var cur = NvApiOc.GetAppliedSettings();
                        SyncThermalGovernorConfig(nextTemp, cur.MaxClockMHz);
                        notes.Add(nextTemp > 0 ? "MaxTemp=" + nextTemp + "°C" : "MaxTemp=Stock");
                    }
                }

                // 6. Optional Nvpwr TDP unlock (runs asynchronously so IPC/UI returns at once)
                if(profile.NvpwrWatts != 0 && NvpwrBridge.IsAvailable()) {
                    Guid returnGuid = targetPlanGuid != Guid.Empty ? targetPlanGuid : Os.GetActivePowerPlanGuid();
                    int reqWatts = profile.NvpwrWatts;
                    NvpwrBridge.ApplyTargetAsync(reqWatts, returnGuid, (ok, nmsg) => {
                        if(ok)
                            this.LastNvpwrWatts = reqWatts <= 0 ? 175 : reqWatts;
                    });
                    notes.Add(reqWatts <= 0 || reqWatts == 175 ? "Nvpwr=Stock" : "Nvpwr=" + reqWatts + "W");
                }

                // 7. Optional Smart VRAM Lock, Keep-Awake (Caffeine), NVAPI CUDA Force P2 & BIOS Idle Mode
                if(profile.GpuSmartVramLockMHz.HasValue) {
                    int vramLockTarget = SmartVramGovernor.ClampMemLockMHz(profile.GpuSmartVramLockMHz.Value);
                    this.VramGovernor.Configure(vramLockTarget);
                    if(vramLockTarget <= 0) {
                        if(NvApiOc.IsAvailable && NvApiOc.ApplyMemoryLockedClock(0, true))
                            this.VramGovernor.Reset();
                        notes.Add("SmartVRAM=Off");
                    } else {
                        notes.Add("SmartVRAM=" + vramLockTarget + "MHz");
                    }
                }
                if(profile.Caffeine.HasValue) {
                    Os.SetCaffeine(profile.Caffeine.Value);
                    notes.Add("Caffeine=" + (profile.Caffeine.Value ? "On" : "Off"));
                }
                if(profile.CudaForceP2Off.HasValue && NvApiOc.IsAvailable) {
                    string drsMsg;
                    if(NvApiOc.SetCudaForceP2Off(profile.CudaForceP2Off.Value, out drsMsg))
                        notes.Add("CudaP2Off=" + (profile.CudaForceP2Off.Value ? "On" : "Off"));
                }
                if(profile.BiosIdleMode.HasValue) {
                    string idleMsg;
                    if(this.SetBiosIdleMode(profile.BiosIdleMode.Value, out idleMsg))
                        notes.Add("BiosIdle=" + (profile.BiosIdleMode.Value ? "On" : "Off"));
                }

                this.ActiveProfileName = profile.Name;
                this.ActiveProfileModified = false;
                if(persistActive && !string.Equals(Config.ActiveSystemProfile, profile.Name, StringComparison.Ordinal)) {
                    Config.ActiveSystemProfile = profile.Name;
                    Config.Save();
                }
                Context.Monitor?.RequestSample();

                message = "Profile '" + profile.Name + "' active (" + string.Join(", ", notes) + ")";
                if(!silent)
                    Context.Monitor?.EnqueueBalloon(message, Config.AppName + " — Profile Switched", ToolTipIcon.Info);

                try {
                    var frm = Context.FormMain;
                    if(frm != null && !frm.IsDisposed && frm.IsHandleCreated)
                        frm.BeginInvoke((Action)(() => frm.OnExternalProfileApplied()));
                } catch { }
                return true;
            }
        }

        internal void SyncThermalGovernorConfig(int targetMaxTempC, int userMaxClockMHz) {
            this.ThermalGovernor.Configure(
                targetMaxTempC,
                userMaxClockMHz,
                NvApiOc.IsHwTempPolicySupported,
                NvApiOc.HwTempMinC);
        }

        public void SyncPowerManagerFromConfig() {
            this.PowerManager.Configure(
                Config.PowerMgrEnabled,
                Config.PowerMgrMinBatteryPct,
                Config.PowerMgrHysteresisPct,
                Config.PowerMgrCombinedBudgetWatts,
                Config.PowerMgrMinCpuPl1,
                HybridPowerManager.ParsePriority(Config.PowerMgrPriority));
        }

        public BiosCpuPowerLimits GetEffectiveBaselineCpuLimits(MonitorSnapshot snap) {
            if(this.LastCpuPowerLimits.HasAny)
                return this.LastCpuPowerLimits;
            if(snap != null && (snap.EcEnforcedPl1 >= BiosCpuPowerLimits.Pl1Min || snap.EcCpuPl1 >= BiosCpuPowerLimits.Pl1Min)) {
                int p1 = snap.EcEnforcedPl1 >= BiosCpuPowerLimits.Pl1Min ? snap.EcEnforcedPl1 : snap.EcCpuPl1;
                int p2 = snap.EcEnforcedPl2 >= BiosCpuPowerLimits.Pl2Min ? snap.EcEnforcedPl2 : snap.EcCpuPl2;
                int p4 = snap.EcEnforcedPl4 >= BiosCpuPowerLimits.Pl4Min ? snap.EcEnforcedPl4 : snap.EcCpuPl4;
                return new BiosCpuPowerLimits(p1, p2, p4, 0);
            }
            return new BiosCpuPowerLimits(150, 200, 254, 150);
        }

        public bool SetBiosIdleMode(bool enabled, out string message) {
            try {
                lock(this.HardwareLock) {
                    if(Hw.Bios == null || !Hw.Bios.IsInitialized) {
                        message = "BIOS interface unavailable";
                        return false;
                    }
                    Hw.Bios.SetIdle(enabled);
                }
                this.LastBiosIdleMode = enabled;
                message = "BIOS Idle Mode set to " + (enabled ? "ON" : "OFF");
                Context.Monitor?.RequestSample();
                return true;
            } catch(Exception ex) {
                message = "BIOS Idle failed: " + ex.Message;
                return false;
            }
        }

        public bool SetEcHidDisabled(bool disabled, out string message) {
            try {
                bool written = false;
                lock(this.HardwareLock) {
                    if(Hw.Ec == null || !Hw.Ec.IsInitialized) {
                        message = "EC interface unavailable";
                        return false;
                    }
                    byte val = disabled ? (byte) 0x01 : (byte) 0x00;
                    written = Hw.EcExecBatch(() => {
                        Hw.Ec.WriteByte((byte) EmbeddedControllerData.Register.XHID, val);
                    });
                }
                if(!written) {
                    message = "Could not acquire EC lock";
                    return false;
                }
                message = disabled ? "EC HID/Hotkey disabled (XHID=0x01)" : "EC HID/Hotkey enabled (XHID=0x00)";
                Context.Monitor?.RequestSample();
                return true;
            } catch(Exception ex) {
                message = "EC XHID write failed: " + ex.Message;
                return false;
            }
        }

        public bool ReadFullEcDump(out byte[] dump, out string error) {
            dump = new byte[256];
            error = "";
            try {
                byte[] buf = new byte[256];
                bool ok = false;
                lock(this.HardwareLock) {
                    if(Hw.Ec == null || !Hw.Ec.IsInitialized) {
                        error = "EC interface unavailable";
                        return false;
                    }
                    ok = Hw.EcExecBatch(() => {
                        for(int i = 0; i < 256; i++) {
                            byte b;
                            if(Hw.Ec.TryReadByte((byte) i, out b))
                                buf[i] = b;
                        }
                    });
                }
                if(!ok) {
                    error = "EC mutex busy — try Refresh again";
                    return false;
                }
                dump = buf;
                return true;
            } catch(Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        public bool WriteEcRegisterSafe(byte reg, byte value, out string message) {
            try {
                bool ok = false;
                lock(this.HardwareLock) {
                    if(Hw.Ec == null || !Hw.Ec.IsInitialized) {
                        message = "EC interface unavailable";
                        return false;
                    }
                    ok = Hw.EcExecBatch(() => {
                        Hw.Ec.WriteByte(reg, value);
                    });
                }
                if(!ok) {
                    message = "Failed to acquire EC lock for write";
                    return false;
                }
                message = string.Format("Wrote EC[0x{0:X2}] = 0x{1:X2} ({1})", reg, value);
                Context.Monitor?.RequestSample();
                return true;
            } catch(Exception ex) {
                message = "EC write error: " + ex.Message;
                return false;
            }
        }

        // Applies native NVIDIA GPU OC & Thermal limit settings and optionally persists them as startup defaults.
        public bool ApplyGpuOc(GpuOcSettings settings, bool saveAsStartup, out string message) {
            if(!NvApiOc.IsAvailable) {
                message = "NVIDIA GPU OC unavailable on this system";
                return false;
            }

            var clamped = GpuOcLogic.Clamp(settings);
            bool ok = NvApiOc.Apply(clamped, out message);
            if(ok) {
                SyncThermalGovernorConfig(clamped.MaxTempC, clamped.MaxClockMHz);
                MarkProfileModified();
                if(saveAsStartup) {
                    Config.GpuOcApplyOnStartup = !GpuOcLogic.IsStock(clamped);
                    Config.GpuOcCoreOffset = clamped.CoreOffsetMHz;
                    Config.GpuOcMemOffset  = clamped.MemOffsetMHz;
                    Config.GpuOcMaxClock   = clamped.MaxClockMHz;
                    Config.GpuOcMaxTemp    = clamped.MaxTempC;
                    Config.Save();
                    message += " (saved to OmenMon.xml)";
                }
            }
            Context.Monitor?.RequestSample();
            return ok;
        }

        // Persists full GPU OC (Core, Mem, MaxClock Cap, MaxTemp) onto a named SystemProfile in OmenMon.xml.
        public bool SaveProfileGpuOc(string profileName, GpuOcSettings rawSettings, out string message) {
            var profile = ControlProtocol.FindProfile(Config.SystemProfiles, profileName);
            if(profile == null) {
                message = "Unknown system profile: " + (profileName ?? "");
                return false;
            }

            var clamped = GpuOcLogic.Clamp(rawSettings);
            profile.GpuCoreOffset = clamped.CoreOffsetMHz;
            profile.GpuMemOffset  = clamped.MemOffsetMHz;
            profile.GpuMaxClock   = clamped.MaxClockMHz;
            profile.GpuMaxTemp    = clamped.MaxTempC;
            Config.Save();

            bool appliedNow = string.IsNullOrEmpty(this.ActiveProfileName)
                || string.Equals(this.ActiveProfileName, profile.Name, StringComparison.OrdinalIgnoreCase);

            if(appliedNow && NvApiOc.IsAvailable) {
                string applyMsg;
                if(NvApiOc.Apply(clamped, out applyMsg))
                    SyncThermalGovernorConfig(clamped.MaxTempC, clamped.MaxClockMHz);
            }

            string capPart = clamped.MaxClockMHz > 0 ? ", Cap " + clamped.MaxClockMHz + " MHz" : "";
            string tempPart = clamped.MaxTempC > 0 ? ", MaxTemp " + clamped.MaxTempC + "°C" : ", MaxTemp Stock";
            message = string.Format("Saved GPU OC ({0:+#;-#;0}/{1:+#;-#;0} MHz{2}{3}) to '{4}'{5}",
                clamped.CoreOffsetMHz, clamped.MemOffsetMHz, capPart, tempPart,
                profile.Name, appliedNow ? " (active now)" : "");
            Context.Monitor?.RequestSample();
            return true;
        }

        // Captures the current live hardware/OS settings into the named SystemProfile and persists to OmenMon.xml.
        public bool SaveCurrentLiveStateToProfile(string profileName, out string message) {
            var profile = ControlProtocol.FindProfile(Config.SystemProfiles, profileName);
            if(profile == null) {
                message = "No active profile selected to save into.";
                return false;
            }

            if(this.Program != null && this.Program.IsEnabled && !string.IsNullOrWhiteSpace(this.Program.GetName()))
                profile.FanProgram = this.Program.GetName();

            string planName = Os.GetActivePowerPlanName();
            if(!string.IsNullOrWhiteSpace(planName))
                profile.PowerPlan = planName;

            MonitorSnapshot snap = Context.Monitor?.Current;
            var lim = this.LastCpuPowerLimits;
            int pl1 = lim.Pl1 > 0 ? lim.Pl1 : (this.LastCpuPl1Watts > 0 ? this.LastCpuPl1Watts : (snap != null && snap.EcEnforcedPl1 > 0 ? snap.EcEnforcedPl1 : (snap != null ? snap.EcCpuPl1 : 0)));
            int pl2 = lim.Pl2 > 0 ? lim.Pl2 : (snap != null && snap.EcEnforcedPl2 > 0 ? snap.EcEnforcedPl2 : (snap != null ? snap.EcCpuPl2 : 0));
            int pl4 = lim.Pl4 > 0 ? lim.Pl4 : (snap != null && snap.EcEnforcedPl4 > 0 ? snap.EcEnforcedPl4 : (snap != null ? snap.EcCpuPl4 : 0));
            if(pl1 > 0) profile.CpuPl1 = pl1;
            if(pl2 > 0) profile.CpuPl2 = pl2;
            if(pl4 > 0) profile.CpuPl4 = pl4;
            if(lim.PlWithGpu > 0) profile.CpuPlWithGpu = lim.PlWithGpu;

            if(snap != null) {
                profile.GpuPower = snap.GpuCustomTgp == BiosData.GpuCustomTgp.Off ? "Minimum"
                    : (snap.GpuPpab == BiosData.GpuPpab.On ? "Maximum" : "Medium");
            }
            int liveNvp = this.LastNvpwrWatts > 0 ? this.LastNvpwrWatts
                : (snap != null && snap.GpuTelemetry.Available && snap.GpuTelemetry.EnforcedPowerLimitWatts > 0
                    ? ((snap.GpuTelemetry.EnforcedPowerLimitWatts + 2) / 5) * 5 : 0);
            if(liveNvp > 0)
                profile.NvpwrWatts = liveNvp;

            if(NvApiOc.IsAvailable) {
                var oc = NvApiOc.GetAppliedSettings();
                profile.GpuCoreOffset = oc.CoreOffsetMHz;
                profile.GpuMemOffset  = oc.MemOffsetMHz;
                profile.GpuMaxClock   = oc.MaxClockMHz;
                profile.GpuMaxTemp    = oc.MaxTempC;
            }

            profile.HighResTimer = Os.IsHighResTimerEnabled;
            int hz = Os.GetRefreshRate();
            if(hz > 0)
                profile.RefreshRate = hz;

            Config.Save();
            this.ActiveProfileModified = false;
            message = "Saved current live state into '" + profile.Name + "'";
            return true;
        }

        // Creates or updates a SystemProfile entry from the Mode Editor dialog and saves OmenMon.xml.
        public bool SaveOrUpdateSystemProfile(SystemProfileData updated, string originalName, out string message) {
            if(updated == null || string.IsNullOrWhiteSpace(updated.Name)) {
                message = "Mode name cannot be empty.";
                return false;
            }
            updated.Name = updated.Name.Trim();

            if(Config.SystemProfiles == null)
                Config.SystemProfiles = new System.Collections.Generic.List<SystemProfileData>();

            int existingIdx = -1;
            for(int i = 0; i < Config.SystemProfiles.Count; i++) {
                var p = Config.SystemProfiles[i];
                if(p == null) continue;
                if(!string.IsNullOrEmpty(originalName)
                    && string.Equals(p.Name, originalName, StringComparison.OrdinalIgnoreCase)) {
                    existingIdx = i;
                } else if(string.Equals(p.Name, updated.Name, StringComparison.OrdinalIgnoreCase)) {
                    message = "A Mode named '" + updated.Name + "' already exists.";
                    return false;
                }
            }

            if(existingIdx >= 0) {
                Config.SystemProfiles[existingIdx] = updated;
                if(string.Equals(this.ActiveProfileName, originalName, StringComparison.OrdinalIgnoreCase)) {
                    this.ActiveProfileName = updated.Name;
                    this.ActiveProfileModified = false;
                }
                if(string.Equals(Config.ActiveSystemProfile, originalName, StringComparison.OrdinalIgnoreCase))
                    Config.ActiveSystemProfile = updated.Name;
            } else {
                Config.SystemProfiles.Add(updated);
            }

            Config.Save();
            message = existingIdx >= 0 ? ("Updated Mode '" + updated.Name + "'") : ("Created Mode '" + updated.Name + "'");
            return true;
        }

        // Removes a named SystemProfile entry (never deletes the final remaining mode).
        public bool DeleteSystemProfile(string name, out string message) {
            if(Config.SystemProfiles == null || Config.SystemProfiles.Count <= 1) {
                message = "Keep at least one System Mode configured.";
                return false;
            }
            int idx = -1;
            for(int i = 0; i < Config.SystemProfiles.Count; i++) {
                if(Config.SystemProfiles[i] != null
                    && string.Equals(Config.SystemProfiles[i].Name, name, StringComparison.OrdinalIgnoreCase)) {
                    idx = i;
                    break;
                }
            }
            if(idx < 0) {
                message = "Mode not found: " + (name ?? "");
                return false;
            }

            Config.SystemProfiles.RemoveAt(idx);
            if(string.Equals(this.ActiveProfileName, name, StringComparison.OrdinalIgnoreCase)) {
                this.ActiveProfileName = "";
                this.ActiveProfileModified = false;
            }
            if(string.Equals(Config.ActiveSystemProfile, name, StringComparison.OrdinalIgnoreCase))
                Config.ActiveSystemProfile = "";

            Config.Save();
            message = "Deleted Mode '" + name + "'";
            return true;
        }

        // Persists per-mode GpuMaxTemp on a named SystemProfile in OmenMon.xml and applies it live if currently active.
        public bool SaveProfileGpuMaxTemp(string profileName, int rawMaxTempC, out string message) {
            var profile = ControlProtocol.FindProfile(Config.SystemProfiles, profileName);
            if(profile == null) {
                message = "Unknown system profile: " + (profileName ?? "");
                return false;
            }

            int clamped = GpuOcLogic.ClampMaxTemp(rawMaxTempC);
            profile.GpuMaxTemp = clamped;
            Config.Save();

            bool appliedNow = string.IsNullOrEmpty(this.ActiveProfileName)
                || string.Equals(this.ActiveProfileName, profile.Name, StringComparison.OrdinalIgnoreCase);

            if(appliedNow && NvApiOc.IsAvailable) {
                string tMsg;
                if(NvApiOc.SetMaxGpuTemp(clamped, out tMsg)) {
                    var cur = NvApiOc.GetAppliedSettings();
                    SyncThermalGovernorConfig(clamped, cur.MaxClockMHz);
                }
            }

            message = clamped > 0
                ? string.Format("Saved Max GPU Temp {0}°C to '{1}'{2}", clamped, profile.Name, appliedNow ? " (active now)" : "")
                : string.Format("Cleared Max GPU Temp limit on '{0}'{1}", profile.Name, appliedNow ? " (active now)" : "");
            Context.Monitor?.RequestSample();
            return true;
        }

        // Sets BIOS CPU PL1/PL2/PL4/Concurrent CPU+GPU power limits (WMI 0x29) under HardwareLock.
        public bool ApplyBiosCpuPowerLimits(BiosCpuPowerLimits limits, out string message, bool markModified = true) {
            var clamped = limits.Clamp();
            if(!clamped.HasAny) {
                message = "Specify at least one non-zero CPU power limit";
                return false;
            }
            try {
                this.PowerManager.ResetLimitingState();
                lock(this.HardwareLock) {
                    Hw.BiosSet(Hw.Bios.SetCpuPower, clamped.ToBiosCpuPowerData());
                    if(clamped.Pl1 > 0) {
                        this.LastCpuPowerLimits.Pl1 = clamped.Pl1;
                        this.LastCpuPl1Watts = clamped.Pl1;
                    }
                    if(clamped.Pl2 > 0)       this.LastCpuPowerLimits.Pl2 = clamped.Pl2;
                    if(clamped.Pl4 > 0)       this.LastCpuPowerLimits.Pl4 = clamped.Pl4;
                    if(clamped.PlWithGpu > 0) this.LastCpuPowerLimits.PlWithGpu = clamped.PlWithGpu;
                }
                message = string.Format("BIOS CPU Limits applied (PL1={0}W, PL2={1}W, PL4={2}W, GPU+={3}W)",
                    clamped.Pl1, clamped.Pl2, clamped.Pl4, clamped.PlWithGpu);
                if(markModified)
                    MarkProfileModified();
                Context.Monitor?.RequestSample();
                return true;
            } catch(Exception ex) {
                message = ex.Message;
                return false;
            }
        }

        // Persists BIOS CPU Power Limits onto a SystemProfile in OmenMon.xml (and applies immediately if active).
        public bool SaveProfileCpuPowerLimits(string profileName, BiosCpuPowerLimits limits, bool? highResTimer, bool? gamingTweaks, out string message) {
            var profile = ControlProtocol.FindProfile(Config.SystemProfiles, profileName);
            if(profile == null) {
                message = "Unknown system profile: " + (profileName ?? "");
                return false;
            }
            var clamped = limits.Clamp();
            if(clamped.Pl1 > 0) profile.CpuPl1 = clamped.Pl1;
            profile.CpuPl2 = clamped.Pl2 > 0 ? (int?) clamped.Pl2 : null;
            profile.CpuPl4 = clamped.Pl4 > 0 ? (int?) clamped.Pl4 : null;
            profile.CpuPlWithGpu = clamped.PlWithGpu > 0 ? (int?) clamped.PlWithGpu : null;
            if(highResTimer.HasValue)
                profile.HighResTimer = highResTimer.Value;
            if(gamingTweaks.HasValue)
                profile.GamingPowerTweaks = gamingTweaks.Value;
            Config.Save();

            bool isActive = !string.IsNullOrEmpty(this.ActiveProfileName)
                && string.Equals(this.ActiveProfileName, profile.Name, StringComparison.OrdinalIgnoreCase);
            if(isActive) {
                string applyMsg;
                ApplyBiosCpuPowerLimits(clamped, out applyMsg, markModified: false);
                if(highResTimer.HasValue) {
                    double unusedMs;
                    Os.SetHighResTimer(highResTimer.Value, out unusedMs);
                }
            }

            message = string.Format("Saved CPU limits ({0}/{1}/{2}W, GPU+ {3}W) to '{4}'{5}",
                profile.CpuPl1, profile.CpuPl2 ?? 0, profile.CpuPl4 ?? 0, profile.CpuPlWithGpu ?? 0,
                profile.Name, isActive ? " (active now)" : "");
            return true;
        }

        // Sets BIOS GPU Power preset live under HardwareLock and updates any running fan program cache.
        public bool SetGpuPowerLive(BiosData.GpuPowerLevel level, out string error) {
            error = "";
            try {
                lock(this.HardwareLock) {
                    this.Platform.System.SetGpuPower(new BiosData.GpuPowerData(level));
                    this.Program.OverrideGpuPower(level);
                }
                MarkProfileModified();
                Context.Monitor?.SampleNow();
                return true;
            } catch(Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        // Sets BIOS CPU PL1 [W] under HardwareLock while preserving higher PL2/PL4/GPU-shared limits.
        public bool SetCpuPowerLimit1(int watts, out string error) {
            error = "";
            if(watts < BiosCpuPowerLimits.Pl1Min || watts > BiosCpuPowerLimits.Pl1Max) {
                error = "PL1 must be between 15 W and 254 W";
                return false;
            }
            try {
                this.PowerManager.ResetLimitingState();
                lock(this.HardwareLock) {
                    if(this.LastCpuPowerLimits.Pl2 > 0
                        || this.LastCpuPowerLimits.Pl4 > 0
                        || this.LastCpuPowerLimits.PlWithGpu > 0) {
                        var next = this.LastCpuPowerLimits.WithPl1Override(watts);
                        Hw.BiosSet(Hw.Bios.SetCpuPower, next.ToBiosCpuPowerData());
                        this.LastCpuPowerLimits = next;
                        this.LastCpuPl1Watts = next.Pl1;
                    } else {
                        Hw.BiosSet(Hw.Bios.SetCpuPower1, (byte) watts);
                        this.LastCpuPl1Watts = watts;
                        this.LastCpuPowerLimits.Pl1 = watts;
                        this.LastCpuPowerLimits.Pl2 = watts;
                    }
                }
                MarkProfileModified();
                Context.Monitor?.RequestSample();
                return true;
            } catch(Exception ex) {
                error = ex.Message;
                return false;
            }
        }

        // Switches the active fan program live under HardwareLock and applies its linked Windows Power Plan.
        public bool SwitchFanProgramLive(string name, out string error) {
            error = "";
            if(string.IsNullOrWhiteSpace(name) || !Config.FanProgram.ContainsKey(name)) {
                error = "Unknown fan program: " + (name ?? "");
                return false;
            }
            lock(this.HardwareLock) {
                if(!this.Program.Run(name, !this.FullPower)) {
                    error = "Failed to start fan program: " + name;
                    return false;
                }
                Context.Monitor?.ResetProgramTick();
            }
            string linkedPlan = ControlProtocol.ResolveFanProgramPowerPlan(
                Config.FanProgram[name].PowerPlan,
                Config.SystemProfiles,
                name);
            if(!string.IsNullOrEmpty(linkedPlan)) {
                string rName; Guid rGuid;
                Os.SetPowerPlan(linkedPlan, out rName, out rGuid);
            }
            MarkProfileModified();
            Context.Monitor?.RequestSample();
            return true;
        }

        // Dispatches a JSON command received via \\.\pipe\OmenMon_Control.
        public string HandleControlCommand(ControlCommand cmd) {
            if(cmd == null || string.IsNullOrWhiteSpace(cmd.Cmd))
                return ControlProtocol.FormatError("Missing 'cmd' field");

            try {
                switch(cmd.Cmd) {
                    case "status": {
                        MonitorSnapshot s = Context.Monitor?.Current;
                        int cpuRpm = s != null && s.FanSpeed.Length > 0 ? s.FanSpeed[0] : 0;
                        int gpuRpm = s != null && s.FanSpeed.Length > 1 ? s.FanSpeed[1] : 0;
                        int cpuTmp = s != null ? s.CpuTemp : 0;
                        int gpuTmp = s != null ? s.GpuTemp : 0;
                        int nvpwr = this.LastNvpwrWatts > 0 ? this.LastNvpwrWatts : NvpwrBridge.GetSavedTargetWatts();
                        GpuTelemetry gput = NvApiOc.IsAvailable ? NvApiOc.GetTelemetry() : default(GpuTelemetry);
                        double batHealth = (s != null && s.EcBatDesignMah > 0 && s.EcBatFullMah > 0)
                            ? Math.Round(100.0 * s.EcBatFullMah / s.EcBatDesignMah, 1)
                            : 0.0;
                        var fields = new System.Collections.Generic.Dictionary<string, object> {
                            ["version"] = Config.AppVersion,
                            ["profile"] = this.ActiveProfileName ?? "",
                            ["profile_modified"] = this.ActiveProfileModified,
                            ["program"] = this.Program.IsEnabled ? this.Program.GetName() : "",
                            ["power_plan"] = Os.GetActivePowerPlanName(),
                            ["power_plan_guid"] = Os.GetActivePowerPlanGuid().ToString(),
                            ["cpu_temp"] = cpuTmp,
                            ["gpu_temp"] = gpuTmp,
                            ["gpu_die_temp"] = gput.TempC,
                            ["cpu_rpm"] = cpuRpm,
                            ["gpu_rpm"] = gpuRpm,
                            ["cpu_load_pct"] = s != null ? s.OsCpuLoadPct : 0,
                            ["ram_used_gb"] = s != null ? Math.Round(s.OsRamUsedGb, 2).ToString(System.Globalization.CultureInfo.InvariantCulture) : "0",
                            ["cpu_pl1"] = this.LastCpuPl1Watts > 0 ? this.LastCpuPl1Watts : (s != null ? s.EcCpuPl1 : 0),
                            ["ec_pl1"] = s != null ? (s.EcEnforcedPl1 > 0 ? s.EcEnforcedPl1 : s.EcCpuPl1) : 0,
                            ["ec_pl2"] = s != null ? (s.EcEnforcedPl2 > 0 ? s.EcEnforcedPl2 : s.EcCpuPl2) : 0,
                            ["ec_pl4"] = s != null ? (s.EcEnforcedPl4 > 0 ? s.EcEnforcedPl4 : s.EcCpuPl4) : 0,
                            ["battery_pct"] = s != null && s.BatteryPower.Available ? s.BatteryPower.Percent : (s != null ? s.EcBatteryPct : 0),
                            ["battery_drain_w"] = s != null ? Math.Round(s.BatteryPower.DrainWatts, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "0",
                            ["ec_bat_health_pct"] = batHealth.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                            ["ec_bat_mv"] = s != null ? s.EcBatVoltageMv : 0,
                            ["ec_bat_ma"] = s != null ? s.EcBatCurrentMa : 0,
                            ["adapter_status"] = s != null ? s.AdapterStatus.ToString() : "",
                            ["throttling"] = s != null ? s.Throttling.ToString() : "",
                            ["test_signing"] = NvpwrBridge.IsTestSigningEnabled(),
                            ["power_mgr_enabled"] = this.PowerManager.IsEnabled,
                            ["power_mgr_floor_pct"] = this.PowerManager.MinBatteryFloorPct,
                            ["power_mgr_status"] = this.PowerManager.LastStatusText,
                            ["gpu_core_mhz"] = gput.CoreClockMHz,
                            ["gpu_mem_mhz"] = gput.MemClockMHz,
                            ["gpu_power_w"] = Math.Round(gput.PowerWatts, 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                            ["gpu_util_pct"] = gput.GpuUtilPct,
                            ["mem_util_pct"] = gput.MemUtilPct,
                            ["vram_used_mb"] = gput.VramUsedMB,
                            ["vram_total_mb"] = gput.VramTotalMB,
                            ["enforced_power_limit_w"] = gput.EnforcedPowerLimitWatts,
                            ["gpu_throttle"] = GpuOcLogic.FormatThrottleReasons(gput.ThrottleReasons),
                            ["gpu_oc_core"] = gput.AppliedCoreOffsetMHz,
                            ["gpu_oc_mem"] = gput.AppliedMemOffsetMHz,
                            ["gpu_oc_cap"] = gput.AppliedMaxClockMHz,
                            ["gpu_mem_lock_mhz"] = gput.AppliedMemLockMHz,
                            ["smart_vram_target_mhz"] = this.VramGovernor.TargetLockMHz,
                            ["smart_vram_status"] = this.VramGovernor.LastStatusText,
                            ["gpu_max_temp_target"] = gput.TargetMaxTempC,
                            ["gpu_hw_temp_limit"] = gput.HwTempLimitC,
                            ["gpu_thermal_guard_cap_mhz"] = gput.ThermalGuardCapMHz,
                            ["nvpwr_available"] = NvpwrBridge.IsAvailable(),
                            ["nvpwr_watts"] = nvpwr,
                            ["refresh_hz"] = Os.GetRefreshRate(),
                            ["caffeine"] = Os.IsCaffeineEnabled,
                            ["watchdog_recoveries"] = FanDropTracker.Instance.TotalRecoveries,
                            ["ec_timeouts"] = Hw.EcLockTimeoutCount
                        };
                        return ControlProtocol.FormatOk("status", fields);
                    }

                    case "profiles": {
                        var names = new System.Collections.Generic.List<string>(Config.SystemProfiles.Count);
                        foreach(var p in Config.SystemProfiles)
                            names.Add(p.Name);
                        var fields = new System.Collections.Generic.Dictionary<string, object> {
                            ["active"] = this.ActiveProfileName ?? "",
                            ["profiles"] = names
                        };
                        return ControlProtocol.FormatOk("profiles", fields);
                    }

                    case "profile": {
                        string msg;
                        if(ApplySystemProfile(cmd.Name, out msg))
                            return ControlProtocol.FormatOk(msg, new System.Collections.Generic.Dictionary<string, object> {
                                ["profile"] = this.ActiveProfileName ?? ""
                            });
                        return ControlProtocol.FormatError(msg);
                    }

                    case "program": {
                        string err;
                        if(SwitchFanProgramLive(cmd.Name, out err))
                            return ControlProtocol.FormatOk("Fan program switched to " + cmd.Name);
                        return ControlProtocol.FormatError(err);
                    }

                    case "powerplan": {
                        string query = !string.IsNullOrWhiteSpace(cmd.Guid) ? cmd.Guid : cmd.Name;
                        string rName; Guid rGuid;
                        if(Os.SetPowerPlan(query, out rName, out rGuid)) {
                            MarkProfileModified();
                            Context.Monitor?.RequestSample();
                            return ControlProtocol.FormatOk("Power plan set to " + rName, new System.Collections.Generic.Dictionary<string, object> {
                                ["power_plan"] = rName,
                                ["guid"] = rGuid.ToString()
                            });
                        }
                        return ControlProtocol.FormatError("Power plan not found: " + query);
                    }

                    case "cpu_pl": {
                        int watts = cmd.Pl1 ?? 0;
                        string err;
                        if(SetCpuPowerLimit1(watts, out err))
                            return ControlProtocol.FormatOk("CPU PL1 set to " + watts + " W", new System.Collections.Generic.Dictionary<string, object> {
                                ["cpu_pl1"] = watts
                            });
                        return ControlProtocol.FormatError(err);
                    }

                    case "gpu_power": {
                        BiosData.GpuPowerLevel lvl;
                        if(!Enum.TryParse(cmd.Level, true, out lvl))
                            return ControlProtocol.FormatError("Invalid gpu_power level (use Minimum, Medium, Maximum)");
                        string err;
                        if(SetGpuPowerLive(lvl, out err))
                            return ControlProtocol.FormatOk("GPU power set to " + lvl);
                        return ControlProtocol.FormatError(err);
                    }

                    case "gpu_oc": {
                        if(!NvApiOc.IsAvailable)
                            return ControlProtocol.FormatError("NVIDIA GPU OC unavailable");
                        string msg;
                        if(cmd.Reset == true) {
                            if(NvApiOc.ResetToStock(out msg)) {
                                SyncThermalGovernorConfig(0, 0);
                                this.VramGovernor.Configure(0);
                                this.VramGovernor.Reset();
                                MarkProfileModified();
                                Context.Monitor?.RequestSample();
                                return ControlProtocol.FormatOk(msg);
                            }
                            return ControlProtocol.FormatError(msg);
                        }
                        var cur = NvApiOc.GetAppliedSettings();
                        var next = new GpuOcSettings(
                            cmd.Core ?? cur.CoreOffsetMHz,
                            cmd.Mem ?? cur.MemOffsetMHz,
                            cmd.MaxClock ?? cur.MaxClockMHz,
                            cmd.MaxTemp ?? cur.MaxTempC);
                        if(ApplyGpuOc(next, false, out msg))
                            return ControlProtocol.FormatOk(msg, new System.Collections.Generic.Dictionary<string, object> {
                                ["core"] = next.CoreOffsetMHz,
                                ["mem"] = next.MemOffsetMHz,
                                ["max_clock"] = next.MaxClockMHz,
                                ["max_temp"] = GpuOcLogic.ClampMaxTemp(next.MaxTempC)
                            });
                        return ControlProtocol.FormatError(msg);
                    }

                    case "gpu_temp_limit": {
                        if(!NvApiOc.IsAvailable)
                            return ControlProtocol.FormatError("NVIDIA GPU unavailable");
                        int targetTemp = cmd.MaxTemp ?? 0;
                        string targetProf = !string.IsNullOrWhiteSpace(cmd.Profile) ? cmd.Profile : cmd.Name;
                        string msg;
                        if(!string.IsNullOrWhiteSpace(targetProf)) {
                            if(SaveProfileGpuMaxTemp(targetProf, targetTemp, out msg))
                                return ControlProtocol.FormatOk(msg, new System.Collections.Generic.Dictionary<string, object> {
                                    ["profile"] = targetProf,
                                    ["max_temp"] = GpuOcLogic.ClampMaxTemp(targetTemp)
                                });
                            return ControlProtocol.FormatError(msg);
                        }
                        if(NvApiOc.SetMaxGpuTemp(targetTemp, out msg)) {
                            var cur = NvApiOc.GetAppliedSettings();
                            SyncThermalGovernorConfig(cur.MaxTempC, cur.MaxClockMHz);
                            MarkProfileModified();
                            Context.Monitor?.RequestSample();
                            return ControlProtocol.FormatOk(msg, new System.Collections.Generic.Dictionary<string, object> {
                                ["max_temp"] = cur.MaxTempC
                            });
                        }
                        return ControlProtocol.FormatError(msg);
                    }

                    case "nvpwr": {
                        if(!NvpwrBridge.IsAvailable())
                            return ControlProtocol.FormatError("Nvpwr is unavailable (missing NvpwrCtl.exe or TESTSIGNING OFF)");
                        int w = cmd.Watts ?? 0;
                        if(w == 0)
                            return ControlProtocol.FormatError("Specify 'watts' (150..225 or 'stock')");
                        Guid activeGuid = Os.GetActivePowerPlanGuid();
                        NvpwrBridge.ApplyTargetAsync(w, activeGuid, (ok, msg) => {
                            if(ok) {
                                this.LastNvpwrWatts = w <= 0 ? 175 : w;
                                MarkProfileModified();
                                Context.Monitor?.EnqueueBalloon(msg, Config.AppName + " — GPU TDP", ToolTipIcon.Info);
                            }
                        });
                        return ControlProtocol.FormatOk(w <= 0 || w == 175 ? "Restoring stock GPU TDP..." : "Applying Nvpwr " + w + " W...");
                    }

                    case "refresh": {
                        int hz = cmd.Hz ?? 0;
                        if(hz <= 0)
                            return ControlProtocol.FormatError("Specify positive 'hz'");
                        Os.SetRefreshRate(hz);
                        MarkProfileModified();
                        return ControlProtocol.FormatOk("Refresh rate requested: " + hz + " Hz", new System.Collections.Generic.Dictionary<string, object> {
                            ["refresh_hz"] = Os.GetRefreshRate()
                        });
                    }

                    case "caffeine": {
                        bool next = cmd.Enabled ?? !Os.IsCaffeineEnabled;
                        Os.SetCaffeine(next);
                        return ControlProtocol.FormatOk("Keep Awake " + (next ? "enabled" : "disabled"), new System.Collections.Generic.Dictionary<string, object> {
                            ["caffeine"] = Os.IsCaffeineEnabled
                        });
                    }

                    case "cpu_power": {
                        var limits = new BiosCpuPowerLimits(
                            cmd.Pl1 ?? this.LastCpuPowerLimits.Pl1,
                            cmd.Pl2 ?? this.LastCpuPowerLimits.Pl2,
                            cmd.Pl4 ?? this.LastCpuPowerLimits.Pl4,
                            cmd.PlWithGpu ?? this.LastCpuPowerLimits.PlWithGpu);
                        string msg;
                        if(ApplyBiosCpuPowerLimits(limits, out msg)) {
                            var c = limits.Clamp();
                            return ControlProtocol.FormatOk(msg, new System.Collections.Generic.Dictionary<string, object> {
                                ["pl1"] = c.Pl1,
                                ["pl2"] = c.Pl2,
                                ["pl4"] = c.Pl4,
                                ["pl_gpu"] = c.PlWithGpu
                            });
                        }
                        return ControlProtocol.FormatError(msg);
                    }

                    case "timer_res": {
                        bool next = cmd.Enabled ?? !Os.IsHighResTimerEnabled;
                        double ms;
                        if(Os.SetHighResTimer(next, out ms)) {
                            MarkProfileModified();
                            return ControlProtocol.FormatOk("High-Res Timer " + (next ? "enabled (0.5 ms)" : "restored"), new System.Collections.Generic.Dictionary<string, object> {
                                ["enabled"] = Os.IsHighResTimerEnabled,
                                ["resolution_ms"] = ms.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                            });
                        }
                        return ControlProtocol.FormatError("Failed to change Windows timer resolution");
                    }

                    case "nv_drs": {
                        if(!NvApiOc.IsAvailable)
                            return ControlProtocol.FormatError("NVIDIA GPU unavailable");
                        var messages = new System.Collections.Generic.List<string>();
                        if(cmd.CudaP2Off.HasValue) {
                            string m;
                            if(!NvApiOc.SetCudaForceP2Off(cmd.CudaP2Off.Value, out m))
                                return ControlProtocol.FormatError(m);
                            messages.Add(m);
                        }
                        if(cmd.NvPowerMode.HasValue) {
                            string m;
                            if(!NvApiOc.SetPowerManagementMode((uint) cmd.NvPowerMode.Value, out m))
                                return ControlProtocol.FormatError(m);
                            messages.Add(m);
                        }
                        var drs = NvApiOc.ReadDrsState();
                        return ControlProtocol.FormatOk(messages.Count > 0 ? string.Join("; ", messages) : "DRS state read", new System.Collections.Generic.Dictionary<string, object> {
                            ["cuda_p2_off"] = drs.CudaForceP2Off,
                            ["nv_power_mode"] = drs.PowerManagementMode
                        });
                    }

                    case "power_tweaks": {
                        Guid target = Os.GetActivePowerPlanGuid();
                        if(!string.IsNullOrWhiteSpace(cmd.Guid)) {
                            Guid parsed;
                            if(Guid.TryParse(cmd.Guid, out parsed))
                                target = parsed;
                        }
                        var preset = string.Equals(cmd.Preset, "eco", StringComparison.OrdinalIgnoreCase)
                            ? PowerPlanTuningValues.EcoPreset()
                            : PowerPlanTuningValues.GamingPreset();
                        if(Os.ApplyPowerPlanTuning(target, preset))
                            return ControlProtocol.FormatOk("Applied '" + (string.IsNullOrWhiteSpace(cmd.Preset) ? "gaming" : cmd.Preset) + "' power plan tweaks");
                        return ControlProtocol.FormatError("Failed to write Windows power plan tuning");
                    }

                    case "power_mgr": {
                        if(cmd.Enabled.HasValue)
                            Config.PowerMgrEnabled = cmd.Enabled.Value;
                        if(cmd.FloorPct.HasValue)
                            Config.PowerMgrMinBatteryPct = Math.Max(HybridPowerManager.MinFloorPct, Math.Min(HybridPowerManager.MaxFloorPct, cmd.FloorPct.Value));
                        if(cmd.BudgetWatts.HasValue)
                            Config.PowerMgrCombinedBudgetWatts = cmd.BudgetWatts.Value <= 0 ? 0 : Math.Max(HybridPowerManager.MinBudgetW, Math.Min(HybridPowerManager.MaxBudgetW, cmd.BudgetWatts.Value));
                        if(cmd.MinCpuPl1.HasValue)
                            Config.PowerMgrMinCpuPl1 = Math.Max(HybridPowerManager.MinCpuFloorW, Math.Min(HybridPowerManager.MaxCpuFloorW, cmd.MinCpuPl1.Value));
                        if(!string.IsNullOrWhiteSpace(cmd.Priority))
                            Config.PowerMgrPriority = HybridPowerManager.ParsePriority(cmd.Priority).ToString();
                        Config.Save();
                        SyncPowerManagerFromConfig();
                        Context.Monitor?.RequestSample();
                        try {
                            var frm = Context.FormMain;
                            if(frm != null && !frm.IsDisposed && frm.IsHandleCreated)
                                frm.BeginInvoke((Action)(() => frm.OnExternalProfileApplied()));
                        } catch { }
                        return ControlProtocol.FormatOk("Power Manager updated (" + this.PowerManager.LastStatusText + ")", new System.Collections.Generic.Dictionary<string, object> {
                            ["enabled"] = this.PowerManager.IsEnabled,
                            ["floor_pct"] = this.PowerManager.MinBatteryFloorPct,
                            ["budget_w"] = this.PowerManager.CombinedBudgetWatts,
                            ["min_cpu_pl1"] = this.PowerManager.MinCpuPl1Watts,
                            ["priority"] = this.PowerManager.Priority.ToString()
                        });
                    }

                    case "diag": {
                        return ControlProtocol.FormatOk("diag", new System.Collections.Generic.Dictionary<string, object> {
                            ["markdown"] = OmenMon.AppCli.CliOp.DiagGetMarkdown()
                        });
                    }

                    default:
                        return ControlProtocol.FormatError("Unknown command: " + cmd.Cmd);
                }
            } catch(Exception ex) {
                return ControlProtocol.FormatError(ex.Message);
            }
        }
#endregion

    }

}
