using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NowKit;

/// <summary>
/// 다국어 (한국어 · English). 코드는 한국어 문자열을 그대로 쓰고, 화면에 보일 때만 바꾼다
/// (비교·저장 값은 한국어 그대로라 동작이 바뀌지 않음).
/// 표: i18n_en.tsv (DeckNow · ReNow · 태블릿 앱이 같은 표를 씀). 찾는 순서: 그대로 → {0} 틀 → 아는 조각 바꾸기.
/// Pref: "auto"(Windows 표시 언어) · "ko" · "en".
/// </summary>
public static class I18n
{
    public static string Pref { get; private set; } = "auto";
    public static bool En { get; private set; }

    static readonly Dictionary<string, string> Exact = new();
    static readonly List<(Regex re, string en, int lit)> Patterns = new();
    static readonly List<(string ko, string en)> Frags = new();
    static readonly Dictionary<string, string> Cache = new();
    static readonly object Lock = new();
    static bool _loaded;
    static readonly Regex Hangul = new("[가-힣]", RegexOptions.Compiled);
    static readonly Regex Ph = new(@"\{(\d+)\}", RegexOptions.Compiled);

    public static void Init(string pref)
    {
        Pref = pref is "ko" or "en" ? pref : "auto";
        En = Pref == "en" || (Pref == "auto" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ko");
        lock (Lock) Cache.Clear();
        if (En) Load();
    }

    static void Load()
    {
        lock (Lock)
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                var asm = typeof(I18n).Assembly;
                // 앱 표(i18n_en.tsv) + 공용 표(kit.i18n_en.tsv)
                foreach (string name in asm.GetManifestResourceNames().Where(n => n.EndsWith("i18n_en.tsv")).OrderBy(n => n.StartsWith("kit.") ? 1 : 0))
                {
                using var r = new StreamReader(asm.GetManifestResourceStream(name), Encoding.UTF8);
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    int tab = line.IndexOf('\t');
                    if (tab <= 0) continue;
                    string ko = Unesc(line.Substring(0, tab)), en = Unesc(line.Substring(tab + 1));
                    if (Ph.IsMatch(ko))
                    {
                        var sb = new StringBuilder("^");
                        int last = 0, lit = 0;
                        foreach (Match m in Ph.Matches(ko))
                        {
                            string part = ko.Substring(last, m.Index - last);
                            sb.Append(Regex.Escape(part)); lit += part.Length;
                            sb.Append("(?<p").Append(m.Groups[1].Value).Append(">.*?)");
                            last = m.Index + m.Length;
                        }
                        string tail = ko.Substring(last);
                        sb.Append(Regex.Escape(tail)).Append('$'); lit += tail.Length;
                        if (lit == 0 || !Hangul.IsMatch(ko)) continue;
                        try { Patterns.Add((new Regex(sb.ToString(), RegexOptions.Singleline), en, lit)); } catch { }
                    }
                    else
                    {
                        if (!Exact.ContainsKey(ko)) Exact[ko] = en;
                        string t = ko.Trim();
                        if (t != ko && !Exact.ContainsKey(t)) Exact[t] = en.Trim();
                        if (Hangul.Matches(t).Count >= 2) Frags.Add((t, en.Trim()));
                    }
                }
                }
                Patterns.Sort((a, b) => b.lit.CompareTo(a.lit));
                Frags.Sort((a, b) => b.ko.Length.CompareTo(a.ko.Length));
            }
            catch { }
        }
    }

    static string Unesc(string s)
    {
        if (s.IndexOf('\\') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                char n = s[++i];
                sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n);
            }
            else sb.Append(s[i]);
        }
        return sb.ToString();
    }

    /// <summary>화면에 보일 글자. 한국어 설정이거나 한글이 없으면 그대로.</summary>
    public static string T(string s)
    {
        if (!En || string.IsNullOrEmpty(s) || !Hangul.IsMatch(s)) return s;
        lock (Lock)
        {
            if (Cache.TryGetValue(s, out var c)) return c;
            string r = Find(s, 0);
            if (Cache.Count > 4000) Cache.Clear();
            Cache[s] = r;
            return r;
        }
    }

    /// <summary>틀을 옮긴 뒤 값을 채움: F("{0}개 지움", n)</summary>
    public static string F(string fmt, params object[] a) { try { return string.Format(T(fmt), a); } catch { return string.Format(fmt, a); } }

    /// <summary>표에 꼭 맞는 것만 (사용자가 지은 이름 등은 조각 바꾸기를 하지 않음)</summary>
    public static string Exactly(string s)
    {
        if (!En || string.IsNullOrEmpty(s)) return s;
        lock (Lock) return Exact.TryGetValue(s, out var e) ? e : Exact.TryGetValue(s.Trim(), out e) ? e : s;
    }

    static string Find(string s, int depth)
    {
        if (Exact.TryGetValue(s, out var e)) return e;
        string t = s.Trim();
        if (t.Length != s.Length && Exact.TryGetValue(t, out e)) return s.Substring(0, s.IndexOf(t[0])) + e + s.Substring(s.IndexOf(t[0]) + t.Length);
        if (s.IndexOf('\n') >= 0)
            return string.Join("\n", s.Split('\n').Select(l => Hangul.IsMatch(l) ? Find(l, depth) : l));
        if (depth < 2)
            foreach (var (re, en, _) in Patterns)
            {
                var m = re.Match(s);
                if (!m.Success) continue;
                return Ph.Replace(en, x =>
                {
                    var g = m.Groups["p" + x.Groups[1].Value];
                    if (!g.Success) return x.Value;
                    return Hangul.IsMatch(g.Value) ? Find(g.Value, depth + 1) : g.Value;
                });
            }
        // 아는 조각만 바꾸기 (긴 것부터)
        string r = s;
        foreach (var (ko, en) in Frags)
        {
            if (r.IndexOf(ko, System.StringComparison.Ordinal) < 0) continue;
            r = r.Replace(ko, en);
            if (!Hangul.IsMatch(r)) break;
        }
        return r;
    }

    // ── WinForms: 컨트롤 트리에 걸어 두면 나중에 바뀌는 글자 · 새로 붙는 컨트롤까지 바꾼다 ──
    static readonly ConditionalWeakTable<object, object> Hooked = new();
    [System.ThreadStatic] static bool _busy;

    public static void Apply(Control c)
    {
        if (!En || c == null || Hooked.TryGetValue(c, out _)) return;
        Hooked.Add(c, null);
        Fix(c);
        c.TextChanged += (s, e) => Fix((Control)s);
        c.ControlAdded += (s, e) => Apply(e.Control);
        if (c.ContextMenuStrip != null) Apply(c.ContextMenuStrip);
        if (c is ToolStrip ts) HookStrip(ts);
        foreach (Control k in c.Controls) Apply(k);
    }

    static void Fix(Control c)
    {
        if (_busy || c is TextBoxBase || c is ToolStrip) return;
        if (c is ComboBox cb && cb.DropDownStyle != ComboBoxStyle.DropDownList) return;
        string t = c.Text;
        if (string.IsNullOrEmpty(t) || !Hangul.IsMatch(t)) return;
        string n = T(t);
        if (n == t) return;
        _busy = true;
        try { c.Text = n; } finally { _busy = false; }
    }

    /// <summary>메뉴(트레이 · 오른쪽 클릭): 열 때마다 항목 글자를 바꾼다</summary>
    public static void HookStrip(ToolStrip ts)
    {
        if (!En || ts == null) return;
        if (!Hooked.TryGetValue(ts, out _)) Hooked.Add(ts, null);
        Items(ts.Items);
        if (ts is ToolStripDropDown dd) dd.Opening += (s, e) => Items(((ToolStrip)s).Items);
        ts.ItemAdded += (s, e) => Item(e.Item);
    }

    static void Items(ToolStripItemCollection items) { foreach (ToolStripItem i in items) Item(i); }
    static void Item(ToolStripItem i)
    {
        if (!string.IsNullOrEmpty(i.Text) && Hangul.IsMatch(i.Text)) i.Text = T(i.Text);
        if (!string.IsNullOrEmpty(i.ToolTipText) && Hangul.IsMatch(i.ToolTipText)) i.ToolTipText = T(i.ToolTipText);
        if (i is ToolStripDropDownItem d && d.HasDropDownItems) Items(d.DropDownItems);
    }

    // ── 메시지 상자 ──
    public static DialogResult Box(IWin32Window owner, string text, string caption = null, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        => MessageBox.Show(owner, T(text), T(caption ?? ""), buttons, icon);
    public static DialogResult Box(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
        => MessageBox.Show(owner, T(text), T(caption ?? ""), buttons, icon, def);
    public static DialogResult Box(string text, string caption = null, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        => MessageBox.Show(T(text), T(caption ?? ""), buttons, icon);
}
