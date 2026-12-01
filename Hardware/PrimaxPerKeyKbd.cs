  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/
// Primax 0461:4E9A / 4E9B Per-Key HID protocol & key tables adapted from P4R1H/ohman (GPL-3.0-or-later)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using OmenMon.Library;

namespace OmenMon.Hardware {

    // Physical key layout rectangle & LED slot table for Primax Per-Key RGB HP OMEN keyboards
    public sealed class PrimaxKeyDef {
        public string Label;
        public float NormX;     // Normalized 0..1 across keyboard width
        public float NormY;     // Normalized 0..1 across keyboard height
        public float DrawX;     // Pitch units X
        public float DrawY;     // Row index Y
        public float DrawW;     // Pitch units Width
        public int[] Slots;     // MCU slot indices
    }

    public sealed class PrimaxBoardModel {
        public readonly string Name;
        public readonly string Model;
        public readonly ushort Pid;
        public readonly int Slots;
        public readonly PrimaxKeyDef[] Keys;
        public readonly float[] KeyNormX;
        public readonly float[] KeyNormY;

        private static readonly string[] CybugKeys = {
            "P1 0,6 @352,125,24", "Esc 1,7 @386,125,24", "F1 2,8 @412,125,24", "F2 3,9 @438,125,24", "F3 4,10 @464,125,24", "F4 5,11 @490,125,24", "F5 60,66 @516,125,24", "F6 61,67 @542,125,24", "F7 62,68 @568,125,24", "F8 63,69 @594,125,24", "F9 64,70 @620,125,24", "F10 65,71 @646,125,24", "F11 120,126 @672,125,24", "F12 121,127 @698,125,24", "Pwr 122,128 @724,125,24", "Del 123,129 @750,125,24", "Omen 124,130 @782,125,24", "Num 125,131 @808,125,24", "PrtSc 137,143 @834,125,24",
            "P2 12 @352,147,24", "` 13 @386,147,24", "1 14 @412,147,25", "2 15 @439,147,25", "3 16 @466,147,25", "4 17 @493,147,25", "5 72 @520,147,25", "6 73 @547,147,25", "7 74 @574,147,25", "8 75 @601,147,25", "9 76 @628,147,25", "0 77 @655,147,25", "- 132 @682,147,25", "= 133 @709,147,25", "Bksp 134-136 @736,147,38", "Ins 150 @782,147,24", "Home 151 @808,147,24", "PgUp 152 @834,147,24",
            "P3 18 @352,174,24", "Tab 19,25,31 @386,174,37", "Q 20 @425,174,25", "W 21 @452,174,25", "E 22 @479,174,25", "R 23 @506,174,25", "T 78 @533,174,25", "Y 79 @560,174,25", "U 80 @587,174,25", "I 81 @614,174,25", "O 82 @641,174,25", "P 83 @668,174,25", "[ 138 @695,174,25", "] 139 @722,174,25", "\\ 140 @749,174,25", "Pause 153 @782,174,24", "End 154 @808,174,24", "PgDn 155 @834,174,24",
            "P4 24 @352,201,24", "Caps 26,27 @386,201,44", "A 28 @432,201,25", "S 29 @459,201,25", "D 35 @486,201,25", "F 84 @513,201,25", "G 85 @540,201,25", "H 86 @567,201,25", "J 87 @594,201,25", "K 88 @621,201,25", "L 89 @648,201,25", "; 144 @675,201,25", "' 145 @702,201,25", "Enter 146-148 @729,201,44",
            "P5 30 @352,228,24", "Shift 36-38 @386,228,57", "Z 32 @445,228,25", "X 33 @472,228,25", "C 34 @499,228,25", "V 90 @526,228,25", "B 91 @553,228,25", "N 92 @580,228,25", "M 93 @607,228,25", ", 94 @634,228,25", ". 95 @661,228,25", "/ 156 @688,228,25", "Shift 157-159 @715,228,58", "Up 160 @807,228,24",
            "P6 42 @352,255,24", "Ctrl 43 @386,255,24", "Fn 44 @412,255,25", "Win 45 @439,255,25", "Alt 46 @466,255,25", "Space 96-100 @493,255,172", "Alt 101 @667,255,25", "Menu 107 @694,255,25", "<> 163 @721,255,25", "Ctrl 164 @748,255,25", "Left 165 @781,255,24", "Down 166 @807,255,24", "Right 167 @833,255,24"
        };

        private static readonly string[] RalphKeys = {
            "Esc 0,6 @352,125,25", "F1 1,7 @380,125,25", "F2 2,8 @408,125,25", "F3 3,9 @436,125,25", "F4 4,10 @464,125,25", "F5 5,11 @492,125,25", "F6 60,66 @520,125,25", "F7 61,67 @548,125,25", "F8 62,68 @576,125,25", "F9 63,69 @604,125,25", "F10 64,70 @632,125,25", "F11 65,71 @660,125,25", "F12 120,126 @688,125,25", "Pwr 121,127 @716,125,25", "Del 122,128 @744,125,25", "Omen 123,129 @777,125,25", "Num 124,130 @805,125,25", "PrtSc 125,131 @833,125,25",
            "` 12,18 @352,149,19", "1 13 @374,149,26", "2 14 @403,149,26", "3 15 @432,149,26", "4 16 @461,149,26", "5 17 @490,149,26", "6 72 @519,149,26", "7 73 @548,149,26", "8 74 @577,149,26", "9 75 @606,149,26", "0 76 @635,149,26", "- 77 @664,149,26", "= 132 @693,149,26", "Bksp 133-135 @722,149,47", "Ins 138,139 @777,149,25", "Home 140,141 @805,149,25", "PgUp 142,143 @833,149,25",
            "Tab 24,25 @352,178,34", "Q 19 @389,178,26", "W 20 @418,178,26", "E 21 @447,178,26", "R 22 @476,178,26", "T 23 @505,178,26", "Y 78 @534,178,26", "U 79 @563,178,26", "I 80 @592,178,26", "O 81 @621,178,26", "P 82 @650,178,26", "[ 83 @679,178,26", "] 150 @708,178,26", "\\ 136,137 @737,178,32", "Pause 144,145 @777,178,25", "End 146,147 @805,178,25", "PgDn 148,149 @833,178,25",
            "Caps 30-32 @352,207,41", "A 26 @396,207,26", "S 27 @425,207,26", "D 28 @454,207,26", "F 29 @483,207,26", "G 84 @512,207,26", "H 85 @541,207,26", "J 86 @570,207,26", "K 87 @599,207,26", "L 88 @628,207,26", "; 89 @657,207,26", "' 151 @686,207,26", "Enter 152-154 @715,207,54",
            "Shift 36-38 @352,236,55", "Z 33 @410,236,26", "X 34 @439,236,26", "C 35 @468,236,26", "V 41 @497,236,26", "B 90 @526,236,26", "N 91 @555,236,26", "M 92 @584,236,26", ", 93 @613,236,26", ". 94 @642,236,26", "/ 95 @671,236,26", "Shift 156-158 @700,236,69", "Up 159 @805,236,25",
            "Ctrl 42 @352,265,26", "Fn 43 @381,265,26", "Win 44 @410,265,26", "Alt 45 @439,265,26", "Space 96-101 @468,265,185", "Alt 102 @656,265,26", "Menu 103 @685,265,26", "<> 162 @714,265,26", "Ctrl 163 @743,265,26", "Left 164 @777,265,25", "Down 165 @805,265,25", "Right 166 @833,265,25"
        };

        private PrimaxBoardModel(string name, string model, ushort pid, int slots, string[] defs) {
            this.Name = name;
            this.Model = model;
            this.Pid = pid;
            this.Slots = slots;

            int n = defs.Length;
            int[] px = new int[n], py = new int[n], pw = new int[n];
            string[] labels = new string[n];
            int[][] ledArrays = new int[n][];

            int minX = int.MaxValue, maxRight = int.MinValue;
            var ys = new List<int>();
            int qIdx = -1, wIdx = -1;

            for(int i = 0; i < n; i++) {
                string[] parts = defs[i].Split(' ');
                labels[i] = parts[0];
                ledArrays[i] = ParseRanges(parts[1]).ToArray();
                string[] rect = parts[2].Substring(1).Split(',');
                px[i] = int.Parse(rect[0]);
                py[i] = int.Parse(rect[1]);
                pw[i] = int.Parse(rect[2]);
                if(px[i] < minX) minX = px[i];
                if(px[i] + pw[i] > maxRight) maxRight = px[i] + pw[i];
                if(!ys.Contains(py[i])) ys.Add(py[i]);
                if(labels[i] == "Q") qIdx = i;
                if(labels[i] == "W") wIdx = i;
            }
            ys.Sort();

            float pitch = (qIdx >= 0 && wIdx >= 0 && px[wIdx] > px[qIdx]) ? (px[wIdx] - px[qIdx]) : 27f;
            float gap = (qIdx >= 0) ? Math.Max(0f, pitch - pw[qIdx]) : 2f;
            float spanX = Math.Max(1f, maxRight - minX);
            float maxRow = Math.Max(1f, ys.Count - 1);

            this.Keys = new PrimaxKeyDef[n];
            this.KeyNormX = new float[n];
            this.KeyNormY = new float[n];

            for(int i = 0; i < n; i++) {
                int row = ys.IndexOf(py[i]);
                float centerX = (px[i] + pw[i] * 0.5f - minX) / spanX;
                float normY = ys.Count > 1 ? row / maxRow : 0.5f;
                this.KeyNormX[i] = centerX;
                this.KeyNormY[i] = normY;
                this.Keys[i] = new PrimaxKeyDef {
                    Label = labels[i],
                    NormX = centerX,
                    NormY = normY,
                    DrawX = (px[i] - minX) / pitch,
                    DrawY = row,
                    DrawW = (pw[i] + gap) / pitch,
                    Slots = ledArrays[i]
                };
            }
        }

        private static List<int> ParseRanges(string spec) {
            var list = new List<int>();
            foreach(string part in spec.Split(',')) {
                int dash = part.IndexOf('-');
                if(dash < 0) {
                    list.Add(int.Parse(part));
                } else {
                    int a = int.Parse(part.Substring(0, dash));
                    int b = int.Parse(part.Substring(dash + 1));
                    for(int k = a; k <= b; k++)
                        list.Add(k);
                }
            }
            return list;
        }

        private static PrimaxBoardModel cybug;
        private static PrimaxBoardModel ralph;

        public static PrimaxBoardModel ForProductId(ushort pid) {
            switch(pid) {
                case 0x4E9A:
                    return cybug ?? (cybug = new PrimaxBoardModel("Cybug", "OMEN 17", 0x4E9A, 168, CybugKeys));
                case 0x4E9B:
                case 0x4F03:
                case 0x4F11:
                case 0x4F1E:
                    return ralph ?? (ralph = new PrimaxBoardModel("Ralph", "OMEN 16", pid, 167, RalphKeys));
                default:
                    return null;
            }
        }
    }

    // Native USB HID driver for Primax HP OMEN Per-Key RGB keyboards (VID 0x0461, mi_02, UsagePage 0xFF13).
    // Strictly RAM-only updates (never commits to flash; Guard enforces PrimaxProtocolGuard.IsAllowedCommand).
    public sealed class PrimaxPerKeyKbd : IDisposable {

        public const ushort VendorIdPrimax = 0x0461;
        private const int ReportLen = 65;
        private const byte ReportId = 0;
        private const int WriteTimeoutMs = 900;
        private const int ReadTimeoutMs = 900;
        private const int MutexWaitMs = 600;

        public readonly PrimaxBoardModel Board;
        public readonly string DevicePath;
        public string DeviceSummary { get; private set; }
        public string LastError { get; private set; } = "";
        public long LastWriteMs { get; private set; }

        private FileStream _stream;
        private Task<int> _pendingRead;
        private byte[] _pendingBuf;
        private Mutex _oghMutex;
        private bool _mutexFailed;
        private bool _lightingOn;
        private DateTime _lastLightingOnSentUtc = DateTime.MinValue;
        private DateTime _lastFrameUtc = DateTime.MinValue;
        private readonly object _ioLock = new object();

        private PrimaxPerKeyKbd(string path, PrimaxBoardModel board) {
            this.DevicePath = path;
            this.Board = board;
            this.DeviceSummary = "Primax Per-Key (" + board.Model + " " + VendorIdPrimax.ToString("X4") + ":" + board.Pid.ToString("X4") + ")";
        }

        public static PrimaxPerKeyKbd TryOpenSupported() {
            try {
                foreach(var info in EnumerateHidDevices()) {
                    if(info.VendorId != VendorIdPrimax)
                        continue;
                    var board = PrimaxBoardModel.ForProductId(info.ProductId);
                    if(board == null)
                        continue;
                    if(info.Path.IndexOf("mi_02", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    if(info.InputReportLength != ReportLen || info.OutputReportLength != ReportLen)
                        continue;

                    var dev = new PrimaxPerKeyKbd(info.Path, board);
                    try {
                        if(dev.OpenHandle() && dev.PerformHandshake())
                            return dev;
                    } catch { }
                    dev.Dispose();
                }
            } catch { }
            return null;
        }

        public bool WritePerKeyFrame(RgbColor[] perKeyColors, bool powerOn) {
            if(perKeyColors == null || perKeyColors.Length < this.Board.Keys.Length)
                return false;

            int slots = this.Board.Slots;
            byte[] r = new byte[slots];
            byte[] g = new byte[slots];
            byte[] b = new byte[slots];

            if(powerOn) {
                for(int k = 0; k < this.Board.Keys.Length; k++) {
                    RgbColor c = perKeyColors[k];
                    int[] keySlots = this.Board.Keys[k].Slots;
                    for(int s = 0; s < keySlots.Length; s++) {
                        int idx = keySlots[s];
                        if(idx >= 0 && idx < slots) {
                            r[idx] = c.R;
                            g[idx] = c.G;
                            b[idx] = c.B;
                        }
                    }
                }
            }

            lock(_ioLock) {
                var frameSw = Stopwatch.StartNew();
                try {
                    // Pace frames politely (~10 FPS max) so 9-packet USB HID writes never saturate the MCU
                    double sinceMs = (DateTime.UtcNow - _lastFrameUtc).TotalMilliseconds;
                    if(sinceMs >= 0 && sinceMs < 85)
                        Thread.Sleep((int)(85 - sinceMs));

                    bool ok = WriteChannelMapLocked(r, g, b, powerOn);
                    _lastFrameUtc = DateTime.UtcNow;
                    this.LastWriteMs = frameSw.ElapsedMilliseconds;
                    if(ok)
                        this.LastError = "";
                    return ok;
                } catch(Exception ex) {
                    // USB resume / power reset or read timeout leaves the old handle stale — reset & retry once
                    _lightingOn = false;
                    CloseHandleLocked();
                    if(!ReopenMatchingHandleLocked()) {
                        this.LastError = ex.Message;
                        return false;
                    }
                    try {
                        bool ok2 = WriteChannelMapLocked(r, g, b, powerOn);
                        _lastFrameUtc = DateTime.UtcNow;
                        this.LastWriteMs = frameSw.ElapsedMilliseconds;
                        this.LastError = ok2 ? "" : "Write retry failed";
                        return ok2;
                    } catch(Exception ex2) {
                        this.LastError = ex2.Message;
                        CloseHandleLocked();
                        return false;
                    }
                }
            }
        }

        public void TurnOff() {
            lock(_ioLock) {
                try {
                    if(_stream == null && !ReopenMatchingHandleLocked())
                        return;
                    byte[] zero = new byte[this.Board.Slots];
                    WithOghMutex(() => {
                        WriteChannelPages(PrimaxProtocolGuard.CmdWriteRed, zero);
                        WriteChannelPages(PrimaxProtocolGuard.CmdWriteGreen, zero);
                        WriteChannelPages(PrimaxProtocolGuard.CmdWriteBlue, zero);
                        SetChecked(PrimaxProtocolGuard.CmdLightingPower, 0x00, new byte[] { 0x00 }, 1);
                    });
                    _lightingOn = false;
                    this.LastError = "";
                } catch(Exception ex) {
                    this.LastError = ex.Message;
                    CloseHandleLocked();
                }
            }
        }

        private bool WriteChannelMapLocked(byte[] r, byte[] g, byte[] b, bool powerOn) {
            if(_stream == null && !ReopenMatchingHandleLocked())
                return false;

            bool needOn = powerOn && (!_lightingOn || (DateTime.UtcNow - _lastLightingOnSentUtc).TotalMilliseconds >= 2000);
            WithOghMutex(() => {
                if(needOn) {
                    SetChecked(PrimaxProtocolGuard.CmdLightingPower, 0x00, new byte[] { 0x01 }, 1);
                    _lightingOn = true;
                    _lastLightingOnSentUtc = DateTime.UtcNow;
                }

                WriteChannelPages(PrimaxProtocolGuard.CmdWriteRed, r);
                WriteChannelPages(PrimaxProtocolGuard.CmdWriteGreen, g);
                WriteChannelPages(PrimaxProtocolGuard.CmdWriteBlue, b);

                if(!powerOn && _lightingOn) {
                    SetChecked(PrimaxProtocolGuard.CmdLightingPower, 0x00, new byte[] { 0x00 }, 1);
                    _lightingOn = false;
                }
            });
            return true;
        }

        private void WriteChannelPages(byte cmd, byte[] channelBytes) {
            byte[] page = new byte[60];
            int totalSlots = this.Board.Slots;
            for(byte pageIdx = 0; pageIdx < 3; pageIdx++) {
                Array.Clear(page, 0, 60);
                int srcOff = pageIdx * 60;
                int copyLen = Math.Max(0, Math.Min(60, channelBytes.Length - srcOff));
                if(copyLen > 0)
                    Array.Copy(channelBytes, srcOff, page, 0, copyLen);
                // Crucial on Primax Cybug/Ralph firmware (e.g. FW 00.03.21.00):
                // bytes 3..4 MUST carry Board.Slots (168 / 167), otherwise MCU returns EC FA 02!
                SetChecked(cmd, pageIdx, page, totalSlots);
            }
        }

        private bool PerformHandshake() {
            byte[] info = null;
            WithOghMutex(() => {
                info = ExchangeChecked(PrimaxProtocolGuard.CmdGetDeviceInfo, 0x01, null, 0);
            });
            if(info == null || info.Length < 12)
                return false;
            if(info[4] == 0xEC && info[5] == 0xFA)
                return false;
            if(info[8] != 0x01)
                return false;

            this.DeviceSummary = string.Format("Primax Per-Key {0} ({1:X4}:{2:X4}, FW {3:X2}.{4:X2})",
                this.Board.Model, VendorIdPrimax, this.Board.Pid, info[4], info[5]);
            return true;
        }

        private void SetChecked(byte cmd, byte index, byte[] data, int declaredLen) {
            byte[] reply = ExchangeChecked(cmd, index, data, declaredLen);
            if(reply[4] == 0xEC && reply[5] == 0xAC)
                return;
            if(reply[4] == 0xEC && reply[5] == 0xFA)
                throw new IOException("Device refused command 0x" + cmd.ToString("X2"));
            throw new IOException("Missing ack for command 0x" + cmd.ToString("X2"));
        }

        private byte[] ExchangeChecked(byte cmd, byte index, byte[] data, int declaredLen) {
            byte firstByte = (data != null && data.Length > 0) ? data[0] : (byte)0;
            if(!PrimaxProtocolGuard.IsAllowedCommand(cmd, index, declaredLen, firstByte))
                throw new InvalidOperationException("Blocked disallowed Primax command 0x" + cmd.ToString("X2"));
            if(_stream == null)
                throw new IOException("HID handle closed");

            var packet = new byte[ReportLen];
            packet[0] = ReportId;
            packet[1] = cmd;
            packet[2] = index;
            packet[3] = (byte)(declaredLen & 0xFF);
            packet[4] = (byte)((declaredLen >> 8) & 0xFF);
            if(data != null)
                Array.Copy(data, 0, packet, 5, Math.Min(60, data.Length));

            if(!_stream.WriteAsync(packet, 0, ReportLen).Wait(WriteTimeoutMs))
                throw new IOException("HID write timeout");

            var sw = Stopwatch.StartNew();
            while(true) {
                if(_pendingRead == null) {
                    _pendingBuf = new byte[ReportLen];
                    _pendingRead = _stream.ReadAsync(_pendingBuf, 0, ReportLen);
                }
                int remaining = ReadTimeoutMs - (int)sw.ElapsedMilliseconds;
                if(remaining <= 0 || !_pendingRead.Wait(remaining))
                    throw new IOException("HID read timeout");

                int n = _pendingRead.Result;
                byte[] buf = _pendingBuf;
                _pendingRead = null;
                if(n < 7)
                    continue;
                // Skip unsolicited key-press events (OMEN / Fn notifications: EC BD)
                if(buf[5] == 0xEC && buf[6] == 0xBD)
                    continue;
                if(buf[1] != cmd || buf[2] != index)
                    continue;

                var reply = new byte[64];
                Array.Copy(buf, 1, reply, 0, 64);
                return reply;
            }
        }

        private void WithOghMutex(Action body) {
            if(_oghMutex == null && !_mutexFailed) {
                try {
                    _oghMutex = new Mutex(false,
                        "omen_device_vid[0461]_pid[" + this.Board.Pid.ToString("x4") + "]_interface_string[mi_02]");
                } catch {
                    _mutexFailed = true;
                }
            }

            bool held = false;
            if(_oghMutex != null) {
                try { held = _oghMutex.WaitOne(MutexWaitMs); }
                catch(AbandonedMutexException) { held = true; }
                catch { }
            }

            try {
                body();
            } finally {
                if(held)
                    try { _oghMutex.ReleaseMutex(); } catch { }
            }
        }

        private bool OpenHandle() {
            return OpenPath(this.DevicePath);
        }

        private bool ReopenMatchingHandleLocked() {
            CloseHandleLocked();
            foreach(var info in EnumerateHidDevices()) {
                if(info.VendorId == VendorIdPrimax && info.ProductId == this.Board.Pid
                    && info.Path.IndexOf("mi_02", StringComparison.OrdinalIgnoreCase) >= 0
                    && info.InputReportLength == ReportLen && info.OutputReportLength == ReportLen) {
                    if(OpenPath(info.Path))
                        return true;
                }
            }
            return false;
        }

        private bool OpenPath(string path) {
            const uint GENERIC_READ = 0x80000000;
            const uint GENERIC_WRITE = 0x40000000;
            const uint FILE_SHARE_READ = 1;
            const uint FILE_SHARE_WRITE = 2;
            const uint OPEN_EXISTING = 3;
            const uint FILE_FLAG_OVERLAPPED = 0x40000000;

            SafeFileHandle h = NativeCreateFile(
                path,
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);

            if(h == null || h.IsInvalid) {
                h?.Dispose();
                return false;
            }

            try {
                _stream = new FileStream(h, FileAccess.ReadWrite, ReportLen, isAsync: true);
                return true;
            } catch {
                h.Dispose();
                return false;
            }
        }

        private void CloseHandleLocked() {
            _pendingRead = null;
            _pendingBuf = null;
            try { _stream?.Dispose(); } catch { }
            _stream = null;
        }

        public void Dispose() {
            lock(_ioLock) {
                CloseHandleLocked();
            }
            try { _oghMutex?.Dispose(); } catch { }
            _oghMutex = null;
        }

        #region HID Enumeration P/Invoke
        private struct HidInfo {
            public string Path;
            public ushort VendorId;
            public ushort ProductId;
            public int InputReportLength;
            public int OutputReportLength;
        }

        private static List<HidInfo> EnumerateHidDevices() {
            var list = new List<HidInfo>();
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);

            const uint DIGCF_PRESENT = 0x02;
            const uint DIGCF_DEVICEINTERFACE = 0x10;
            IntPtr devSet = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if(devSet == IntPtr.Zero || devSet == new IntPtr(-1))
                return list;

            try {
                var ifData = new SP_DEVICE_INTERFACE_DATA {
                    cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA))
                };
                for(uint idx = 0; SetupDiEnumDeviceInterfaces(devSet, IntPtr.Zero, ref hidGuid, idx, ref ifData); idx++) {
                    uint req = 0;
                    SetupDiGetDeviceInterfaceDetail(devSet, ref ifData, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if(req == 0)
                        continue;

                    IntPtr detail = Marshal.AllocHGlobal((int)req);
                    try {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if(!SetupDiGetDeviceInterfaceDetail(devSet, ref ifData, detail, req, out req, IntPtr.Zero))
                            continue;
                        string path = Marshal.PtrToStringAuto(IntPtr.Add(detail, 4));
                        if(string.IsNullOrEmpty(path))
                            continue;

                        using(SafeFileHandle h = NativeCreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
                            if(h == null || h.IsInvalid)
                                continue;
                            HIDD_ATTRIBUTES attrs = new HIDD_ATTRIBUTES {
                                Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES))
                            };
                            if(!HidD_GetAttributes(h, ref attrs))
                                continue;

                            IntPtr ppd;
                            if(HidD_GetPreparsedData(h, out ppd)) {
                                try {
                                    HIDP_CAPS caps;
                                    if(HidP_GetCaps(ppd, out caps) == 0x00110000) {
                                        list.Add(new HidInfo {
                                            Path = path,
                                            VendorId = attrs.VendorID,
                                            ProductId = attrs.ProductID,
                                            InputReportLength = caps.InputReportByteLength,
                                            OutputReportLength = caps.OutputReportByteLength
                                        });
                                    }
                                } finally {
                                    HidD_FreePreparsedData(ppd);
                                }
                            }
                        }
                    } finally {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            } finally {
                SetupDiDestroyDeviceInfoList(devSet);
            }

            return list;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", EntryPoint = "CreateFile", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle NativeCreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);
        #endregion
    }

}
