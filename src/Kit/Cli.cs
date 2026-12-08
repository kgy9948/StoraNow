// 명령줄(CLI) 도우미. 설치 프로그램이 <앱>.com (콘솔 버전 사본)을 만들고 PATH 에 넣으므로
// 터미널에서 '앱이름 명령' 으로 바로 쓸 수 있다. GUI exe 를 직접 불러도 부모 콘솔에 붙어 출력한다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace NowKit
{
    public static class Cli
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);

        public static bool Json, Quiet, Yes;
        static bool _attached;

        /// <summary>콘솔 준비 (GUI exe 면 부모 콘솔에 붙음). UTF-8 출력</summary>
        public static void Begin()
        {
            if (_attached) return; _attached = true;
            bool hasStd = GetStdHandle(-11) != IntPtr.Zero && GetStdHandle(-11) != new IntPtr(-1);
            if (GetConsoleWindow() == IntPtr.Zero && !hasStd) AttachConsole(-1);
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            var o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            Console.SetOut(o);
            var e = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            Console.SetError(e);
        }

        /// <summary>--json · --quiet · --yes 같은 공통 옵션을 떼어 내고 나머지 인자를 돌려줌</summary>
        public static List<string> Parse(string[] args)
        {
            var rest = new List<string>();
            foreach (var a in args)
            {
                string l = a.ToLowerInvariant();
                if (l == "--json") Json = true;
                else if (l == "-q" || l == "--quiet") Quiet = true;
                else if (l == "-y" || l == "--yes") Yes = true;
                else rest.Add(a);
            }
            return rest;
        }
        public static string Opt(List<string> a, string name, string def = null)
        {
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)) { string v = a[i].Substring(name.Length + 1); a.RemoveAt(i); return v; }
                if (string.Equals(a[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < a.Count) { string v = a[i + 1]; a.RemoveRange(i, 2); return v; }
            }
            return def;
        }
        public static bool Flag(List<string> a, string name) { int i = a.FindIndex(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)); if (i < 0) return false; a.RemoveAt(i); return true; }

        public static void Out(string s) { if (!Quiet) Console.WriteLine(I18n.T(s)); }
        public static void Err(string s) => Console.Error.WriteLine(I18n.T(s));
        public static void JsonOut(object o) => Console.WriteLine(MiniJson.Write(o));

        /// <summary>표 출력 (열 너비 맞춤, 한글 2칸)</summary>
        public static void Table(IList<string> head, IEnumerable<IList<string>> rows)
        {
            var all = new List<IList<string>> { head.Select(I18n.T).ToList() }; all.AddRange(rows);
            int n = head.Count; var w = new int[n];
            foreach (var r in all) for (int i = 0; i < n && i < r.Count; i++) w[i] = Math.Max(w[i], Width(r[i]));
            foreach (var r in all)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < n; i++) { string c = i < r.Count ? r[i] ?? "" : ""; sb.Append(c); if (i < n - 1) sb.Append(' ', w[i] - Width(c) + 2); }
                Console.WriteLine(sb.ToString().TrimEnd());
            }
        }
        static int Width(string s) { int w = 0; foreach (char c in s ?? "") w += c >= 0x1100 && (c <= 0x115F || (c >= 0x2E80 && c <= 0xA4CF) || (c >= 0xAC00 && c <= 0xD7A3) || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFF00 && c <= 0xFF60)) ? 2 : 1; return w; }

        /// <summary>y/N 확인 (--yes 면 바로 예)</summary>
        public static bool Confirm(string q)
        {
            if (Yes) return true;
            Console.Write(I18n.T(q) + " [y/N] ");
            string l = Console.In.ReadLine();
            return l != null && (l.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) || l.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>관리자 권한이 없으면 안내하고 false</summary>
        public static bool NeedAdmin()
        {
            if (Kit.IsAdmin) return true;
            Err("이 명령은 관리자 권한이 필요합니다. 관리자 권한 터미널에서 다시 실행하세요.");
            return false;
        }

        /// <summary>진행 표시 (한 줄 덮어쓰기)</summary>
        public static void Progress(string s) { if (Quiet || Console.IsOutputRedirected) return; try { Console.Write("\r" + s.PadRight(Math.Max(0, Console.WindowWidth - 1)).Substring(0, Math.Max(0, Console.WindowWidth - 1))); } catch { } }
        public static void ProgressEnd() { if (Quiet || Console.IsOutputRedirected) return; try { Console.Write("\r" + new string(' ', Math.Max(0, Console.WindowWidth - 1)) + "\r"); } catch { } }
    }
}
