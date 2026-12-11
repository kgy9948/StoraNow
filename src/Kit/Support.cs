// 문의 · 후원 · 버그 리포트 (Now 시리즈 공용)
//  - 버그 리포트: 개인정보(사용자 이름 · 사용자 경로 · 이메일 · 토큰 · 컴퓨터 이름)를 가린 로그 ZIP 을 만들고 폴더를 연 뒤,
//    요약(기기 · 조건 · 오류 · 시각 · 원인)이 채워진 메일 창(mailto)을 연다. mailto 는 첨부를 못 하므로 사용자가 ZIP 을 끌어 넣는다.
//  - 후원은 kgy9948.github.io/#support 한 곳으로 (링크가 바뀌어도 앱 업데이트 불필요)
//  - 디스코드는 초대 링크가 생길 때까지 숨김 (DiscordUrl 이 비면 버튼 없음)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit.UI;

namespace NowKit
{
    public static class Support
    {
        public const string Email = "kgy9948@naver.com";
        public const string XUrl = "https://x.com/Str_berry_misu";
        public const string DonateUrl = "https://kgy9948.github.io/#support";
        /// <summary>디스코드 초대 링크 (비어 있으면 버튼을 숨김)</summary>
        public const string DiscordUrl = "";

        static string Tx(string ko, string en) => I18n.En ? en : ko;

        /// <summary>정보 카드에 넣을 버튼 줄: 버그 리포트 · 이메일 · X · (디스코드) · 후원</summary>
        public static FlowLayoutPanel Buttons(IWin32Window owner)
        {
            var list = new List<Control>();
            var report = new TButton(Tx("버그 리포트", "Bug report"), BtnKind.Normal, ""); report.Click += (s, e) => BugReport(owner); list.Add(report);
            var mail = new TButton(Tx("이메일", "Email"), BtnKind.Normal, ""); mail.Click += (s, e) => Kit.Open("mailto:" + Email); list.Add(mail);
            var x = new TButton("X", BtnKind.Normal, ""); x.Click += (s, e) => Kit.Open(XUrl); list.Add(x);
            if (!string.IsNullOrEmpty(DiscordUrl)) { var d = new TButton("Discord", BtnKind.Normal, ""); d.Click += (s, e) => Kit.Open(DiscordUrl); list.Add(d); }
            var don = new TButton(Tx("후원", "Support"), BtnKind.Normal, ""); don.Click += (s, e) => Kit.Open(DonateUrl); list.Add(don);
            return L.Row(list.ToArray());
        }

        // ───────────────────────── 버그 리포트 ─────────────────────────

        public static void BugReport(IWin32Window owner)
        {
            TInput what = null, error = null, when = null;
            string auto = AutoSummary();
            Dialogs.Custom(owner, Tx("버그 리포트", "Bug report"),
                Tx("무엇을 하다가 어떤 문제가 생겼는지 적어 주세요. 로그는 개인정보(사용자 이름 · 경로 · 이메일 · 토큰)를 가려서 ZIP 으로 만듭니다.\n메일 창이 열리면 열린 폴더의 ZIP 을 메일에 끌어다 첨부해 주세요.",
                   "Describe what you were doing and what went wrong. Logs are zipped with personal data (user name, paths, emails, tokens) removed.\nWhen the mail window opens, drag the ZIP from the opened folder into it."),
                new[] { Tx("ZIP 만들고 메일 쓰기", "Create ZIP and write email"), Tx("요약 복사", "Copy summary"), Tx("닫기", "Close") },
                b =>
                {
                    what = Field(b, Tx("어떤 조건에서 (무엇을 하다가)", "Conditions (what you were doing)"), 3);
                    error = Field(b, Tx("어떤 오류가 (무엇이 잘못됐는지)", "What went wrong"), 3);
                    when = Field(b, Tx("언제", "When"), 1);
                    when.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    b.Body.Controls.Add(L.Text(Tx("자동으로 넣는 정보", "Added automatically") + "\n" + auto, true, 520));
                    b.CanClose = r =>
                    {
                        string sum = Summary(what.Text, error.Text, when.Text, auto);
                        if (r == 1) { try { Clipboard.SetText(RedactAll(sum)); } catch { } return false; }
                        if (r == 0) return Send(b, sum);
                        return true;
                    };
                }, 600);
        }

        static TInput Field(Dialogs.Box b, string label, int lines)
        {
            b.Body.Controls.Add(L.Text(label, true, 520));
            var i = new TInput(540) { Margin = new Padding(0, 0, 0, T.Dpi(8)) };
            if (lines > 1)
            {
                i.Box.Multiline = true; i.Box.AcceptsReturn = true;
                i.Height = T.Fh(22) * lines + T.Dpi(10); i.Box.Height = i.Height - T.Dpi(10);
            }
            b.Body.Controls.Add(i);
            return i;
        }

        static string Summary(string what, string error, string when, string auto)
        {
            string lastErr = LastLogError();
            return string.Join(Environment.NewLine, new[]
            {
                "[" + Kit.Meta.Name + " v" + Kit.Version + "] " + Tx("버그 리포트", "Bug report"),
                "",
                Tx("■ 어떤 기기", "■ Device") + Environment.NewLine + auto,
                Tx("■ 어느 조건에서", "■ Conditions") + ": " + Clean(what),
                Tx("■ 어떤 오류가", "■ Error") + ": " + Clean(error) + (lastErr != "" ? Environment.NewLine + Tx("  최근 기록된 오류: ", "  Last logged error: ") + lastErr : ""),
                Tx("■ 언제", "■ When") + ": " + Clean(when),
                Tx("■ 왜 (추정)", "■ Why (guess)") + ": " + Guess(error + " " + lastErr),
                "",
                Tx("(로그 ZIP 을 첨부해 주세요)", "(Please attach the log ZIP)")
            });
        }

        static string Clean(string s) { s = Redact((s ?? "").Trim()); return s == "" ? "-" : s; }

        static string Guess(string text)
        {
            var hints = new List<string>();
            var listen = ListeningMics();
            if (listen.Count > 0) hints.Add(Tx("Windows '이 장치로 듣기'가 켜진 마이크가 있어 목소리가 스피커로도 나갑니다 (방송 · 녹화에서 울림)", "A microphone has Windows 'Listen to this device' on, so your voice also plays to speakers (echo in streams)"));
            string t = text.ToLowerInvariant();
            if (t.Contains("access") || t.Contains("권한") || t.Contains("denied")) hints.Add(Tx("권한 부족", "Insufficient permissions"));
            if (t.Contains("network") || t.Contains("socket") || t.Contains("연결") || t.Contains("timeout")) hints.Add(Tx("네트워크 · 연결 문제", "Network / connection problem"));
            if (t.Contains("disk") || t.Contains("space") || t.Contains("공간")) hints.Add(Tx("저장 공간 문제", "Disk space"));
            return hints.Count == 0 ? Tx("확인 전", "Unknown yet") : string.Join("; ", hints);
        }

        /// <summary>ZIP 을 만들고 폴더 · 메일 창을 연다. 실패하면 창을 닫지 않음</summary>
        static bool Send(IWin32Window owner, string summary)
        {
            summary = RedactAll(summary);
            string zip;
            try { zip = MakeZip(summary); }
            catch (Exception ex) { Kit.Log("버그 리포트 ZIP 실패: " + ex.Message); Dialogs.Error(owner, Tx("로그 ZIP 을 만들지 못했습니다: ", "Could not create the log ZIP: ") + ex.Message); return false; }
            try { Process.Start("explorer.exe", "/select,\"" + zip + "\""); } catch { Kit.Open(Path.GetDirectoryName(zip)); }
            string subject = "[" + Kit.Meta.Name + " v" + Kit.Version + "] " + Tx("버그 리포트", "Bug report");
            string body = summary.Length > 1500 ? summary.Substring(0, 1500) + "…" : summary;
            Kit.Open("mailto:" + Email + "?subject=" + Uri.EscapeDataString(subject) + "&body=" + Uri.EscapeDataString(body));
            try { Clipboard.SetText(summary); } catch { }
            Kit.Log("버그 리포트 ZIP 만듦: " + Path.GetFileName(zip));
            return true;
        }

        /// <summary>data\reports\<앱>-report-날짜.zip : summary.txt · system.txt · log(가림) · settings(가림)</summary>
        public static string MakeZip(string summary)
        {
            string dir = Path.Combine(Kit.DataDir, "reports");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, Kit.Meta.Name + "-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            using (var fs = new FileStream(path, FileMode.Create))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                Entry(z, "summary.txt", RedactAll(summary));
                Entry(z, "system.txt", AutoSummary(true));
                foreach (var name in new[] { "log.old.txt", "log.txt", "settings.json" })
                {
                    string text = ReadShared(Path.Combine(Kit.DataDir, name), 2 * 1024 * 1024);
                    if (text != null) Entry(z, name, string.Join("\n", text.Split('\n').Select(Redact)));
                }
                foreach (var extra in ExtraLogs)
                {
                    try
                    {
                        string text = ReadShared(extra, 2 * 1024 * 1024);
                        if (text != null) Entry(z, "extra/" + Path.GetFileName(extra), string.Join("\n", text.Split('\n').Select(Redact)));
                    }
                    catch { }
                }
            }
            return path;
        }

        /// <summary>앱이 따로 쓰는 로그 파일 (있으면 ZIP 에 가려서 넣음)</summary>
        public static readonly List<string> ExtraLogs = new List<string>();

        static void Entry(ZipArchive z, string name, string text)
        {
            using (var w = new StreamWriter(z.CreateEntry(name).Open(), new UTF8Encoding(false))) w.Write(text);
        }

        static string ReadShared(string path, int max)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (s.Length > max) s.Seek(-max, SeekOrigin.End);
                    using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
                }
            }
            catch { return null; }
        }

        static string LastLogError()
        {
            string log = ReadShared(Path.Combine(Kit.DataDir, "log.txt"), 256 * 1024) ?? "";
            var line = log.Split('\n').LastOrDefault(l => Regex.IsMatch(l, @"\b(error|failed|exception)\b|오류|실패", RegexOptions.IgnoreCase));
            return line == null ? "" : Redact(line.Trim());
        }

        // ───────────────────────── 개인정보 가리기 ─────────────────────────

        public static string Redact(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            if (Regex.IsMatch(line, @"(?i)(token|secret|password|passwd|authorization|api[-_ ]?key|cookie|bearer)\s*[""']?\s*[:=]|비밀번호|인증 토큰"))
                line = Regex.Replace(line, @"(?i)((?:token|secret|password|passwd|authorization|api[-_ ]?key|cookie|bearer)\s*[""']?\s*[:=]\s*[""']?)[^""',;\s}]+", "$1[가림]");
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
            {
                line = Replace(line, home, "%USERPROFILE%");
                line = Replace(line, home.Replace('\\', '/'), "%USERPROFILE%");
            }
            line = Regex.Replace(line, @"(?i)([A-Z]:[\\/]Users[\\/])[^\\/""\r\n]+", "$1<user>");
            foreach (var who in new[] { Environment.UserName, Environment.MachineName })
                if (!string.IsNullOrEmpty(who) && who.Length >= 3) line = Regex.Replace(line, @"(?i)(?<![A-Za-z0-9])" + Regex.Escape(who) + @"(?![A-Za-z0-9])", "<user>");
            line = Regex.Replace(line, @"(?i)\b[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}\b", "[email]");
            line = Regex.Replace(line, @"\b[A-Za-z0-9_\-]{32,}\b", "[긴 키 가림]");
            line = Regex.Replace(line, @"\b(\d{1,3})\.(\d{1,3})\.\d{1,3}\.\d{1,3}\b", "$1.$2.x.x");
            return line;
        }

        public static string RedactAll(string text) => string.Join("\n", (text ?? "").Replace("\r\n", "\n").Split('\n').Select(Redact)).Replace("\n", Environment.NewLine);

        static string Replace(string s, string find, string with)
        {
            int i;
            while ((i = s.IndexOf(find, StringComparison.OrdinalIgnoreCase)) >= 0) s = s.Substring(0, i) + with + s.Substring(i + find.Length);
            return s;
        }

        // ───────────────────────── 기기 정보 ─────────────────────────

        public static string AutoSummary(bool full = false)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Tx("앱", "App") + ": " + Kit.Meta.Name + " v" + Kit.Version + (Kit.Portable ? " (portable)" : "") + (Kit.IsAdmin ? " · admin" : ""));
            sb.AppendLine("Windows: " + WinName() + " (" + Environment.OSVersion.Version + ", " + (Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit") + ")");
            string model = (RegStr(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer") + " " + RegStr(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName")).Trim();
            if (model != "") sb.AppendLine(Tx("기기", "Device") + ": " + model);
            sb.AppendLine("CPU: " + RegStr(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString").Trim() + " · " + Environment.ProcessorCount + " threads");
            try { var m = new MemStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(MemStatus)) }; if (GlobalMemoryStatusEx(ref m)) sb.AppendLine("RAM: " + (m.Total / (1024 * 1024 * 1024.0)).ToString("0.0") + " GB"); } catch { }
            try { sb.AppendLine(Tx("화면", "Screens") + ": " + string.Join(", ", Screen.AllScreens.Select(s => s.Bounds.Width + "x" + s.Bounds.Height + (s.Primary ? "*" : "")))); } catch { }
            sb.AppendLine(Tx("언어", "Language") + ": " + System.Globalization.CultureInfo.CurrentUICulture.Name);
            var listen = ListeningMics();
            if (listen.Count > 0) sb.AppendLine(Tx("⚠ '이 장치로 듣기' 켜진 마이크: ", "⚠ Mics with 'Listen to this device' on: ") + string.Join(", ", listen));
            if (full)
            {
                sb.AppendLine(".NET: " + Environment.Version);
                sb.AppendLine(Tx("가동 시간", "Uptime") + ": " + TimeSpan.FromMilliseconds(GetTickCount64()).ToString(@"d\.hh\:mm"));
                try { var d = new DriveInfo(Path.GetPathRoot(Kit.DataDir)); sb.AppendLine(Tx("남은 공간", "Free space") + ": " + (d.AvailableFreeSpace / (1024 * 1024 * 1024.0)).ToString("0.0") + " GB"); } catch { }
            }
            return Redact(sb.ToString().TrimEnd());
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct MemStatus { public uint Length, Load; public ulong Total, Avail, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        static string WinName()
        {
            string n = RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string build = RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild");
            if (int.TryParse(build, out int b) && b >= 22000) n = n.Replace("Windows 10", "Windows 11");
            string dv = RegStr(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            return (n + " " + dv).Trim();
        }

        static string RegStr(string key, string name)
        {
            try { using (var k = Registry.LocalMachine.OpenSubKey(key)) return Convert.ToString(k?.GetValue(name) ?? ""); } catch { return ""; }
        }

        /// <summary>
        /// Windows 소리 설정의 '이 장치로 듣기'가 켜진 (연결된) 마이크 → 목소리가 스피커로도 나가
        /// OBS 데스크톱 오디오 · Discord 화면 공유가 한 번 더 잡아 울림이 생긴다. "마이크 이름 → 재생 장치"
        /// </summary>
        public static List<string> ListeningMics()
        {
            var r = new List<string>();
            const string Base = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\";
            const string ListenOn = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},1", ListenTo = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},0";
            const string Name = "{a45c254e-df1c-4efd-8020-67d146a850e0},2", Adapter = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
            try
            {
                using (var cap = Registry.LocalMachine.OpenSubKey(Base + "Capture"))
                {
                    if (cap == null) return r;
                    foreach (var id in cap.GetSubKeyNames())
                    {
                        using (var dev = cap.OpenSubKey(id))
                        using (var props = cap.OpenSubKey(id + @"\Properties"))
                        {
                            if (dev == null || props == null) continue;
                            if (!(dev.GetValue("DeviceState") is int st) || st != 1) continue;   // 1 = 사용 중 (연결됨)
                            if (!(props.GetValue(ListenOn) is byte[] v) || v.Length < 10 || (v[8] == 0 && v[9] == 0)) continue;
                            string target = Convert.ToString(props.GetValue(ListenTo) ?? "");
                            string to = Tx("기본 재생 장치", "default output");
                            int brace = target.LastIndexOf('{');
                            if (brace >= 0)
                                using (var rp = Registry.LocalMachine.OpenSubKey(Base + @"Render\" + target.Substring(brace) + @"\Properties"))
                                    if (rp != null) to = rp.GetValue(Name) + " (" + rp.GetValue(Adapter) + ")";
                            r.Add(props.GetValue(Name) + " (" + props.GetValue(Adapter) + ") → " + to);
                        }
                    }
                }
            }
            catch { }
            return r;
        }
    }
}
