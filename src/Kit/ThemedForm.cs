using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NowKit.UI
{
    /// <summary>
    /// 테마별 제목 표시줄을 직접 그리는 창.
    /// 테두리(크기 조절·그림자·스냅)는 Windows 기본 동작을 그대로 쓰고, 캡션 영역만 없앤다
    /// (WM_NCCALCSIZE 에서 위쪽 비클라이언트 영역 제거 — Windows Terminal 과 같은 방식).
    /// </summary>
    public class ThemedForm : Form
    {
        enum Cap { None, Min, Max, Close }
        Cap _hover = Cap.None, _down = Cap.None;
        public bool ShowMinMax { get; set; } = true;
        public string Subtitle { get; set; }

        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, int msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int l, r, t, b; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        public ThemedForm()
        {
            // 다국어: 붙는 컨트롤 · 바뀌는 글자를 영어로 (한국어 설정이면 아무것도 안 함)
            I18n.Apply(this);
            var t = T.Cur;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            BackColor = t.Window;
            ForeColor = t.Text;
            Font = t.Font;
            Padding = new Padding(0, TitleH, 0, 0);
        }

        protected int TitleH => T.Dpi(T.Cur.TitleHeight);

        // ── 모니터 배율(DPI) ──
        // .NET Framework 4.8 WinForms 는 (App.config 설정 없이는) 모니터 배율이 바뀌어도 아무것도 하지 않아, 주 모니터와 배율이
        // 다른 모니터(예: 150%)에서는 창 전체가 작게 보였다. → 창을 다시 만들 수 있는 창(HandlesDpi)은 그 모니터 배율로 다시 만든다.
        // 창을 끄는 중이면 끌기가 끝난 뒤에 (끄는 도중 창을 다시 만들면 끌기가 끊김).
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        /// <summary>이 창이 있는 모니터의 DPI (Windows 10 1607 이상, 아니면 시스템 DPI)</summary>
        public static int WindowDpi(IntPtr h)
        {
            try { int d = (int)GetDpiForWindow(h); return d > 0 ? d : T.SystemDpi; } catch { return T.SystemDpi; }
        }
        /// <summary>모니터 배율이 바뀌면 창을 다시 만드는 창인가</summary>
        protected virtual bool HandlesDpi => false;
        /// <summary>다른 배율 모니터에 있게 됐을 때 (atOpen = 처음 열 때부터). 기본: 아무것도 안 함</summary>
        protected virtual void OnMonitorDpi(int dpi, bool atOpen) { }
        bool _sizeMove, _dpiPending;
        /// <summary>지금 창 크기(픽셀)가 맞춰져 있는 DPI — 처음엔 만든 배율</summary>
        int _sizeDpi = (int)Math.Round(T.MonScale * T.SystemDpi);

        void QueueDpi(bool atOpen)
        {
            try { BeginInvoke((Action)(() => { if (!IsDisposed && IsHandleCreated) OnMonitorDpi(WindowDpi(Handle), atOpen); })); } catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (HandlesDpi && Math.Abs(WindowDpi(Handle) / (float)T.SystemDpi - T.MonScale) > 0.01f) QueueDpi(true);
            var t = T.Cur;
            try
            {
                // 둥근 모서리: Win11/모던/리퀴드/우분투=둥글게, Win10=각지게, Win7/XP=살짝 둥글게
                int pref = t.Chrome == Chrome.Win10 ? 1 : (t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7) ? 3 : 2;
                DwmSetWindowAttribute(Handle, 33, ref pref, 4);
                int dark = t.Dark ? 1 : 0;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                // 테두리 색 (Win11)
                int border = t.Chrome == Chrome.XP ? ColorRef(Color.FromArgb(0, 25, 207)) : t.Chrome == Chrome.Win7 ? ColorRef(Color.FromArgb(120, 150, 190)) : t.Chrome == Chrome.Ubuntu ? ColorRef(t.TitleBar) : -1;
                if (border != -1) DwmSetWindowAttribute(Handle, 34, ref border, 4);
                var m = new MARGINS { t = 1 };
                DwmExtendFrameIntoClientArea(Handle, ref m);
            }
            catch { }
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0027); // SWP_FRAMECHANGED|NOMOVE|NOSIZE|NOZORDER
        }

        static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0, WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;
            if (HandlesDpi)
            {
                if (m.Msg == WM_DPICHANGED)
                {
                    // 위치는 Windows 가 제안한 곳, 크기는 '지금 크기 × 새 DPI ÷ 지금 크기의 DPI' (Windows 의 '옛 배율' 은 숨은 창 등에서 틀릴 수 있음).
                    // 내용은 다시 만든다
                    int dpi = (int)((long)m.WParam & 0xFFFF);
                    var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    MinimumSize = Size.Empty;
                    if (WindowState == FormWindowState.Normal && dpi > 0 && _sizeDpi > 0)
                    {
                        int w = (int)Math.Round(Width * (double)dpi / _sizeDpi), h = (int)Math.Round(Height * (double)dpi / _sizeDpi);
                        SetWindowPos(Handle, IntPtr.Zero, r.L, r.T, w, h, 0x0014); // NOZORDER|NOACTIVATE
                    }
                    if (dpi > 0) _sizeDpi = dpi;
                    if (_sizeMove) _dpiPending = true; else QueueDpi(false);
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (m.Msg == WM_ENTERSIZEMOVE) _sizeMove = true;
                if (m.Msg == WM_EXITSIZEMOVE) { _sizeMove = false; if (_dpiPending) { _dpiPending = false; QueueDpi(false); } }
            }
            const int WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                int top = r.T;
                DefWindowProc(m.HWnd, m.Msg, m.WParam, m.LParam);
                var nr = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                // 최대화 시 창은 화면 밖으로 테두리 두께만큼 나가 있으므로, 같은 두께(=왼쪽 테두리 폭)만큼 위를 비운다
                bool maxed = IsZoomed(m.HWnd);
                nr.T = top + (maxed ? Math.Max(nr.L - r.L, GetSystemMetrics(33) + GetSystemMetrics(92)) : 0);
                Marshal.StructureToPtr(nr, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) // HTCLIENT
                {
                    var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                    if (p.Y < T.Dpi(5) && WindowState != FormWindowState.Maximized && FormBorderStyle == FormBorderStyle.Sizable) { m.Result = (IntPtr)12; return; } // HTTOP
                    if (p.Y < TitleH && HitCap(p) == Cap.None && !IsTitleControl(p)) m.Result = (IntPtr)2; // HTCAPTION
                }
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>제목 표시줄에 올려 둔 컨트롤 위에서는 드래그하지 않는다</summary>
        protected virtual bool IsTitleControl(Point p) => false;

        // ── 캡션 버튼 위치 ──
        Dictionary<Cap, Rectangle> CapRects()
        {
            var t = T.Cur;
            var d = new Dictionary<Cap, Rectangle>();
            int h = TitleH, w = ClientSize.Width;
            switch (t.Chrome)
            {
                case Chrome.Mac:
                {
                    int s = T.Dpi(12), gap = T.Dpi(8), y = (h - s) / 2, x = T.Dpi(14);
                    d[Cap.Close] = new Rectangle(x, y, s, s);
                    if (ShowMinMax) { d[Cap.Min] = new Rectangle(x + s + gap, y, s, s); d[Cap.Max] = new Rectangle(x + 2 * (s + gap), y, s, s); }
                    break;
                }
                case Chrome.Ubuntu:
                {
                    int s = T.Dpi(24), gap = T.Dpi(10), y = (h - s) / 2, x = w - T.Dpi(10) - s;
                    d[Cap.Close] = new Rectangle(x, y, s, s);
                    if (ShowMinMax) { d[Cap.Max] = new Rectangle(x - s - gap, y, s, s); d[Cap.Min] = new Rectangle(x - 2 * (s + gap), y, s, s); }
                    break;
                }
                case Chrome.XP:
                {
                    int s = T.Dpi(21), gap = T.Dpi(2), y = (h - s) / 2, x = w - T.Dpi(6) - s;
                    d[Cap.Close] = new Rectangle(x, y, s, s);
                    if (ShowMinMax) { d[Cap.Max] = new Rectangle(x - s - gap, y, s, s); d[Cap.Min] = new Rectangle(x - 2 * (s + gap), y, s, s); }
                    break;
                }
                case Chrome.Win7:
                {
                    int hh = T.Dpi(20), cw = T.Dpi(43), mw = T.Dpi(26), x = w - T.Dpi(6) - cw;
                    d[Cap.Close] = new Rectangle(x, 0, cw, hh);
                    if (ShowMinMax) { d[Cap.Max] = new Rectangle(x - mw, 0, mw, hh); d[Cap.Min] = new Rectangle(x - 2 * mw, 0, mw, hh); }
                    break;
                }
                default:
                {
                    int bw = T.Dpi(46);
                    d[Cap.Close] = new Rectangle(w - bw, 0, bw, h);
                    if (ShowMinMax) { d[Cap.Max] = new Rectangle(w - 2 * bw, 0, bw, h); d[Cap.Min] = new Rectangle(w - 3 * bw, 0, bw, h); }
                    break;
                }
            }
            return d;
        }

        Cap HitCap(Point p)
        {
            foreach (var kv in CapRects())
            {
                var r = kv.Value;
                if (T.Cur.Chrome == Chrome.Mac || T.Cur.Chrome == Chrome.Ubuntu) r.Inflate(T.Dpi(3), T.Dpi(3));
                if (r.Contains(p)) return kv.Key;
            }
            return Cap.None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var h = HitCap(e.Location);
            if (h != _hover) { _hover = h; Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleH)); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = Cap.None; _down = Cap.None; Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleH)); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = HitCap(e.Location); Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleH)); base.OnMouseDown(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var h = HitCap(e.Location);
            if (h != Cap.None && h == _down)
            {
                if (h == Cap.Close) Close();
                else if (h == Cap.Min) WindowState = FormWindowState.Minimized;
                else if (h == Cap.Max) WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            }
            _down = Cap.None;
            Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleH));
            base.OnMouseUp(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleH)); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleH)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            PaintTitle(e.Graphics);
        }

        void PaintTitle(Graphics g)
        {
            var t = T.Cur;
            Theme.HQ(g);
            int h = TitleH, w = ClientSize.Width;
            var tr = new Rectangle(0, 0, w, h);
            bool active = Form.ActiveForm == this;

            // ── 배경 ──
            switch (t.Chrome)
            {
                case Chrome.XP:
                {
                    using (var b = new LinearGradientBrush(tr, t.TitleBar, t.TitleBar2, LinearGradientMode.Vertical))
                    {
                        b.InterpolationColors = new ColorBlend
                        {
                            Colors = active
                                ? new[] { Color.FromArgb(0, 88, 238), Color.FromArgb(61, 149, 255), Color.FromArgb(0, 84, 227), Color.FromArgb(0, 70, 213), Color.FromArgb(0, 61, 215) }
                                : new[] { Color.FromArgb(118, 151, 231), Color.FromArgb(157, 185, 235), Color.FromArgb(122, 150, 223), Color.FromArgb(118, 146, 222), Color.FromArgb(118, 146, 222) },
                            Positions = new[] { 0f, 0.1f, 0.35f, 0.85f, 1f }
                        };
                        g.FillRectangle(b, tr);
                    }
                    break;
                }
                case Chrome.Win7:
                {
                    var c1 = active ? Color.FromArgb(198, 219, 242) : Color.FromArgb(220, 228, 238);
                    var c2 = active ? Color.FromArgb(168, 196, 232) : Color.FromArgb(205, 214, 228);
                    using (var b = new LinearGradientBrush(tr, c1, c2, LinearGradientMode.Vertical)) g.FillRectangle(b, tr);
                    // 유리 반사 줄무늬
                    using (var b = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.ForwardDiagonal))
                        g.FillPolygon(b, new[] { new Point(w / 3, 0), new Point(w / 3 + T.Dpi(120), 0), new Point(w / 3 + T.Dpi(60), h), new Point(w / 3 - T.Dpi(60), h) });
                    break;
                }
                case Chrome.Mac:
                    using (var b = new LinearGradientBrush(tr, t.TitleBar, t.TitleBar2, LinearGradientMode.Vertical)) g.FillRectangle(b, tr);
                    using (var pen = new Pen(Color.FromArgb(25, 0, 0, 0))) g.DrawLine(pen, 0, h - 1, w, h - 1);
                    break;
                default:
                    using (var b = new SolidBrush(t.TitleBar)) g.FillRectangle(b, tr);
                    if (t.Chrome == Chrome.Win10) using (var pen = new Pen(t.Border)) g.DrawLine(pen, 0, h - 1, w, h - 1);
                    break;
            }

            // ── 제목 ──
            Color tc = active ? t.TitleText : Theme.Mix(t.TitleText, t.TitleBar, 0.45f);
            string title = Text + (string.IsNullOrEmpty(Subtitle) ? "" : "  ·  " + Subtitle);
            switch (t.Chrome)
            {
                case Chrome.Mac:
                case Chrome.Ubuntu:
                    TextRenderer.DrawText(g, I18n.T(title), t.TitleFont, tr, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    break;
                case Chrome.XP:
                {
                    var ic = new Rectangle(T.Dpi(8), (h - T.Dpi(16)) / 2, T.Dpi(16), T.Dpi(16));
                    DrawAppIcon(g, ic);
                    var r = new Rectangle(T.Dpi(30), 0, w - T.Dpi(110), h);
                    TextRenderer.DrawText(g, I18n.T(title), t.TitleFont, new Rectangle(r.X + 1, r.Y + 1, r.Width, r.Height), Color.FromArgb(10, 24, 131), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, I18n.T(title), t.TitleFont, r, Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    break;
                }
                default:
                {
                    var ic = new Rectangle(T.Dpi(12), (h - T.Dpi(16)) / 2, T.Dpi(16), T.Dpi(16));
                    DrawAppIcon(g, ic);
                    TextRenderer.DrawText(g, I18n.T(title), t.TitleFont, new Rectangle(T.Dpi(38), 0, w - T.Dpi(200), h), tc, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    break;
                }
            }

            // ── 캡션 버튼 ──
            foreach (var kv in CapRects()) DrawCap(g, kv.Key, kv.Value, kv.Key == _hover, kv.Key == _down && kv.Key == _hover, active);
        }

        Bitmap _iconBmp; int _iconBmpSize;
        void DrawAppIcon(Graphics g, Rectangle r)
        {
            // 앱 아이콘 (창 아이콘) 을 제목 표시줄 크기에 맞춰 그림
            if (Icon == null) return;
            if (_iconBmp == null || _iconBmpSize != r.Width)
            {
                _iconBmp?.Dispose(); _iconBmpSize = r.Width;
                try { using (var ic = new Icon(Icon, new Size(Math.Max(16, r.Width), Math.Max(16, r.Width)))) _iconBmp = ic.ToBitmap(); } catch { _iconBmp = Icon.ToBitmap(); }
            }
            var im = g.InterpolationMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(_iconBmp, r);
            g.InterpolationMode = im;
        }

        void DrawCap(Graphics g, Cap c, Rectangle r, bool hover, bool down, bool active)
        {
            var t = T.Cur;
            switch (t.Chrome)
            {
                case Chrome.Mac:
                {
                    Color col = !active && !hover ? Color.FromArgb(205, 205, 210) : c == Cap.Close ? Color.FromArgb(255, 95, 87) : c == Cap.Min ? Color.FromArgb(254, 188, 46) : Color.FromArgb(40, 200, 64);
                    using (var b = new SolidBrush(down ? Theme.Darken(col, 0.15f) : col)) g.FillEllipse(b, r);
                    using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0))) g.DrawEllipse(pen, r);
                    if (_hover != Cap.None)
                    {
                        using (var pen = new Pen(Color.FromArgb(150, 60, 20, 10), 1.3f))
                        {
                            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, s = r.Width * 0.22f;
                            if (c == Cap.Close) { g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s); g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s); }
                            else if (c == Cap.Min) g.DrawLine(pen, cx - s - 1, cy, cx + s + 1, cy);
                            else { g.DrawLine(pen, cx - s, cy, cx + s, cy); g.DrawLine(pen, cx, cy - s, cx, cy + s); }
                        }
                    }
                    break;
                }
                case Chrome.Ubuntu:
                {
                    Color bg = hover ? (c == Cap.Close ? t.Accent : Color.FromArgb(80, 80, 80)) : Color.FromArgb(62, 62, 62);
                    using (var b = new SolidBrush(down ? Theme.Darken(bg, 0.2f) : bg)) g.FillEllipse(b, r);
                    Glyph(g, c, r, Color.FromArgb(240, 240, 240), 1.3f, 0.2f);
                    break;
                }
                case Chrome.XP:
                {
                    var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                    Color c1, c2;
                    if (c == Cap.Close) { c1 = hover ? Color.FromArgb(244, 145, 120) : Color.FromArgb(227, 112, 82); c2 = hover ? Color.FromArgb(214, 70, 37) : Color.FromArgb(194, 53, 21); }
                    else { c1 = hover ? Color.FromArgb(120, 170, 255) : Color.FromArgb(90, 145, 255); c2 = hover ? Color.FromArgb(40, 110, 245) : Color.FromArgb(20, 85, 235); }
                    if (down) { var tmp = c1; c1 = c2; c2 = tmp; }
                    using (var p = Theme.RoundRect(rf, 3))
                    {
                        Theme.FillGradient(g, p, rf, c1, c2);
                        using (var pen = new Pen(Color.White)) g.DrawPath(pen, p);
                    }
                    Glyph(g, c, r, Color.White, 2f, 0.25f);
                    break;
                }
                case Chrome.Win7:
                {
                    var rf = new RectangleF(r.X + 0.5f, r.Y - 2, r.Width - 1, r.Height + 1.5f);
                    using (var p = Theme.RoundRect(rf, 3))
                    {
                        if (c == Cap.Close)
                            Theme.FillGlossy(g, p, rf, hover ? Color.FromArgb(248, 165, 150) : Color.FromArgb(235, 155, 140), hover ? Color.FromArgb(235, 105, 85) : Color.FromArgb(215, 100, 85), hover ? Color.FromArgb(212, 45, 25) : Color.FromArgb(192, 55, 40), hover ? Color.FromArgb(240, 110, 70) : Color.FromArgb(205, 95, 75));
                        else
                            Theme.FillGlossy(g, p, rf, hover ? Color.FromArgb(220, 240, 255) : Color.FromArgb(225, 236, 248), hover ? Color.FromArgb(170, 215, 250) : Color.FromArgb(200, 218, 240), hover ? Color.FromArgb(90, 170, 235) : Color.FromArgb(175, 198, 228), hover ? Color.FromArgb(120, 200, 250) : Color.FromArgb(190, 210, 235));
                        using (var pen = new Pen(Color.FromArgb(100, 50, 70, 100))) g.DrawPath(pen, p);
                    }
                    Glyph(g, c, r, Color.White, 2f, 0.16f, true);
                    break;
                }
                default:
                {
                    if (hover)
                    {
                        Color bg = c == Cap.Close ? Color.FromArgb(down ? 241 : 196, down ? 112 : 43, down ? 122 : 28) : Color.FromArgb(t.Dark || t.TitleBar.GetBrightness() < 0.4f ? 40 : 20, t.Dark ? Color.White : Color.Black);
                        if (c == Cap.Close) bg = down ? Color.FromArgb(241, 112, 122) : Color.FromArgb(196, 43, 28);
                        using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
                    }
                    Color fg = hover && c == Cap.Close ? Color.White : (active ? t.TitleText : Theme.Mix(t.TitleText, t.TitleBar, 0.45f));
                    using (var f = new Font("Segoe MDL2 Assets", T.Pt(7.5f)))
                    {
                        string glyph = c == Cap.Close ? "" : c == Cap.Min ? "" : (WindowState == FormWindowState.Maximized ? "" : "");
                        TextRenderer.DrawText(g, I18n.T(glyph), f, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                    break;
                }
            }
        }

        void Glyph(Graphics g, Cap c, Rectangle r, Color col, float w, float k, bool shadow = false)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, s = Math.Min(r.Width, r.Height) * k + 1;
            Action<Pen> draw = pen =>
            {
                if (c == Cap.Close) { g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s); g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s); }
                else if (c == Cap.Min) g.DrawLine(pen, cx - s, cy + s * 0.8f, cx + s * 0.4f, cy + s * 0.8f);
                else g.DrawRectangle(pen, cx - s, cy - s, s * 2, s * 2);
            };
            if (shadow) using (var pen = new Pen(Color.FromArgb(120, 0, 0, 0), w + 1.2f)) draw(pen);
            using (var pen = new Pen(col, w)) draw(pen);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  왼쪽 내비게이션
    // ═══════════════════════════════════════════════════════════════
    public sealed class TNav : Control
    {
        public sealed class Item { public string Key, Text, Icon; public bool Separator; }
        public readonly List<Item> Items = new List<Item>();
        string _sel;
        int _hover = -1;
        public event Action<string> Selected;
        public string Footer;
        public Color FooterColor;

        public TNav()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Width = T.Dpi(196);
            Font = T.Cur.Font;
            Cursor = Cursors.Hand;
        }

        public string SelectedKey { get => _sel; set { _sel = value; Invalidate(); } }

        int BaseItemH => T.Fh(T.Cur.Chrome == Chrome.XP || T.Cur.Chrome == Chrome.Win7 ? 30 : 38);
        int Top0 => T.Dpi(T.Cur.Chrome == Chrome.XP ? 12 : 10);
        /// <summary>창이 낮아 메뉴가 아래 상태 글(Footer)과 겹치면 (큰 화면 배율) 항목 높이 · 구분선 간격을 줄인다</summary>
        bool Tight
        {
            get
            {
                int seps = Items.FindAll(x => x.Separator).Count, n = Items.Count - seps;
                return Height > 0 && Top0 + seps * T.Dpi(14) + n * (BaseItemH + T.Dpi(2)) > Height - T.Fh(58);
            }
        }
        int SepH => Tight ? T.Dpi(7) : T.Dpi(14);
        int ItemH
        {
            get
            {
                if (!Tight) return BaseItemH;
                int seps = Items.FindAll(x => x.Separator).Count, n = Math.Max(1, Items.Count - seps);
                int avail = Height - T.Fh(58) - Top0 - seps * SepH - n * T.Dpi(2);
                return Math.Max(T.Cur.Font.Height + T.Dpi(4), Math.Min(BaseItemH, avail / n));
            }
        }

        Rectangle ItemRect(int i)
        {
            int y = Top0, h = ItemH, sh = SepH;
            for (int k = 0; k < i; k++) y += Items[k].Separator ? sh : h + T.Dpi(2);
            return new Rectangle(T.Dpi(8), y, Width - T.Dpi(16), Items[i].Separator ? sh : h);
        }

        int HitIndex(Point p)
        {
            for (int i = 0; i < Items.Count; i++) if (!Items[i].Separator && ItemRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e) { int h = HitIndex(e.Location); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = HitIndex(e.Location);
            if (h >= 0) { _sel = Items[h].Key; Invalidate(); Selected?.Invoke(_sel); }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, Width, Math.Max(1, Height)), t.Sidebar, t.Sidebar2, LinearGradientMode.Vertical)) g.FillRectangle(b, ClientRectangle);
            if (t.Chrome == Chrome.Win7) using (var pen = new Pen(Color.FromArgb(200, 214, 232))) g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
            if (t.Chrome == Chrome.Modern || t.Chrome == Chrome.Mac || t.Chrome == Chrome.Ubuntu) using (var pen = new Pen(t.Border)) g.DrawLine(pen, Width - 1, 0, Width - 1, Height);

            using (var iconFont = new Font("Segoe MDL2 Assets", T.Pt(t.FontSize + 1.5f)))
            {
                for (int i = 0; i < Items.Count; i++)
                {
                    var it = Items[i];
                    var r = ItemRect(i);
                    if (it.Separator)
                    {
                        using (var pen = new Pen(t.Chrome == Chrome.XP ? Color.FromArgb(120, 255, 255, 255) : t.Border)) g.DrawLine(pen, r.X + T.Dpi(8), r.Y + r.Height / 2, r.Right - T.Dpi(8), r.Y + r.Height / 2);
                        continue;
                    }
                    bool sel = it.Key == _sel, hov = i == _hover;
                    Color fg = sel ? t.SidebarSelText : t.SidebarText;
                    var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                    switch (t.Chrome)
                    {
                        case Chrome.Win11:
                            if (sel || hov) using (var p = Theme.RoundRect(rf, 4)) using (var b = new SolidBrush(sel ? t.SidebarSel : t.Hover)) g.FillPath(b, p);
                            if (sel) using (var p = Theme.RoundRect(new RectangleF(r.X, r.Y + r.Height / 2f - T.Dpi(8), T.Dpi(3), T.Dpi(16)), 1.5f)) using (var b = new SolidBrush(t.Accent)) g.FillPath(b, p);
                            break;
                        case Chrome.Win10:
                            if (sel || hov) using (var b = new SolidBrush(sel ? t.SidebarSel : t.Hover)) g.FillRectangle(b, 0, r.Y, Width, r.Height);
                            if (sel) using (var b = new SolidBrush(t.Accent)) g.FillRectangle(b, 0, r.Y, T.Dpi(4), r.Height);
                            break;
                        case Chrome.Win7:
                            if (sel || hov)
                                using (var p = Theme.RoundRect(rf, 3))
                                {
                                    Theme.FillGradient(g, p, rf, sel ? Color.FromArgb(220, 235, 252) : Color.FromArgb(240, 247, 255), sel ? Color.FromArgb(193, 219, 252) : Color.FromArgb(222, 237, 252));
                                    using (var pen = new Pen(sel ? Color.FromArgb(125, 162, 206) : Color.FromArgb(184, 214, 251))) g.DrawPath(pen, p);
                                }
                            break;
                        case Chrome.XP:
                            if (sel)
                                using (var p = Theme.RoundRect(rf, 3)) { using (var b = new SolidBrush(Color.White)) g.FillPath(b, p); }
                            else if (hov)
                                using (var p = Theme.RoundRect(rf, 3)) using (var b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillPath(b, p);
                            break;
                        case Chrome.Mac:
                            if (sel || hov) using (var p = Theme.RoundRect(rf, 7)) using (var b = new SolidBrush(sel ? t.SidebarSel : t.Dark ? Color.FromArgb(25, 255, 255, 255) : Color.FromArgb(25, 0, 0, 0))) g.FillPath(b, p);
                            break;
                        case Chrome.Ubuntu:
                            if (sel || hov) using (var p = Theme.RoundRect(rf, 6)) using (var b = new SolidBrush(sel ? t.SidebarSel : t.Hover)) g.FillPath(b, p);
                            break;
                        default:
                            if (sel || hov) using (var p = Theme.RoundRect(rf, 8)) using (var b = new SolidBrush(sel ? t.SidebarSel : t.Hover)) g.FillPath(b, p);
                            break;
                    }
                    Color ic = sel && t.Chrome == Chrome.Modern ? t.Accent : sel && t.Chrome == Chrome.Mac ? t.Accent : fg;
                    if (t.Chrome == Chrome.XP && sel) ic = Color.FromArgb(33, 93, 198);
                    TextRenderer.DrawText(g, I18n.T(it.Icon), iconFont, new Rectangle(r.X + T.Dpi(8), r.Y, T.Dpi(24), r.Height), ic, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, I18n.T(it.Text), sel ? t.Bold : t.Font, new Rectangle(r.X + T.Dpi(40), r.Y, r.Width - T.Dpi(44), r.Height), fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }
            if (!string.IsNullOrEmpty(Footer))
                TextRenderer.DrawText(g, I18n.T(Footer), t.Small, new Rectangle(T.Dpi(16), Height - T.Fh(54), Width - T.Dpi(24), T.Fh(44)), FooterColor.IsEmpty ? t.SidebarText : FooterColor, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.WordBreak);
        }
    }
}
