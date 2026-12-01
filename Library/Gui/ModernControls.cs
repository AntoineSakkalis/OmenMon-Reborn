  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OmenMon.AppGui;
using OmenMon.Hardware;

namespace OmenMon.Library.Gui {

    // Fluent-inspired elevated rounded card container replacing raw FixedSingle panels.
    public class RoundedCard : Panel {

        public int CornerRadius { get; set; } = 10;
        public string Title {
            get => _title;
            set { _title = value ?? ""; Invalidate(); }
        }
        public string Subtitle {
            get => _subtitle;
            set { _subtitle = value ?? ""; Invalidate(); }
        }
        public bool Highlighted {
            get => _highlighted;
            set { _highlighted = value; Invalidate(); }
        }
        public Color CustomAccentColor { get; set; } = Color.Empty;
        public bool UseSurfaceFill { get; set; } = false;

        private string _title = "";
        private string _subtitle = "";
        private bool _highlighted;
        private bool _hovered;

        public RoundedCard() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.BackColor = Color.Transparent;
        }

        public bool InteractiveHover { get; set; } = false;

        protected override void OnMouseEnter(EventArgs e) {
            base.OnMouseEnter(e);
            if(InteractiveHover) { _hovered = true; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) {
            base.OnMouseLeave(e);
            if(InteractiveHover) { _hovered = false; Invalidate(); }
        }

        protected override void OnPaintBackground(PaintEventArgs e) {
            base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Math.Max(2, this.Width - 1), Math.Max(2, this.Height - 1));
            Color fill = _highlighted ? p.ActiveCardBg
                : (UseSurfaceFill ? (_hovered ? p.SurfaceHover : p.Surface)
                    : (_hovered ? p.Surface : p.CardBg));
            Color border = _highlighted
                ? (CustomAccentColor.IsEmpty ? p.AccentBlue : CustomAccentColor)
                : (_hovered ? p.BorderStrong : p.Border);

            using(GraphicsPath path = HubTheme.RoundedRect(rect, CornerRadius)) {
                using(var br = new SolidBrush(fill))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(border, _highlighted ? 1.6f : 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            if(!string.IsNullOrEmpty(_title)) {
                using(var fTitle = HubTheme.MakeFont(9.5f, FontStyle.Bold))
                using(var brTitle = new SolidBrush(p.Text)) {
                    e.Graphics.DrawString(_title, fTitle, brTitle, new PointF(14, 11));
                }
            }
            if(!string.IsNullOrEmpty(_subtitle)) {
                using(var fSub = HubTheme.MakeFont(8.2f, FontStyle.Regular))
                using(var brSub = new SolidBrush(p.TextMuted)) {
                    var fmt = new StringFormat { Alignment = StringAlignment.Far };
                    e.Graphics.DrawString(_subtitle, fSub, brSub, new PointF(this.Width - 14, 12), fmt);
                }
            }

            base.OnPaint(e);
        }
    }

    // Sleek rounded pill/chip button with smooth Selected + Accent states.
    public class PillButton : Control {

        public int CornerRadius { get; set; } = 8;
        public bool Selected {
            get => _selected;
            set { if(_selected != value) { _selected = value; Invalidate(); } }
        }
        public Color AccentColor {
            get => _accent;
            set { _accent = value; Invalidate(); }
        }
        public bool IsPrimarySolid {
            get => _isPrimarySolid;
            set { _isPrimarySolid = value; Invalidate(); }
        }

        private bool _selected;
        private bool _hovered;
        private bool _pressed;
        private Color _accent = Color.Empty;
        private bool _isPrimarySolid;

        public PillButton() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.Cursor = Cursors.Hand;
            this.Font = HubTheme.MakeFont(8.8f, FontStyle.Bold);
            this.Size = new Size(100, 32);
            this.BackColor = Color.Transparent;
        }

        protected override void OnTextChanged(EventArgs e) {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e) {
            base.OnEnabledChanged(e);
            this.Cursor = this.Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if(e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color accent = _accent.IsEmpty ? p.AccentBlue : _accent;
            var rect = new Rectangle(1, 1, Math.Max(2, this.Width - 3), Math.Max(2, this.Height - 3));

            Color bg;
            Color fg;
            Color border;

            if(!this.Enabled) {
                bg = p.Surface;
                fg = p.TextDim;
                border = p.Border;
            } else if(_selected || _isPrimarySolid) {
                bg = _pressed ? ControlPaint.Dark(accent, 0.12f)
                    : (_hovered ? ControlPaint.Light(accent, 0.12f) : accent);
                fg = Color.White;
                border = bg;
            } else {
                bg = _pressed ? p.Border : (_hovered ? p.SurfaceHover : p.Surface);
                fg = p.Text;
                border = _hovered && !_accent.IsEmpty ? accent : p.Border;
            }

            using(GraphicsPath path = HubTheme.RoundedRect(rect, CornerRadius)) {
                using(var br = new SolidBrush(bg))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(border, 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            var textFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, this.Text ?? "", this.Font, rect, fg, textFlags);
        }
    }

    // Custom flat rounded slider replacing ugly Win32 TrackBar with no clashing grey chrome.
    public class ModernSlider : Control {

        public event EventHandler ValueChanged;

        private int _min = 0;
        private int _max = 100;
        private int _val = 0;
        private int _smallChange = 5;
        private Color _accentColor = Color.Empty;
        private bool _dragging;
        private bool _hoverThumb;

        public int Minimum {
            get => _min;
            set { _min = value; if(_val < _min) Value = _min; Invalidate(); }
        }
        public int Maximum {
            get => _max;
            set { _max = value; if(_val > _max) Value = _max; Invalidate(); }
        }
        public int SmallChange {
            get => _smallChange;
            set => _smallChange = Math.Max(1, value);
        }
        public Color AccentColor {
            get => _accentColor;
            set { _accentColor = value; Invalidate(); }
        }

        public int Value {
            get => _val;
            set {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if(_val != clamped) {
                    _val = clamped;
                    Invalidate();
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public void SetValueSilent(int value) {
            int clamped = Math.Max(_min, Math.Min(_max, value));
            if(_val != clamped) {
                _val = clamped;
                Invalidate();
            }
        }

        public ModernSlider() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.Cursor = Cursors.Hand;
            this.Size = new Size(360, 28);
            this.BackColor = Color.Transparent;
        }

        protected override void OnEnabledChanged(EventArgs e) {
            base.OnEnabledChanged(e);
            this.Cursor = this.Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if(!this.Enabled || e.Button != MouseButtons.Left)
                return;
            _dragging = true;
            this.Focus();
            UpdateFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if(!this.Enabled) return;
            if(_dragging) {
                UpdateFromX(e.X);
            } else if(!_hoverThumb) {
                _hoverThumb = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);
            if(_dragging) { _dragging = false; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) {
            base.OnMouseLeave(e);
            _hoverThumb = false;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);
            if(!this.Enabled) return;
            this.Value += e.Delta > 0 ? _smallChange : -_smallChange;
        }

        private void UpdateFromX(int mouseX) {
            int pad = 10;
            int trackW = Math.Max(1, this.Width - pad * 2);
            double ratio = (double)(mouseX - pad) / trackW;
            if(ratio < 0) ratio = 0;
            if(ratio > 1) ratio = 1;
            int raw = (int)Math.Round(_min + ratio * (_max - _min));
            // Snap gently to SmallChange grid unless at endpoints
            if(_smallChange > 1 && raw > _min && raw < _max) {
                int snapped = (int)Math.Round((double)raw / _smallChange) * _smallChange;
                raw = Math.Max(_min, Math.Min(_max, snapped));
            }
            this.Value = raw;
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int pad = 10;
            int trackH = 6;
            int trackY = (this.Height - trackH) / 2;
            int trackW = Math.Max(8, this.Width - pad * 2);

            Color accent = !this.Enabled ? p.TextDim : (_accentColor.IsEmpty ? p.AccentBlue : _accentColor);

            using(GraphicsPath trackPath = HubTheme.RoundedRect(new Rectangle(pad, trackY, trackW, trackH), 3))
            using(var brTrack = new SolidBrush(p.SliderTrack))
                e.Graphics.FillPath(brTrack, trackPath);

            double frac = _max > _min ? (double)(_val - _min) / (_max - _min) : 0.0;
            int fillX = pad;
            int fillW;
            if(_min < 0 && _max > 0) {
                double zeroFrac = (double)(0 - _min) / (_max - _min);
                int zx = pad + (int)Math.Round(zeroFrac * trackW);
                int vx = pad + (int)Math.Round(frac * trackW);
                fillX = Math.Min(zx, vx);
                fillW = Math.Abs(vx - zx);
            } else {
                fillW = (int)Math.Round(frac * trackW);
            }

            if(fillW >= 2) {
                using(GraphicsPath fillPath = HubTheme.RoundedRect(new Rectangle(fillX, trackY, fillW, trackH), 3))
                using(var brFill = new SolidBrush(accent))
                    e.Graphics.FillPath(brFill, fillPath);
            }

            int thumbX = pad + (int)Math.Round(frac * trackW);
            int thumbR = (_dragging || _hoverThumb) ? 8 : 7;
            var thumbRect = new Rectangle(thumbX - thumbR, (this.Height / 2) - thumbR, thumbR * 2, thumbR * 2);
            using(var brThumb = new SolidBrush(p.SliderThumb))
                e.Graphics.FillEllipse(brThumb, thumbRect);
            using(var penThumb = new Pen(accent, 2.2f))
                e.Graphics.DrawEllipse(penThumb, thumbRect);
        }
    }

    // Sleek rounded horizontal progress bar for fan speed %.
    public class ModernProgressBar : Control {

        private int _val;
        public int Value {
            get => _val;
            set {
                int v = Math.Max(0, Math.Min(100, value));
                if(_val != v) { _val = v; Invalidate(); }
            }
        }
        public Color GradientStart { get; set; } = Color.Empty;
        public Color GradientEnd { get; set; } = Color.Empty;

        public ModernProgressBar() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.Size = new Size(320, 10);
            this.BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var full = new Rectangle(0, 0, Math.Max(4, this.Width - 1), Math.Max(4, this.Height - 1));
            int rad = Math.Max(2, full.Height / 2);

            using(var path = HubTheme.RoundedRect(full, rad))
            using(var br = new SolidBrush(p.SliderTrack))
                e.Graphics.FillPath(br, path);

            int fillW = (int)Math.Round((_val / 100.0) * full.Width);
            if(fillW >= 4) {
                var fillRect = new Rectangle(0, 0, fillW, full.Height);
                Color c1 = GradientStart.IsEmpty ? p.AccentCyan : GradientStart;
                Color c2 = GradientEnd.IsEmpty ? p.AccentBlue : GradientEnd;
                using(var path = HubTheme.RoundedRect(fillRect, rad))
                using(var lg = new LinearGradientBrush(fillRect, c1, c2, LinearGradientMode.Horizontal))
                    e.Graphics.FillPath(lg, path);
            }
        }
    }

    // Live per-key / 4-zone rounded keyboard visualizer. Renders at zero cost unless Tab 4 is visible.
    public class KeyboardPreviewControl : Control {

        public PrimaxBoardModel PerKeyBoard {
            get => _board;
            set { _board = value; Invalidate(); }
        }

        private PrimaxBoardModel _board;
        private RgbColor[] _colors = new RgbColor[0];

        public KeyboardPreviewControl() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.BackColor = Color.Transparent;
            this.Size = new Size(460, 175);
        }

        public void UpdateColors(RgbColor[] colors) {
            _colors = colors ?? new RgbColor[0];
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var chassis = new Rectangle(0, 0, Math.Max(10, this.Width - 1), Math.Max(10, this.Height - 1));
            using(var path = HubTheme.RoundedRect(chassis, 10)) {
                using(var br = new SolidBrush(p.IsDark ? Color.FromArgb(14, 17, 23) : Color.FromArgb(30, 36, 48)))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(p.Border, 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            if(_board != null && _board.Keys.Length > 0) {
                DrawPerKey(_board, e.Graphics, p);
            } else {
                DrawFourZone(e.Graphics, p);
            }
        }

        private void DrawPerKey(PrimaxBoardModel board, Graphics g, ThemePalette p) {
            float maxRight = 1f, maxRow = 6f;
            for(int i = 0; i < board.Keys.Length; i++) {
                float r = board.Keys[i].DrawX + board.Keys[i].DrawW;
                if(r > maxRight) maxRight = r;
                if(board.Keys[i].DrawY + 1 > maxRow) maxRow = board.Keys[i].DrawY + 1;
            }

            float padX = 14f, padY = 12f;
            float availW = Math.Max(20f, this.Width - padX * 2);
            float availH = Math.Max(20f, this.Height - padY * 2);
            float unitW = availW / maxRight;
            float unitH = availH / maxRow;
            float gap = Math.Max(2f, unitW * 0.14f);

            for(int i = 0; i < board.Keys.Length; i++) {
                var k = board.Keys[i];
                float x = padX + k.DrawX * unitW;
                float y = padY + k.DrawY * unitH;
                float w = Math.Max(4f, k.DrawW * unitW - gap);
                float h = Math.Max(4f, unitH - gap * 1.15f);

                RgbColor rc = i < _colors.Length ? _colors[i] : RgbColor.Black;
                Color fill = (rc.R + rc.G + rc.B == 0)
                    ? Color.FromArgb(40, 48, 62)
                    : Color.FromArgb(rc.R, rc.G, rc.B);

                var kr = new Rectangle((int)x, (int)y, (int)w, (int)h);
                using(var kp = HubTheme.RoundedRect(kr, 3)) {
                    using(var br = new SolidBrush(fill))
                        g.FillPath(br, kp);
                }
            }
        }

        private void DrawFourZone(Graphics g, ThemePalette p) {
            string[] names = { "Left", "Middle", "Right", "WASD" };
            int[] colorIdx = { 2, 1, 0, 3 };
            int pad = 14;
            int gap = 8;
            int w = (this.Width - pad * 2 - gap * 3) / 4;
            int h = this.Height - pad * 2;
            for(int i = 0; i < 4; i++) {
                int ci = colorIdx[i];
                RgbColor rc = ci < _colors.Length ? _colors[ci] : RgbColor.Black;
                Color c = (rc.R + rc.G + rc.B == 0) ? Color.FromArgb(40, 48, 62) : Color.FromArgb(rc.R, rc.G, rc.B);
                var zr = new Rectangle(pad + i * (w + gap), pad, w, h);
                using(var path = HubTheme.RoundedRect(zr, 8)) {
                    using(var br = new SolidBrush(c))
                        g.FillPath(br, path);
                    using(var f = HubTheme.MakeFont(8.5f, FontStyle.Bold)) {
                        int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                        TextRenderer.DrawText(g, names[i], f, zr, lum > 135 ? Color.Black : Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
            }
        }
    }

}
