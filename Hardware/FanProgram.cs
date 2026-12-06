  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Collections.Generic;
using System.Threading;
using OmenMon.Hardware.Bios;
using OmenMon.Library;

namespace OmenMon.Hardware.Platform {

#region Data
    // Stores fan program data
    public class FanProgramData {

        // Fan mode to maintain while the program is running
        public BiosData.FanMode FanMode;

        // GPU power level to set when the program starts
        public BiosData.GpuPowerLevel GpuPower;

        // Stores the mapping of temperature thresholds
        // to fan levels for each fan
        public SortedDictionary<byte, byte[]> Level;

        // Optional linked Windows Power Plan name or GUID activated with this curve
        public string PowerPlan;

        // Fan program name
        public string Name;

        // Constructs a fan program data instance
        public FanProgramData(
            string name,
            BiosData.FanMode fanMode,
            BiosData.GpuPowerLevel gpuPower,
            SortedDictionary<byte, byte[]> level,
            string powerPlan = "") {

            this.Name = name;
            this.FanMode = fanMode;
            this.GpuPower = gpuPower;
            this.Level = level;
            this.PowerPlan = powerPlan ?? "";

        }

    }
#endregion

    // Stores fan program logic
    public class FanProgram {

#region Variables & Initialization
        // Status callback importance rating
        public enum Severity {
            Verbose,    // Only for reference
            Notice,     // Might be shown if possible
            Important   // Need to be shown to the user
        }

        // Callback method for status updates
        private Action<FanProgram.Severity, string> Callback;

        // GPU power data for the current program
        private BiosData.GpuPowerData GpuPowerData;

        // State flags
        public bool IsAlternate { get; private set; }
        public bool IsEnabled { get; private set; }
        public bool IsSuspended { get; private set; }

        // Last fan mode and GPU power data before the program started
        private BiosData.FanMode LastFanMode;
        private BiosData.GpuPowerData LastGpuPowerData;

        // Level list for the current program
        // to facilitate threshold look-ups
        private List<byte> Levels;

        // Name of the last running program
        private string Name;

        // Parent class reference
        private Platform Platform;

        // Anti-drop state: last applied target levels, whether a valid non-zero temperature
        // has been observed in this program run, and whether the BIOS thermal mode still
        // needs its initial application (set on Run/Resume).
        private byte[] LastTargetLevels;
        private bool HasValidTemp;
        private bool NeedsInitialModeApply;

        // Time to wait after a BIOS SetFanMode / SetGpuPower WMI call so ACPI AML
        // finishes updating EC registers before manual EC fan levels are asserted.
        private const int BiosSettleDelayMs = 50;

        // Constructs a fan program instance
        public FanProgram(
            Platform platform,
            Action<FanProgram.Severity, string> callback) {

            this.Callback = callback;
            this.GpuPowerData = default(BiosData.GpuPowerData);
            this.IsAlternate = false;
            this.IsEnabled = false;
            this.IsSuspended = false;
            this.LastFanMode = BiosData.FanMode.Default;
            this.LastGpuPowerData = default(BiosData.GpuPowerData);
            this.Levels = new List<byte>();
            this.Name = "";
            this.Platform = platform;
            this.LastTargetLevels = null;
            this.HasValidTemp = false;
            this.NeedsInitialModeApply = false;

        }
#endregion

#region Public Methods
        // Retrieves the name of the current fan program
        public string GetName() {

            return this.Name;

        }

        // Updates the target BIOS GPU power cached by the active fan program so monitor ticks
        // do not revert an explicit System Profile or manual Dashboard GPU Power override.
        public void OverrideGpuPower(BiosData.GpuPowerLevel level) {
            if(this.IsEnabled)
                this.GpuPowerData = new BiosData.GpuPowerData(level);
        }

        // Retrieves a copy of the last target fan levels applied by this program, or null
        public byte[] GetLastTargetLevels() {
            byte[] levels = this.LastTargetLevels;
            return levels != null ? new byte[] { levels[0], levels[1] } : null;
        }

        // Re-enable fan program
        // following a resume from suspend
        public bool Resume() {

            // Fail if no program active
            // or if not suspended
            if(!this.IsEnabled || !this.IsSuspended)
                return false;

            // Set the state flag and re-assert BIOS thermal mode after wake
            this.IsSuspended = false;
            this.NeedsInitialModeApply = true;

            // Update the program under quiet EC lock handling in case the
            // EC bus is busy at launch or under contention
            bool previousQuiet = Hw.EcLockQuiet;
            Hw.EcLockQuiet = true;
            try {
                Update();
            } finally {
                Hw.EcLockQuiet = previousQuiet;
            }

            // Report success
            return true;

        }

        // Starts a fan program given its name
        public bool Run(string name, bool isAlternate = false) {

            // Note: no need to terminate
            // the previous program first, if any

            // Try to set up the new program
            // bail out if not succesful
            if(!Setup(name))
                return false;

            // Set the alternate flag
            this.IsAlternate = isAlternate;

            // Set the state flag
            this.IsEnabled = true;

            // Ensure initial BIOS mode / GPU power apply runs before EC manual levels
            this.NeedsInitialModeApply = true;

            // Save the last fan mode
            this.LastFanMode = Platform.Fans.GetMode();

            // Save the last GPU power state
            this.LastGpuPowerData = Platform.System.GetGpuPower();

            // Update the program under quiet EC lock handling in case the
            // EC bus is busy at launch or under contention
            bool previousQuiet = Hw.EcLockQuiet;
            Hw.EcLockQuiet = true;
            try {
                Update();
            } finally {
                Hw.EcLockQuiet = previousQuiet;
            }

            // Report success
            return true;

        }

        // Suspend the running fan program
        public bool Suspend() {

            // Fail if no program active
            // or if already suspended
            if(!this.IsEnabled || this.IsSuspended)
                return false;

            // Set the state flag
            this.IsSuspended = true;

            // Reset fan speed
            SetFanLevel(new byte[] { Byte.MaxValue, Byte.MaxValue } );

            // Disable manual fan mode
            if(Config.FanLevelNeedManual)
                Platform.Fans.SetManual(false);

            // Restore the previous fan mode
            UpdateFanMode(true, this.LastFanMode);

            // Restore the previous GPU power settings
            UpdateGpuPower(true, this.LastGpuPowerData);

            // Report success
            return true;

        }

        // Terminates the running fan program, if any is running
        public bool Terminate() {

            // Fail if no program active
            if(!this.IsEnabled)
                return false;

            // Reset fan speed
            SetFanLevel(new byte[] { Byte.MaxValue, Byte.MaxValue } );

            // Disable manual fan mode
            if(Config.FanLevelNeedManual)
                Platform.Fans.SetManual(false);

            // Restore the previous fan mode
            UpdateFanMode(true, this.LastFanMode);

            // Restore the previous GPU power settings
            UpdateGpuPower(true, this.LastGpuPowerData);

            // Set the state flags
            this.IsAlternate = false;
            this.IsEnabled = false;
            this.IsSuspended = false;

            // Reset data
            Reset();

            // Update the status
            Status(Severity.Notice, Config.Locale.Get(Config.L_PROG + "End"));

            // Report success
            return true;

        }

        // Updates the fan program, if any is running
        public bool Update() {

            // Fail if no program active
            // or program is suspended
            if(!this.IsEnabled || this.IsSuspended)
                return false;

            // Read individual CPU and GPU temperatures.
            // GetCpuTemperature updates all sensors once; GetGpuTemperature
            // re-reads the cached values without a second hardware pass.
            byte cpuTemp = Platform.GetCpuTemperature(true);
            byte gpuTemp = Platform.GetGpuTemperature(false);

            // Zero-temperature glitch guard: if both sensors read 0 after valid temps were
            // already seen in this program run, hold the last target fan levels and keep
            // manual/countdown alive instead of commanding the 0 C idle row (0% fans).
            if(FanSafety.ShouldHoldOnZeroTemp(cpuTemp, gpuTemp, this.HasValidTemp, this.LastTargetLevels)) {
                byte[] held = this.LastTargetLevels;
                FanDropTracker.Instance.RecordZeroTempHold(this.Name, held[0], held[1]);
                Status(Severity.Notice,
                    "Glitch guard: holding fans at "
                    + Conv.GetString(held[0], 2, 10) + ", " + Conv.GetString(held[1], 2, 10)
                    + " (transient 0" + Config.Locale.Get(Config.L_UNIT + "Temperature") + " read)");
                if(Config.FanLevelUseEc) {
                    Action holdEc = () => ApplyEcFanState(held, true);
                    if(!Hw.EcExecBatch(holdEc))
                        holdEc();
                } else {
                    SetFanLevel(held);
                    UpdateCountdown(true);
                }
                return true;
            }

            if(cpuTemp > 0 || gpuTemp > 0)
                this.HasValidTemp = true;

            // GPU-temperature fallback for boards without a real GPU temp sensor.
            // The two cases we need to distinguish when gpuTemp == 0:
            //   (a) discrete GPU exists but is currently powered off (issue #66) —
            //       want the GPU fan to stay at the idle row of the curve, NOT
            //       ramp up under CPU load.
            //   (b) board has no usable GPU temp sensor at all (issue #62) — want
            //       the GPU fan to track CPU temp so it never sits idle while
            //       the system actually needs cooling.
            // Platform.HasObservedGpuTemperature() returns true once GPTM has
            // produced a single non-zero reading since startup, which is the
            // honest discriminator: a real sensor latches the flag true on its
            // first valid sample, after which subsequent zero readings are
            // unambiguously the GPU-powered-off case (a) and the fallback stays
            // skipped. Without the flag ever latching, case (b) holds and the
            // fallback fires. This is the corrected version of the v1.4.2 check
            // — the original `HasGpuTemperatureSensor()` matched against the
            // configured sensor list, which the default OmenMon.xml always
            // populated with "GPTM" regardless of hardware (Copilot review #1
            // on the v1.4.2 PR).
            if(gpuTemp == 0 && !this.Platform.HasObservedGpuTemperature()) gpuTemp = cpuTemp;

            // Independent level lookups: each fan reacts to its own
            // component's temperature instead of the global maximum,
            // unless configured to share it (common heat pipes)
            byte sharedTemp = Math.Max(cpuTemp, gpuTemp);
            byte cpuLevel = GetTemperatureLevel(Config.FanProgramSharedTemperature ? sharedTemp : cpuTemp);
            byte gpuLevel = GetTemperatureLevel(Config.FanProgramSharedTemperature ? sharedTemp : gpuTemp);

            // Assemble the fan speed array: CPU fan speed from the CPU-temp
            // level row, GPU fan speed from the GPU-temp level row.
            byte[] cpuFans = GetFanLevel(cpuLevel);
            byte[] gpuFans = GetFanLevel(gpuLevel);
            byte[] rawFans = new byte[] { cpuFans[0], gpuFans[1] };

            // Safe ceiling clamp: guards against percentage-style XML curves (e.g. 100
            // intended as 100%, which would otherwise write 0x64 = 10,000 RPM to EC[0x34/0x35]
            // and trip firmware rate-limiters on boards like 8BAD) while leaving all valid
            // krpm values (0..max(FanLevelMax, 57)) untouched.
            byte[] fans = FanSafety.ClampCurveLevels(rawFans, Config.FanLevelMax);
            if(fans[0] != rawFans[0] || fans[1] != rawFans[1])
                FanDropTracker.Instance.RecordLevelClamp();

            // Keep GetMaxTemperature populated for thermal-panic and tray icon
            // (sensors are already up-to-date, no extra EC reads)
            Platform.GetMaxTemperature(false);

            // Report both temperatures so the user can see independent tracking
            Status(Severity.Notice,
                Config.Locale.Get(Config.L_PROG + "T") + " "
                + "CPU " + Conv.GetString(cpuTemp, 2, 10) + Config.Locale.Get(Config.L_UNIT + "Temperature")
                + " GPU " + Conv.GetString(gpuTemp, 2, 10) + Config.Locale.Get(Config.L_UNIT + "Temperature") + " "
                + Config.Locale.Get(Config.L_PROG + "Fans") + " "
                + Conv.GetString(fans[0], 2, 10) + ", " + Conv.GetString(fans[1], 2, 10));

            if(Config.FanLevelUseEc) {

                // EC-direct control (e.g. 2023+ HP OMEN 17 8BAD):
                // 1) Apply BIOS thermal mode and GPU power FIRST (and only send BIOS
                //    SetFanMode on initial start/resume or when EC[ModeReg] actually drifted),
                //    because BIOS SetFanMode after EC manual writes kicks the EC back to Auto.
                bool forceInitialMode = this.NeedsInitialModeApply && !Config.FanProgramModeCheckFirst;
                bool modeApplied = UpdateFanMode(forceInitialMode);
                this.NeedsInitialModeApply = false;
                bool gpuApplied = UpdateGpuPower();

                if(modeApplied || gpuApplied)
                    Thread.Sleep(BiosSettleDelayMs);

                // 2) Atomically clear Off latch (if spinning), assert Manual=ON, write levels,
                //    and ALWAYS refresh Countdown under ONE Global\Access_EC mutex hold.
                Action applyEc = () => ApplyEcFanState(fans, true);
                if(!Hw.EcExecBatch(applyEc))
                    applyEc();

            } else {

                // BIOS SetFanLevel(0x2E) mode (legacy boards & 8BAC):
                // Preserve SetLevels -> SetMode ordering, but ALWAYS maintain the EC countdown
                // (removing the old bug where FanProgramModeCheckFirst=false skipped UpdateCountdown).
                SetFanLevel(fans);
                bool modeApplied = UpdateFanMode(!Config.FanProgramModeCheckFirst);
                this.NeedsInitialModeApply = false;
                UpdateGpuPower();
                UpdateCountdown(modeApplied);

            }

            this.LastTargetLevels = new byte[] { fans[0], fans[1] };

            // Report success
            return true;

        }

        // Self-healing fan-drop watchdog: inspects live EC Manual, Countdown, and FanLevel
        // registers under a single Global\Access_EC hold. If firmware/ACPI cleared Manual,
        // clobbered EC fan levels, or let Countdown drop/expire between program ticks,
        // immediately re-asserts manual control + target levels + countdown and logs the event.
        public bool MaintainWatchdog() {
            if(!this.IsEnabled || this.IsSuspended)
                return false;

            byte[] target = this.LastTargetLevels;
            if(target == null || target.Length < 2)
                return false;

            bool useEc = Config.FanLevelUseEc;
            bool needManual = Config.FanLevelNeedManual;
            bool hasManual = false;
            bool manualActive = true;
            bool hasCountdown = false;
            int countdown = -1;
            bool hasLevels = false;
            byte[] actualLevels = null;
            WatchdogDecision decision = new WatchdogDecision(WatchdogAction.None, "");
            bool actedInBatch = false;

            bool batchRan = Hw.EcExecBatch(() => {
                hasCountdown = this.Platform.Fans.TryReadCountdown(out countdown);
                if(needManual)
                    hasManual = this.Platform.Fans.TryReadManual(out manualActive);
                if(useEc)
                    hasLevels = this.Platform.Fans.TryReadEcLevels(out actualLevels);

                byte actualCpu = (hasLevels && actualLevels != null && actualLevels.Length > 0) ? actualLevels[0] : (byte) 0;
                byte actualGpu = (hasLevels && actualLevels != null && actualLevels.Length > 1) ? actualLevels[1] : (byte) 0;

                decision = FanSafety.EvaluateWatchdog(
                    useEc,
                    needManual,
                    hasManual,
                    manualActive,
                    hasCountdown,
                    countdown,
                    Config.FanCountdownExtendThreshold,
                    hasLevels,
                    actualCpu,
                    actualGpu,
                    target);

                if(decision.Action == WatchdogAction.ExtendCountdownOnly) {
                    this.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
                    FanDropTracker.Instance.RecordCountdownExtension();
                    actedInBatch = true;
                } else if(decision.Action == WatchdogAction.RecoverFull && useEc) {
                    ApplyEcFanState(target, true);
                    FanDropTracker.Instance.RecordRecovery(
                        this.Name,
                        decision.Reason,
                        hasCountdown ? countdown : -1,
                        hasManual ? manualActive : true,
                        target[0],
                        target[1]);
                    actedInBatch = true;
                }
            });

            if(!batchRan)
                return false;

            // In BIOS-level mode, execute WMI BIOS recovery OUTSIDE Hw.EcExecBatch
            // so Global\Access_EC is never held across an ACPI/WMI call.
            if(decision.Action == WatchdogAction.RecoverFull && !useEc) {
                SetFanLevel(target);
                this.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
                FanDropTracker.Instance.RecordRecovery(
                    this.Name,
                    decision.Reason,
                    hasCountdown ? countdown : -1,
                    hasManual ? manualActive : true,
                    target[0],
                    target[1]);
                return true;
            }

            return actedInBatch;
        }
#endregion

#region Private Methods
        // Obtains the fan levels for the given temperature level
        private byte[] GetFanLevel(byte level) {

            // Retrieve the value from the configuration data
            return Config.FanProgram[this.Name].Level[level];

        }

        // Obtains the program level for the given temperature
        private byte GetTemperatureLevel(byte temperature) {
            int value;

            // Binary-search the level list
            // If the result is non-negative, an index was found
            if((value = Levels.BinarySearch(temperature)) >= 0)

                // Return the item at the index directly
                return this.Levels[value];

            // The result is a bitwise complement of the next larger item index,
            // or the index of the last element of the list if no larger item exists
            else {

                // Return the item at the binary complement index less one,
                // clamped to a minimum of 0 to avoid OutOfBoundsException if the
                // temperature is lower than the lowest defined threshold in the curve.
                int index = ~value - 1;
                return this.Levels[index < 0 ? 0 : index];

            }

        }

        // Resets the state data when terminating a program
        private void Reset() {

            // Clear the GPU power data
            this.GpuPowerData = default(BiosData.GpuPowerData);

            // Clear the last fan mode
            this.LastFanMode = BiosData.FanMode.Default;

            // Note: do not clear the last program name since leaving it
            // is harmless, and also can be used to show a more meaningful
            // status message using GetName() even after the program ended

            // Clear the level keys
            this.Levels = new List<byte>();

            // Clear anti-drop tracking state
            this.LastTargetLevels = null;
            this.HasValidTemp = false;
            this.NeedsInitialModeApply = false;

        }

        // Applies EC fan levels, manual latch, off-latch clear, and countdown refresh.
        // Caller should invoke this inside Hw.EcExecBatch so all writes happen atomically
        // under a single Global\Access_EC mutex hold.
        private void ApplyEcFanState(byte[] level, bool forceCountdown) {
            if(level[0] > 0 || level[1] > 0) {
                try {
                    if(this.Platform.Fans.GetOff())
                        this.Platform.Fans.SetOff(false);
                } catch { }
            }

            if(Config.FanLevelNeedManual)
                this.Platform.Fans.SetManual(true);

            for(int i = 0; i < level.Length && i < this.Platform.Fans.Fan.Length; i++)
                this.Platform.Fans.Fan[i].SetLevel(level[i]);

            if(forceCountdown)
                this.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
            else
                UpdateCountdown(false);
        }

        // Set the fan levels to the given parameter
        private void SetFanLevel(byte[] level) {

            // Clear a stale fan-off latch before writing levels. On some boards
            // (e.g. 8D07 — issue #39) the GPU fan stays parked because a prior
            // SetOff(true) is still in effect; SetLevels would then succeed for
            // the CPU fan but silently no-op for the GPU. Only clear when the
            // latch is actually set so we don't trample on intentional state
            // managed by the user / GUI in between program ticks.
            // Deliberately do NOT clear the "Max Fan" latch here — that is the
            // safety override used by Thermal Panic, and clearing it on every
            // tick would defeat it (GuiOp.CheckThermalPanic asserts max only on
            // the transition into panic, not on every refresh).
            try {
                if(this.Platform.Fans.GetOff())
                    this.Platform.Fans.SetOff(false);
            } catch { }

            // Set the fan levels
            this.Platform.Fans.SetLevels(level);

            // Note: this does not currently handle the case when both fans are being set to 0
            // since this is not allowed by the hardware through this call, and would depend
            // on calling Fans.SetOff(true) instead; not implemented due to possible long-term
            // implications of the fans being switched off for extended periods of time

        }

        // Sets up a new fan program to be run
        private bool Setup(string name) {

            // Bail out if referring to a non-existent program
            if(!Config.FanProgram.ContainsKey(name))
                return false;

            // Set up the program name
            this.Name = name;

            // Set up the level keys
            this.Levels = new List<byte>(Config.FanProgram[this.Name].Level.Keys);

            // Set up the target GPU power data
            this.GpuPowerData = new BiosData.GpuPowerData(Config.FanProgram[this.Name].GpuPower);

            // Reset per-program anti-drop state
            this.LastTargetLevels = null;
            this.HasValidTemp = false;

            // Report success
            return true;

        }

        // Reports fan program status
        private void Status(Severity severity, string message) {

            // Report status via the callback method
            Callback(severity, message);

        }

        // Updates the fan manual mode countdown, optionally only if necessary
        public void UpdateCountdown(bool forceUpdate = false, bool skipZero = false) {
            if(forceUpdate) {
                this.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
                return;
            }

            Action checkAndExtend = () => {
                int countdown;
                if(!this.Platform.Fans.TryReadCountdown(out countdown))
                    return;

                // Optionally, do not update if no countdown
                if(skipZero && countdown == 0)
                    return;

                // Skip if there still is enough time to do it
                // during the next update, unless forced not to
                if(countdown < (Config.UpdateProgramInterval + Config.FanCountdownExtendThreshold))
                    this.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
            };

            if(!Hw.EcExecBatch(checkAndExtend))
                checkAndExtend();
        }

        // Updates the fan mode, optionally only if different than the desired target state.
        // Returns true if BIOS SetFanMode was actually invoked.
        private bool UpdateFanMode(
            bool forceUpdate = false,
            BiosData.FanMode? mode = null) {

            // Set the default mode if empty
            if(mode == null)
                mode = Config.FanProgram[this.Name].FanMode;

            if(forceUpdate) {
                this.Platform.Fans.SetMode((BiosData.FanMode) mode);
                return true;
            }

            // Only invoke BIOS SetFanMode when we got an authentic live EC reading
            // that actually differs from the target mode (never reset on EC timeout).
            BiosData.FanMode currentMode;
            if(this.Platform.Fans.TryReadMode(out currentMode) && currentMode != mode) {
                this.Platform.Fans.SetMode((BiosData.FanMode) mode);
                return true;
            }

            return false;

        }

        // Updates the GPU power, optionally only if different than the desired target state.
        // Returns true if BIOS SetGpuPower was actually invoked.
        private bool UpdateGpuPower(
            bool forceUpdate = false,
            BiosData.GpuPowerData? power = null) {

            // Set the default GPU power data if empty
            if(power == null)
                power = this.GpuPowerData;

            // Skip if the settings are the same already, unless forced not to
            if(forceUpdate
                || this.Platform.System.GetGpuCustomTgp() != this.GpuPowerData.CustomTgp
                || this.Platform.System.GetGpuPpab() != this.GpuPowerData.Ppab) {

                // Set the GPU power
                this.Platform.System.SetGpuPower((BiosData.GpuPowerData) power);
                return true;

            }

            return false;

        }

#endregion
    }

}
