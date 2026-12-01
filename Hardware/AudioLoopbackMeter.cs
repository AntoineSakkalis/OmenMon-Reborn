  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Runtime.InteropServices;

namespace OmenMon.Hardware {

    // Pure Windows WASAPI audio energy & loopback 3-band analyzer (zero external DLLs).
    // Only opened while Audio or Hybrid RGB modes are actively running; releases all COM
    // interfaces immediately when stopped or switched to Static/Ambient/Off.
    public sealed class AudioLoopbackMeter : IDisposable {

        private const int eRender = 0;
        private const int eMultimedia = 1;
        private const uint CLSCTX_ALL = 0x17;
        private const uint AUDCLNT_SHAREMODE_SHARED = 0;
        private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;

        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
        private static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00AA00389B71");

        private IMMDeviceEnumerator _enum;
        private IMMDevice _device;
        private IAudioMeterInformation _meter;
        private IAudioClient _audioClient;
        private IAudioCaptureClient _captureClient;
        private int _sampleRate = 48000;
        private int _channels = 2;
        private bool _loopbackFloatReady;
        private bool _disposed;

        // Lightweight 1-pole IIR filter states for Bass (<200Hz), Mid (200..2kHz), High (>2kHz)
        private float _lpBass;
        private float _lpMid;
        private float _smoothPeak;
        private float _smoothBass;
        private float _smoothMid;
        private float _smoothHigh;
        private float _agcFloor = 0.08f;

        private DateTime _lastReinitUtc = DateTime.MinValue;

        public AudioLoopbackMeter() {
            TryInitialize();
        }

        public void Sample(out float peak, out float bass, out float mid, out float high) {
            peak = _smoothPeak;
            bass = _smoothBass;
            mid  = _smoothMid;
            high = _smoothHigh;

            if(_disposed)
                return;

            if(_meter == null && (DateTime.UtcNow - _lastReinitUtc).TotalSeconds >= 2)
                TryInitialize();

            float rawPeak = 0f;
            if(_meter != null) {
                try {
                    _meter.GetPeakValue(out rawPeak);
                } catch {
                    ReleaseCom();
                    return;
                }
            }

            float rawBass = rawPeak * 0.9f;
            float rawMid  = rawPeak * 0.75f;
            float rawHigh = rawPeak * 0.55f;

            if(_loopbackFloatReady && _captureClient != null) {
                try {
                    DrainLoopbackBands(ref rawBass, ref rawMid, ref rawHigh);
                } catch {
                    // Fallback gracefully to peak-only if audio endpoint changed (headphones plugged/unplugged)
                    ReleaseCom();
                }
            }

            // Gentle automatic gain smoothing so quiet background music & loud games both animate nicely
            float maxObserved = Math.Max(rawPeak, Math.Max(rawBass, Math.Max(rawMid, rawHigh)));
            if(maxObserved > _agcFloor)
                _agcFloor = _agcFloor * 0.90f + maxObserved * 0.10f;
            else
                _agcFloor = Math.Max(0.06f, _agcFloor * 0.996f);

            float gain = 1.0f / Math.Max(0.10f, _agcFloor);

            _smoothPeak = Envelope(_smoothPeak, Clamp01(rawPeak * gain));
            _smoothBass = Envelope(_smoothBass, Clamp01(rawBass * gain * 1.15f));
            _smoothMid  = Envelope(_smoothMid,  Clamp01(rawMid  * gain * 1.35f));
            _smoothHigh = Envelope(_smoothHigh, Clamp01(rawHigh * gain * 1.75f));

            peak = _smoothPeak;
            bass = _smoothBass;
            mid  = _smoothMid;
            high = _smoothHigh;
        }

        private float[] _pcmScratch = new float[2048];

        private void DrainLoopbackBands(ref float outBass, ref float outMid, ref float outHigh) {
            uint packetLen = 0;
            if(_captureClient.GetNextPacketSize(out packetLen) != 0 || packetLen == 0)
                return;

            float sumBass = 0f, sumMid = 0f, sumHigh = 0f;
            int frameTotal = 0;

            int safetyPackets = 0;
            while(packetLen > 0 && safetyPackets++ < 24) {
                IntPtr dataPtr;
                uint numFrames, flags;
                ulong devPos, qpcPos;
                int hr = _captureClient.GetBuffer(out dataPtr, out numFrames, out flags, out devPos, out qpcPos);
                if(hr != 0)
                    break;

                try {
                    bool silent = (flags & 0x2) != 0 || dataPtr == IntPtr.Zero;
                    if(!silent && numFrames > 0) {
                        int totalFloats = (int)numFrames * _channels;
                        if(totalFloats > _pcmScratch.Length)
                            _pcmScratch = new float[totalFloats];
                        Marshal.Copy(dataPtr, _pcmScratch, 0, totalFloats);

                        int step = Math.Max(1, (int)(numFrames / 128)); // Decimate lightly for minimal CPU
                        double effRate = Math.Max(1000.0, (double)_sampleRate / step);
                        float alphaBass = Math.Min(0.45f, (float)(2.0 * Math.PI * 190.0 / effRate));
                        float alphaMid  = Math.Min(0.75f, (float)(2.0 * Math.PI * 2200.0 / effRate));

                        for(int f = 0; f < numFrames; f += step) {
                            int baseIdx = f * _channels;
                            float x = _pcmScratch[baseIdx];
                            if(_channels > 1)
                                x = 0.5f * (x + _pcmScratch[baseIdx + 1]);

                            _lpBass += alphaBass * (x - _lpBass);
                            _lpMid  += alphaMid  * (x - _lpMid);

                            float bVal = Math.Abs(_lpBass);
                            float mVal = Math.Abs(_lpMid - _lpBass);
                            float hVal = Math.Abs(x - _lpMid);

                            sumBass += bVal * bVal;
                            sumMid  += mVal * mVal;
                            sumHigh += hVal * hVal;
                            frameTotal++;
                        }
                    }
                } finally {
                    _captureClient.ReleaseBuffer(numFrames);
                }

                if(_captureClient.GetNextPacketSize(out packetLen) != 0)
                    break;
            }

            if(frameTotal > 0) {
                outBass = (float)Math.Sqrt(sumBass / frameTotal) * 2.4f;
                outMid  = (float)Math.Sqrt(sumMid  / frameTotal) * 2.8f;
                outHigh = (float)Math.Sqrt(sumHigh / frameTotal) * 3.4f;
            }
        }

        private void TryInitialize() {
            _lastReinitUtc = DateTime.UtcNow;
            ReleaseCom();
            try {
                Type t = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
                if(t == null)
                    return;
                _enum = (IMMDeviceEnumerator)Activator.CreateInstance(t);
                if(_enum.GetDefaultAudioEndpoint(eRender, eMultimedia, out _device) != 0 || _device == null)
                    return;

                Guid iidMeter = IID_IAudioMeterInformation;
                object meterObj;
                if(_device.Activate(ref iidMeter, CLSCTX_ALL, IntPtr.Zero, out meterObj) == 0)
                    _meter = meterObj as IAudioMeterInformation;

                // Optional WASAPI loopback client for frequency-band separation
                Guid iidClient = IID_IAudioClient;
                object clientObj;
                if(_device.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out clientObj) == 0) {
                    _audioClient = clientObj as IAudioClient;
                    if(_audioClient != null) {
                        IntPtr fmtPtr;
                        if(_audioClient.GetMixFormat(out fmtPtr) == 0 && fmtPtr != IntPtr.Zero) {
                            try {
                                ushort wFormatTag = (ushort)Marshal.ReadInt16(fmtPtr, 0);
                                ushort nChannels  = (ushort)Marshal.ReadInt16(fmtPtr, 2);
                                int nSamples      = Marshal.ReadInt32(fmtPtr, 4);
                                ushort wBits      = (ushort)Marshal.ReadInt16(fmtPtr, 14);
                                // IEEE_FLOAT (3) or WAVE_FORMAT_EXTENSIBLE (0xFFFE) with KSDATAFORMAT_SUBTYPE_IEEE_FLOAT
                                bool isFloat32 = (wBits == 32) && (wFormatTag == 3);
                                if(!isFloat32 && wBits == 32 && wFormatTag == 0xFFFE) {
                                    short cbSize = Marshal.ReadInt16(fmtPtr, 16);
                                    if(cbSize >= 22) {
                                        byte[] subBytes = new byte[16];
                                        Marshal.Copy(IntPtr.Add(fmtPtr, 24), subBytes, 0, 16);
                                        if(new Guid(subBytes) == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT)
                                            isFloat32 = true;
                                    }
                                }
                                if(isFloat32 && nChannels >= 1 && nSamples > 8000) {
                                    _channels = nChannels;
                                    _sampleRate = nSamples;
                                    long bufferDuration = 1000000; // 100 ms in 100-ns units
                                    if(_audioClient.Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK,
                                        bufferDuration, 0, fmtPtr, IntPtr.Zero) == 0) {
                                        Guid iidCap = IID_IAudioCaptureClient;
                                        object capObj;
                                        if(_audioClient.GetService(ref iidCap, out capObj) == 0) {
                                            _captureClient = capObj as IAudioCaptureClient;
                                            if(_captureClient != null && _audioClient.Start() == 0)
                                                _loopbackFloatReady = true;
                                        }
                                    }
                                }
                            } finally {
                                Marshal.FreeCoTaskMem(fmtPtr);
                            }
                        }
                    }
                }
            } catch {
                // If loopback init fails, peak meter alone still works cleanly
            }
        }

        private static float Envelope(float current, float target) {
            return target >= current
                ? current * 0.35f + target * 0.65f
                : current * 0.78f + target * 0.22f;
        }

        private static float Clamp01(float v) {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        private void ReleaseCom() {
            _loopbackFloatReady = false;
            try { _audioClient?.Stop(); } catch { }
            ReleaseObj(ref _captureClient);
            ReleaseObj(ref _audioClient);
            ReleaseObj(ref _meter);
            ReleaseObj(ref _device);
            ReleaseObj(ref _enum);
        }

        private static void ReleaseObj<T>(ref T comObj) where T : class {
            if(comObj != null) {
                try { Marshal.FinalReleaseComObject(comObj); } catch { }
                comObj = null;
            }
        }

        public void Dispose() {
            if(_disposed)
                return;
            _disposed = true;
            ReleaseCom();
        }

        #region COM Interop Declarations
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator {
            int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice {
            int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation {
            int GetPeakValue(out float pfPeak);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient {
            int Initialize(uint ShareMode, uint StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
            int GetBufferSize(out uint pNumBufferFrames);
            int GetStreamLatency(out long phnsLatency);
            int GetCurrentPadding(out uint pNumPaddingFrames);
            int IsFormatSupported(uint ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            int GetMixFormat(out IntPtr ppDeviceFormat);
            int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            int Start();
            int Stop();
            int Reset();
            int SetEventHandle(IntPtr eventHandle);
            int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient {
            int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            int ReleaseBuffer(uint NumFramesRead);
            int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }
        #endregion
    }

}
