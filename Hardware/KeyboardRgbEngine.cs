  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Diagnostics;
using System.Threading;
using OmenMon.Hardware.Bios;
using OmenMon.Library;

namespace OmenMon.Hardware {

    public enum KbdHardwareBackend {
        None = 0,
        PrimaxPerKey = 1,
        BiosFourZone = 2
    }

    public sealed class RgbRuntimeConfig {
        public RgbMode Mode = RgbMode.Off;
        public RgbAudioStyle AudioStyle = RgbAudioStyle.VuBar;
        public int Brightness = 100;
        public int Vibrance = 35;
        public RgbColor StaticColor = new RgbColor(6, 182, 212);
        public bool PauseOnDisplayOff = true;

        public RgbRuntimeConfig Clone() {
            return new RgbRuntimeConfig {
                Mode = this.Mode,
                AudioStyle = this.AudioStyle,
                Brightness = this.Brightness,
                Vibrance = this.Vibrance,
                StaticColor = this.StaticColor,
                PauseOnDisplayOff = this.PauseOnDisplayOff
            };
        }

        public static RgbRuntimeConfig FromAppConfig() {
            return new RgbRuntimeConfig {
                Mode = RgbEngineMath.ParseMode(Config.KbdRgbMode, RgbMode.Off),
                AudioStyle = RgbEngineMath.ParseAudioStyle(Config.KbdRgbAudioStyle, RgbAudioStyle.VuBar),
                Brightness = Math.Max(10, Math.Min(100, Config.KbdRgbBrightness)),
                Vibrance = Math.Max(0, Math.Min(100, Config.KbdRgbVibrance)),
                StaticColor = RgbColor.ParseHexOrDefault(Config.KbdRgbStaticColor, new RgbColor(6, 182, 212)),
                PauseOnDisplayOff = Config.KbdRgbPauseOnDisplayOff
            };
        }
    }

    // Orchestrates Keyboard RGB hardware (Primax USB HID Per-Key + 4-Zone BIOS fallback)
    // with a strict ZERO-CPU guarantee:
    //   - Off & Static stop the worker thread completely and dispose all screen/audio samplers.
    //   - Dynamic modes (Ambient / Audio / Hybrid / Breathing) run on one ~10 FPS background thread
    //     that instantiates ONLY the sampler(s) required by the selected mode.
    public sealed class KeyboardRgbEngine : IDisposable {

        private const int DynamicFrameMs = 95; // ~10.5 FPS matches Primax 9-packet HID bandwidth cleanly

        private readonly OmenMon.Hardware.Platform.Platform _platform;
        private readonly object _hardwareLock;
        private readonly object _stateLock = new object();
        private readonly object _applyLock = new object();
        private readonly object _previewLock = new object();

        private PrimaxPerKeyKbd _primax;
        private KbdHardwareBackend _backend = KbdHardwareBackend.None;
        private bool _detected;

        private static readonly float[] FourZoneNormX = new float[] { 0.85f, 0.50f, 0.12f, 0.20f };
        private static readonly float[] FourZoneNormY = new float[] { 0.50f, 0.50f, 0.50f, 0.50f };

        private RgbRuntimeConfig _config = new RgbRuntimeConfig();
        private volatile bool _paused;
        private volatile bool _disposed;
        private string _lastError = "";

        private Thread _worker;
        private CancellationTokenSource _workerCts;
        private RgbColor[] _latestPreview;

        public KeyboardRgbEngine(OmenMon.Hardware.Platform.Platform platform, object hardwareLock) {
            _platform = platform;
            _hardwareLock = hardwareLock;
        }

        public KbdHardwareBackend Backend {
            get { EnsureDetected(); return _backend; }
        }

        public PrimaxBoardModel PerKeyBoard {
            get { EnsureDetected(); return _primax?.Board; }
        }

        public bool IsHardwareConnected {
            get { EnsureDetected(); return _backend != KbdHardwareBackend.None; }
        }

        public string LastError {
            get {
                if(_primax != null && !string.IsNullOrEmpty(_primax.LastError))
                    return _primax.LastError;
                lock(_stateLock)
                    return _lastError;
            }
        }

        public string BackendDescription {
            get {
                EnsureDetected();
                if(_primax != null)
                    return _primax.DeviceSummary;
                if(_backend == KbdHardwareBackend.BiosFourZone)
                    return "HP BIOS 4-Zone RGB";
                return "No RGB keyboard detected";
            }
        }

        public bool IsWorkerRunning {
            get {
                lock(_stateLock)
                    return _worker != null && _worker.IsAlive;
            }
        }

        public RgbRuntimeConfig CurrentConfig {
            get { lock(_stateLock) return _config.Clone(); }
        }

        public void EnsureDetected() {
            if(_detected)
                return;
            lock(_stateLock) {
                if(_detected)
                    return;
                _detected = true;

                _primax = PrimaxPerKeyKbd.TryOpenSupported();
                if(_primax != null) {
                    _backend = KbdHardwareBackend.PrimaxPerKey;
                    _latestPreview = new RgbColor[_primax.Board.Keys.Length];
                    return;
                }

                try {
                    if(_platform?.System != null
                        && _platform.System.GetKbdBacklightSupport()
                        && _platform.System.GetKbdColorSupport()) {
                        _backend = KbdHardwareBackend.BiosFourZone;
                        _latestPreview = new RgbColor[4];
                    }
                } catch { }
            }
        }

        public void ApplyConfig(RgbRuntimeConfig nextConfig) {
            if(_disposed || nextConfig == null)
                return;

            lock(_applyLock) {
                if(_disposed)
                    return;

                EnsureDetected();

                bool wasRunning = this.IsWorkerRunning;
                RgbMode prevMode;
                lock(_stateLock) {
                    prevMode = _config.Mode;
                    _config = nextConfig.Clone();
                    _lastError = "";
                }

                if(_backend == KbdHardwareBackend.None) {
                    StopWorkerOnly();
                    UpdatePreviewOnly(nextConfig);
                    return;
                }

                if(_paused) {
                    StopWorkerOnly();
                    TurnHardwareOff();
                    return;
                }

                // If both previous and next are dynamic and the worker is already alive,
                // let the live loop pick up _config seamlessly without tearing down samplers!
                if(wasRunning && RgbEngineMath.IsDynamicMode(prevMode) && RgbEngineMath.IsDynamicMode(nextConfig.Mode))
                    return;

                StopWorkerOnly();

                if(!RgbEngineMath.IsDynamicMode(nextConfig.Mode)) {
                    ApplyOneShot(nextConfig);
                    return;
                }

                CancellationTokenSource localCts;
                Thread t;
                lock(_stateLock) {
                    if(_disposed)
                        return;
                    localCts = new CancellationTokenSource();
                    _workerCts = localCts;
                    t = new Thread(() => WorkerLoop(localCts)) {
                        Name = "OmenMon Keyboard RGB Loop",
                        IsBackground = true,
                        Priority = ThreadPriority.BelowNormal
                    };
                    t.SetApartmentState(ApartmentState.MTA);
                    _worker = t;
                    t.Start();
                }
            }
        }

        public void SetPaused(bool paused) {
            if(_paused == paused)
                return;
            _paused = paused;
            if(paused) {
                lock(_applyLock) {
                    StopWorkerOnly();
                    TurnHardwareOff();
                }
            } else {
                ApplyConfig(this.CurrentConfig);
            }
        }

        public RgbColor[] GetPreviewSnapshot() {
            lock(_previewLock) {
                if(_latestPreview == null)
                    return new RgbColor[0];
                var copy = new RgbColor[_latestPreview.Length];
                Array.Copy(_latestPreview, copy, _latestPreview.Length);
                return copy;
            }
        }

        private void ApplyOneShot(RgbRuntimeConfig cfg) {
            double bright = RgbEngineMath.NormalizeBrightness(cfg.Brightness);
            int count = KeyCount();
            if(cfg.Mode == RgbMode.Off) {
                SetPreviewColors(new RgbColor[count]);
                TurnHardwareOff();
                return;
            }

            RgbColor[] colors = RgbEngineMath.ComputeStaticKeyColors(count, cfg.StaticColor, bright);
            SetPreviewColors(colors);
            WriteHardwareFrame(colors, powerOn: true);
        }

        private void UpdatePreviewOnly(RgbRuntimeConfig cfg) {
            double bright = RgbEngineMath.NormalizeBrightness(cfg.Brightness);
            if(cfg.Mode == RgbMode.Off)
                SetPreviewColors(new RgbColor[4]);
            else
                SetPreviewColors(RgbEngineMath.ComputeStaticKeyColors(4, cfg.StaticColor, bright));
        }

        private void WorkerLoop(CancellationTokenSource localCts) {
            CancellationToken token = localCts.Token;
            ScreenAmbientSampler screenSampler = null;
            AudioLoopbackMeter audioMeter = null;
            RgbColor[] prevAmbient = null;
            double phase = 0.0;
            int consecutiveFailures = 0;

            float[] normX = GetKeyNormX();
            float[] normY = GetKeyNormY();
            var frameClock = new Stopwatch();

            try {
                while(!_disposed && !_paused && !token.IsCancellationRequested) {
                    frameClock.Restart();
                    try {
                        RgbRuntimeConfig cfg = this.CurrentConfig;
                        if(!RgbEngineMath.IsDynamicMode(cfg.Mode))
                            break;

                        bool needScreen = RgbEngineMath.NeedsScreenCapture(cfg.Mode);
                        bool needAudio  = RgbEngineMath.NeedsAudioCapture(cfg.Mode);

                        if(needScreen && screenSampler == null)
                            screenSampler = new ScreenAmbientSampler();
                        else if(!needScreen && screenSampler != null) {
                            screenSampler.Dispose();
                            screenSampler = null;
                        }

                        if(needAudio && audioMeter == null)
                            audioMeter = new AudioLoopbackMeter();
                        else if(!needAudio && audioMeter != null) {
                            audioMeter.Dispose();
                            audioMeter = null;
                        }

                        double bright = RgbEngineMath.NormalizeBrightness(cfg.Brightness);
                        double vib = Math.Max(0.0, Math.Min(1.0, cfg.Vibrance / 100.0));
                        RgbColor[] nextColors = null;

                        switch(cfg.Mode) {
                            case RgbMode.Ambient: {
                                RgbColor[] grid = screenSampler.CaptureGrid();
                                nextColors = RgbEngineMath.ComputeAmbientKeyColors(
                                    grid, ScreenAmbientSampler.GridCols, ScreenAmbientSampler.GridRows,
                                    normX, normY, prevAmbient, 0.38, vib, bright);
                                prevAmbient = nextColors;
                                break;
                            }
                            case RgbMode.Audio: {
                                float pk, bs, md, hi;
                                audioMeter.Sample(out pk, out bs, out md, out hi);
                                nextColors = RgbEngineMath.ComputeAudioKeyColors(
                                    pk, bs, md, hi, cfg.AudioStyle, cfg.StaticColor, normX, normY, bright);
                                break;
                            }
                            case RgbMode.Hybrid: {
                                RgbColor[] grid = screenSampler.CaptureGrid();
                                RgbColor[] amb = RgbEngineMath.ComputeAmbientKeyColors(
                                    grid, ScreenAmbientSampler.GridCols, ScreenAmbientSampler.GridRows,
                                    normX, normY, prevAmbient, 0.42, vib, bright);
                                prevAmbient = amb;

                                float pk, bs, md, hi;
                                audioMeter.Sample(out pk, out bs, out md, out hi);
                                nextColors = RgbEngineMath.ComputeHybridKeyColors(amb, pk, bright);
                                break;
                            }
                            case RgbMode.Breathing: {
                                phase += 0.16;
                                if(phase > Math.PI * 2.0) phase -= Math.PI * 2.0;
                                nextColors = RgbEngineMath.ComputeBreathingKeyColors(normX.Length, cfg.StaticColor, phase, bright);
                                break;
                            }
                        }

                        if(nextColors != null) {
                            SetPreviewColors(nextColors);
                            if(WriteHardwareFrame(nextColors, powerOn: true)) {
                                consecutiveFailures = 0;
                                lock(_stateLock) _lastError = "";
                            } else {
                                consecutiveFailures++;
                            }
                        }
                    } catch(OperationCanceledException) {
                        break;
                    } catch(Exception ex) {
                        consecutiveFailures++;
                        lock(_stateLock) _lastError = ex.Message;
                    }

                    int elapsed = (int)frameClock.ElapsedMilliseconds;
                    int waitMs = consecutiveFailures >= 3
                        ? 1500
                        : Math.Max(20, DynamicFrameMs - elapsed);

                    try {
                        if(token.WaitHandle.WaitOne(waitMs))
                            break;
                    } catch(ObjectDisposedException) {
                        break;
                    }
                }
            } finally {
                try { screenSampler?.Dispose(); } catch { }
                try { audioMeter?.Dispose(); } catch { }
                try { localCts.Dispose(); } catch { }
            }
        }

        private bool WriteHardwareFrame(RgbColor[] colors, bool powerOn) {
            if(_backend == KbdHardwareBackend.PrimaxPerKey && _primax != null) {
                bool ok = _primax.WritePerKeyFrame(colors, powerOn);
                if(!ok && !string.IsNullOrEmpty(_primax.LastError))
                    lock(_stateLock) _lastError = _primax.LastError;
                return ok;
            }
            if(_backend == KbdHardwareBackend.BiosFourZone && _platform?.System != null && _hardwareLock != null) {
                float[] nx = GetKeyNormX();
                RgbColor[] zones = colors.Length == 4 ? colors : RgbEngineMath.DownsampleToFourZones(colors, nx);
                int[] rawInts = new int[4];
                for(int i = 0; i < 4; i++)
                    rawInts[i] = zones[i].ToArgbInt();

                if(Monitor.TryEnter(_hardwareLock, 120)) {
                    try {
                        _platform.System.SetKbdBacklight(powerOn);
                        if(powerOn)
                            _platform.System.SetKbdColor(new BiosData.ColorTable(rawInts));
                        return true;
                    } catch(Exception ex) {
                        lock(_stateLock) _lastError = ex.Message;
                    } finally {
                        Monitor.Exit(_hardwareLock);
                    }
                }
            }
            return false;
        }

        private void TurnHardwareOff() {
            if(_backend == KbdHardwareBackend.PrimaxPerKey && _primax != null) {
                _primax.TurnOff();
            } else if(_backend == KbdHardwareBackend.BiosFourZone && _platform?.System != null && _hardwareLock != null) {
                if(Monitor.TryEnter(_hardwareLock, 150)) {
                    try {
                        _platform.System.SetKbdBacklight(false);
                    } catch {
                    } finally {
                        Monitor.Exit(_hardwareLock);
                    }
                }
            }
        }

        private int KeyCount() {
            return _primax != null ? _primax.Board.Keys.Length : 4;
        }

        private float[] GetKeyNormX() {
            return _primax != null ? _primax.Board.KeyNormX : FourZoneNormX;
        }

        private float[] GetKeyNormY() {
            return _primax != null ? _primax.Board.KeyNormY : FourZoneNormY;
        }

        private void SetPreviewColors(RgbColor[] colors) {
            lock(_previewLock) {
                _latestPreview = colors;
            }
        }

        private void StopWorkerOnly() {
            Thread t;
            CancellationTokenSource cts;
            lock(_stateLock) {
                t = _worker;
                cts = _workerCts;
                _worker = null;
                _workerCts = null;
            }
            if(cts != null) {
                try { cts.Cancel(); } catch { }
            }
            if(t != null && t.IsAlive && t != Thread.CurrentThread) {
                try { t.Join(1800); } catch { }
            }
        }

        public void Dispose() {
            if(_disposed)
                return;
            _disposed = true;
            StopWorkerOnly();
            try { _primax?.Dispose(); } catch { }
            _primax = null;
        }
    }

}
