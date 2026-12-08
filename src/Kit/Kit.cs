// NowKit — Now 시리즈(NAMU.LABS) 공용 바탕: 앱 정보 · 설정 저장 · 테마 · 언어 · 로그 · 권한 · 프로세스 · 크기 표시
// 모든 Now 앱이 같은 파일을 그대로 넣어 쓴다 (G:\as\github\NowKit\Kit → 각 앱 src\Kit, sync-kit.ps1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit.UI;

namespace NowKit
{
    /// <summary>앱 정보 + 9가지 성격 (관리자 · 자동 실행 · 런처 실행 · 런처 관리 · 런처 업데이트 · 자체 업데이트 · 추가 테마 · 클로드 테마 · CLI)</summary>
    public sealed class AppMeta
    {
        public string Name, Repo, DescKo, DescEn;
        public Color Brand;
        public bool NeedsAdmin, ExtraThemes, Cli, SelfUpdate = true;
        /// <summary>릴리스 자산 중 설치 파일 이름 앞부분 (기본 = 이름)</summary>
        public string AssetPrefix;
    }

    public static class Kit
    {
        public static AppMeta Meta;
        public static string Version => _ver ?? (_ver = ReadVersion());
        static string _ver;
        static string ReadVersion()
        {
            var a = Assembly.GetEntryAssembly() ?? typeof(Kit).Assembly;
            var iv = a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrEmpty(iv)) { int p = iv.IndexOf('+'); return p > 0 ? iv.Substring(0, p) : iv; }
            var v = a.GetName().Version; return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        public static string ExePath => _exe ?? (_exe = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName));
        static string _exe;
        public static string ExeDir => Path.GetDirectoryName(ExePath);
        /// <summary>exe 옆에 portable(.txt) 파일이 있으면 포터블: 설정 · 기록을 exe 폴더에</summary>
        public static bool Portable => File.Exists(Path.Combine(ExeDir, "portable")) || File.Exists(Path.Combine(ExeDir, "portable.txt"));
        public static string DataDir
        {
            get
            {
                if (_data != null) return _data;
                _data = Portable ? Path.Combine(ExeDir, "data") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NAMU.LABS", Meta.Name);
                try { Directory.CreateDirectory(_data); } catch { }
                return _data;
            }
        }
        static string _data;

        // ── 설정 (data\settings.json, 평면 키 → 값) ──
        static Dictionary<string, object> _set;
        static readonly object SetLock = new object();
        static string SetPath => Path.Combine(DataDir, "settings.json");
        static Dictionary<string, object> S
        {
            get
            {
                if (_set != null) return _set;
                try { _set = File.Exists(SetPath) ? MiniJson.Obj(MiniJson.Parse(File.ReadAllText(SetPath, Encoding.UTF8))) : null; } catch { _set = null; }
                return _set ?? (_set = new Dictionary<string, object>());
            }
        }
        public static string Get(string k, string def = "") { lock (SetLock) return S.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : def; }
        public static bool GetBool(string k, bool def) { lock (SetLock) return S.TryGetValue(k, out var v) && v is bool b ? b : def; }
        public static double GetNum(string k, double def) { lock (SetLock) return S.TryGetValue(k, out var v) && v is double d ? d : def; }
        public static object GetRaw(string k) { lock (SetLock) return S.TryGetValue(k, out var v) ? v : null; }
        public static void Set(string k, object v) { lock (SetLock) { if (v is int i) v = (double)i; else if (v is long l) v = (double)l; if (v == null) S.Remove(k); else S[k] = v; Save(); } }
        static void Save()
        {
            try
            {
                string tmp = SetPath + ".tmp";
                File.WriteAllText(tmp, MiniJson.Write(S), new UTF8Encoding(false));
                if (File.Exists(SetPath)) File.Replace(tmp, SetPath, null); else File.Move(tmp, SetPath);
            }
            catch (Exception ex) { Log("설정 저장 실패: " + ex.Message); }
        }

        // ── 로그 (data\log.txt, 512KB 넘으면 log.old.txt 로) ──
        static readonly object LogLock = new object();
        public static void Log(string s)
        {
            try
            {
                lock (LogLock)
                {
                    string p = Path.Combine(DataDir, "log.txt");
                    if (File.Exists(p) && new FileInfo(p).Length > 512 * 1024) { string o = Path.Combine(DataDir, "log.old.txt"); if (File.Exists(o)) File.Delete(o); File.Move(p, o); }
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        // ── 권한 ──
        public static bool IsAdmin
        {
            get { try { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } }
        }
        /// <summary>같은 exe 를 관리자 권한으로 다시 실행 (UAC). 취소하면 false</summary>
        public static bool RelaunchElevated(string args, bool wait = false)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(ExePath, args ?? "") { UseShellExecute = true, Verb = "runas", WorkingDirectory = ExeDir });
                if (wait) p?.WaitForExit();
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
        public static string JoinArgs(IEnumerable<string> args) => string.Join(" ", args.Select(Quote));
        public static string Quote(string a) => string.IsNullOrEmpty(a) ? "\"\"" : a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? a : "\"" + a.Replace("\\\"", "\\\\\"").Replace("\"", "\\\"") + (a.EndsWith("\\") ? "\\" : "") + "\"";

        /// <summary>프로그램 실행 후 출력 받기 (창 없음). 시간 초과면 종료하고 -1</summary>
        public static int Run(string file, string args, out string output, int timeoutMs = 120000, Encoding enc = null)
        {
            var sb = new StringBuilder();
            try
            {
                var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = enc ?? Encoding.UTF8, StandardErrorEncoding = enc ?? Encoding.UTF8 };
                using (var p = new Process { StartInfo = psi })
                {
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } output = sb.ToString(); return -1; }
                    p.WaitForExit();
                    output = sb.ToString(); return p.ExitCode;
                }
            }
            catch (Exception ex) { output = ex.Message; return -2; }
        }
        public static int Run(string file, string args, int timeoutMs = 120000) => Run(file, args, out _, timeoutMs);
        public static void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception ex) { Log("열기 실패 " + target + ": " + ex.Message); } }
        public static void Reveal(string path) { try { Process.Start("explorer.exe", "/select," + Quote(path)); } catch { } }

        // ── 표시 ──
        public static string Size(double b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB", "PB" };
            int i = 0; bool neg = b < 0; b = Math.Abs(b);
            while (b >= 1024 && i < u.Length - 1) { b /= 1024; i++; }
            return (neg ? "-" : "") + (i == 0 ? b.ToString("0") : b < 10 ? b.ToString("0.00") : b < 100 ? b.ToString("0.0") : b.ToString("0")) + " " + u[i];
        }
        public static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalDays >= 365) return (int)(d.TotalDays / 365) + "년 전";
            if (d.TotalDays >= 30) return (int)(d.TotalDays / 30) + "개월 전";
            if (d.TotalDays >= 1) return (int)d.TotalDays + "일 전";
            if (d.TotalHours >= 1) return (int)d.TotalHours + "시간 전";
            return Math.Max(0, (int)d.TotalMinutes) + "분 전";
        }

        // ── 테마 ──
        /// <summary>Windows 앱 모드가 어둡게인가</summary>
        public static bool SystemDark
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k?.GetValue("AppsUseLightTheme") is int v && v == 0; }
                catch { return false; }
            }
        }
        /// <summary>고를 수 있는 테마 이름: auto, light, dark (+ 추가 테마 이름)</summary>
        public static string[] ThemeChoices => new[] { "auto", "light", "dark" }.Concat(Meta.ExtraThemes ? Theme.All.Skip(2).Select(t => t.Name) : new string[0]).ToArray();
        public static string ThemeLabel(string k) => k == "auto" ? "자동 (Windows 따라감)" : k == "light" ? "심플 라이트" : k == "dark" ? "심플 다크" : k;
        public static void ApplyTheme()
        {
            string p = Get("theme", "auto");
            Theme b;
            if (p == "light") b = Theme.All[0];
            else if (p == "dark") b = Theme.All[1];
            else if (Meta.ExtraThemes && Theme.All.Skip(2).FirstOrDefault(x => x.Name == p) is Theme x2) b = x2;
            else b = SystemDark ? Theme.All[1] : Theme.All[0];
            var t = b.Clone();
            if (t.Chrome == Chrome.Modern)
            {
                // 심플 테마: 포인트 색만 앱 색으로
                var c = Meta.Brand;
                t.Accent = t.Dark ? Mix(c, Color.White, 0.08) : Mix(c, Color.Black, 0.06);
                t.AccentHover = Mix(t.Accent, Color.White, 0.12);
                t.SidebarSel = t.Dark ? t.SidebarSel : Mix(c, Color.White, 0.88);
                t.SidebarSelText = t.Dark ? Color.White : Mix(c, Color.Black, 0.15);
                t.AccentText = Luma(t.Accent) > 0.62 ? Color.Black : Color.White;
            }
            T.Cur = t;
        }
        public static Color Mix(Color a, Color b, double k) => Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        public static double Luma(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

        // ── 실행 틀 ──
        /// <summary>창을 다시 만들어 달라는 요청 (테마 · 언어 · 배율 바뀜)</summary>
        public static event Action RebuildRequested;
        public static void RequestRebuild() => RebuildRequested?.Invoke();

        static Mutex _single;
        /// <summary>이미 켜져 있으면 그 창을 앞으로 가져오고 false</summary>
        public static bool SingleInstance()
        {
            _single = new Mutex(true, @"Local\NAMU.LABS." + Meta.Name, out bool first);
            if (first) return true;
            try
            {
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExePath)))
                    if (p.Id != Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero)
                    { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); break; }
            }
            catch { }
            return false;
        }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        /// <summary>GUI 실행: 언어 · 테마 · 단일 실행 · 예외 기록 · 창 다시 만들기를 맡는다</summary>
        public static void RunGui(Func<Form> make)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { Log("오류: " + e.Exception); Dialogs.Error(null, "예상하지 못한 오류가 났습니다.\n\n" + e.Exception.Message); };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("치명적 오류: " + e.ExceptionObject);
            I18n.Init(Get("lang", "auto"));
            ApplyTheme();
            var ctx = new ApplicationContext();
            Form cur = null;
            Action show = null;
            show = () =>
            {
                var old = cur;
                if (old is KitForm okf) okf.MarkRebuilding();
                var nf = make();
                if (old != null && old.WindowState == FormWindowState.Normal) { nf.StartPosition = FormStartPosition.Manual; nf.Bounds = old.Bounds; }
                cur = nf;
                ctx.MainForm = nf;
                nf.FormClosed += (s, e) => { if (cur == nf) ctx.ExitThread(); };
                nf.Show();
                if (old != null) { cur = nf; old.Hide(); old.Close(); old.Dispose(); }
            };
            bool pending = false;
            RebuildRequested += () =>
            {
                if (pending || cur == null) return;
                pending = true;
                cur.BeginInvoke(new Action(() => { pending = false; I18n.Init(Get("lang", "auto")); ApplyTheme(); show(); }));
            };
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category != UserPreferenceCategory.General || Get("theme", "auto") != "auto") return;
                bool d = SystemDark;
                if (d != T.Cur.Dark) RequestRebuild();
            };
            show();
            Application.Run(ctx);
        }

        /// <summary>관리자 권한이 꼭 필요한 앱: 일반 권한이면 UAC 로 다시 실행하고 true(= 이 프로세스는 끝낼 것)</summary>
        public static bool ElevateIfNeeded(string[] args)
        {
            if (IsAdmin) return false;
            if (RelaunchElevated(JoinArgs(args))) return true;
            Dialogs.Error(null, Meta.Name + " 은(는) 저장 장치 · 메모리 · 시스템 설정을 다루기 때문에 관리자 권한이 필요합니다.\n권한 요청(UAC)을 허용해야 실행할 수 있습니다.");
            return true;
        }
    }
}
