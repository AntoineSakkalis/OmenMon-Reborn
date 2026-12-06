  //\\   OmenMon: Hardware Monitoring & Control Utility
 //  \\  Copyright © 2023-2026 Piotr Szczepański & Contributors * License: GPL3
     //  https://omenmon.github.io/

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OmenMon.AppGui;
using OmenMon.External;
using OmenMon.Hardware;

namespace OmenMon.Library.Gui {

    internal static class DpiHelper {
        private static float? _systemDpi;

        public static float SystemDpi {
            get {
                if(_systemDpi.HasValue)
                    return _systemDpi.Value;
                float dpi = 96f;
                try {
                    uint sys = User32.GetDpiForSystem();
                    if(sys >= 96)
                        dpi = sys;
                } catch {
                    try {
                        using(Graphics g = Graphics.FromHwnd(IntPtr.Zero)) {
                            if(g.DpiX >= 96f)
                                dpi = g.DpiX;
                        }
                    } catch { }
                }
                _systemDpi = dpi;
                return dpi;
            }
        }

        public static float ScaleOf(Control c) {
            try {
                if(c != null && c.IsHandleCreated) {
                    uint winDpi = User32.GetDpiForWindow(c.Handle);
                    if(winDpi >= 96)
                        return Math.Max(1f, winDpi / 96f);
                }
            } catch { }
            try {
                if(c != null && c.DeviceDpi > 96)
                    return Math.Max(1f, c.DeviceDpi / 96f);
            } catch { }
            return Math.Max(1f, SystemDpi / 96f);
        }

        public static int ScalePx(Control c, int px) {
            return (int)Math.Round(px * ScaleOf(c));
        }
    }

    // Fluent elevated rounded card container replacing raw Win32 borders.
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
        public bool InteractiveHover { get; set; } = false;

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

        protected override void OnMouseEnter(EventArgs e) {
            base.OnMouseEnter(e);
            if(InteractiveHover) { _hovered = true; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) {
            base.OnMouseLeave(e);
            if(InteractiveHover) { _hovered = false; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float sc = DpiHelper.ScaleOf(this);

            int rad = (int)Math.Round(CornerRadius * sc);
            var rect = new Rectangle(0, 0, Math.Max(4, this.Width - 1), Math.Max(4, this.Height - 1));
            Color fill = _highlighted ? p.ActiveCardBg
                : (UseSurfaceFill ? (_hovered ? p.SurfaceHover : p.Surface)
                    : (_hovered ? p.Surface : p.CardBg));
            Color border = _highlighted
                ? (CustomAccentColor.IsEmpty ? p.AccentBlue : CustomAccentColor)
                : (_hovered ? p.BorderStrong : p.Border);

            using(GraphicsPath path = HubTheme.RoundedRect(rect, rad)) {
                using(var br = new SolidBrush(fill))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(border, _highlighted ? 1.8f : 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            int padX = (int)Math.Round(16 * sc);
            int padY = (int)Math.Round(12 * sc);

            if(!string.IsNullOrEmpty(_title)) {
                using(var fTitle = HubTheme.MakeFont(10f, FontStyle.Bold))
                using(var brTitle = new SolidBrush(p.Text))
                    e.Graphics.DrawString(_title, fTitle, brTitle, new PointF(padX, padY));
            }
            if(!string.IsNullOrEmpty(_subtitle)) {
                using(var fSub = HubTheme.MakeFont(8.4f, FontStyle.Regular))
                using(var brSub = new SolidBrush(p.TextMuted))
                using(var fmt = new StringFormat { Alignment = StringAlignment.Far }) {
                    e.Graphics.DrawString(_subtitle, fSub, brSub, new PointF(this.Width - padX, padY + 2), fmt);
                }
            }

            base.OnPaint(e);
        }
    }

    // Non-interactive rounded display badge (no hover cursor so humans know it is read-only telemetry).
    public class StatPill : Control {
        public Color CustomAccentColor {
            get => _accent;
            set { _accent = value; Invalidate(); }
        }
        public string Label {
            get => _label;
            set { _label = value ?? ""; Invalidate(); }
        }
        public string ValueText {
            get => _val;
            set { _val = value ?? ""; Invalidate(); }
        }
        private Color _accent = Color.Empty;
        private string _label = "";
        private string _val = "";

        public StatPill() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.BackColor = Color.Transparent;
            this.Size = new Size(190, 42);
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            float sc = DpiHelper.ScaleOf(this);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(1, 1, Math.Max(4, this.Width - 3), Math.Max(4, this.Height - 3));
            using(var path = HubTheme.RoundedRect(rect, (int)(8 * sc))) {
                using(var br = new SolidBrush(p.Surface))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(p.Border, 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            Color valCol = _accent.IsEmpty ? p.Text : _accent;
            int pad = (int)(10 * sc);
            var rTop = new Rectangle(pad, (int)(4 * sc), Math.Max(10, this.Width - pad * 2), (int)(16 * sc));
            var rBot = new Rectangle(pad, (int)(19 * sc), Math.Max(10, this.Width - pad * 2), (int)(20 * sc));

            using(var fLbl = HubTheme.MakeFont(7.6f, FontStyle.Regular))
            using(var fVal = HubTheme.MakeFont(8.5f, FontStyle.Bold)) {
                TextRenderer.DrawText(e.Graphics, _label, fLbl, rTop, p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, _val, fVal, rBot, valCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Left sidebar navigation button with active 3px pill accent indicator.
    public class NavSidebarItem : Control {
        public string Glyph { get; set; } = "●";
        public string Caption {
            get => this.Text;
            set => this.Text = value ?? "";
        }
        public string Description {
            get => _desc;
            set { _desc = value ?? ""; Invalidate(); }
        }
        public bool Selected {
            get => _selected;
            set { if(_selected != value) { _selected = value; Invalidate(); } }
        }

        private string _desc = "";
        private bool _selected;
        private bool _hovered;

        public NavSidebarItem() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
            this.Size = new Size(196, 50);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            float sc = DpiHelper.ScaleOf(this);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(2, 1, Math.Max(6, this.Width - 5), Math.Max(6, this.Height - 3));
            if(_selected || _hovered) {
                Color bg = _selected ? p.ActiveCardBg : p.Surface;
                using(var path = HubTheme.RoundedRect(rect, (int)(8 * sc)))
                using(var br = new SolidBrush(bg))
                    e.Graphics.FillPath(br, path);
                if(_selected) {
                    using(var path = HubTheme.RoundedRect(rect, (int)(8 * sc)))
                    using(var pen = new Pen(p.BorderStrong, 1f))
                        e.Graphics.DrawPath(pen, path);
                }
            }

            if(_selected) {
                int barW = Math.Max(3, (int)(3.5f * sc));
                int barH = Math.Max(14, (int)(22 * sc));
                int barY = (this.Height - barH) / 2;
                var pill = new Rectangle((int)(5 * sc), barY, barW, barH);
                using(var gp = HubTheme.RoundedRect(pill, 2))
                using(var br = new SolidBrush(p.AccentBlue))
                    e.Graphics.FillPath(br, gp);
            }

            int glyphW = (int)(28 * sc);
            int glyphX = (int)(12 * sc);
            var rGlyph = new Rectangle(glyphX, 0, glyphW, this.Height);
            using(var fG = HubTheme.MakeFont(11.5f, FontStyle.Regular)) {
                TextRenderer.DrawText(e.Graphics, this.Glyph, fG, rGlyph, _selected ? p.AccentBlue : p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            int txtX = glyphX + glyphW + (int)(4 * sc);
            int txtW = Math.Max(20, this.Width - txtX - (int)(8 * sc));
            bool hasDesc = !string.IsNullOrEmpty(_desc);
            var rTitle = new Rectangle(txtX, hasDesc ? (int)(6 * sc) : 0, txtW, hasDesc ? (int)(20 * sc) : this.Height);
            using(var fT = HubTheme.MakeFont(9.4f, _selected ? FontStyle.Bold : FontStyle.Regular)) {
                TextRenderer.DrawText(e.Graphics, this.Text ?? "", fT, rTitle, _selected ? p.Text : p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if(hasDesc) {
                var rDesc = new Rectangle(txtX, (int)(26 * sc), txtW, (int)(16 * sc));
                using(var fD = HubTheme.MakeFont(7.6f, FontStyle.Regular)) {
                    TextRenderer.DrawText(e.Graphics, _desc, fD, rDesc, p.TextDim,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    // Clean Fluent Windows 11 pill toggle switch replacing legacy checkbox squares.
    public class ModernToggleSwitch : Control {

        public event EventHandler CheckedChanged;

        private bool _checked;
        private bool _hovered;

        public bool Checked {
            get => _checked;
            set {
                if(_checked != value) {
                    _checked = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public void SetCheckedSilent(bool value) {
            if(_checked != value) {
                _checked = value;
                Invalidate();
            }
        }

        public ModernToggleSwitch() {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
            this.Size = new Size(46, 24);
        }

        protected override void OnEnabledChanged(EventArgs e) {
            base.OnEnabledChanged(e);
            this.Cursor = this.Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnClick(EventArgs e) {
            base.OnClick(e);
            if(this.Enabled)
                this.Checked = !this.Checked;
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            float sc = DpiHelper.ScaleOf(this);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int w = Math.Max(28, (int)Math.Round(42 * sc));
            int h = Math.Max(16, (int)Math.Round(22 * sc));
            int x = (this.Width - w) / 2;
            int y = (this.Height - h) / 2;
            var track = new Rectangle(x, y, w, h);

            Color fill;
            Color border;
            Color knob;
            if(!this.Enabled) {
                fill = p.Surface;
                border = p.Border;
                knob = p.TextDim;
            } else if(_checked) {
                fill = _hovered ? ControlPaint.Light(p.AccentBlue, 0.1f) : p.AccentBlue;
                border = fill;
                knob = Color.White;
            } else {
                fill = _hovered ? p.SurfaceHover : p.Surface;
                border = p.BorderStrong;
                knob = p.TextMuted;
            }

            using(var path = HubTheme.RoundedRect(track, h / 2)) {
                using(var br = new SolidBrush(fill))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(border, 1.2f))
                    e.Graphics.DrawPath(pen, path);
            }

            int pad = Math.Max(3, (int)(3.5f * sc));
            int d = h - pad * 2;
            int kx = _checked ? (x + w - pad - d) : (x + pad);
            using(var brKnob = new SolidBrush(knob))
                e.Graphics.FillEllipse(brKnob, kx, y + pad, d, d);
        }
    }

    // Sleek theme-aware numeric stepper (- [value] +) replacing ugly Win32 NumericUpDown.
    public class ValueStepper : Panel {

        public event EventHandler ValueChanged;

        private int _min = 0;
        private int _max = 100;
        private int _val = 0;
        private int _step = 5;
        private string _suffix = "";
        private readonly PillButton _btnMinus;
        private readonly PillButton _btnPlus;
        private readonly TextBox _txtVal;
        private bool _updatingText;

        public int Minimum { get => _min; set { _min = value; Value = Math.Max(_min, _val); } }
        public int Maximum { get => _max; set { _max = value; Value = Math.Min(_max, _val); } }
        public int Increment { get => _step; set => _step = Math.Max(1, value); }
        public string Suffix { get => _suffix; set { _suffix = value ?? ""; SyncText(); } }

        public void CommitPendingText() {
            CommitText();
        }

        public int Value {
            get {
                if(_txtVal != null && _txtVal.Focused && !_updatingText)
                    CommitText();
                return _val;
            }
            set {
                int c = Math.Max(_min, Math.Min(_max, value));
                if(_val != c) {
                    _val = c;
                    SyncText();
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                } else {
                    SyncText();
                }
            }
        }

        public void SetValueSilent(int value) {
            _val = Math.Max(_min, Math.Min(_max, value));
            SyncText();
        }

        public ValueStepper() {
            ThemePalette p = HubTheme.Current;
            this.BackColor = p.InputBg;

            _btnMinus = new PillButton { Text = "−", CornerRadius = 6, Font = HubTheme.MakeFont(10f, FontStyle.Bold) };
            _btnPlus  = new PillButton { Text = "+", CornerRadius = 6, Font = HubTheme.MakeFont(10f, FontStyle.Bold) };
            _txtVal   = new TextBox {
                BorderStyle = BorderStyle.None,
                BackColor = p.InputBg,
                ForeColor = p.Text,
                Font = HubTheme.MakeFont(8.5f, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center
            };

            _btnMinus.Click += (s, e) => this.Value -= _step;
            _btnPlus.Click  += (s, e) => this.Value += _step;
            _txtVal.Leave += (s, e) => CommitText();
            _txtVal.KeyDown += (s, e) => {
                if(e.KeyCode == Keys.Enter) {
                    e.SuppressKeyPress = true;
                    CommitText();
                }
            };

            this.Controls.Add(_btnMinus);
            this.Controls.Add(_txtVal);
            this.Controls.Add(_btnPlus);

            this.Size = new Size(132, 32);
            ApplyThemeColors();
            LayoutChildren();
            SyncText();
        }

        protected override void OnEnabledChanged(EventArgs e) {
            base.OnEnabledChanged(e);
            if(_btnMinus == null || _btnPlus == null || _txtVal == null)
                return;
            _btnMinus.Enabled = this.Enabled;
            _btnPlus.Enabled  = this.Enabled;
            _txtVal.ReadOnly  = !this.Enabled;
            _txtVal.TabStop   = this.Enabled;
            ApplyThemeColors();
        }

        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            LayoutChildren();
        }

        public void ApplyThemeColors() {
            ThemePalette p = HubTheme.Current;
            this.BackColor = p.InputBg;
            if(_txtVal != null) {
                _txtVal.BackColor = p.InputBg;
                _txtVal.ForeColor = this.Enabled ? p.Text : p.TextDim;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            ThemePalette p = HubTheme.Current;
            using(var pen = new Pen(p.Border, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1));
        }

        private void LayoutChildren() {
            if(_btnMinus == null || _btnPlus == null || _txtVal == null)
                return;
            int btnW = Math.Max(26, Math.Min(34, this.Height - 4));
            _btnMinus.SetBounds(2, 2, btnW, this.Height - 4);
            _btnPlus.SetBounds(this.Width - btnW - 2, 2, btnW, this.Height - 4);
            int txW = Math.Max(20, this.Width - btnW * 2 - 8);
            int ty = Math.Max(2, (this.Height - _txtVal.PreferredHeight) / 2);
            _txtVal.SetBounds(btnW + 4, ty, txW, this.Height - 6);
        }

        private void SyncText() {
            if(_updatingText || _txtVal == null) return;
            _updatingText = true;
            try {
                string sign = (_min < 0 && _val > 0) ? "+" : "";
                _txtVal.Text = sign + _val + _suffix;
            } finally {
                _updatingText = false;
            }
        }

        private void CommitText() {
            if(_updatingText || _txtVal == null) return;
            string s = (_txtVal.Text ?? "").Trim();
            if(!string.IsNullOrEmpty(_suffix) && s.EndsWith(_suffix, StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - _suffix.Length).Trim();
            int parsed;
            if(int.TryParse(s, out parsed))
                this.Value = parsed;
            else
                SyncText();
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
        public Color SwatchColor {
            get => _swatch;
            set { _swatch = value; Invalidate(); }
        }

        private bool _selected;
        private bool _hovered;
        private bool _pressed;
        private Color _accent = Color.Empty;
        private bool _isPrimarySolid;
        private Color _swatch = Color.Empty;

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

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) {
            base.OnEnabledChanged(e);
            this.Cursor = this.Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if(e.Button == MouseButtons.Left) {
                if(this.CanFocus) this.Focus();
                _pressed = true;
                Invalidate();
            }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            float sc = DpiHelper.ScaleOf(this);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color accent = _accent.IsEmpty ? p.AccentBlue : _accent;
            var rect = new Rectangle(1, 1, Math.Max(2, this.Width - 3), Math.Max(2, this.Height - 3));

            Color bg, fg, border;
            if(!this.Enabled) {
                if(_isPrimarySolid && !_accent.IsEmpty) {
                    bg = Color.FromArgb(95, accent);
                    fg = p.TextDim;
                    border = p.Border;
                } else {
                    bg = p.Surface;
                    fg = p.TextDim;
                    border = p.Border;
                }
            } else if(_selected || _isPrimarySolid) {
                bg = _pressed ? ControlPaint.Dark(accent, 0.12f)
                    : (_hovered ? ControlPaint.Light(accent, 0.12f) : accent);
                fg = Color.White;
                border = _selected && _isPrimarySolid ? Color.White : bg;
            } else {
                bg = _pressed ? p.Border : (_hovered ? p.SurfaceHover : p.Surface);
                fg = p.Text;
                border = _hovered && !_accent.IsEmpty ? accent : p.Border;
            }

            using(GraphicsPath path = HubTheme.RoundedRect(rect, (int)(CornerRadius * sc))) {
                using(var br = new SolidBrush(bg))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(border, (_selected && _isPrimarySolid) ? 2f : 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            Rectangle textRect = rect;
            if(!_swatch.IsEmpty) {
                int dot = Math.Max(10, (int)(12 * sc));
                int dx = rect.X + (int)(10 * sc);
                int dy = rect.Y + (rect.Height - dot) / 2;
                using(var brSw = new SolidBrush(_swatch))
                    e.Graphics.FillEllipse(brSw, dx, dy, dot, dot);
                using(var penSw = new Pen(p.BorderStrong, 1f))
                    e.Graphics.DrawEllipse(penSw, dx, dy, dot, dot);
                textRect = new Rectangle(dx + dot + (int)(4 * sc), rect.Y, Math.Max(10, rect.Right - (dx + dot + (int)(6 * sc))), rect.Height);
            }

            var textFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, this.Text ?? "", this.Font, textRect, fg, textFlags);
        }
    }

    // Custom flat rounded slider replacing ugly Win32 TrackBar.
    public class ModernSlider : Control {

        public event EventHandler ValueChanged;

        private int _min = 0;
        private int _max = 100;
        private int _val = 0;
        private int _smallChange = 5;
        private Color _accentColor = Color.Empty;
        private bool _dragging;
        private bool _hoverThumb;

        public int Minimum { get => _min; set { _min = value; if(_val < _min) Value = _min; Invalidate(); } }
        public int Maximum { get => _max; set { _max = value; if(_val > _max) Value = _max; Invalidate(); } }
        public int SmallChange { get => _smallChange; set => _smallChange = Math.Max(1, value); }
        public Color AccentColor { get => _accentColor; set { _accentColor = value; Invalidate(); } }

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
            if(!this.Enabled || e.Button != MouseButtons.Left) return;
            _dragging = true;
            this.Focus();
            UpdateFromX(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if(!this.Enabled) return;
            if(_dragging) UpdateFromX(e.X);
            else if(!_hoverThumb) { _hoverThumb = true; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if(_dragging) { _dragging = false; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverThumb = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);
            if(!this.Enabled) return;
            this.Value += e.Delta > 0 ? _smallChange : -_smallChange;
        }

        private void UpdateFromX(int mouseX) {
            int pad = DpiHelper.ScalePx(this, 10);
            int trackW = Math.Max(1, this.Width - pad * 2);
            double ratio = (double)(mouseX - pad) / trackW;
            if(ratio < 0) ratio = 0;
            if(ratio > 1) ratio = 1;
            int raw = (int)Math.Round(_min + ratio * (_max - _min));
            if(_smallChange > 1 && raw > _min && raw < _max) {
                int snapped = (int)Math.Round((double)raw / _smallChange) * _smallChange;
                raw = Math.Max(_min, Math.Min(_max, snapped));
            }
            this.Value = raw;
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            float sc = DpiHelper.ScaleOf(this);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int pad = (int)(10 * sc);
            int trackH = Math.Max(5, (int)(6 * sc));
            int trackY = (this.Height - trackH) / 2;
            int trackW = Math.Max(8, this.Width - pad * 2);

            Color accent = !this.Enabled ? p.TextDim : (_accentColor.IsEmpty ? p.AccentBlue : _accentColor);

            using(GraphicsPath trackPath = HubTheme.RoundedRect(new Rectangle(pad, trackY, trackW, trackH), trackH / 2))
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
                using(GraphicsPath fillPath = HubTheme.RoundedRect(new Rectangle(fillX, trackY, fillW, trackH), trackH / 2))
                using(var brFill = new SolidBrush(accent))
                    e.Graphics.FillPath(brFill, fillPath);
            }

            int thumbX = pad + (int)Math.Round(frac * trackW);
            int thumbR = (int)(((_dragging || _hoverThumb) ? 8.5f : 7.5f) * sc);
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
            set { int v = Math.Max(0, Math.Min(100, value)); if(_val != v) { _val = v; Invalidate(); } }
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

    // Live per-key / 4-zone rounded keyboard visualizer. Renders at zero cost unless Keyboard RGB page is visible.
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
            this.Size = new Size(680, 180);
        }

        public void UpdateColors(RgbColor[] colors) {
            _colors = colors ?? new RgbColor[0];
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) {
            ThemePalette p = HubTheme.Current;
            float sc = DpiHelper.ScaleOf(this);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var chassis = new Rectangle(0, 0, Math.Max(10, this.Width - 1), Math.Max(10, this.Height - 1));
            using(var path = HubTheme.RoundedRect(chassis, (int)(10 * sc))) {
                using(var br = new SolidBrush(p.IsDark ? Color.FromArgb(14, 17, 23) : Color.FromArgb(30, 36, 48)))
                    e.Graphics.FillPath(br, path);
                using(var pen = new Pen(p.Border, 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            if(_board != null && _board.Keys.Length > 0)
                DrawPerKey(_board, e.Graphics, sc);
            else
                DrawFourZone(e.Graphics, sc);
        }

        private void DrawPerKey(PrimaxBoardModel board, Graphics g, float sc) {
            float maxRight = 1f, maxRow = 6f;
            for(int i = 0; i < board.Keys.Length; i++) {
                float r = board.Keys[i].DrawX + board.Keys[i].DrawW;
                if(r > maxRight) maxRight = r;
                if(board.Keys[i].DrawY + 1 > maxRow) maxRow = board.Keys[i].DrawY + 1;
            }

            float padX = 16f * sc, padY = 12f * sc;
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
                using(var kp = HubTheme.RoundedRect(kr, Math.Max(2, (int)(3 * sc)))) {
                    using(var br = new SolidBrush(fill))
                        g.FillPath(br, kp);
                }
            }
        }

        private void DrawFourZone(Graphics g, float sc) {
            string[] names = { "Left", "Middle", "Right", "WASD" };
            int[] colorIdx = { 2, 1, 0, 3 };
            int pad = (int)(14 * sc);
            int gap = (int)(10 * sc);
            int w = Math.Max(8, (this.Width - pad * 2 - gap * 3) / 4);
            int h = Math.Max(8, this.Height - pad * 2);
            for(int i = 0; i < 4; i++) {
                int ci = colorIdx[i];
                RgbColor rc = ci < _colors.Length ? _colors[ci] : RgbColor.Black;
                Color c = (rc.R + rc.G + rc.B == 0) ? Color.FromArgb(40, 48, 62) : Color.FromArgb(rc.R, rc.G, rc.B);
                var zr = new Rectangle(pad + i * (w + gap), pad, w, h);
                using(var path = HubTheme.RoundedRect(zr, (int)(8 * sc))) {
                    using(var br = new SolidBrush(c))
                        g.FillPath(br, path);
                    using(var f = HubTheme.MakeFont(8.5f, FontStyle.Bold)) {
                        int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                        TextRenderer.DrawText(g, names[i], f, zr, lum > 135 ? Color.Black : Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    }
                }
            }
        }
    }

}
