using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace NowKit.UI
{
    /// <summary>창 모양(제목 표시줄·버튼·체크박스 그리기 방식)</summary>
    public enum Chrome { Win11, Win10, Win7, XP, Mac, Ubuntu, Modern }

    /// <summary>
    /// 테마 12종:
    ///  기본(Windows 11) · 기본 다크 · 라이트(Windows 10) · 라이트 다크 · 올드(Windows 7 Aero) · 클래식(Windows XP Luna)
    ///  심플 라이트 · 심플 다크(기본, 맨 앞) · 리퀴드(macOS) · 리퀴드 다크 · 오픈소스(Ubuntu Yaru) · 오픈소스 다크
    /// </summary>
    public sealed class Theme
    {
        public string Name, Description;
        public Chrome Chrome;
        public bool Dark;

        public Color Window, Surface, Surface2, Border, Text, SubText, Accent, AccentText, AccentHover;
        public Color Sidebar, Sidebar2, SidebarText, SidebarSel, SidebarSelText;
        public Color TitleBar, TitleBar2, TitleText;
        public Color Input, InputBorder, InputText, Hover, Pressed;
        public Color Danger = Color.FromArgb(220, 53, 69), Good = Color.FromArgb(46, 160, 67), Warn = Color.FromArgb(214, 140, 0);
        public Color Rec = Color.FromArgb(232, 56, 72);

        public int Radius;        // 컨트롤 모서리
        public int CardRadius;    // 카드 모서리
        public int TitleHeight;
        public string FontName;
        public float FontSize;
        public bool Switches;     // 체크박스 대신 토글 스위치

        Font _font, _bold, _small, _title, _big, _huge, _card;
        /// <summary>배율이 바뀌었으면 캐시된 글꼴을 버린다 (쓰던 창은 다시 만들어지므로 Dispose 는 GC 에 맡김)</summary>
        void CheckScale() { if (_fontScale != T.UiScale * T.MonScale || _myFontRev != _fontRev) { _font = _bold = _small = _title = _big = _huge = _card = null; _fontScale = T.UiScale * T.MonScale; _myFontRev = _fontRev; } }
        public Font Font { get { CheckScale(); return _font ?? (_font = MakeFont(FontSize, FontStyle.Regular)); } }
        public Font Bold { get { CheckScale(); return _bold ?? (_bold = MakeFont(FontSize, FontStyle.Bold)); } }
        public Font Small { get { CheckScale(); return _small ?? (_small = MakeFont(FontSize - 0.75f, FontStyle.Regular)); } }
        public Font TitleFont { get { CheckScale(); return _title ?? (_title = MakeFont(Chrome == Chrome.XP ? 9.5f : FontSize + 0.5f, Chrome == Chrome.XP || Chrome == Chrome.Mac || Chrome == Chrome.Ubuntu ? FontStyle.Bold : FontStyle.Regular, Chrome == Chrome.XP ? "Trebuchet MS" : null)); } }
        public Font Header { get { CheckScale(); return _big ?? (_big = MakeFont(FontSize + 4.5f, Chrome == Chrome.XP ? FontStyle.Bold : FontStyle.Bold)); } }
        /// <summary>카드 제목 (전에는 그릴 때마다 새 글꼴을 만들었음)</summary>
        public Font CardTitle { get { CheckScale(); return _card ?? (_card = MakeFont(FontSize + 1.5f, FontStyle.Bold)); } }
        public Font Huge { get { CheckScale(); return _huge ?? (_huge = MakeFont(FontSize + 12f, FontStyle.Bold)); } }

        static readonly string[] Installed = new InstalledFontCollection().Families.Select(f => f.Name).ToArray();

        float _fontScale = 1f;
        Font MakeFont(float size, FontStyle st, string family = null)
        {
            _fontScale = T.UiScale * T.MonScale;
            size *= T.UiScale * T.MonScale * FontScale;
            // 사용자가 고른 시스템 글꼴이 있으면 그것 먼저 (테마 글꼴 · XP 제목 글꼴보다 앞)
            string name = FontOverride.Length > 0 ? FontOverride : family ?? FontName;
            foreach (var cand in (name + ",Malgun Gothic,Segoe UI").Split(','))
                if (Installed.Contains(cand))
                    try { return new Font(cand, size, st); } catch { }   // 그 굵기가 없는 글꼴
            return new Font(FontFamily.GenericSansSerif, size, st);
        }

        // ── 사용자 글꼴 (설정 › 테마 › 글꼴) ──
        /// <summary>고른 시스템 글꼴 ("" = 테마 기본)</summary>
        public static string FontOverride { get; private set; } = "";
        static int _fontRev;
        int _myFontRev;
        /// <summary>글꼴 바꾸기 (설치되지 않은 이름이면 기본). 모든 테마의 글꼴을 다시 만든다</summary>
        public static void SetFontOverride(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length > 0 && !Installed.Contains(name)) name = "";
            if (name == FontOverride) return;
            FontOverride = name; _fontRev++;
        }
        /// <summary>고를 수 있는 시스템 글꼴 (보통 굵기가 있는 것, 이름순)</summary>
        public static string[] InstalledFamilies => _families ?? (_families = new InstalledFontCollection().Families.Where(f => { try { return f.IsStyleAvailable(FontStyle.Regular); } catch { return false; } }).Select(f => f.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray());
        static string[] _families;
        /// <summary>창 글꼴 크기 배율 (설정 › 테마 › 글꼴 › 크기, 1 = 테마 기본)</summary>
        public static float FontScale { get; private set; } = 1f;
        /// <summary>글꼴 크기 바꾸기 (퍼센트, 80~150). 모든 테마의 글꼴을 다시 만든다</summary>
        public static void SetFontScale(int percent)
        {
            float v = Math.Max(80, Math.Min(150, percent <= 0 ? 100 : percent)) / 100f;
            if (Math.Abs(v - FontScale) < 0.001f) return;
            FontScale = v; _fontRev++;
        }

        public static bool IsInstalled(string name) => !string.IsNullOrEmpty(name) && Installed.Contains(name);

        public Theme Clone() { var c = (Theme)MemberwiseClone(); c._font = c._bold = c._small = c._title = c._big = c._huge = c._card = null; return c; }
        public static Color C(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

        public static readonly Theme[] All =
        {
            new Theme
            {
                Name = "심플 라이트", Description = "깔끔한 평면 · 라이트 (기본)", Chrome = Chrome.Modern,
                Window = C(0xF5F6FA), Surface = C(0xFFFFFF), Surface2 = C(0xF0F1F6), Border = C(0xE3E5EC),
                Text = C(0x15171C), SubText = C(0x6A6F7E), Accent = C(0x5B5BF0), AccentText = Color.White, AccentHover = C(0x6D6DF4),
                Sidebar = C(0xFFFFFF), Sidebar2 = C(0xFFFFFF), SidebarText = C(0x4B5060), SidebarSel = C(0xEEEEFD), SidebarSelText = C(0x3F3FD8),
                TitleBar = C(0xFFFFFF), TitleBar2 = C(0xFFFFFF), TitleText = C(0x15171C),
                Input = C(0xFFFFFF), InputBorder = C(0xDADDE6), InputText = C(0x15171C), Hover = C(0xF0F1F6), Pressed = C(0xE6E8EF),
                Radius = 8, CardRadius = 12, TitleHeight = 38, FontName = "Segoe UI", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "심플 다크", Description = "깔끔한 평면 · 다크 (기본)", Chrome = Chrome.Modern, Dark = true,
                Window = C(0x111215), Surface = C(0x1B1C21), Surface2 = C(0x24262D), Border = C(0x2E3038),
                Text = C(0xECECF1), SubText = C(0x9A9CAA), Accent = C(0x7C5CFF), AccentText = Color.White, AccentHover = C(0x8F74FF),
                Sidebar = C(0x0C0D10), Sidebar2 = C(0x0C0D10), SidebarText = C(0xA9ABB8), SidebarSel = C(0x1F2027), SidebarSelText = C(0xFFFFFF),
                TitleBar = C(0x0C0D10), TitleBar2 = C(0x0C0D10), TitleText = C(0xECECF1),
                Input = C(0x24262D), InputBorder = C(0x363945), InputText = C(0xECECF1), Hover = C(0x2A2C34), Pressed = C(0x32343D),
                Danger = C(0xFF5D6C), Good = C(0x46D17E), Warn = C(0xFFC14D),
                Radius = 8, CardRadius = 12, TitleHeight = 38, FontName = "Segoe UI", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "기본", Description = "Windows 11 · Fluent", Chrome = Chrome.Win11,
                Window = C(0xF3F3F3), Surface = C(0xFBFBFB), Surface2 = C(0xF0F0F0), Border = C(0xE3E3E3),
                Text = C(0x1B1B1B), SubText = C(0x616161), Accent = C(0x005FB8), AccentText = Color.White, AccentHover = C(0x1A6FC2),
                Sidebar = C(0xF3F3F3), Sidebar2 = C(0xF3F3F3), SidebarText = C(0x1B1B1B), SidebarSel = C(0xEAEAEA), SidebarSelText = C(0x1B1B1B),
                TitleBar = C(0xF3F3F3), TitleBar2 = C(0xF3F3F3), TitleText = C(0x1B1B1B),
                Input = C(0xFFFFFF), InputBorder = C(0xD9D9D9), InputText = C(0x1B1B1B), Hover = C(0xEDEDED), Pressed = C(0xE3E3E3),
                Radius = 4, CardRadius = 8, TitleHeight = 40, FontName = "Segoe UI Variable Text", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "기본 다크", Description = "Windows 11 · Fluent 다크", Chrome = Chrome.Win11, Dark = true,
                Window = C(0x202020), Surface = C(0x2B2B2B), Surface2 = C(0x323232), Border = C(0x3A3A3A),
                Text = C(0xFFFFFF), SubText = C(0xB8B8B8), Accent = C(0x60CDFF), AccentText = C(0x000000), AccentHover = C(0x5AB9E6),
                Sidebar = C(0x202020), Sidebar2 = C(0x202020), SidebarText = C(0xFFFFFF), SidebarSel = C(0x2D2D2D), SidebarSelText = C(0xFFFFFF),
                TitleBar = C(0x202020), TitleBar2 = C(0x202020), TitleText = C(0xFFFFFF),
                Input = C(0x2D2D2D), InputBorder = C(0x454545), InputText = C(0xFFFFFF), Hover = C(0x383838), Pressed = C(0x2A2A2A),
                Danger = C(0xFF99A4), Good = C(0x6CCB5F), Warn = C(0xFCE100),
                Radius = 4, CardRadius = 8, TitleHeight = 40, FontName = "Segoe UI Variable Text", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "라이트", Description = "Windows 10 · 라이트", Chrome = Chrome.Win10,
                Window = C(0xFFFFFF), Surface = C(0xFFFFFF), Surface2 = C(0xF2F2F2), Border = C(0xDADADA),
                Text = C(0x000000), SubText = C(0x5D5D5D), Accent = C(0x0078D7), AccentText = Color.White, AccentHover = C(0x1484DD),
                Sidebar = C(0xF2F2F2), Sidebar2 = C(0xF2F2F2), SidebarText = C(0x000000), SidebarSel = C(0xDADADA), SidebarSelText = C(0x000000),
                TitleBar = C(0xFFFFFF), TitleBar2 = C(0xFFFFFF), TitleText = C(0x000000),
                Input = C(0xFFFFFF), InputBorder = C(0x999999), InputText = C(0x000000), Hover = C(0xE5E5E5), Pressed = C(0xCCCCCC),
                Radius = 0, CardRadius = 0, TitleHeight = 32, FontName = "Segoe UI", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "라이트 다크", Description = "Windows 10 · 다크", Chrome = Chrome.Win10, Dark = true,
                Window = C(0x191919), Surface = C(0x1F1F1F), Surface2 = C(0x2B2B2B), Border = C(0x3C3C3C),
                Text = C(0xFFFFFF), SubText = C(0xA6A6A6), Accent = C(0x0078D7), AccentText = Color.White, AccentHover = C(0x1484DD),
                Sidebar = C(0x2B2B2B), Sidebar2 = C(0x2B2B2B), SidebarText = C(0xFFFFFF), SidebarSel = C(0x464646), SidebarSelText = C(0xFFFFFF),
                TitleBar = C(0x1F1F1F), TitleBar2 = C(0x1F1F1F), TitleText = C(0xFFFFFF),
                Input = C(0x2B2B2B), InputBorder = C(0x6E6E6E), InputText = C(0xFFFFFF), Hover = C(0x333333), Pressed = C(0x464646),
                Danger = C(0xFF6B78), Good = C(0x4CC25A), Warn = C(0xFFB900),
                Radius = 0, CardRadius = 0, TitleHeight = 32, FontName = "Segoe UI", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "올드", Description = "Windows 7 · Aero", Chrome = Chrome.Win7,
                Window = C(0xF0F0F0), Surface = C(0xFFFFFF), Surface2 = C(0xF5F5F5), Border = C(0xD5DFE5),
                Text = C(0x1E1E1E), SubText = C(0x5A6B7B), Accent = C(0x3399FF), AccentText = Color.White, AccentHover = C(0x5CADFF),
                Sidebar = C(0xF2F7FD), Sidebar2 = C(0xD6E5F5), SidebarText = C(0x1E3287), SidebarSel = C(0xDCEBFC), SidebarSelText = C(0x1E3287),
                TitleBar = C(0xBCD4EE), TitleBar2 = C(0x9DBCE2), TitleText = C(0x000000),
                Input = C(0xFFFFFF), InputBorder = C(0xABADB3), InputText = C(0x000000), Hover = C(0xE5F3FB), Pressed = C(0xCCE8FF),
                Radius = 3, CardRadius = 4, TitleHeight = 30, FontName = "Segoe UI", FontSize = 9f, Switches = false
            },
            new Theme
            {
                Name = "클래식", Description = "Windows XP · Luna", Chrome = Chrome.XP,
                Window = C(0xECE9D8), Surface = C(0xF7F6EE), Surface2 = C(0xFFFFFF), Border = C(0xD0D0BF),
                Text = C(0x000000), SubText = C(0x4A4A4A), Accent = C(0x316AC5), AccentText = Color.White, AccentHover = C(0x4A82D8),
                Sidebar = C(0x7BA2E7), Sidebar2 = C(0x6375D6), SidebarText = C(0xFFFFFF), SidebarSel = C(0xFFFFFF), SidebarSelText = C(0x215DC6),
                TitleBar = C(0x0A5BEF), TitleBar2 = C(0x0040C8), TitleText = Color.White,
                Input = C(0xFFFFFF), InputBorder = C(0x7F9DB9), InputText = C(0x000000), Hover = C(0xFFF0C8), Pressed = C(0xE3E0D0),
                Radius = 3, CardRadius = 5, TitleHeight = 30, FontName = "Tahoma", FontSize = 8.5f, Switches = false
            },
            new Theme
            {
                Name = "리퀴드", Description = "macOS · Liquid Glass", Chrome = Chrome.Mac,
                Window = C(0xF2F2F5), Surface = C(0xFFFFFF), Surface2 = C(0xF5F5F7), Border = C(0xDCDCE1),
                Text = C(0x1D1D1F), SubText = C(0x6E6E73), Accent = C(0x0A84FF), AccentText = Color.White, AccentHover = C(0x3396FF),
                Sidebar = C(0xE9E9EE), Sidebar2 = C(0xDEDFE6), SidebarText = C(0x1D1D1F), SidebarSel = C(0xD2D3DB), SidebarSelText = C(0x1D1D1F),
                TitleBar = C(0xF7F7FA), TitleBar2 = C(0xE9E9EE), TitleText = C(0x3A3A3C),
                Input = C(0xFFFFFF), InputBorder = C(0xD1D1D6), InputText = C(0x1D1D1F), Hover = C(0xECECF1), Pressed = C(0xE0E0E6),
                Good = C(0x30B85C), Radius = 7, CardRadius = 14, TitleHeight = 38, FontName = "Segoe UI", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "리퀴드 다크", Description = "macOS · Liquid Glass 다크", Chrome = Chrome.Mac, Dark = true,
                Window = C(0x1C1C1E), Surface = C(0x2C2C2E), Surface2 = C(0x3A3A3C), Border = C(0x3D3D40),
                Text = C(0xF5F5F7), SubText = C(0x98989D), Accent = C(0x0A84FF), AccentText = Color.White, AccentHover = C(0x3396FF),
                Sidebar = C(0x262628), Sidebar2 = C(0x1F1F21), SidebarText = C(0xF5F5F7), SidebarSel = C(0x3A3A3C), SidebarSelText = C(0xFFFFFF),
                TitleBar = C(0x323234), TitleBar2 = C(0x2A2A2C), TitleText = C(0xE5E5EA),
                Input = C(0x2C2C2E), InputBorder = C(0x48484A), InputText = C(0xF5F5F7), Hover = C(0x3A3A3C), Pressed = C(0x48484A),
                Danger = C(0xFF453A), Good = C(0x30D158), Warn = C(0xFFD60A), Radius = 7, CardRadius = 14, TitleHeight = 38, FontName = "Segoe UI", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "오픈소스", Description = "Ubuntu · Yaru", Chrome = Chrome.Ubuntu,
                Window = C(0xFAFAFA), Surface = C(0xFFFFFF), Surface2 = C(0xF2F2F2), Border = C(0xDCDCDC),
                Text = C(0x3D3D3D), SubText = C(0x777777), Accent = C(0xE95420), AccentText = Color.White, AccentHover = C(0xF0662F),
                Sidebar = C(0xF0F0F0), Sidebar2 = C(0xF0F0F0), SidebarText = C(0x3D3D3D), SidebarSel = C(0xE95420), SidebarSelText = Color.White,
                TitleBar = C(0x2C2C2C), TitleBar2 = C(0x2C2C2C), TitleText = C(0xF7F7F7),
                Input = C(0xFFFFFF), InputBorder = C(0xCDCDCD), InputText = C(0x3D3D3D), Hover = C(0xEAEAEA), Pressed = C(0xDDDDDD),
                Rec = C(0xE95420), Radius = 6, CardRadius = 10, TitleHeight = 42, FontName = "Ubuntu", FontSize = 9.5f, Switches = true
            },
            new Theme
            {
                Name = "오픈소스 다크", Description = "Ubuntu · Yaru 다크", Chrome = Chrome.Ubuntu, Dark = true,
                Window = C(0x262626), Surface = C(0x303030), Surface2 = C(0x383838), Border = C(0x454545),
                Text = C(0xF7F7F7), SubText = C(0xABABAB), Accent = C(0xE95420), AccentText = Color.White, AccentHover = C(0xF0662F),
                Sidebar = C(0x2C2C2C), Sidebar2 = C(0x2C2C2C), SidebarText = C(0xF7F7F7), SidebarSel = C(0xE95420), SidebarSelText = Color.White,
                TitleBar = C(0x1F1F1F), TitleBar2 = C(0x1F1F1F), TitleText = C(0xF7F7F7),
                Input = C(0x2A2A2A), InputBorder = C(0x555555), InputText = C(0xF7F7F7), Hover = C(0x3A3A3A), Pressed = C(0x454545),
                Danger = C(0xF66151), Good = C(0x57E389), Warn = C(0xF8E45C), Rec = C(0xE95420), Radius = 6, CardRadius = 10, TitleHeight = 42, FontName = "Ubuntu", FontSize = 9.5f, Switches = true
            },
        };

        public static Theme Get(string name) { name = Canon(name); return All.FirstOrDefault(t => t.Name == name) ?? All[0]; }

        /// <summary>예전 이름 → 지금 이름 (모던 → 심플, 저장된 설정 · 태블릿이 보낸 이름)</summary>
        public static string Canon(string name) => name == "모던 다크" ? "심플 다크" : name == "모던 라이트" ? "심플 라이트" : name;

        /// <summary>밝은/어두운 짝: 시스템 테마 따라가기에서 서로 바꾼다 (짝이 없는 테마는 그대로)</summary>
        public static readonly (string light, string dark)[] Pairs = { ("기본", "기본 다크"), ("라이트", "라이트 다크"), ("심플 라이트", "심플 다크"), ("리퀴드", "리퀴드 다크"), ("오픈소스", "오픈소스 다크") };

        public static string ForSystem(string name, bool dark)
        {
            name = Canon(name);
            foreach (var p in Pairs) if (name == p.light || name == p.dark) return dark ? p.dark : p.light;
            return name;
        }

        public static bool HasPair(string name) { name = Canon(name); return Pairs.Any(p => p.light == name || p.dark == name); }

        /// <summary>Windows 설정 → 개인 설정 → 색 → '앱 모드' 가 어두움인지</summary>
        public static bool SystemDark()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch { return false; }
        }

        // ─────────────────────────────────────────────
        //  그리기 도우미
        // ─────────────────────────────────────────────
        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (rad <= 0.5f) { p.AddRectangle(r); return p; }
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static GraphicsPath TopRound(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }

        public static Color Mix(Color a, Color b, float t) =>
            Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

        public static Color Lighten(Color c, float t) => Mix(c, Color.White, t);
        public static Color Darken(Color c, float t) => Mix(c, Color.Black, t);

        public static void HQ(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static void FillGradient(Graphics g, GraphicsPath path, RectangleF r, Color top, Color bottom)
        {
            if (r.Height < 1 || r.Width < 1) return;
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 0.5f, r.Width, r.Height + 1), top, bottom, LinearGradientMode.Vertical))
                g.FillPath(b, path);
        }

        /// <summary>윈도우 7/XP 식 광택(위 절반 밝게) 그라디언트</summary>
        public static void FillGlossy(Graphics g, GraphicsPath path, RectangleF r, Color c1, Color c2, Color c3, Color c4)
        {
            if (r.Height < 2) return;
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 0.5f, r.Width, r.Height + 1), c1, c4, LinearGradientMode.Vertical))
            {
                var cb = new ColorBlend(4)
                {
                    Colors = new[] { c1, c2, c3, c4 },
                    Positions = new[] { 0f, 0.48f, 0.52f, 1f }
                };
                b.InterpolationColors = cb;
                g.FillPath(b, path);
            }
        }
    }
}
