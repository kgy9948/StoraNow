using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace NowKit.UI
{
    /// <summary>현재 테마 (테마를 바꾸면 창을 다시 만든다)</summary>
    public static class T
    {
        public static Theme Cur = Theme.All[0];
        public static int Dpi(int v) => (int)Math.Round(v * DpiScale);
        /// <summary>글자가 들어가는 높이: 글꼴 크기를 키웠으면 같이 키움 (글자가 잘리지 않게)</summary>
        public static int Fh(int v) => (int)Math.Round(v * DpiScale * Math.Max(1f, Theme.FontScale));
        public static float DpiScale = 1f;
        /// <summary>사용자 배율 (설정 › 일반 › 화면 배율). 글꼴 · 크기 모두에 곱한다</summary>
        public static float UiScale = 1f;
        public static readonly int[] UiScales = { 80, 90, 100, 110, 125, 150, 175, 200, 225, 250 };
        public static float ScaleOf(int percent) => percent <= 0 ? 1f : Math.Max(50, Math.Min(300, percent)) / 100f;
        /// <summary>모니터 배율 보정 = 창이 있는 모니터 DPI ÷ 시스템(주 모니터) DPI. 배율이 다른 모니터로 옮기면 창을 이 배율로 다시 만든다</summary>
        public static float MonScale = 1f;
        static int _sysDpi;
        /// <summary>시스템(주 모니터) DPI — .NET Framework 의 글꼴(pt) · DeviceDpi 는 늘 이 값 기준</summary>
        public static int SystemDpi
        {
            get
            {
                if (_sysDpi == 0) try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) _sysDpi = (int)Math.Round(g.DpiX); } catch { _sysDpi = 96; }
                return _sysDpi;
            }
        }
        /// <summary>창의 모니터 DPI × 사용자 배율</summary>
        public static float FormScale(Control c) => c.DeviceDpi / 96f * UiScale * MonScale;
        /// <summary>고정 크기 글꼴(pt)에 사용자 배율 · 모니터 배율을 곱한다</summary>
        public static float Pt(float size) => size * UiScale * MonScale;

        /// <summary>투명 패널을 건너뛰고 실제로 칠해진 부모 배경색을 찾는다 (모서리 흰색 번짐 방지)</summary>
        public static Color BackOf(Control c)
        {
            for (; c != null; c = c.Parent)
                if (c.BackColor.A == 255) return c.BackColor;
            return Cur.Window;
        }
    }

    public enum BtnKind { Normal, Primary, Danger, Ghost }

    // ═══════════════════════════════════════════════════════════════
    //  버튼
    // ═══════════════════════════════════════════════════════════════
    public class TButton : Control
    {
        bool _hover, _down;
        public BtnKind Kind { get; set; }
        public string Icon { get; set; }          // Segoe MDL2 글리프 (선택)
        public bool AutoWidth { get; set; } = true;

        public TButton(string text, BtnKind kind = BtnKind.Normal, string icon = null)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Text = text; Kind = kind; Icon = icon;
            Cursor = Cursors.Hand;
            Font = kind == BtnKind.Primary ? T.Cur.Bold : T.Cur.Font;
            Height = T.Cur.Chrome == Chrome.XP || T.Cur.Chrome == Chrome.Win7 ? T.Fh(25) : T.Fh(32);
            BackColor = Color.Transparent;
            Margin = new Padding(0, 0, T.Dpi(6), 0);
            Fit();
        }

        public void Fit()
        {
            if (!AutoWidth) return;
            var sz = TextRenderer.MeasureText(I18n.T(Text ?? ""), Font);
            Width = sz.Width + T.Dpi(Icon != null ? 44 : 28);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            bool primary = Kind == BtnKind.Primary, danger = Kind == BtnKind.Danger;
            Color fg = t.Text;
            float rad = t.Radius;

            switch (t.Chrome)
            {
                case Chrome.Win7:
                {
                    Color[] c; Color border;
                    if (!Enabled) { c = new[] { Color.FromArgb(244, 244, 244), Color.FromArgb(244, 244, 244), Color.FromArgb(244, 244, 244), Color.FromArgb(244, 244, 244) }; border = Color.FromArgb(173, 178, 181); }
                    else if (_down) { c = new[] { Color.FromArgb(229, 244, 252), Color.FromArgb(196, 229, 246), Color.FromArgb(152, 209, 239), Color.FromArgb(104, 179, 219) }; border = Color.FromArgb(44, 98, 139); }
                    else if (_hover || primary) { c = new[] { Color.FromArgb(234, 246, 253), Color.FromArgb(217, 240, 252), Color.FromArgb(190, 230, 253), Color.FromArgb(167, 217, 245) }; border = primary && !_hover ? Color.FromArgb(60, 127, 177) : Color.FromArgb(60, 127, 177); }
                    else { c = new[] { Color.FromArgb(242, 242, 242), Color.FromArgb(235, 235, 235), Color.FromArgb(221, 221, 221), Color.FromArgb(207, 207, 207) }; border = Color.FromArgb(112, 112, 112); }
                    if (danger && Enabled) { c = new[] { Color.FromArgb(250, 210, 200), Color.FromArgb(240, 170, 155), Color.FromArgb(225, 115, 95), Color.FromArgb(200, 80, 60) }; border = Color.FromArgb(140, 40, 30); fg = Color.White; }
                    using (var p = Theme.RoundRect(r, 3)) { Theme.FillGlossy(g, p, r, c[0], c[1], c[2], c[3]); using (var pen = new Pen(border)) g.DrawPath(pen, p); }
                    using (var p = Theme.RoundRect(RectangleF.Inflate(r, -1, -1), 2)) using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255))) g.DrawPath(pen, p);
                    if (primary && Enabled && !_down)
                        using (var p = Theme.RoundRect(RectangleF.Inflate(r, -1.5f, -1.5f), 2)) using (var pen = new Pen(Color.FromArgb(140, 72, 216, 251))) g.DrawPath(pen, p);
                    if (!Enabled) fg = Color.FromArgb(131, 131, 131);
                    break;
                }
                case Chrome.XP:
                {
                    Color top = Color.White, bot = Color.FromArgb(214, 208, 197);
                    if (_down) { top = Color.FromArgb(229, 228, 221); bot = Color.FromArgb(241, 240, 234); }
                    if (danger && Enabled) { top = Color.FromArgb(255, 220, 200); bot = Color.FromArgb(230, 120, 90); }
                    using (var p = Theme.RoundRect(r, 3))
                    {
                        using (var b = new LinearGradientBrush(r, top, bot, LinearGradientMode.Vertical))
                        {
                            b.InterpolationColors = new ColorBlend { Colors = new[] { top, Theme.Mix(top, bot, 0.25f), bot }, Positions = new[] { 0f, 0.8f, 1f } };
                            g.FillPath(b, p);
                        }
                        using (var pen = new Pen(Enabled ? Color.FromArgb(0, 60, 116) : Color.FromArgb(201, 199, 186))) g.DrawPath(pen, p);
                    }
                    if (Enabled && (_hover || primary) && !_down)
                    {
                        Color i1 = _hover ? Color.FromArgb(255, 240, 207) : Color.FromArgb(206, 231, 255);
                        Color i2 = _hover ? Color.FromArgb(229, 151, 0) : Color.FromArgb(105, 130, 238);
                        var ir = RectangleF.Inflate(r, -1.5f, -1.5f);
                        using (var p = Theme.RoundRect(ir, 2))
                        using (var b = new LinearGradientBrush(ir, i1, i2, LinearGradientMode.Vertical))
                        using (var pen = new Pen(b, 2f)) g.DrawPath(pen, p);
                    }
                    if (!Enabled) fg = Color.FromArgb(161, 161, 146);
                    break;
                }
                case Chrome.Win10:
                {
                    Color fill = primary ? t.Accent : danger ? t.Danger : Color.FromArgb(204, 204, 204);
                    if (_down) fill = primary ? Theme.Darken(t.Accent, 0.2f) : Color.FromArgb(153, 153, 153);
                    if (!Enabled) fill = Color.FromArgb(204, 204, 204);
                    if (t.Dark && !primary && !danger) fill = !Enabled ? t.Surface2 : _down ? Color.FromArgb(102, 102, 102) : Color.FromArgb(51, 51, 51);
                    if (t.Dark && !Enabled && (primary || danger)) fill = Theme.Mix(fill, t.Window, 0.5f);
                    using (var b = new SolidBrush(fill)) g.FillRectangle(b, 0, 0, Width, Height);
                    if (_hover && Enabled && !_down)
                        using (var pen = new Pen(primary ? Theme.Darken(t.Accent, 0.35f) : t.Dark ? Color.FromArgb(133, 133, 133) : Color.FromArgb(122, 122, 122), 2)) g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
                    fg = !Enabled ? Color.FromArgb(122, 122, 122) : primary || danger ? Color.White : t.Dark ? Color.White : Color.Black;
                    break;
                }
                case Chrome.Mac:
                {
                    rad = Math.Min(Height / 2f, 8);
                    if (primary || danger)
                    {
                        Color c0 = danger ? t.Danger : t.Accent;
                        Color top = _down ? Theme.Darken(c0, 0.15f) : Theme.Lighten(c0, 0.18f), bot = _down ? Theme.Darken(c0, 0.25f) : c0;
                        if (!Enabled) { top = bot = Theme.Mix(c0, Color.White, 0.5f); }
                        using (var p = Theme.RoundRect(r, rad)) Theme.FillGradient(g, p, r, top, bot);
                        // 유리 하이라이트
                        var hr = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height / 2);
                        using (var p = Theme.RoundRect(hr, rad - 1)) using (var b = new LinearGradientBrush(hr, Color.FromArgb(90, 255, 255, 255), Color.FromArgb(5, 255, 255, 255), LinearGradientMode.Vertical)) g.FillPath(b, p);
                        fg = Color.White;
                    }
                    else
                    {
                        using (var sh = Theme.RoundRect(new RectangleF(r.X, r.Y + 1, r.Width, r.Height), rad)) using (var b = new SolidBrush(Color.FromArgb(18, 0, 0, 0))) g.FillPath(b, sh);
                        using (var p = Theme.RoundRect(r, rad))
                        {
                            Theme.FillGradient(g, p, r, _down ? t.Pressed : (t.Dark ? Theme.Mix(t.Surface2, Color.White, 0.06f) : Color.White), _down ? t.Pressed : (_hover ? t.Hover : t.Dark ? t.Surface2 : Color.FromArgb(250, 250, 252)));
                            using (var pen = new Pen(t.InputBorder)) g.DrawPath(pen, p);
                        }
                        if (!Enabled) fg = t.SubText;
                    }
                    break;
                }
                default: // Win11 / Ubuntu / Modern
                {
                    Color fill, border = Color.Empty;
                    if (primary) fill = _down ? Theme.Darken(t.Accent, 0.12f) : _hover ? t.AccentHover : t.Accent;
                    else if (danger) fill = _down ? Theme.Darken(t.Danger, 0.12f) : _hover ? Theme.Lighten(t.Danger, 0.1f) : t.Danger;
                    else if (Kind == BtnKind.Ghost) fill = _down ? t.Pressed : _hover ? t.Hover : Color.Transparent;
                    else
                    {
                        fill = _down ? t.Pressed : _hover ? t.Hover : (t.Chrome == Chrome.Win11 && !t.Dark ? Color.FromArgb(251, 251, 251) : t.Chrome == Chrome.Ubuntu ? (t.Dark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(234, 234, 234)) : t.Surface2);
                        border = t.Chrome == Chrome.Ubuntu ? Color.Empty : t.Dark ? t.Border : t.InputBorder;
                    }
                    if (!Enabled) { fill = t.Dark ? Theme.Mix(t.Surface2, t.Window, 0.5f) : Theme.Mix(fill.A == 0 ? t.Surface2 : fill, Color.White, 0.55f); }
                    using (var p = Theme.RoundRect(r, rad))
                    {
                        if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                        if (border != Color.Empty) using (var pen = new Pen(border)) g.DrawPath(pen, p);
                    }
                    if (t.Chrome == Chrome.Win11 && !primary && !danger && Kind != BtnKind.Ghost && Enabled)
                        using (var pen = new Pen(Color.FromArgb(30, t.Dark ? Color.White : Color.Black))) g.DrawLine(pen, r.X + rad, r.Bottom, r.Right - rad, r.Bottom);
                    fg = !Enabled ? t.SubText : primary || danger ? t.AccentText : t.Text;
                    break;
                }
            }

            var tr = ClientRectangle;
            if (!string.IsNullOrEmpty(Icon))
            {
                var tw = TextRenderer.MeasureText(I18n.T(Text ?? ""), Font).Width;
                int iw = T.Dpi(18);
                int x0 = (Width - tw - iw - T.Dpi(6)) / 2;
                using (var f = new Font("Segoe MDL2 Assets", Font.Size + 0.5f))
                    TextRenderer.DrawText(g, I18n.T(Icon), f, new Rectangle(x0, 0, iw, Height), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                tr = new Rectangle(x0 + iw + T.Dpi(6), 0, tw + 2, Height);
                TextRenderer.DrawText(g, I18n.T(Text), Font, tr, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else TextRenderer.DrawText(g, I18n.T(Text), Font, tr, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  체크박스 / 토글 스위치 / 라디오
    // ═══════════════════════════════════════════════════════════════
    public class TCheck : Control
    {
        bool _checked, _hover;
        public bool Radio { get; }
        public event EventHandler CheckedChanged;
        public string Group { get; set; }

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                if (value && Radio && Parent != null)
                    foreach (var c in AllRadios(FindForm() ?? (Control)Parent))
                        if (c != this && c.Group == Group && c._checked) { c._checked = false; c.Invalidate(); c.CheckedChanged?.Invoke(c, EventArgs.Empty); }
                Invalidate();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        static IEnumerable<TCheck> AllRadios(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is TCheck tc && tc.Radio) yield return tc;
                foreach (var x in AllRadios(c)) yield return x;
            }
        }

        bool UseSwitch => T.Cur.Switches && !Radio;

        public TCheck(string text, bool radio = false, string group = "g")
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Radio = radio; Group = group;
            Text = text;
            Font = T.Cur.Font;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, T.Dpi(3), T.Dpi(16), T.Dpi(3));
            Fit();
        }

        int GlyphW => UseSwitch ? T.Dpi(T.Cur.Chrome == Chrome.Win10 ? 44 : 40) : T.Dpi(T.Cur.Chrome == Chrome.XP || T.Cur.Chrome == Chrome.Win7 ? 13 : 18);
        int GlyphH => UseSwitch ? T.Dpi(20) : GlyphW;

        void Fit()
        {
            var sz = TextRenderer.MeasureText(I18n.T(Text ?? ""), Font);
            Width = GlyphW + (string.IsNullOrEmpty(Text) ? 0 : T.Dpi(8) + sz.Width) + 2;
            Height = Math.Max(GlyphH + 4, sz.Height + 4);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            if (Radio) Checked = true; else Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            int gw = GlyphW, gh = GlyphH;
            var gr = new RectangleF(0.5f, (Height - gh) / 2f, gw - 1, gh - 1);
            float alpha = Enabled ? 1f : 0.45f;
            Color A(Color c) => Color.FromArgb((int)(c.A * alpha), c);

            if (UseSwitch)
            {
                float rad = gr.Height / 2;
                bool win10 = t.Chrome == Chrome.Win10;
                using (var p = Theme.RoundRect(gr, rad))
                {
                    if (_checked)
                    {
                        using (var b = new SolidBrush(A(_hover ? t.AccentHover : t.Accent))) g.FillPath(b, p);
                    }
                    else
                    {
                        using (var b = new SolidBrush(A(t.Chrome == Chrome.Mac && !t.Dark ? Color.FromArgb(225, 225, 230) : t.Dark ? (t.Chrome == Chrome.Mac || t.Chrome == Chrome.Ubuntu ? Theme.Mix(t.Surface2, Color.White, 0.12f) : t.Surface2) : (t.Chrome == Chrome.Ubuntu ? Color.FromArgb(214, 214, 214) : t.Input)))) g.FillPath(b, p);
                        if (t.Chrome != Chrome.Mac && t.Chrome != Chrome.Ubuntu)
                            using (var pen = new Pen(A(win10 ? (t.Dark ? t.Text : Color.Black) : t.SubText), win10 ? 2f : 1f)) g.DrawPath(pen, p);
                    }
                }
                float kd = t.Chrome == Chrome.Mac || t.Chrome == Chrome.Ubuntu ? gh - 4 : (_checked || _hover ? gh - 8 : gh - 10);
                float kx = _checked ? gr.Right - kd - (gh - kd) / 2 : gr.X + (gh - kd) / 2;
                float ky = gr.Y + (gr.Height - kd) / 2;
                Color knob = _checked ? Color.White : (t.Chrome == Chrome.Mac || t.Chrome == Chrome.Ubuntu ? Color.White : (win10 ? (t.Dark ? t.Text : Color.Black) : t.SubText));
                if (t.Chrome == Chrome.Mac || t.Chrome == Chrome.Ubuntu)
                    using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillEllipse(b, kx, ky + 1, kd, kd);
                using (var b = new SolidBrush(A(knob))) g.FillEllipse(b, kx, ky, kd, kd);
            }
            else if (Radio)
            {
                var c = new RectangleF(gr.X + 0.5f, gr.Y + 0.5f, gr.Width - 1, gr.Height - 1);
                switch (t.Chrome)
                {
                    case Chrome.XP:
                        using (var b = new LinearGradientBrush(c, Color.FromArgb(220, 220, 215), Color.White, LinearGradientMode.ForwardDiagonal)) g.FillEllipse(b, c);
                        using (var pen = new Pen(A(Color.FromArgb(28, 81, 128)))) g.DrawEllipse(pen, c);
                        if (_checked) using (var b = new LinearGradientBrush(c, Color.FromArgb(85, 215, 80), Color.FromArgb(33, 161, 33), LinearGradientMode.ForwardDiagonal)) g.FillEllipse(b, RectangleF.Inflate(c, -3.5f, -3.5f));
                        break;
                    case Chrome.Win7:
                        using (var b = new LinearGradientBrush(c, Color.FromArgb(203, 207, 213), Color.FromArgb(246, 246, 246), LinearGradientMode.ForwardDiagonal)) g.FillEllipse(b, c);
                        using (var pen = new Pen(A(_hover ? Color.FromArgb(60, 127, 177) : Color.FromArgb(142, 143, 143)))) g.DrawEllipse(pen, c);
                        if (_checked) using (var b = new LinearGradientBrush(c, Color.FromArgb(90, 190, 255), Color.FromArgb(10, 80, 160), LinearGradientMode.ForwardDiagonal)) g.FillEllipse(b, RectangleF.Inflate(c, -3.5f, -3.5f));
                        break;
                    default:
                        if (_checked)
                        {
                            using (var b = new SolidBrush(A(t.Accent))) g.FillEllipse(b, c);
                            float d = c.Width * (_hover ? 0.5f : 0.42f);
                            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, c.X + (c.Width - d) / 2, c.Y + (c.Height - d) / 2, d, d);
                        }
                        else
                        {
                            using (var b = new SolidBrush(A(t.Dark ? t.Surface2 : t.Input))) g.FillEllipse(b, c);
                            using (var pen = new Pen(A(_hover ? t.Text : t.SubText))) g.DrawEllipse(pen, c);
                        }
                        break;
                }
            }
            else
            {
                var c = new RectangleF(gr.X + 0.5f, gr.Y + 0.5f, gr.Width - 1, gr.Height - 1);
                switch (t.Chrome)
                {
                    case Chrome.XP:
                        using (var b = new LinearGradientBrush(c, Color.FromArgb(220, 220, 215), Color.White, LinearGradientMode.ForwardDiagonal)) g.FillRectangle(b, c);
                        using (var pen = new Pen(A(Color.FromArgb(28, 81, 128)))) g.DrawRectangle(pen, c.X, c.Y, c.Width, c.Height);
                        if (_checked) DrawCheck(g, c, A(Color.FromArgb(33, 161, 33)), 2f);
                        break;
                    case Chrome.Win7:
                        using (var b = new LinearGradientBrush(c, Color.FromArgb(203, 207, 213), Color.FromArgb(246, 246, 246), LinearGradientMode.ForwardDiagonal)) g.FillRectangle(b, c);
                        using (var pen = new Pen(A(_hover ? Color.FromArgb(60, 127, 177) : Color.FromArgb(142, 143, 143)))) g.DrawRectangle(pen, c.X, c.Y, c.Width, c.Height);
                        if (_checked) DrawCheck(g, c, A(Color.FromArgb(28, 81, 128)), 2f);
                        break;
                    default:
                        using (var p = Theme.RoundRect(c, Math.Max(2, t.Radius / 1.5f)))
                        {
                            if (_checked) using (var b = new SolidBrush(A(t.Accent))) g.FillPath(b, p);
                            else
                            {
                                using (var b = new SolidBrush(A(t.Input))) g.FillPath(b, p);
                                using (var pen = new Pen(A(_hover ? t.Text : t.SubText))) g.DrawPath(pen, p);
                            }
                        }
                        if (_checked) DrawCheck(g, c, Color.White, 1.8f);
                        break;
                }
            }
            if (!string.IsNullOrEmpty(Text))
                TextRenderer.DrawText(g, I18n.T(Text), Font, new Rectangle(gw + T.Dpi(8), 0, Width - gw - T.Dpi(8), Height), Enabled ? t.Text : t.SubText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        static void DrawCheck(Graphics g, RectangleF c, Color col, float w)
        {
            using (var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[]
                {
                    new PointF(c.X + c.Width * 0.22f, c.Y + c.Height * 0.52f),
                    new PointF(c.X + c.Width * 0.42f, c.Y + c.Height * 0.72f),
                    new PointF(c.X + c.Width * 0.78f, c.Y + c.Height * 0.30f)
                });
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  입력 칸 (TextBox 를 감싼 테마 테두리)
    // ═══════════════════════════════════════════════════════════════
    public class TInput : Panel
    {
        public readonly TextBox Box;
        bool _focus, _hover;
        protected int RightPad;

        public TInput(int width = 260, Control inner = null)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            var t = T.Cur;
            Box = inner as TextBox ?? new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = t.Input;
            Box.ForeColor = t.InputText;
            Box.Font = t.Font;
            Controls.Add(Box);
            Width = T.Dpi(width);
            Height = t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7 ? T.Fh(23) : T.Fh(32);
            BackColor = t.Input;
            Margin = new Padding(0, 0, T.Dpi(6), 0);
            Box.GotFocus += (s, e) => { _focus = true; Invalidate(); };
            Box.LostFocus += (s, e) => { _focus = false; Invalidate(); };
            Box.MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            Box.MouseLeave += (s, e) => { _hover = false; Invalidate(); };
            Cursor = Cursors.IBeam;
            Click += (s, e) => Box.Focus();
        }

        public override string Text { get => Box.Text; set => Box.Text = value; }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = T.Dpi(8);
            Box.Width = Width - pad * 2 - RightPad;
            Box.Location = new Point(pad, (Height - Box.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7 ? 0 : t.Radius;
            Color border = _focus ? t.Accent : _hover ? t.Text : t.InputBorder;
            if (t.Chrome == Chrome.Win7 && (_focus || _hover)) border = Color.FromArgb(61, 123, 173);
            if (t.Chrome == Chrome.XP) border = t.InputBorder;
            using (var p = Theme.RoundRect(r, rad))
            {
                using (var b = new SolidBrush(Enabled ? t.Input : Theme.Mix(t.Input, t.Window, 0.6f))) g.FillPath(b, p);
                using (var pen = new Pen(t.Chrome == Chrome.Win11 ? (_focus ? t.InputBorder : t.InputBorder) : border, t.Chrome == Chrome.Win10 && _focus ? 2 : 1)) g.DrawPath(pen, p);
            }
            if (t.Chrome == Chrome.Win11)
            {
                // Fluent: 포커스 시 아래쪽 강조선
                using (var pen = new Pen(_focus ? t.Accent : Color.FromArgb(120, t.Dark ? Color.White : Color.Black), _focus ? 2f : 1f))
                    g.DrawLine(pen, r.X + rad, r.Bottom - (_focus ? 0.5f : 0), r.Right - rad, r.Bottom - (_focus ? 0.5f : 0));
            }
            if (t.Chrome == Chrome.Mac && _focus)
                using (var p = Theme.RoundRect(RectangleF.Inflate(r, 1.5f, 1.5f), rad + 1.5f)) using (var pen = new Pen(Color.FromArgb(110, t.Accent), 3)) g.DrawPath(pen, p);
            PaintExtra(g);
        }

        protected virtual void PaintExtra(Graphics g) { }
    }

    /// <summary>숫자 입력 (휠/화살표로 조절)</summary>
    public class TNumber : TInput
    {
        decimal _value;
        public decimal Minimum = 0, Maximum = 100, Increment = 1;
        public event EventHandler ValueChanged;

        public TNumber(decimal min, decimal max, int width = 96) : base(width)
        {
            Minimum = min; Maximum = max;
            RightPad = T.Dpi(20);
            Box.TextAlign = HorizontalAlignment.Right;
            Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Up) { Value += Increment; e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { Value -= Increment; e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { Commit(); e.Handled = e.SuppressKeyPress = true; }
            };
            Box.LostFocus += (s, e) => Commit();
            Box.MouseWheel += (s, e) => Value += e.Delta > 0 ? Increment : -Increment;
            MouseDown += (s, e) =>
            {
                if (e.X < Width - RightPad - T.Dpi(4)) return;
                Value += e.Y < Height / 2 ? Increment : -Increment;
            };
            Cursor = Cursors.Default;
            Value = min;
        }

        void Commit()
        {
            if (decimal.TryParse(Box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var v)) Value = v;
            else Box.Text = _value.ToString("0.##");
        }

        public decimal Value
        {
            get => _value;
            set
            {
                var v = Math.Max(Minimum, Math.Min(Maximum, value));
                Box.Text = v.ToString("0.##");
                if (v == _value) return;
                _value = v;
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void PaintExtra(Graphics g)
        {
            var t = T.Cur;
            int x = Width - RightPad - T.Dpi(2), w = RightPad;
            using (var f = new Font("Segoe MDL2 Assets", T.Pt(6.5f)))
            {
                TextRenderer.DrawText(g, "\uE70E", f, new Rectangle(x, 2, w, Height / 2 - 2), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "\uE70D", f, new Rectangle(x, Height / 2, w, Height / 2 - 2), t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  드롭다운 (테마 메뉴로 펼침)
    // ═══════════════════════════════════════════════════════════════
    public class TCombo : Control
    {
        public readonly List<object> Items = new List<object>();
        int _sel = -1;
        bool _hover, _open;
        public event EventHandler SelectedIndexChanged;

        public TCombo(int width = 260, params object[] items)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Items.AddRange(items);
            Width = T.Dpi(width);
            Height = T.Cur.Chrome == Chrome.XP || T.Cur.Chrome == Chrome.Win7 ? T.Fh(23) : T.Fh(32);
            Font = T.Cur.Font;
            Cursor = Cursors.Hand;
            TabStop = true;
            Margin = new Padding(0, 0, T.Dpi(6), 0);
            if (Items.Count > 0) _sel = 0;
        }

        public int SelectedIndex
        {
            get => _sel;
            set
            {
                int v = Items.Count == 0 ? -1 : Math.Max(-1, Math.Min(Items.Count - 1, value));
                if (v == _sel) return;
                _sel = v; Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public object SelectedItem
        {
            get => _sel >= 0 && _sel < Items.Count ? Items[_sel] : null;
            set { SelectedIndex = Items.IndexOf(value); }
        }

        public void SetItems(IEnumerable<object> items, int select = 0)
        {
            Items.Clear(); Items.AddRange(items);
            _sel = -1;
            SelectedIndex = Items.Count > 0 ? Math.Max(0, Math.Min(select, Items.Count - 1)) : -1;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Focused) SelectedIndex = Math.Max(0, _sel + (e.Delta > 0 ? -1 : 1)); base.OnMouseWheel(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down) SelectedIndex = Math.Min(Items.Count - 1, _sel + 1);
            else if (e.KeyCode == Keys.Up) SelectedIndex = Math.Max(0, _sel - 1);
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || (e.KeyCode == Keys.F4)) Open();
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left && Enabled) Open(); base.OnMouseDown(e); }

        public bool DroppedDown => _open;

        void Open()
        {
            if (Items.Count == 0) return;
            var menu = new ContextMenuStrip { Renderer = new TMenuRenderer(), ShowImageMargin = false, ShowCheckMargin = true, Font = Font };
            for (int i = 0; i < Items.Count; i++)
            {
                int idx = i;
                var it = new ToolStripMenuItem(Items[i]?.ToString() ?? "") { Checked = i == _sel };
                it.Click += (s, e) => SelectedIndex = idx;
                menu.Items.Add(it);
            }
            menu.MinimumSize = new Size(Width, 0);
            menu.Closed += (s, e) => { _open = false; Invalidate(); BeginInvoke((Action)(() => menu.Dispose())); };
            _open = true; Invalidate();
            menu.Show(this, new Point(0, Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            int bw = T.Dpi(t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7 ? 17 : 28);
            Color fg = Enabled ? t.InputText : t.SubText;
            switch (t.Chrome)
            {
                case Chrome.XP:
                {
                    using (var b = new SolidBrush(Enabled ? Color.White : t.Window)) g.FillRectangle(b, r);
                    using (var pen = new Pen(t.InputBorder)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                    var br = new RectangleF(Width - bw - 1.5f, 1.5f, bw, Height - 3.5f);
                    Color c1 = _hover ? Color.FromArgb(253, 255, 255) : Color.FromArgb(193, 211, 251), c2 = _hover ? Color.FromArgb(185, 218, 251) : Color.FromArgb(160, 190, 247);
                    using (var p = Theme.RoundRect(br, 2)) { Theme.FillGradient(g, p, br, c1, c2); using (var pen = new Pen(Color.FromArgb(185, 202, 239))) g.DrawPath(pen, p); }
                    DrawChevron(g, br, Color.FromArgb(77, 97, 133), 1.6f);
                    break;
                }
                case Chrome.Win7:
                {
                    var p0 = Theme.RoundRect(r, 2);
                    if (_hover || _open) Theme.FillGlossy(g, p0, r, Color.FromArgb(234, 246, 253), Color.FromArgb(217, 240, 252), Color.FromArgb(190, 230, 253), Color.FromArgb(167, 217, 245));
                    else Theme.FillGlossy(g, p0, r, Color.FromArgb(242, 242, 242), Color.FromArgb(235, 235, 235), Color.FromArgb(221, 221, 221), Color.FromArgb(207, 207, 207));
                    using (var pen = new Pen(_hover ? Color.FromArgb(60, 127, 177) : Color.FromArgb(112, 112, 112))) g.DrawPath(pen, p0);
                    p0.Dispose();
                    DrawChevron(g, new RectangleF(Width - bw, 0, bw, Height), Color.Black, 1.3f);
                    break;
                }
                case Chrome.Win10:
                {
                    Color cFill = t.Dark ? (Enabled ? (_hover || _open ? t.Hover : t.Input) : t.Surface2) : (Enabled ? Color.White : t.Surface2);
                    Color cLine = t.Dark ? (_hover || _open || Focused ? Color.White : t.InputBorder) : (_hover || _open || Focused ? Color.FromArgb(0, 0, 0) : Color.FromArgb(153, 153, 153));
                    using (var b = new SolidBrush(cFill)) g.FillRectangle(b, r);
                    using (var pen = new Pen(cLine, 2)) g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
                    DrawChevron(g, new RectangleF(Width - bw, 0, bw, Height), t.Dark ? t.Text : Color.Black, 1.3f);
                    break;
                }
                default:
                {
                    Color fill = t.Chrome == Chrome.Win11 && !t.Dark ? (_hover ? Color.FromArgb(246, 246, 246) : Color.FromArgb(251, 251, 251)) : (_hover ? t.Hover : t.Input);
                    if (t.Chrome == Chrome.Mac && !t.Dark) fill = Color.White;
                    if (t.Dark) fill = _hover ? t.Hover : t.Input;
                    using (var p = Theme.RoundRect(r, t.Radius))
                    {
                        using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                        using (var pen = new Pen(Focused || _open ? t.Accent : t.InputBorder)) g.DrawPath(pen, p);
                    }
                    if (t.Chrome == Chrome.Mac)
                    {
                        // macOS 팝업 버튼: 오른쪽 파란 캡슐
                        var cr = new RectangleF(Width - T.Dpi(22), T.Dpi(5), T.Dpi(17), Height - T.Dpi(10) - 1);
                        using (var p = Theme.RoundRect(cr, 4)) Theme.FillGradient(g, p, cr, Theme.Lighten(t.Accent, 0.15f), t.Accent);
                        using (var f = new Font("Segoe MDL2 Assets", T.Pt(6f)))
                        {
                            TextRenderer.DrawText(g, "\uE70E", f, new Rectangle((int)cr.X, (int)cr.Y - 1, (int)cr.Width, (int)cr.Height / 2 + 1), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                            TextRenderer.DrawText(g, "\uE70D", f, new Rectangle((int)cr.X, (int)(cr.Y + cr.Height / 2) - 1, (int)cr.Width, (int)cr.Height / 2 + 1), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        }
                    }
                    else DrawChevron(g, new RectangleF(Width - bw, 0, bw, Height), t.SubText, 1.3f);
                    break;
                }
            }
            string text = SelectedItem?.ToString() ?? "";
            TextRenderer.DrawText(g, I18n.T(text), Font, new Rectangle(T.Dpi(8), 0, Width - bw - T.Dpi(10), Height), fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        static void DrawChevron(Graphics g, RectangleF r, Color c, float w)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            float s = Math.Min(4.5f, r.Width / 4) * T.DpiScale;
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) });
        }
    }

    /// <summary>테마 색의 메뉴 (드롭다운·트레이 메뉴 공용)</summary>
    public sealed class TMenuRenderer : ToolStripProfessionalRenderer
    {
        public TMenuRenderer() : base(new Colors()) { RoundedEdges = false; }

        sealed class Colors : ProfessionalColorTable
        {
            Theme t => T.Cur;
            public override Color ToolStripDropDownBackground => t.Chrome == Chrome.XP ? Color.White : t.Dark ? t.Surface2 : t.Surface;
            public override Color MenuItemSelected => t.Chrome == Chrome.XP || t.Chrome == Chrome.Win10 ? t.Accent : t.Hover;
            public override Color MenuItemSelectedGradientBegin => MenuItemSelected;
            public override Color MenuItemSelectedGradientEnd => MenuItemSelected;
            public override Color MenuItemBorder => t.Chrome == Chrome.Win7 ? Color.FromArgb(168, 216, 235) : MenuItemSelected;
            public override Color MenuBorder => t.Chrome == Chrome.XP ? Color.FromArgb(172, 168, 153) : t.Border;
            public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
            public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
            public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
            public override Color SeparatorDark => t.Border;
            public override Color SeparatorLight => t.Border;
            public override Color CheckBackground => Color.Transparent;
            public override Color CheckSelectedBackground => Color.Transparent;
            public override Color CheckPressedBackground => Color.Transparent;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var t = T.Cur;
            e.TextColor = !e.Item.Enabled ? t.SubText : e.Item.Selected && (t.Chrome == Chrome.XP || t.Chrome == Chrome.Win10) ? Color.White : (t.Dark ? t.Text : t.Text);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var t = T.Cur;
            var r = e.ImageRectangle;
            using (var pen = new Pen(e.Item.Selected && (t.Chrome == Chrome.XP || t.Chrome == Chrome.Win10) ? Color.White : t.Accent, 2f))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(pen, new[] { new PointF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.5f), new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f), new PointF(r.X + r.Width * 0.82f, r.Y + r.Height * 0.28f) });
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = T.Cur.SubText; base.OnRenderArrow(e); }
    }

    // ═══════════════════════════════════════════════════════════════
    //  세그먼트 (간단/세부/전문가, 필수/권장/상향…)
    // ═══════════════════════════════════════════════════════════════
    public class TSegment : Control
    {
        readonly string[] _items;
        int _sel, _hover = -1;
        public event EventHandler SelectedIndexChanged;

        public TSegment(params string[] items)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            _items = items;
            Font = T.Cur.Font;
            // 칸은 똑같은 폭으로 나눠 그리므로, 합이 아니라 가장 긴 글자 기준 × 칸 수 (긴 항목이 잘리던 문제)
            int w = items.Length * items.Max(s => TextRenderer.MeasureText(I18n.T(s), T.Cur.Bold).Width + T.Dpi(28));
            Size = new Size(w + 6, T.Cur.Chrome == Chrome.XP || T.Cur.Chrome == Chrome.Win7 ? T.Fh(26) : T.Fh(34));
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, T.Dpi(6), 0);
        }

        public int SelectedIndex
        {
            get => _sel;
            set { if (value == _sel) return; _sel = value; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); }
        }

        int Hit(int x) => Math.Max(0, Math.Min(_items.Length - 1, (x - 3) * _items.Length / Math.Max(1, Width - 6)));
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.X); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (Enabled) SelectedIndex = Hit(e.X); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = t.Chrome == Chrome.Mac ? Height / 2f - 1 : Math.Max(t.Radius, t.Chrome == Chrome.Win10 ? 0 : 3);
            bool flatSel = t.Chrome == Chrome.Win10 || t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7 || t.Chrome == Chrome.Ubuntu || t.Dark;
            using (var p = Theme.RoundRect(r, rad))
            {
                using (var b = new SolidBrush(t.Chrome == Chrome.XP ? Color.White : t.Dark ? t.Surface2 : Theme.Mix(t.Surface2, t.Border, 0.35f))) g.FillPath(b, p);
                using (var pen = new Pen(t.Chrome == Chrome.XP ? t.InputBorder : t.Border)) g.DrawPath(pen, p);
            }
            float sw = (Width - 6f) / _items.Length;
            for (int i = 0; i < _items.Length; i++)
            {
                var cr = new RectangleF(3 + i * sw, 3, sw, Height - 7);
                bool sel = i == _sel;
                if (sel)
                {
                    using (var p = Theme.RoundRect(cr, Math.Max(0, rad - 2)))
                    {
                        if (t.Chrome == Chrome.Win7) Theme.FillGlossy(g, p, cr, Color.FromArgb(234, 246, 253), Color.FromArgb(217, 240, 252), Color.FromArgb(190, 230, 253), Color.FromArgb(167, 217, 245));
                        else if (t.Chrome == Chrome.XP) Theme.FillGradient(g, p, cr, Color.FromArgb(74, 140, 240), Color.FromArgb(33, 93, 198));
                        else using (var b = new SolidBrush(flatSel ? t.Accent : t.Surface)) g.FillPath(b, p);
                        if (!flatSel) using (var pen = new Pen(Color.FromArgb(30, 0, 0, 0))) g.DrawPath(pen, p);
                        if (t.Chrome == Chrome.Win7) using (var pen = new Pen(Color.FromArgb(60, 127, 177))) g.DrawPath(pen, p);
                    }
                }
                else if (i == _hover && Enabled)
                    using (var p = Theme.RoundRect(cr, Math.Max(0, rad - 2))) using (var b = new SolidBrush(Color.FromArgb(t.Dark ? 30 : 18, t.Dark ? Color.White : Color.Black))) g.FillPath(b, p);
                Color fg = sel ? (flatSel && t.Chrome != Chrome.Win7 ? t.AccentText : (t.Chrome == Chrome.Win7 ? Color.Black : t.Accent)) : t.Text;
                if (!Enabled) fg = t.SubText;
                TextRenderer.DrawText(g, I18n.T(_items[i]), sel ? t.Bold : Font, Rectangle.Round(cr), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  슬라이더 / 진행 막대
    // ═══════════════════════════════════════════════════════════════
    public class TSlider : Control
    {
        int _value, _min, _max = 100;
        bool _drag;
        public event EventHandler ValueChanged;
        public Func<int, string> Format = v => v + "%";

        public TSlider(int min, int max, int width = 220)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            _min = min; _max = max;
            Size = new Size(T.Dpi(width), T.Dpi(28));
            Font = T.Cur.Font;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, T.Dpi(6), 0);
        }

        public int Value
        {
            get => _value;
            set { int v = Math.Max(_min, Math.Min(_max, value)); if (v == _value) return; _value = v; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty); }
        }

        int TrackW => Width - T.Dpi(56);
        void SetFromX(int x) => Value = _min + (int)Math.Round((x - T.Dpi(8)) / (double)Math.Max(1, TrackW - T.Dpi(16)) * (_max - _min));
        protected override void OnMouseDown(MouseEventArgs e) { _drag = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (_drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Value += e.Delta > 0 ? 5 : -5; base.OnMouseWheel(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            float x0 = T.Dpi(8), x1 = TrackW - T.Dpi(8), cy = Height / 2f;
            float pos = x0 + (x1 - x0) * (_value - _min) / Math.Max(1f, _max - _min);
            float th = t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7 ? 4 : 4;
            using (var p = Theme.RoundRect(new RectangleF(x0, cy - th / 2, x1 - x0, th), th / 2)) using (var b = new SolidBrush(t.Dark ? t.Border : Theme.Mix(t.InputBorder, t.Window, 0.2f))) g.FillPath(b, p);
            using (var p = Theme.RoundRect(new RectangleF(x0, cy - th / 2, Math.Max(th, pos - x0), th), th / 2)) using (var b = new SolidBrush(t.Accent)) g.FillPath(b, p);
            float kd = T.Dpi(t.Chrome == Chrome.Win10 ? 8 : 16);
            if (t.Chrome == Chrome.Win10)
                using (var b = new SolidBrush(t.Accent)) g.FillRectangle(b, pos - 4, cy - T.Dpi(11), 8, T.Dpi(22));
            else if (t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7)
            {
                var kr = new RectangleF(pos - 5, cy - T.Dpi(10), 10, T.Dpi(20));
                using (var p = Theme.RoundRect(kr, 2)) { Theme.FillGradient(g, p, kr, Color.White, Color.FromArgb(214, 214, 214)); using (var pen = new Pen(t.Chrome == Chrome.XP ? Color.FromArgb(28, 81, 128) : Color.FromArgb(112, 112, 112))) g.DrawPath(pen, p); }
            }
            else
            {
                using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillEllipse(b, pos - kd / 2, cy - kd / 2 + 1, kd, kd);
                using (var b = new SolidBrush(t.Dark ? t.Text : Color.White)) g.FillEllipse(b, pos - kd / 2, cy - kd / 2, kd, kd);
                using (var pen = new Pen(t.Border)) g.DrawEllipse(pen, pos - kd / 2, cy - kd / 2, kd, kd);
                if (t.Chrome == Chrome.Win11) using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, pos - kd / 4, cy - kd / 4, kd / 2, kd / 2);
            }
            TextRenderer.DrawText(g, I18n.T(Format(_value)), Font, new Rectangle(TrackW, 0, Width - TrackW, Height), t.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    public class TProgress : Control
    {
        double _value;
        public Color? BarColor;
        public double Value { get => _value; set { _value = Math.Max(0, Math.Min(1, value)); Invalidate(); } }

        public TProgress(int width = 300)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(T.Dpi(width), T.Dpi(T.Cur.Chrome == Chrome.XP || T.Cur.Chrome == Chrome.Win7 ? 16 : 8));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color bar = BarColor ?? t.Accent;
            if (t.Chrome == Chrome.XP)
            {
                using (var p = Theme.RoundRect(r, 3)) { using (var b = new SolidBrush(Color.White)) g.FillPath(b, p); using (var pen = new Pen(Color.FromArgb(104, 104, 104))) g.DrawPath(pen, p); }
                int blocks = (int)((Width - 6) * _value / 9);
                for (int i = 0; i < blocks; i++)
                {
                    var br = new RectangleF(3 + i * 9, 3, 7, Height - 7);
                    using (var b = new LinearGradientBrush(br, Color.FromArgb(160, 240, 150), Color.FromArgb(40, 190, 40), LinearGradientMode.Vertical)) g.FillRectangle(b, br);
                }
                return;
            }
            if (t.Chrome == Chrome.Win7)
            {
                using (var p = Theme.RoundRect(r, 2)) { Theme.FillGradient(g, p, r, Color.FromArgb(230, 230, 230), Color.FromArgb(205, 205, 205)); using (var pen = new Pen(Color.FromArgb(178, 178, 178))) g.DrawPath(pen, p); }
                var fr = new RectangleF(1.5f, 1.5f, (Width - 3.5f) * (float)_value, Height - 3.5f);
                if (fr.Width > 1) using (var p = Theme.RoundRect(fr, 1)) Theme.FillGlossy(g, p, fr, Color.FromArgb(150, 240, 150), Color.FromArgb(90, 215, 90), Color.FromArgb(6, 176, 37), Color.FromArgb(30, 200, 60));
                return;
            }
            float rad = Height / 2f;
            using (var p = Theme.RoundRect(r, t.Chrome == Chrome.Win10 ? 0 : rad)) using (var b = new SolidBrush(t.Dark ? t.Surface2 : Theme.Mix(t.InputBorder, t.Window, 0.4f))) g.FillPath(b, p);
            if (_value > 0.001)
                using (var p = Theme.RoundRect(new RectangleF(r.X, r.Y, Math.Max(Height, r.Width * (float)_value), r.Height), t.Chrome == Chrome.Win10 ? 0 : rad)) using (var b = new SolidBrush(bar)) g.FillPath(b, p);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  카드 (섹션 묶음)
    // ═══════════════════════════════════════════════════════════════
    public class TCard : Panel
    {
        public readonly TableLayoutPanel Body;
        public string Title;
        public string Subtitle;

        public TCard(string title, string subtitle = null)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            var t = T.Cur;
            Title = title; Subtitle = subtitle;
            BackColor = CardFill;
            int top = string.IsNullOrEmpty(title) ? T.Dpi(14) : T.Fh(string.IsNullOrEmpty(subtitle) ? 42 : 60);
            if (t.Chrome == Chrome.XP && !string.IsNullOrEmpty(title)) top = T.Fh(string.IsNullOrEmpty(subtitle) ? 30 : 46);
            Padding = new Padding(T.Dpi(18), top, T.Dpi(18), T.Dpi(14));
            Margin = new Padding(0, 0, 0, T.Dpi(12));
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Body = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = BackColor, Margin = Padding.Empty };
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, T.Dpi(150)));
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(Body);
        }

        public static Color CardFill
        {
            get
            {
                var t = T.Cur;
                return t.Chrome == Chrome.XP ? t.Surface : t.Chrome == Chrome.Win7 ? Color.White : t.Chrome == Chrome.Win10 && !t.Dark ? Color.White : t.Surface;
            }
        }

        public void SetWidth(int w) { MinimumSize = new Size(w, 0); MaximumSize = new Size(w, 0); }

        // ── 긴 설명 글이 카드 밖으로 나가지 않도록 실제 남은 폭에 맞춰 줄바꿈 ──
        readonly Dictionary<Label, int> _origMax = new Dictionary<Label, int>();
        bool _fitting;
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_fitting || MaximumSize.Width <= 0) return;
            _fitting = true;
            try { FitLabels(this, 0); }
            finally { _fitting = false; }
        }

        void FitLabels(Control parent, int x0)
        {
            int right = Width - Padding.Right;
            foreach (Control c in parent.Controls)
            {
                if (!c.Visible) continue;
                int x = x0 + c.Left;
                if (c is Label lb && lb.AutoSize)
                {
                    if (!_origMax.TryGetValue(lb, out int orig)) _origMax[lb] = orig = lb.MaximumSize.Width > 0 ? lb.MaximumSize.Width : int.MaxValue;
                    int avail = Math.Max(T.Dpi(80), right - x - lb.Margin.Right - T.Dpi(4));
                    int want = Math.Min(orig, avail);
                    if (lb.MaximumSize.Width != want) lb.MaximumSize = new Size(want, 0);
                }
                else if (c.HasChildren && !(c is TCard)) FitLabels(c, x);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            switch (t.Chrome)
            {
                case Chrome.XP:
                {
                    // 작업창(Task Pane) 그룹 상자 느낌
                    using (var p = Theme.RoundRect(r, 5)) { using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p); using (var pen = new Pen(t.Border)) g.DrawPath(pen, p); }
                    if (!string.IsNullOrEmpty(Title))
                    {
                        var hr = new RectangleF(r.X, r.Y, r.Width, T.Fh(24));
                        using (var p = Theme.TopRound(hr, 5)) using (var b = new LinearGradientBrush(hr, Color.White, Color.FromArgb(198, 211, 247), LinearGradientMode.Horizontal)) g.FillPath(b, p);
                    }
                    break;
                }
                case Chrome.Win7:
                    using (var p = Theme.RoundRect(r, 4)) { using (var b = new SolidBrush(Color.White)) g.FillPath(b, p); using (var pen = new Pen(t.Border)) g.DrawPath(pen, p); }
                    break;
                case Chrome.Win10:
                    using (var b = new SolidBrush(t.Dark ? t.Surface : Color.White)) g.FillRectangle(b, r);
                    using (var pen = new Pen(t.Border)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                    break;
                case Chrome.Mac:
                {
                    using (var sh = Theme.RoundRect(new RectangleF(r.X, r.Y + 1.5f, r.Width, r.Height), t.CardRadius)) using (var b = new SolidBrush(Color.FromArgb(14, 0, 0, 0))) g.FillPath(b, sh);
                    using (var p = Theme.RoundRect(r, t.CardRadius))
                    {
                        using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p);
                        // 리퀴드 글래스: 위쪽 반사광
                        var hr = new RectangleF(r.X, r.Y, r.Width, Math.Min(Padding.Top - T.Dpi(2), r.Height));   // 본문 패널에 가려지지 않는 머리 부분에만
                        using (var b = new LinearGradientBrush(hr, Color.FromArgb(70, 210, 225, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                        { var clip = g.Clip; g.SetClip(p); g.FillRectangle(b, hr); g.Clip = clip; }
                        using (var pen = new Pen(Color.FromArgb(t.Dark ? 40 : 200, 255, 255, 255), 1.2f)) g.DrawPath(pen, p);
                        using (var pen = new Pen(t.Dark ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(40, 0, 0, 0))) g.DrawPath(pen, p);
                    }
                    break;
                }
                default:
                    using (var p = Theme.RoundRect(r, t.CardRadius))
                    {
                        using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p);
                        using (var pen = new Pen(t.Border)) g.DrawPath(pen, p);
                    }
                    break;
            }
            if (!string.IsNullOrEmpty(Title))
            {
                Color tc = t.Chrome == Chrome.XP ? Color.FromArgb(33, 93, 198) : t.Text;
                int ty = t.Chrome == Chrome.XP ? T.Dpi(5) : T.Dpi(14);
                TextRenderer.DrawText(g, I18n.T(Title), t.Chrome == Chrome.XP ? t.Bold : t.CardTitle, new Point(T.Dpi(t.Chrome == Chrome.XP ? 10 : 18), ty), tc, TextFormatFlags.NoPadding);
                if (!string.IsNullOrEmpty(Subtitle))
                    TextRenderer.DrawText(g, I18n.T(Subtitle), t.Small, new Rectangle(T.Dpi(18), ty + T.Fh(t.Chrome == Chrome.XP ? 22 : 24), Width - T.Dpi(36), T.Fh(20)), t.SubText, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>테마 라벨 도우미</summary>
    public static class L
    {
        public static Label Text(string s, bool sub = false, int maxWidth = 560)
        {
            var t = T.Cur;
            return new Label
            {
                Text = s, AutoSize = true, ForeColor = sub ? t.SubText : t.Text, BackColor = Color.Transparent,
                Font = sub ? t.Small : t.Font, MaximumSize = new Size(T.Dpi(maxWidth), 0), Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(4))
            };
        }

        public static Label Color_(string s, Color c, bool bold = false)
        {
            var l = Text(s);
            l.ForeColor = c;
            if (bold) l.Font = T.Cur.Bold;
            return l;
        }

        public static FlowLayoutPanel Row(params Control[] cs)
        {
            var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), BackColor = Color.Transparent };
            foreach (var c in cs)
            {
                if (c is Label lb) lb.Margin = new Padding(0, T.Dpi(7), T.Dpi(8), 0);
                f.Controls.Add(c);
            }
            return f;
        }

        public static FlowLayoutPanel Stack(params Control[] cs)
        {
            var f = Row(cs);
            f.FlowDirection = FlowDirection.TopDown;
            foreach (Control c in f.Controls) if (c is Label lb) lb.Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(2));
            return f;
        }
    }
}
