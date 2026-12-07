  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2024 Piotr Szczepański * License: GPL3
     //  https://omenmon.github.io/
// OmenMon-Reborn additions © 2026 seakyy

using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
using OmenMon.Hardware.Bios;
using OmenMon.Hardware.Ec;
using OmenMon.Hardware.Gpu;
using OmenMon.Hardware.Platform;
using OmenMon.Library;

namespace OmenMon.AppGui {

#region Snapshot
    // Immutable snapshot of every sensor/state value the GUI renders, produced by the
    // background monitor thread (GuiMonitor) and consumed lock-free by the WinForms UI
    // thread. The whole point of v1.4.6 (#98): the UI thread NEVER touches the EC/BIOS
    // during passive monitoring — it only reads the most recently published snapshot,
    // so the message pump can never stall behind a 200 ms EC mutex wait or a Thread.Sleep
    // backoff. Reference assignment is atomic, so publication is a single volatile write
    // and readers always observe a fully-built, internally consistent object.
    public sealed class MonitorSnapshot {

        // Fan readings (indexed by PlatformData.FanCount: 0 = CPU, 1 = GPU)
        public readonly int[] FanSpeed;
        public readonly int[] FanLevel;
        public readonly int[] FanRate;
        public int Countdown;
        public BiosData.FanMode Mode;
        public bool Max;
        public bool Off;

        // Temperatures (indexed like Platform.Temperature)
        public int[] TempValue;
        public PlatformData.ValueTrend[] TempTrend;
        public int MaxTemp;
        public int CpuTemp;  // CPUT (or BIOS fallback) — for the tray tooltip
        public int GpuTemp;  // GPTM — for the tray tooltip

        // System information (only sampled when HasFanSys, i.e. the form is open)
        public string Manufacturer = "";
        public string Product = "";
        public string Version = "";
        public string BornDate = "";
        public byte CpuPl4;
        public bool IsFullPower;
        public BiosData.AdapterStatus AdapterStatus;
        public BiosData.GpuMode GpuMode;
        public BiosData.GpuDState GpuDState;
        public BiosData.GpuCustomTgp GpuCustomTgp;
        public BiosData.GpuPpab GpuPpab;
        public BiosData.GpuPowerData GpuPower;
        public BiosData.Throttling Throttling;

        // Live NVIDIA telemetry + active OC state (sampled on full passes)
        public GpuTelemetry GpuTelemetry;

        // Live EC hardware telemetry & Windows battery/OS load telemetry
        public int EcCpuPl1, EcCpuPl2, EcCpuPl4;
        public int EcEnforcedPl1, EcEnforcedPl2, EcEnforcedPl4;
        public int EcBatDesignMah, EcBatFullMah, EcBatRemMah, EcBatVoltageMv, EcBatCurrentMa;
        public byte EcClow, EcCmax;
        public int EcBatteryPct;
        public byte EcThermalFlags;
        public bool EcHidDisabled;
        public byte EcPerfModeRaw;
        public int BiosTempC;
        public int OsCpuLoadPct;
        public double OsRamUsedGb, OsRamTotalGb;
        public BatteryPowerReading BatteryPower;

        // Fan-program / thermal-panic / power state
        public bool ProgramEnabled;
        public bool ProgramAlternate;
        public string ProgramName = "";
        public bool IsThermalPanic;
        public bool IsFullPowerConfirmed;

        // True when the heavy fan + system fields above hold real data — either sampled
        // this pass (full sample: form open or an explicit RequestSample, e.g. the tray
        // menu opening) or carried forward from the last full sample. Light passes skip
        // those reads to keep the EC/BIOS footprint identical to the legacy "only read
        // what's shown" behaviour (the spurious-read avoidance that keeps OmenMon from
        // fighting HP firmware power management), but still republish the previous
        // values so consumers like the tray menus always see the best known state.
        public bool HasFanSys;

        public MonitorSnapshot() {
            this.FanSpeed = new int[PlatformData.FanCount];
            this.FanLevel = new int[PlatformData.FanCount];
            this.FanRate  = new int[PlatformData.FanCount];
        }

    }
#endregion

#region UI message queue
    // A piece of UI work the monitor thread wants performed, drained and executed on the
    // WinForms UI thread by GuiTray's timer tick. The monitor must never touch a WinForms
    // control (NotifyIcon, the main form) directly — doing so off-thread throws
    // InvalidOperationException. This mirrors the existing "raise a signal, let the UI
    // tick act on it" pattern already used for PowerModeChanged (GuiTray.PendingPowerEventSignal).
    public sealed class MonitorUiMessage {
        public enum MessageKind { Balloon, ProgramStatus }
        public MessageKind Kind;
        public string Text;
        public string Title;
        public ToolTipIcon Icon;
        public FanProgram.Severity Severity;
    }
#endregion

    // Owns ALL periodic hardware access for the GUI: sensor sampling, the fan-program
    // tick, the thermal-panic safety net, constant-speed countdown maintenance and the
    // BIOS heartbeat. Runs on a dedicated background thread so none of this can block the
    // UI thread. Every control sequence (here and in user-initiated UI handlers) is
    // serialised by GuiOp.HardwareLock so the multi-step fan/thermal/EC-write sequences
    // never interleave across threads; raw EC port I/O stays serialised by the existing
    // cross-process Global\Access_EC mutex.
    public sealed class GuiMonitor {

#region Data
        private readonly GuiTray Context;

        private Thread Worker;
        private readonly AutoResetEvent Wake = new AutoResetEvent(false);
        private volatile bool Running;
        private volatile bool Paused;

        // Held by the monitor thread for the duration of every Pass(). Pause() takes it
        // once (empty-bodied) after setting the flag, so by the time Pause() returns any
        // in-flight pass — including its fan-program and thermal-panic writes — has fully
        // unwound and the caller (the Auto-Calibration wizard) owns the hardware alone.
        private readonly object PassGate = new object();

        // Set (off-thread, by the UI AC-flicker machine) to ask the monitor to run
        // Op.PowerChange() under the lock on its next pass, so the fan-program switch and
        // its EC/BIOS traffic never run on the UI thread.
        private volatile bool PowerApplyPending;

        // Set (off-thread, by the UI when the tray menu opens) to make the next pass
        // take one full sample regardless of the form-visibility gate, so the menu
        // sections render fresh fan/GPU state without any hardware I/O on the UI thread.
        private volatile bool FullSamplePending;

        // Published snapshot — single volatile reference, atomic swap.
        private volatile MonitorSnapshot CurrentSnapshot;
        public MonitorSnapshot Current { get { return this.CurrentSnapshot; } }

        // UI-message hand-off (monitor → UI thread)
        private readonly object QueueLock = new object();
        private readonly Queue<MonitorUiMessage> Queue = new Queue<MonitorUiMessage>();

        // Scheduling counters — only ever touched on the monitor thread
        private int MonitorTick;
        private int IconTick;
        private int ProgramTick;
        private int WatchdogTick;
        private int HeartbeatAccumMs;
        private int PowerMgrTick = 5;
        private BatteryPowerReading LastBatteryPower;

        // Prime cadence (7 s, coprime with 29/30/37/59 s intervals) for lightweight
        // EC manual/level/countdown watchdog checks while a fan program or constant speed runs.
        private const int WatchdogIntervalSeconds = 7;
#endregion

#region Construction & lifecycle
        public GuiMonitor(GuiTray context) {
            this.Context = context;
        }

        // Starts the background monitor thread
        public void Start() {
            if(this.Worker != null)
                return;
            // Prime the schedule counters to their thresholds so the very first pass
            // samples immediately — the tray tooltip and dynamic icon then show live
            // values within one timer interval of startup instead of one full update
            // interval later (matching the legacy synchronous first Update()).
            this.MonitorTick = Config.UpdateMonitorInterval;
            this.IconTick = Config.UpdateIconInterval;
            this.ProgramTick = Config.UpdateProgramInterval;
            this.WatchdogTick = 0;
            if(Config.FanDataPipeServer)
                try { FanDataPipeServer.Instance.Start(); } catch { }
            if(Config.ControlPipeEnabled)
                try { ControlPipeServer.Instance.Start(cmd => Context.Op.HandleControlCommand(cmd)); } catch { }
            this.Running = true;
            this.Worker = new Thread(Loop) {
                IsBackground = true,
                Name = "OmenMonMonitor"
            };
            this.Worker.Start();
        }

        // Stops the monitor thread and waits briefly for it to unwind
        public void Stop() {
            this.Running = false;
            this.Wake.Set();
            try {
                if(this.Worker != null)
                    this.Worker.Join(2000);
            } catch { }
            this.Worker = null;
            try { ControlPipeServer.Instance.Stop(); } catch { }
            try { FanDataPipeServer.Instance.Stop(); } catch { }
        }

        // Suspends periodic sampling and control. Used by the Auto-Calibration wizard so
        // its RPM measurements and fan-control writes are not perturbed by a concurrent
        // monitor pass. Blocks until any in-flight pass has unwound (PassGate barrier),
        // so after this returns the monitor is guaranteed quiescent — only the BIOS
        // keep-alive heartbeat continues, which is WMI-only and does not touch the EC.
        public void Pause() {
            this.Paused = true;
            lock(this.PassGate) { }
        }
        public void Resume() {
            this.Paused = false;
            this.Wake.Set();
        }

        // Asks the monitor to apply a debounced AC power-state change on its next pass
        // (off the UI thread). Called by the GuiTray AC-flicker state machine.
        public void RequestPowerApply() {
            this.PowerApplyPending = true;
            this.Wake.Set();
        }

        // Asks the monitor for one immediate full sample (off the UI thread). Called
        // when the tray menu opens: by the time the user reaches a submenu, the
        // published snapshot reflects current hardware, and the menu render itself
        // never blocks on the EC mutex (issue #98).
        public void RequestSample() {
            this.FullSamplePending = true;
            this.Wake.Set();
        }

        // Wakes up the monitor thread immediately (e.g. following system resume or power change)
        public void WakeUp() {
            this.Wake.Set();
        }

        // Delays the next fan-program tick by a full UpdateProgramInterval. Called from
        // the UI thread right after a user manually starts a program, which has already
        // applied the curve — the periodic re-application can wait a whole interval
        // (mirrors the legacy UpdateProgramTick reset). The unsynchronised write can at
        // worst lose one concurrent increment, shifting the next tick by one timer beat.
        public void ResetProgramTick() {
            this.ProgramTick = 0;
        }
#endregion

#region UI message hand-off
        // Enqueued by the monitor thread; drained by the UI thread.
        public void EnqueueBalloon(string text, string title = null, ToolTipIcon icon = ToolTipIcon.None) {
            lock(this.QueueLock)
                this.Queue.Enqueue(new MonitorUiMessage {
                    Kind = MonitorUiMessage.MessageKind.Balloon,
                    Text = text, Title = title, Icon = icon });
        }

        public void EnqueueProgramStatus(FanProgram.Severity severity, string message) {
            lock(this.QueueLock)
                this.Queue.Enqueue(new MonitorUiMessage {
                    Kind = MonitorUiMessage.MessageKind.ProgramStatus,
                    Severity = severity, Text = message });
        }

        // Drains pending UI messages — MUST run on the UI thread (GuiTray timer tick).
        public void DrainUiMessages() {
            while(true) {
                MonitorUiMessage msg;
                lock(this.QueueLock) {
                    if(this.Queue.Count == 0)
                        return;
                    msg = this.Queue.Dequeue();
                }
                try {
                    Context.HandleMonitorUiMessage(msg);
                } catch { }
            }
        }
#endregion

#region Sampling
        // Returns true when Fan.GetSpeed() for this fan index routes through WMI BIOS
        // (AutoCal BiosLevelMirror) instead of reading the EC directly.
        private static bool FanSpeedUsesBios(int fanIndex) {
            byte reg = 0;
            OmenMon.Hardware.Ec.EcDiffScanner.Mode mode = default(OmenMon.Hardware.Ec.EcDiffScanner.Mode);
            int mul = 0;
            bool have = fanIndex == 0
                ? AutoCal.TryGetCpu(out reg, out mode, out mul)
                : fanIndex == 1
                    ? AutoCal.TryGetGpu(out reg, out mode, out mul)
                    : false;
            return have && mode == OmenMon.Hardware.Ec.EcDiffScanner.Mode.BiosLevelMirror;
        }

        // Builds a fresh snapshot. MUST be called while holding Op.HardwareLock so the
        // multi-step reads cannot interleave with a concurrent control sequence. When
        // full == false (form hidden) only the values the tray icon/tooltip need are read.
        // tempsFresh == true skips the sensor sweep because the caller just refreshed it
        // (the fan-program tick reads all sensors via GetCpuTemperature(true)).
        private MonitorSnapshot Sample(bool full, bool tempsFresh = false) {

            Platform plat = Context.Op.Platform;
            GuiOp op = Context.Op;
            MonitorSnapshot s = new MonitorSnapshot();

            // Temperatures — UpdateTemperature batches EC sensors under one EC mutex hold
            // and runs WMI BIOS sensors outside the EC mutex.
            if(!tempsFresh)
                plat.UpdateTemperature();
            int n = plat.Temperature.Length;
            s.TempValue = new int[n];
            s.TempTrend = new PlatformData.ValueTrend[n];
            int cpu = 0, gpu = 0, bios = 0;
            for(int i = 0; i < n; i++) {
                string name = plat.Temperature[i].GetName();
                int val = plat.Temperature[i].GetValue();
                s.TempValue[i] = val;
                s.TempTrend[i] = plat.Temperature[i].GetValueTrend();
                if(name == "CPUT" && val > 0) cpu = val;
                else if(name == "GPTM" && val > 0) gpu = val;
                else if(name == "BIOS" && val > 0) bios = val;
            }
            // CPU temperature is the higher of EC CPUT and the WMI BIOS sensor — same
            // policy as Platform.GetCpuTemperature(). Covers both failure shapes: CPUT
            // reading 0xFF→0 (8C9C, 8BBE, …) and CPUT stuck on a constant non-zero
            // byte of firmware string data (8D87 reads a permanent 52 — issue #97).
            if(bios > cpu) cpu = bios;
            s.CpuTemp = cpu;
            s.GpuTemp = gpu;
            s.MaxTemp = plat.GetMaxTemperature(false); // temps already refreshed above

            bool pipeClientConnected = Config.FanDataPipeServer && FanDataPipeServer.Instance.HasConnectedClient;
            bool sampleSpeeds = full || pipeClientConnected;
            bool[] speedViaBios = new bool[PlatformData.FanCount];
            if(sampleSpeeds) {
                for(int i = 0; i < PlatformData.FanCount; i++)
                    speedViaBios[i] = FanSpeedUsesBios(i);
            }

            // Batch all EC-only fan reads (Mode, plus Speed/Rate/Countdown/Off on full passes)
            // under a SINGLE Global\Access_EC mutex hold instead of 7-8 separate acquisitions.
            // Any BIOS-backed calls (GetLevel, GetMax, BiosLevelMirror speeds, System.*) stay
            // strictly outside Hw.EcExecBatch so the EC lock is never held during WMI/AML calls.
            Action readEcFans = () => {
                s.Mode = plat.Fans.GetMode();
                if(full) {
                    for(int i = 0; i < PlatformData.FanCount; i++) {
                        if(!speedViaBios[i])
                            s.FanSpeed[i] = plat.Fans.Fan[i].GetSpeed();
                        s.FanRate[i] = plat.Fans.Fan[i].GetRate();
                    }
                    s.Countdown = plat.Fans.GetCountdown();
                    s.Off = plat.Fans.GetOff();
                    if(Hw.Ec != null && Hw.Ec.IsInitialized) {
                        byte ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.ECL1, out ecB)
                            && ecB >= BiosCpuPowerLimits.Pl1Min && ecB <= BiosCpuPowerLimits.Pl1Max)
                            s.EcCpuPl1 = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.ECL2, out ecB)
                            && ecB >= BiosCpuPowerLimits.Pl2Min && ecB <= BiosCpuPowerLimits.Pl2Max)
                            s.EcCpuPl2 = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.ECL4, out ecB)
                            && ecB >= BiosCpuPowerLimits.Pl4Min && ecB <= BiosCpuPowerLimits.Pl4Max)
                            s.EcCpuPl4 = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.EL1R, out ecB)
                            && ecB >= BiosCpuPowerLimits.Pl1Min && ecB <= BiosCpuPowerLimits.Pl1Max)
                            s.EcEnforcedPl1 = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.EL2R, out ecB)
                            && ecB >= BiosCpuPowerLimits.Pl2Min && ecB <= BiosCpuPowerLimits.Pl2Max)
                            s.EcEnforcedPl2 = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.EL4R, out ecB)
                            && ecB >= BiosCpuPowerLimits.Pl4Min && ecB <= BiosCpuPowerLimits.Pl4Max)
                            s.EcEnforcedPl4 = ecB;
                        ushort u16;
                        if(TryReadEcU16Le((byte) EmbeddedControllerData.Register.BADC, (byte) EmbeddedControllerData.Register.BADD, out u16)
                            && u16 >= 500 && u16 <= 20000)
                            s.EcBatDesignMah = u16;
                        // BFCD in EcData.cs upstream aliases 0x72 by typo; real high byte is 0x73.
                        if(TryReadEcU16Le(0x72, 0x73, out u16) && u16 >= 500 && u16 <= 20000)
                            s.EcBatFullMah = u16;
                        if(TryReadEcU16Le((byte) EmbeddedControllerData.Register.MBRM, (byte) EmbeddedControllerData.Register.MBRN, out u16)
                            && u16 <= 20000)
                            s.EcBatRemMah = u16;
                        if(TryReadEcU16Le((byte) EmbeddedControllerData.Register.MBCV, (byte) EmbeddedControllerData.Register.MBCW, out u16)
                            && u16 >= 5000 && u16 <= 25000)
                            s.EcBatVoltageMv = u16;
                        if(TryReadEcU16Le((byte) EmbeddedControllerData.Register.MCUR, (byte) EmbeddedControllerData.Register.MCUS, out u16))
                            s.EcBatCurrentMa = unchecked((short) u16);
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.CLOW, out ecB))
                            s.EcClow = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.CMAX, out ecB))
                            s.EcCmax = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.XHID, out ecB))
                            s.EcHidDisabled = (ecB != 0);
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.HPCM, out ecB))
                            s.EcPerfModeRaw = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.XBCH, out ecB) && ecB <= 100)
                            s.EcBatteryPct = ecB;
                        if(Hw.Ec.TryReadByte((byte) EmbeddedControllerData.Register.FTHM, out ecB))
                            s.EcThermalFlags = ecB;
                    }
                } else if(pipeClientConnected) {
                    for(int i = 0; i < PlatformData.FanCount; i++) {
                        if(!speedViaBios[i])
                            s.FanSpeed[i] = plat.Fans.Fan[i].GetSpeed();
                    }
                }
            };
            if(!Hw.EcExecBatch(readEcFans))
                readEcFans();

            // Cheap state (no EC except the BIOS-on-battery branch of IsFullPowerConfirmed)
            s.ProgramEnabled   = op.Program.IsEnabled;
            s.ProgramAlternate = op.Program.IsAlternate;
            s.ProgramName      = op.Program.GetName();
            s.IsThermalPanic   = op.IsThermalPanic;
            s.IsFullPower      = plat.System.IsFullPower();
            s.IsFullPowerConfirmed = plat.System.IsFullPowerConfirmed();

            if(full) {
                for(int i = 0; i < PlatformData.FanCount; i++) {
                    if(speedViaBios[i])
                        s.FanSpeed[i] = plat.Fans.Fan[i].GetSpeed();
                    s.FanLevel[i] = plat.Fans.Fan[i].GetLevel();
                }
                FanDataPipeServer.Instance.Publish(s.FanSpeed[0], s.FanSpeed[1]);
                s.Max = plat.Fans.GetMax();

                ISettings sys = plat.System;
                s.Manufacturer = sys.GetManufacturer();
                s.Product      = sys.GetProduct();
                s.Version      = sys.GetVersion();
                s.BornDate     = sys.GetBornDate();
                s.CpuPl4       = sys.GetDefaultCpuPowerLimit4();
                // Adapter status is only rendered while on AC — keep the read footprint
                // identical to UpdateSys (one BIOS call, and only on full power).
                s.AdapterStatus = s.IsFullPower ? sys.GetAdapterStatus() : default(BiosData.AdapterStatus);
                s.GpuMode      = sys.GetGpuMode(true);
                s.GpuDState    = sys.GetGpuDState(true);   // forces one fresh GpuPower read…
                s.GpuCustomTgp = sys.GetGpuCustomTgp();    // …reused by these two
                s.GpuPpab      = sys.GetGpuPpab();
                s.GpuPower     = sys.GetGpuPower();        // …and cached for the GPU menu
                s.Throttling   = sys.GetThrottling();
                try {
                    if(Hw.Bios != null && Hw.Bios.IsInitialized)
                        s.BiosTempC = Hw.Bios.GetTemperature();
                } catch { }
                s.GpuTelemetry = NvApiOc.IsAvailable ? NvApiOc.GetTelemetry() : default(GpuTelemetry);
                try { Os.ReadSystemLoad(out s.OsCpuLoadPct, out s.OsRamUsedGb, out s.OsRamTotalGb); } catch { }
                s.BatteryPower = this.LastBatteryPower;
                s.HasFanSys = true;

            } else {

                if(pipeClientConnected) {
                    for(int i = 0; i < PlatformData.FanCount; i++) {
                        if(speedViaBios[i])
                            s.FanSpeed[i] = plat.Fans.Fan[i].GetSpeed();
                    }
                    FanDataPipeServer.Instance.Publish(s.FanSpeed[0], s.FanSpeed[1]);
                }

                // Light pass: no fan/system reads, but republish the previous full
                // sample's values so the tray menus (which render Max/Off/GpuMode
                // between full passes) keep seeing the best known state instead of
                // zeroed defaults.
                MonitorSnapshot prev = this.CurrentSnapshot;
                if(prev != null && prev.HasFanSys) {
                    for(int i = 0; i < PlatformData.FanCount; i++) {
                        if(!pipeClientConnected)
                            s.FanSpeed[i] = prev.FanSpeed[i];
                        s.FanLevel[i] = prev.FanLevel[i];
                        s.FanRate[i]  = prev.FanRate[i];
                    }
                    s.Countdown     = prev.Countdown;
                    s.Max           = prev.Max;
                    s.Off           = prev.Off;
                    s.Manufacturer  = prev.Manufacturer;
                    s.Product       = prev.Product;
                    s.Version       = prev.Version;
                    s.BornDate      = prev.BornDate;
                    s.CpuPl4        = prev.CpuPl4;
                    s.AdapterStatus = prev.AdapterStatus;
                    s.GpuMode       = prev.GpuMode;
                    s.GpuDState     = prev.GpuDState;
                    s.GpuCustomTgp  = prev.GpuCustomTgp;
                    s.GpuPpab       = prev.GpuPpab;
                    s.GpuPower      = prev.GpuPower;
                    s.Throttling    = prev.Throttling;
                    s.GpuTelemetry  = prev.GpuTelemetry;
                    s.EcCpuPl1      = prev.EcCpuPl1;
                    s.EcCpuPl2      = prev.EcCpuPl2;
                    s.EcCpuPl4      = prev.EcCpuPl4;
                    s.EcEnforcedPl1 = prev.EcEnforcedPl1;
                    s.EcEnforcedPl2 = prev.EcEnforcedPl2;
                    s.EcEnforcedPl4 = prev.EcEnforcedPl4;
                    s.EcBatDesignMah = prev.EcBatDesignMah;
                    s.EcBatFullMah   = prev.EcBatFullMah;
                    s.EcBatRemMah    = prev.EcBatRemMah;
                    s.EcBatVoltageMv = prev.EcBatVoltageMv;
                    s.EcBatCurrentMa = prev.EcBatCurrentMa;
                    s.EcClow         = prev.EcClow;
                    s.EcCmax         = prev.EcCmax;
                    s.EcBatteryPct  = prev.EcBatteryPct;
                    s.EcThermalFlags = prev.EcThermalFlags;
                    s.EcHidDisabled = prev.EcHidDisabled;
                    s.EcPerfModeRaw = prev.EcPerfModeRaw;
                    s.BiosTempC     = prev.BiosTempC;
                    s.OsCpuLoadPct  = prev.OsCpuLoadPct;
                    s.OsRamUsedGb   = prev.OsRamUsedGb;
                    s.OsRamTotalGb  = prev.OsRamTotalGb;
                    s.BatteryPower  = this.LastBatteryPower.Available ? this.LastBatteryPower : prev.BatteryPower;
                    s.HasFanSys = true;
                }

            }

            return s;
        }

        private static bool TryReadEcU16Le(byte loReg, byte hiReg, out ushort value) {
            value = 0;
            byte lo, hi;
            if(!Hw.Ec.TryReadByte(loReg, out lo) || !Hw.Ec.TryReadByte(hiReg, out hi))
                return false;
            value = (ushort) (lo | (hi << 8));
            return true;
        }

        // Synchronous sample + publish, for the UI thread to call when it needs the
        // display to reflect hardware *now* (form opening, immediately after a user
        // action). Runs the read pass on the calling thread — acceptable because it is
        // user-initiated and bounded, unlike the per-tick passive polling this class
        // removes from the UI thread. Re-entrant against Op.HardwareLock.
        public MonitorSnapshot SampleNow(bool full = true) {
            lock(Context.Op.HardwareLock) {
                MonitorSnapshot s = Sample(full);
                this.CurrentSnapshot = s;
                return s;
            }
        }
#endregion

#region Loop
        private void Loop() {

            // Periodic EC traffic on this thread is recoverable by design — a mutex
            // timeout means "skip this tick, keep the last good value", never a modal
            // error box (issue #94: one box per startup / several per calibration, and
            // raised from this thread it would also stall the thermal-panic safety net
            // until dismissed).
            Hw.EcLockQuiet = true;

            while(this.Running) {
                try {
                    // The Paused check sits INSIDE the gate: Pause() sets the flag and
                    // then takes the gate once, so after it returns every subsequent
                    // gate acquisition here observes Paused == true — checking outside
                    // left a window where a pass could still start after Pause()
                    // returned and race the calibration's fan writes.
                    bool ran = false;
                    lock(this.PassGate)
                        if(!this.Paused) {
                            Pass();
                            ran = true;
                        }
                    if(!ran)
                        // Calibration owns the fans/EC while paused, but the BIOS
                        // keep-alive must go on: it is WMI-only, does not touch the EC,
                        // and Performance Control would otherwise lapse during a long
                        // wizard run (the legacy heartbeat timer also kept firing).
                        TickHeartbeat();
                } catch { }
                // Sleep until the next tick, a wake (shutdown / resume / power-apply /
                // immediate-sample request), whichever comes first.
                this.Wake.WaitOne(Config.GuiTimerInterval);
            }
        }

        // One periodic pass. Mirrors the legacy GuiTray.Update() scheduling (the same
        // UpdateProgram/Monitor/Icon intervals and visibility/dynamic-icon/panic gates),
        // but every hardware step now runs here on the background thread under the lock.
        private void Pass() {

            GuiOp op = Context.Op;

            // Apply a debounced AC power-state change the UI machine asked us to handle.
            if(this.PowerApplyPending) {
                this.PowerApplyPending = false;
                lock(op.HardwareLock) {
                    op.PowerChange();
                }
            }

            bool formVisible = Context.FormVisible;
            // Mirror Icon.IsDynamic without touching the (UI-owned) GuiIcon object.
            bool dynamicIcon = Config.GuiDynamicIcon;
            bool panicActive = Config.ThermalPanicEnabled || op.IsThermalPanic;

            // Fan-program tick (or countdown extend) — every UpdateProgramInterval.
            // A program update reads every sensor (GetCpuTemperature(true)), so the
            // sample below can reuse that sweep instead of issuing a second one.
            bool programRefreshedTemps = false;
            bool programUpdatedThisPass = false;
            if(++this.ProgramTick >= Config.UpdateProgramInterval) {
                this.ProgramTick = 0;
                lock(op.HardwareLock) {
                    if(op.Program.IsEnabled) {
                        programRefreshedTemps = op.Program.Update();
                        programUpdatedThisPass = true;
                    } else if(Config.FanCountdownExtendAlways) {
                        op.Program.UpdateCountdown(false, true);
                    }
                }
            }

            // Lightweight fan-drop watchdog & constant-speed maintenance (every 7 s,
            // coprime with 29/30/37/59 s intervals). Skipped on the same pass that just
            // ran a full Program.Update() so we never double-poll the EC.
            if(programUpdatedThisPass) {
                this.WatchdogTick = 0;
            } else if(++this.WatchdogTick >= WatchdogIntervalSeconds) {
                this.WatchdogTick = 0;
                if(op.Program.IsEnabled && !op.Program.IsSuspended && !op.IsThermalPanic) {
                    lock(op.HardwareLock) {
                        op.Program.MaintainWatchdog();
                    }
                } else if(op.ConstantSpeedActive && !op.IsThermalPanic) {
                    lock(op.HardwareLock) {
                        int threshold = Math.Max(
                            Config.UpdateMonitorInterval + Config.FanCountdownExtendThreshold,
                            WatchdogIntervalSeconds + Config.FanCountdownExtendThreshold);
                        bool needBiosModeReset = false;
                        BiosData.FanMode currentMode = (BiosData.FanMode) 0;
                        Hw.EcExecBatch(() => {
                            int countdown;
                            if(!op.Platform.Fans.TryReadCountdown(out countdown))
                                return;
                            if(countdown < threshold) {
                                if(Config.FanLevelUseEc) {
                                    if(Config.FanLevelNeedManual)
                                        op.Platform.Fans.SetManual(true);
                                    op.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
                                } else {
                                    if(op.Platform.Fans.TryReadMode(out currentMode) && (byte) currentMode != 0)
                                        needBiosModeReset = true;
                                    op.Platform.Fans.SetCountdown(Config.FanCountdownExtendInterval);
                                }
                            }
                        });
                        if(needBiosModeReset)
                            op.Platform.Fans.SetMode(currentMode);
                    }
                }
            }

            // Sensor sampling + snapshot publication + thermal-panic safety net.
            bool monitorFire = (++this.MonitorTick >= Config.UpdateMonitorInterval);
            if(monitorFire) this.MonitorTick = 0;
            bool iconFire = (++this.IconTick >= Config.UpdateIconInterval);
            if(iconFire) this.IconTick = 0;

            // A pending menu-open request forces one full sample this pass.
            bool fullRequest = this.FullSamplePending;
            if(fullRequest)
                this.FullSamplePending = false;

            bool sample = fullRequest
                || (monitorFire && formVisible)
                || (iconFire && (dynamicIcon || panicActive));
            if(sample) {
                lock(op.HardwareLock) {
                    MonitorSnapshot s = Sample(formVisible || fullRequest, programRefreshedTemps);
                    // Overtemperature protection runs on a fresh, hardware-verified reading
                    // whenever it is enabled (or still latched and needs clearing) —
                    // unchanged from the legacy icon-tick behaviour, just off the UI thread.
                    // MaxTemp is sourced from GetMaxTemperature() (a byte), so the cast is safe.
                    op.CheckThermalPanic((byte) s.MaxTemp);
                    this.CurrentSnapshot = s;
                }
            }

            TickHeartbeat();

            // Closed-loop NVIDIA GPU thermal governor & HW limit drift guard (runs outside EC HardwareLock
            // so fast NVML reads never contend with EC fan operations).
            if((op.ThermalGovernor.IsEnabled || NvApiOc.HasActiveThermalTarget) && NvApiOc.IsAvailable)
                TickGpuThermalGovernor(op);

            // Battery power telemetry & Combined CPU+GPU Hybrid Power Manager (every 5s, outside EC lock)
            if(++this.PowerMgrTick >= 5) {
                this.PowerMgrTick = 0;
                try { this.LastBatteryPower = Os.ReadBatteryPowerTelemetry(); } catch { }

                MonitorSnapshot curSnap = this.CurrentSnapshot;
                if(op.LastCpuPl1Watts == 0 && curSnap != null && (curSnap.EcEnforcedPl1 >= BiosCpuPowerLimits.Pl1Min || curSnap.EcCpuPl1 >= BiosCpuPowerLimits.Pl1Min)) {
                    int p1 = curSnap.EcEnforcedPl1 >= BiosCpuPowerLimits.Pl1Min ? curSnap.EcEnforcedPl1 : curSnap.EcCpuPl1;
                    int p2 = curSnap.EcEnforcedPl2 >= BiosCpuPowerLimits.Pl2Min ? curSnap.EcEnforcedPl2 : curSnap.EcCpuPl2;
                    int p4 = curSnap.EcEnforcedPl4 >= BiosCpuPowerLimits.Pl4Min ? curSnap.EcEnforcedPl4 : curSnap.EcCpuPl4;
                    op.LastCpuPl1Watts = p1;
                    op.LastCpuPowerLimits = new BiosCpuPowerLimits(p1, p2, p4, 0);
                }

                if(op.PowerManager.IsEnabled || op.PowerManager.IsLimiting)
                    TickHybridPowerManager(op, curSnap);

                if(NvApiOc.IsAvailable && (op.VramGovernor.IsEnabled || op.VramGovernor.IsLocked))
                    TickSmartVramGovernor(op);
            }

        }

        private void TickHybridPowerManager(GuiOp op, MonitorSnapshot curSnap) {
            try {
                BatteryPowerReading bat = this.LastBatteryPower;
                GpuTelemetry tel = NvApiOc.IsAvailable ? NvApiOc.GetTelemetry() : default(GpuTelemetry);
                BiosCpuPowerLimits baseline = op.GetEffectiveBaselineCpuLimits(curSnap);

                HybridPowerAction action;
                if(!op.PowerManager.Evaluate(
                    bat.PowerOnline,
                    bat.Percent,
                    bat.DrainWatts,
                    tel.PowerWatts,
                    tel.CoreClockMHz,
                    baseline,
                    tel.AppliedMaxClockMHz,
                    DateTime.UtcNow,
                    out action)) {
                    return;
                }

                if(action.RestoreBaseline) {
                    if(baseline.HasAny) {
                        lock(op.HardwareLock) {
                            try { Hw.BiosSet(Hw.Bios.SetCpuPower, baseline.ToBiosCpuPowerData()); } catch { }
                        }
                    }
                    NvApiOc.ApplyPowerManagerClockCap(0, true);
                    this.FullSamplePending = true;
                    return;
                }

                if(action.ApplyCpuLimits && action.TargetCpuLimits.HasAny) {
                    lock(op.HardwareLock) {
                        try { Hw.BiosSet(Hw.Bios.SetCpuPower, action.TargetCpuLimits.ToBiosCpuPowerData()); } catch { }
                    }
                    this.FullSamplePending = true;
                }
                if(action.ApplyGpuClockCap || action.ReleaseGpuClockCap)
                    NvApiOc.ApplyPowerManagerClockCap(action.TargetGpuClockMHz, action.ReleaseGpuClockCap);
            } catch { }
        }

        private static void TickGpuThermalGovernor(GuiOp op) {
            try {
                var tel = NvApiOc.GetTelemetry();
                if(!tel.Available || tel.TempC <= 0)
                    return;

                // Self-heal hardware PMU thermal limit if BIOS 0x22 or driver reset reverted it to 87°C
                NvApiOc.ReassertHwThermalLimitIfDrifted(tel.HwTempLimitC);

                int nextCapMHz;
                bool releaseCap;
                if(op.ThermalGovernor.Evaluate(tel.TempC, tel.CoreClockMHz, DateTime.UtcNow, out nextCapMHz, out releaseCap)) {
                    NvApiOc.ApplyThermalGovernorClockCap(nextCapMHz, releaseCap);
                }
            } catch { }
        }

        private static void TickSmartVramGovernor(GuiOp op) {
            try {
                var tel = NvApiOc.GetTelemetry();
                if(!tel.Available)
                    return;

                int nextLockMHz;
                bool shouldUnlock;
                if(op.VramGovernor.Evaluate(tel.GpuUtilPct, tel.MemUtilPct, tel.VramUsedMB, out nextLockMHz, out shouldUnlock)) {
                    NvApiOc.ApplyMemoryLockedClock(nextLockMHz, shouldUnlock);
                }
            } catch { }
        }

        // BIOS heartbeat — keeps Performance Control alive. Paused on battery to avoid
        // HP firmware triggering an unexpected hibernate (folds in the old HeartbeatTimer).
        // Runs from Pass() and, during a calibration pause, directly from Loop().
        private void TickHeartbeat() {
            if(Config.BiosHeartbeatInterval <= 0)
                return;
            this.HeartbeatAccumMs += Config.GuiTimerInterval;
            if(this.HeartbeatAccumMs >= Config.BiosHeartbeatInterval) {
                this.HeartbeatAccumMs = 0;
                lock(Context.Op.HardwareLock) {
                    if(!Config.BiosHeartbeatPauseOnBattery
                        || Context.Op.Platform.System.IsFullPowerConfirmed())
                        try { BiosCtl.Instance.GetFanCount(); } catch { }
                }
            }
        }
#endregion

    }

}
