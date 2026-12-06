using System;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using OmenMon.Hardware.Ec;
using OmenMon.Library;
using OmenMon.Library.Gui;

namespace OmenMon.AppGui {

    // Live 256-byte Embedded Controller register viewer & optional expert byte writer.
    public sealed class GuiFormEcInspector : Form {

        private readonly GuiOp Op;
        private readonly float UiScale;
        private int S(int px) => (int)Math.Round(px * this.UiScale);

        private Label LblDecoded;
        private RichTextBox TxtDump;
        private PillButton BtnRefresh, BtnCopy, BtnWrite;
        private CheckBox ChkAuto;
        private TextBox TxtReg, TxtVal;
        private Label LblStatus;
        private Timer AutoTimer;
        private byte[] PrevDump;
        private byte[] LastDump;

        public GuiFormEcInspector(GuiOp op) {
            this.Op = op;
            this.UiScale = DpiHelper.ScaleOf(this);

            ThemePalette p = HubTheme.Current;
            this.AutoScaleMode = AutoScaleMode.None;
            this.Text = "Live EC Register Inspector (0x00 - 0xFF)";
            this.ClientSize = new Size(S(740), S(560));
            this.MinimumSize = new Size(S(640), S(480));
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = p.Canvas;
            this.ForeColor = p.Text;
            this.Font = HubTheme.MakeFont(8.8F);

            this.LblDecoded = new Label {
                Location = new Point(S(16), S(12)),
                Size = new Size(S(708), S(58)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = p.CardBg,
                ForeColor = p.AccentCyan,
                Font = new Font("Consolas", 8.4F, FontStyle.Bold),
                Text = "Reading EC registers..."
            };

            this.TxtDump = new RichTextBox {
                Location = new Point(S(16), S(78)),
                Size = new Size(S(708), S(366)),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = p.InputBg,
                ForeColor = p.Text,
                ReadOnly = true,
                WordWrap = false,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.2F)
            };

            this.BtnRefresh = new PillButton {
                Text = "Refresh Now", Location = new Point(S(16), S(456)), Size = new Size(S(120), S(32)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                IsPrimarySolid = true, AccentColor = p.AccentBlue, CornerRadius = 7
            };
            this.BtnRefresh.Click += (s, e) => RefreshDump();

            this.ChkAuto = new CheckBox {
                Text = "Auto-Refresh (2s)", Location = new Point(S(146), S(460)), Size = new Size(S(152), S(24)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                ForeColor = p.Text, BackColor = Color.Transparent, Checked = true
            };
            this.ChkAuto.CheckedChanged += (s, e) => { if(this.AutoTimer != null) this.AutoTimer.Enabled = this.ChkAuto.Checked; };

            this.BtnCopy = new PillButton {
                Text = "Copy Hex Dump", Location = new Point(S(306), S(456)), Size = new Size(S(136), S(32)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                CornerRadius = 7
            };
            this.BtnCopy.Click += (s, e) => {
                if(!string.IsNullOrEmpty(this.TxtDump.Text)) {
                    Clipboard.SetText(this.TxtDump.Text);
                    this.LblStatus.Text = "Hex dump copied to clipboard.";
                    this.LblStatus.ForeColor = p.AccentGreen;
                }
            };

            var lblExp = new Label {
                Text = "Expert Write -> Reg 0x", Location = new Point(S(16), S(502)), Size = new Size(S(152), S(22)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left, ForeColor = p.AccentAmber,
                Font = HubTheme.MakeFont(8.4F, FontStyle.Bold)
            };
            this.TxtReg = new TextBox {
                Location = new Point(S(170), S(499)), Size = new Size(S(52), S(24)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                BackColor = p.InputBg, ForeColor = p.Text, MaxLength = 4, Text = "5F"
            };
            var lblVal = new Label {
                Text = "Val 0x", Location = new Point(S(230), S(502)), Size = new Size(S(48), S(22)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left, ForeColor = p.Text
            };
            this.TxtVal = new TextBox {
                Location = new Point(S(280), S(499)), Size = new Size(S(52), S(24)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                BackColor = p.InputBg, ForeColor = p.Text, MaxLength = 4, Text = "00"
            };
            this.BtnWrite = new PillButton {
                Text = "Write Byte", Location = new Point(S(344), S(496)), Size = new Size(S(108), S(30)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                AccentColor = p.AccentRose, CornerRadius = 7
            };
            this.BtnWrite.Click += EventWriteClick;

            this.LblStatus = new Label {
                Location = new Point(S(462), S(502)), Size = new Size(S(262), S(42)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = p.TextMuted, Font = HubTheme.MakeFont(8.1F),
                Text = "Yellow/Cyan = changed since last read."
            };

            this.Controls.AddRange(new Control[] {
                this.LblDecoded, this.TxtDump,
                this.BtnRefresh, this.ChkAuto, this.BtnCopy,
                lblExp, this.TxtReg, lblVal, this.TxtVal, this.BtnWrite, this.LblStatus
            });

            this.AutoTimer = new Timer { Interval = 2000, Enabled = true };
            this.AutoTimer.Tick += (s, e) => { if(this.Visible) RefreshDump(); };

            RefreshDump();
        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            Gui.ApplyTitleBarTheme(this.Handle, HubTheme.Current.IsDark);
        }

        protected override void Dispose(bool disposing) {
            if(disposing && this.AutoTimer != null) {
                this.AutoTimer.Stop();
                this.AutoTimer.Dispose();
                this.AutoTimer = null;
            }
            base.Dispose(disposing);
        }

        private void EventWriteClick(object sender, EventArgs e) {
            ThemePalette p = HubTheme.Current;
            byte reg, val;
            if(!TryParseHexByte(this.TxtReg.Text, out reg) || !TryParseHexByte(this.TxtVal.Text, out val)) {
                this.LblStatus.Text = "Enter valid hex bytes (e.g. 5F and 00).";
                this.LblStatus.ForeColor = p.AccentRose;
                return;
            }
            DialogResult ans = MessageBox.Show(this,
                string.Format("Write 0x{1:X2} ({1}) to Embedded Controller register 0x{0:X2}?\n\nWriting unknown EC registers can alter fan/power hardware immediately.", reg, val),
                Config.AppName + " — Expert EC Write",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if(ans != DialogResult.Yes)
                return;

            string msg = "EC interface unavailable";
            bool ok = this.Op != null && this.Op.WriteEcRegisterSafe(reg, val, out msg);
            this.LblStatus.Text = msg;
            this.LblStatus.ForeColor = ok ? p.AccentGreen : p.AccentRose;
            RefreshDump();
        }

        private static bool TryParseHexByte(string raw, out byte val) {
            val = 0;
            if(string.IsNullOrWhiteSpace(raw))
                return false;
            string s = raw.Trim();
            if(s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(2);
            return byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val);
        }

        private void RefreshDump() {
            if(this.Op == null)
                return;
            byte[] dump;
            string err;
            if(!this.Op.ReadFullEcDump(out dump, out err)) {
                this.LblStatus.Text = err;
                this.LblStatus.ForeColor = HubTheme.Current.AccentRose;
                return;
            }

            this.PrevDump = this.LastDump;
            this.LastDump = dump;
            RenderDump(dump, this.PrevDump);
        }

        private void RenderDump(byte[] d, byte[] prev) {
            ThemePalette p = HubTheme.Current;
            int pl1 = d[(byte)EmbeddedControllerData.Register.ECL1];
            int pl2 = d[(byte)EmbeddedControllerData.Register.ECL2];
            int pl4 = d[(byte)EmbeddedControllerData.Register.ECL4];
            int el1 = d[(byte)EmbeddedControllerData.Register.EL1R];
            int el2 = d[(byte)EmbeddedControllerData.Register.EL2R];
            int el4 = d[(byte)EmbeddedControllerData.Register.EL4R];
            int srp1 = d[(byte)EmbeddedControllerData.Register.SRP1] * 100;
            int srp2 = d[(byte)EmbeddedControllerData.Register.SRP2] * 100;
            byte omcc = d[(byte)EmbeddedControllerData.Register.OMCC];
            byte xfcd = d[(byte)EmbeddedControllerData.Register.XFCD];
            byte hpcm = d[(byte)EmbeddedControllerData.Register.HPCM];
            byte xbch = d[(byte)EmbeddedControllerData.Register.XBCH];
            byte xhid = d[(byte)EmbeddedControllerData.Register.XHID];
            byte fthm = d[(byte)EmbeddedControllerData.Register.FTHM];
            int cput = d[(byte)EmbeddedControllerData.Register.CPUT];
            int gptm = d[(byte)EmbeddedControllerData.Register.GPTM];
            int designMah = d[(byte)EmbeddedControllerData.Register.BADC] | (d[(byte)EmbeddedControllerData.Register.BADD] << 8);
            int fullMah   = d[0x72] | (d[0x73] << 8);
            int voltMv    = d[(byte)EmbeddedControllerData.Register.MBCV] | (d[(byte)EmbeddedControllerData.Register.MBCW] << 8);
            short curMa   = unchecked((short)(d[(byte)EmbeddedControllerData.Register.MCUR] | (d[(byte)EmbeddedControllerData.Register.MCUS] << 8)));
            double healthPct = designMah > 0 ? (100.0 * fullMah / designMah) : 0.0;
            byte clow = d[(byte)EmbeddedControllerData.Register.CLOW];
            byte cmax = d[(byte)EmbeddedControllerData.Register.CMAX];

            this.LblDecoded.Text = string.Format(
                "PL1/2/4 Req:{0}/{1}/{2}W  Act:{3}/{4}/{5}W  |  SetRPM:{6}/{7}  |  OMCC:0x{8:X2} Hold:{9}s  Mode:0x{10:X2}\r\n"
                + "CPUT:{11}°C  GPTM:{12}°C  |  Bat:{13}%  Health:{14:F1}% ({15}/{16} mAh)  {17:F2}V {18:+#;-#;0}mA\r\n"
                + "XHID:0x{19:X2}  |  FTHM:0x{20:X2}  |  CLOW:{21} CMAX:{22}",
                pl1, pl2, pl4, el1, el2, el4, srp1, srp2, omcc, xfcd, hpcm,
                cput, gptm, xbch, healthPct, fullMah, designMah, voltMv / 1000.0, curMa,
                xhid, fthm, clow, cmax);

            var sb = new StringBuilder(1200);
            sb.AppendLine("     00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F");
            for(int row = 0; row < 16; row++) {
                sb.AppendFormat("{0:X1}0: ", row);
                for(int col = 0; col < 16; col++) {
                    sb.AppendFormat(" {0:X2}", d[row * 16 + col]);
                }
                sb.AppendLine();
            }

            this.TxtDump.SuspendLayout();
            this.TxtDump.Text = sb.ToString();
            this.TxtDump.SelectAll();
            this.TxtDump.SelectionColor = p.Text;
            this.TxtDump.Select(0, 53);
            this.TxtDump.SelectionColor = p.TextMuted;

            if(prev != null && prev.Length == 256) {
                string full = this.TxtDump.Text;
                int lineStart = full.IndexOf('\n') + 1;
                for(int row = 0; row < 16 && lineStart >= 0; row++) {
                    int rowEnd = full.IndexOf('\n', lineStart);
                    for(int col = 0; col < 16; col++) {
                        int idx = row * 16 + col;
                        if(d[idx] != prev[idx]) {
                            int charPos = lineStart + 5 + col * 3;
                            if(charPos + 2 <= full.Length) {
                                this.TxtDump.Select(charPos, 2);
                                this.TxtDump.SelectionColor = p.AccentCyan;
                            }
                        }
                    }
                    lineStart = rowEnd >= 0 ? rowEnd + 1 : -1;
                }
            }
            this.TxtDump.Select(0, 0);
            this.TxtDump.ResumeLayout();
        }
    }

}
