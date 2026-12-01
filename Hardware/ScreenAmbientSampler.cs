  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OmenMon.Library;

namespace OmenMon.Hardware {

    // Ultra-lightweight GDI desktop downsampler for Ambient Screen RGB Sync.
    // Reuses one 16x9 Bitmap + byte buffer (zero per-frame heap allocations), and is ONLY
    // instantiated/allocated when Ambient or Hybrid mode is actively running.
    public sealed class ScreenAmbientSampler : IDisposable {

        public const int GridCols = 16;
        public const int GridRows = 9;

        private const int SRCCOPY = 0x00CC0020;
        private const int HALFTONE = 4;

        private readonly Bitmap _smallBmp;
        private readonly byte[] _bgraBytes;
        private readonly RgbColor[] _samples;
        private bool _disposed;

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(IntPtr hdc, int mode);

        [DllImport("gdi32.dll")]
        private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr lppt);

        [DllImport("gdi32.dll")]
        private static extern bool StretchBlt(
            IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest,
            IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, int rop);

        public ScreenAmbientSampler() {
            _smallBmp = new Bitmap(GridCols, GridRows, PixelFormat.Format32bppRgb);
            _bgraBytes = new byte[GridCols * GridRows * 4];
            _samples = new RgbColor[GridCols * GridRows];
        }

        public RgbColor[] CaptureGrid() {
            if(_disposed)
                return _samples;

            Rectangle bounds = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.Bounds
                : new Rectangle(0, 0, 1920, 1080);

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if(screenDc != IntPtr.Zero) {
                try {
                    using(Graphics g = Graphics.FromImage(_smallBmp)) {
                        IntPtr destDc = g.GetHdc();
                        try {
                            SetStretchBltMode(destDc, HALFTONE);
                            SetBrushOrgEx(destDc, 0, 0, IntPtr.Zero);
                            StretchBlt(
                                destDc, 0, 0, GridCols, GridRows,
                                screenDc, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                                SRCCOPY);
                        } finally {
                            g.ReleaseHdc(destDc);
                        }
                    }
                } finally {
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }

            BitmapData bd = _smallBmp.LockBits(
                new Rectangle(0, 0, GridCols, GridRows),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppRgb);
            try {
                int totalBytes = GridCols * GridRows * 4;
                if(bd.Stride == GridCols * 4) {
                    Marshal.Copy(bd.Scan0, _bgraBytes, 0, totalBytes);
                } else {
                    for(int y = 0; y < GridRows; y++)
                        Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), _bgraBytes, y * GridCols * 4, GridCols * 4);
                }
            } finally {
                _smallBmp.UnlockBits(bd);
            }

            for(int i = 0; i < _samples.Length; i++) {
                int p = i * 4;
                _samples[i] = new RgbColor(_bgraBytes[p + 2], _bgraBytes[p + 1], _bgraBytes[p]);
            }
            return _samples;
        }

        public void Dispose() {
            if(_disposed)
                return;
            _disposed = true;
            try { _smallBmp?.Dispose(); } catch { }
        }
    }

}
