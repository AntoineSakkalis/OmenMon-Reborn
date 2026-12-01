  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Diagnostics;
using System.Threading;
using OmenMon.Hardware.Bios;
using OmenMon.Hardware.Platform;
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
    //   - Dynamic modes (Ambient / Audio / Hybrid / Breathing) run on one ~15 FPS background thread
    //     that instantiates ONLY the sampler(s) required by the selected mode.
    public sealed class KeyboardRgbEngine : IDisposable {

        private const int DynamicFrameMs = 66; // ~15 FPS (matches OMEN Gaming Hub Light Studio smoothness)

        private readonly OmenMon.Hardware.Platform.Platform _platform;
        private readonly object _hardwareLock;
        private readonly object _stateLock = new object();

        private PrimaxPerKeyKbd _primax;
        private KbdHardwareBackend _backend = KbdHardwareBackend.None;
        private bool _detected;

        // Default 4-zone normalized coordinates when falling back to 4-zone BIOS
        private static readonly float[] FourZoneNormX = new float[] { 0.85f, 0.50f, 0.12f, 0.20f };
        private static readonly float[] FourZoneNormY = new float[] { 0.50f, 0.50f, 0.50f, 0.50f };

        private RgbRuntimeConfig _config = new RgbRuntimeConfig();
        private volatile bool _paused;
        private volatile bool _disposed;

        private Thread _worker;
        private ManualResetEventSlim _stopSignal;

        private RgbColor[] _latestPreview;
        private readonly object _previewLock = new object();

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

                // 1. Prefer true USB HID Per-Key controller (e.g. OMEN 17 Cybug 0461:4E9A)
                _primax = PrimaxPerKeyKbd.TryOpenSupported();
                if(_primax != null) {
                    _backend = KbdHardwareBackend.PrimaxPerKey;
                    _latestPreview = new RgbColor[_primax.Board.Keys.Length];
                    return;
                }

                // 2. Fall back to HP WMI BIOS 4-Zone only when not a type-3 inert per-key board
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

            EnsureDetected();
            StopWorkerOnly();

            lock(_stateLock) {
                _config = nextConfig.Clone();
            }

            if(_backend == KbdHardwareBackend.None) {
                UpdatePreviewOnly(nextConfig);
                return;
            }

            if(_paused) {
                TurnHardwareOff();
                return;
            }

            if(!RgbEngineMath.IsDynamicMode(nextConfig.Mode)) {
                // Static or Off: execute ONCE on background task or current thread with ZERO ongoing threads/CPU
                ApplyOneShot(nextConfig);
                return;
            }

            // Dynamic mode: spawn lightweight ~15 FPS worker loop
            lock(_stateLock) {
                if(_disposed)
                    return;
                _stopSignal = new ManualResetEventSlim(false);
                _worker = new Thread(WorkerLoop) {
                    Name = "OmenMon Keyboard RGB Loop",
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal
                };
                _worker.SetApartmentState(ApartmentState.MTA);
                _worker.Start();
            }
        }

        public void SetPaused(bool paused) {
            if(_paused == paused)
                return;
            _paused = paused;
            if(paused) {
                StopWorkerOnly();
                TurnHardwareOff();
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

        private void WorkerLoop() {
            ScreenAmbientSampler screenSampler = null;
            AudioLoopbackMeter audioMeter = null;
            RgbColor[] prevAmbient = null;
            double phase = 0.0;

            float[] normX = GetKeyNormX();
            float[] normY = GetKeyNormY();
            var frameClock = new Stopwatch();

            try {
                while(!_disposed && !_paused && _stopSignal != null && !_stopSignal.IsSet) {
                    frameClock.Restart();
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
                            phase += 0.14;
                            if(phase > Math.PI * 2.0) phase -= Math.PI * 2.0;
                            nextColors = RgbEngineMath.ComputeBreathingKeyColors(normX.Length, cfg.StaticColor, phase, bright);
                            break;
                        }
                    }

                    if(nextColors != null) {
                        SetPreviewColors(nextColors);
                        WriteHardwareFrame(nextColors, powerOn: true);
                    }

                    int elapsed = (int)frameClock.ElapsedMilliseconds;
                    int waitMs = Math.Max(16, DynamicFrameMs - elapsed);
                    if(_stopSignal != null && _stopSignal.Wait(waitMs))
                        break;
                }
            } catch {
            } finally {
                try { screenSampler?.Dispose(); } catch { }
                try { audioMeter?.Dispose(); } catch { }
            }
        }

        private void WriteHardwareFrame(RgbColor[] colors, bool powerOn) {
            if(_backend == KbdHardwareBackend.PrimaxPerKey && _primax != null) {
                _primax.WritePerKeyFrame(colors, powerOn);
            } else if(_backend == KbdHardwareBackend.BiosFourZone && _platform?.System != null && _hardwareLock != null) {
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
                    } catch {
                    } finally {
                        Monitor.Exit(_hardwareLock);
                    }
                }
            }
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
            ManualResetEventSlim sig;
            lock(_stateLock) {
                t = _worker;
                sig = _stopSignal;
                _worker = null;
                _stopSignal = null;
            }
            if(sig != null) {
                try { sig.Set(); } catch { }
            }
            if(t != null && t.IsAlive && t != Thread.CurrentThread) {
                try { t.Join(1200); } catch { }
            }
            try { sig?.Dispose(); } catch { }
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
