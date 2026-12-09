using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace StoraNow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "StoraNow", Repo = "kgy9948/StoraNow", Brand = Color.FromArgb(0xF5, 0x9A, 0x12),
                DescKo = "저장 공간 정리", DescEn = "Storage cleaner",
                NeedsAdmin = true, ExtraThemes = false, Cli = true,
            };
            if (Updater.HandleApplyUpdate(args)) return 0;
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.DemoData(); return new MainForm(); }); return 0; }
            if (args.Length > 0 && !args[0].StartsWith("--")) return CliMain(args);
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?")) return CliMain(new[] { "help" });
            if (Kit.ElevateIfNeeded(args)) return 0;
            if (!Kit.SingleInstance()) return 0;
            Kit.RunGui(() => new MainForm());
            return 0;
        }

        // ── CLI ──
        static long ParseSize(string s, long def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            s = s.Trim().ToUpperInvariant().Replace("B", "");
            long mul = 1;
            if (s.EndsWith("K")) mul = 1L << 10; else if (s.EndsWith("M")) mul = 1L << 20; else if (s.EndsWith("G")) mul = 1L << 30; else if (s.EndsWith("T")) mul = 1L << 40;
            s = s.TrimEnd('K', 'M', 'G', 'T');
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? (long)(v * mul) : def;
        }
        static string[] Roots(List<string> a) => a.Count > 0 ? a.Select(Path.GetFullPath).ToArray() : Finder.UserFolders;

        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv);
            string cmd = a[0].ToLowerInvariant(); a.RemoveAt(0);
            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; cts.Cancel(); };
            try
            {
                switch (cmd)
                {
                    case "drives": return Drives();
                    case "junk": return JunkCmd(a, cts.Token);
                    case "large": return FilesCmd(a, false, cts.Token);
                    case "unused": return FilesCmd(a, true, cts.Token);
                    case "dupes": return DupesCmd(a, cts.Token);
                    case "size": return SizeCmd(a, cts.Token);
                    case "tree": return TreeCmd(a, cts.Token);
                    case "programs": return ProgramsCmd();
                    case "empty": return EmptyCmd(a, cts.Token);
                    case "version": Cli.Out("StoraNow " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (OperationCanceledException) { Cli.ProgressEnd(); Cli.Err("취소했습니다."); return 130; }
            catch (Exception ex) { Cli.ProgressEnd(); Cli.Err(ex.GetBaseException().Message); return 1; }
        }

        static void Help()
        {
            Cli.Out("StoraNow " + Kit.Version + " — " + I18n.T("저장 공간 정리"));
            Cli.Out("");
            Cli.Out(I18n.T("사용법: storanow <명령> [옵션] [--json] [-q] [-y]"));
            Cli.Out("");
            foreach (var (u, d) in new[] {
                ("drives", "드라이브별 사용량"),
                ("junk [--clean] [--only a,b] [--all]", "정크 검사 (--clean: 정리, --all: 기본 해제 항목 포함)"),
                ("large [DIR…] [--min 100M] [--top 50]", "큰 파일"),
                ("unused [DIR…] [--days 365] [--min 10M] [--access]", "오래 안 쓴 파일 (--access: 접근 시간도 따짐)"),
                ("dupes [DIR…] [--min 1M]", "중복 파일 묶음"),
                ("size <DIR> [--top 20]", "하위 폴더 크기"),
                ("tree <DIR> [--depth 2] [--min 100M] [--compare] [--types] [--files 20]", "폴더 나무 (할당 크기 · 폴더 수 · 예전 스냅숏과 비교 · 파일 종류 · 큰 파일)"),
                ("programs", "설치된 프로그램 크기 · 마지막 사용"),
                ("empty [폴더...] [--delete]", "빈 폴더 찾기 (--delete: 휴지통으로)") })
            { Cli.Out("  " + u); Cli.Out("      " + I18n.T(d)); }
            Cli.Out("");
            Cli.Out(I18n.T("폴더를 주지 않으면 내 폴더(바탕 화면 · 문서 · 받은 파일 · 사진 · 동영상 · 음악)를 검사합니다."));
            Cli.Out(I18n.T("정크 정리 항목 이름: ") + string.Join(", ", Junk.All().Select(c => c.Id)));
        }

        static int Drives()
        {
            var ds = DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)).ToList();
            if (Cli.Json) { Cli.JsonOut(ds.Select(d => new Dictionary<string, object> { ["name"] = d.Name, ["label"] = d.VolumeLabel, ["format"] = d.DriveFormat, ["total"] = d.TotalSize, ["free"] = d.AvailableFreeSpace }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("드라이브"), I18n.T("이름"), I18n.T("전체"), I18n.T("사용"), I18n.T("남음"), "%" },
                ds.Select(d => (IList<string>)new[] { d.Name, d.VolumeLabel, Kit.Size(d.TotalSize), Kit.Size(d.TotalSize - d.TotalFreeSpace), Kit.Size(d.AvailableFreeSpace), ((d.TotalSize - d.TotalFreeSpace) * 100 / Math.Max(1, d.TotalSize)) + "%" }));
            return 0;
        }

        static int JunkCmd(List<string> a, CancellationToken ct)
        {
            bool clean = Cli.Flag(a, "--clean"), all = Cli.Flag(a, "--all");
            string only = Cli.Opt(a, "--only");
            var cats = Junk.All();
            if (only != null) { var ids = new HashSet<string>(only.Split(',').Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase); cats = cats.Where(c => ids.Contains(c.Id)).ToList(); }
            else if (!all) cats = cats.Where(c => c.Default).ToList();
            foreach (var c in cats) { Cli.Progress(I18n.T(c.Name)); Junk.Scan(c, ct); }
            Cli.ProgressEnd();
            if (!clean)
            {
                if (Cli.Json) { Cli.JsonOut(cats.Select(c => new Dictionary<string, object> { ["id"] = c.Id, ["name"] = I18n.T(c.Name), ["size"] = c.Size, ["files"] = c.Count, ["note"] = c.Note == null ? null : I18n.T(c.Note) }).ToList()); return 0; }
                Cli.Table(new[] { "id", I18n.T("항목"), I18n.T("크기"), I18n.T("파일"), "" }, cats.Select(c => (IList<string>)new[] { c.Id, I18n.T(c.Name), Kit.Size(c.Size), c.Count.ToString("N0"), c.Note == null ? "" : I18n.T(c.Note) }));
                Cli.Out(I18n.F("합계 {0} · 정리하려면 --clean", Kit.Size(cats.Sum(c => c.Size))));
                return 0;
            }
            if (!Cli.Confirm(I18n.F("{0} 를 정리할까요?", Kit.Size(cats.Sum(c => c.Size))))) return 1;
            long freed = 0; int skipped = 0;
            foreach (var c in cats.Where(c => c.Size > 0 || c.Count > 0))
            {
                if (c.NeedsAdmin && !Kit.IsAdmin) { Cli.Err(I18n.F("{0}: 관리자 권한이 없어 건너뜀", I18n.T(c.Name))); continue; }
                Cli.Progress(I18n.T(c.Name));
                var r = Junk.Clean(c, ct); freed += r.freed; skipped += r.skipped;
            }
            Cli.ProgressEnd();
            if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["freed"] = freed, ["skipped"] = skipped });
            else Cli.Out(I18n.F("{0} 확보 · 건너뜀 {1}개", Kit.Size(freed), skipped));
            return 0;
        }

        static int FilesCmd(List<string> a, bool unused, CancellationToken ct)
        {
            long min = ParseSize(Cli.Opt(a, "--min"), unused ? 10L << 20 : 100L << 20);
            int top = int.TryParse(Cli.Opt(a, "--top"), out var tp) ? tp : 50;
            int days = int.TryParse(Cli.Opt(a, "--days"), out var dd) ? dd : 365;
            bool acc = Cli.Flag(a, "--access");
            var roots = Roots(a);
            int seen = 0;
            Action<string> prog = d => { if ((Interlocked.Increment(ref seen) & 255) == 0) Cli.Progress(d); };
            var res = unused ? Finder.Unused(roots, days, min, ct, prog, acc).Take(top).ToList() : Finder.Large(roots, min, top, ct, prog);
            Cli.ProgressEnd();
            if (Cli.Json) { Cli.JsonOut(res.Select(e => new Dictionary<string, object> { ["path"] = e.Path, ["size"] = e.Size, ["modified"] = e.Write.ToString("o"), ["accessed"] = e.Access.ToString("o") }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("크기"), I18n.T("수정한 날"), I18n.T("경로") },
                res.Select(e => (IList<string>)new[] { Kit.Size(e.Size), (unused && acc && e.Access > e.Write ? e.Access : e.Write).ToString("yyyy-MM-dd"), e.Path }));
            Cli.Out(I18n.F("{0}개 · {1}", res.Count, Kit.Size(res.Sum(e => e.Size))));
            return 0;
        }

        /// <summary>빈 폴더 찾기 · --delete 면 휴지통으로</summary>
        static int EmptyCmd(List<string> a, CancellationToken ct)
        {
            bool del = Cli.Flag(a, "--delete");
            var roots = Roots(a);
            int seen = 0;
            var res = Finder.EmptyDirs(roots, ct, d => { if ((Interlocked.Increment(ref seen) & 255) == 0) Cli.Progress(d); });
            Cli.ProgressEnd();
            if (Cli.Json && !del) { Cli.JsonOut(res.Select(e => (object)new Dictionary<string, object> { ["path"] = e.path, ["subdirs"] = e.subdirs }).ToList()); return 0; }
            foreach (var e in res) Cli.Out(e.path + (e.subdirs > 0 ? "  (+" + e.subdirs + ")" : ""));
            Cli.Out(I18n.F("빈 폴더 {0}개", res.Count));
            if (!del || res.Count == 0) return 0;
            if (!Cli.Confirm(I18n.F("빈 폴더 {0}개를 휴지통으로 보낼까요?", res.Count))) return 1;
            Finder.Recycle(res.Select(e => e.path));
            int n = res.Count(e => !Directory.Exists(e.path));
            Cli.Out(I18n.F("빈 폴더 {0}개 지움", n));
            return n == res.Count ? 0 : 1;
        }

        static int DupesCmd(List<string> a, CancellationToken ct)
        {
            long min = ParseSize(Cli.Opt(a, "--min"), 1L << 20);
            var res = Finder.Dupes(Roots(a), min, ct, (p, m) => Cli.Progress((p >= 0 ? (int)(p * 100) + "%  " : "") + I18n.T(m ?? "")));
            Cli.ProgressEnd();
            if (Cli.Json) { Cli.JsonOut(res.Select(g => new Dictionary<string, object> { ["size"] = g.Size, ["hash"] = g.Hash, ["files"] = g.Files.Select(f => f.Path).ToList() }).ToList()); return 0; }
            foreach (var g in res)
            {
                Cli.Out(I18n.F("── 같은 파일 {0}개 · 낭비 {1}", g.Files.Count, Kit.Size(g.Waste)));
                foreach (var f in g.Files) Cli.Out("   " + f.Path);
            }
            Cli.Out(I18n.F("중복 묶음 {0}개 · 낭비 {1}", res.Count, Kit.Size(res.Sum(g => g.Waste))));
            return 0;
        }

        static int SizeCmd(List<string> a, CancellationToken ct)
        {
            int top = int.TryParse(Cli.Opt(a, "--top"), out var tp) ? tp : 20;
            string dir = a.Count > 0 ? a[0] : Environment.CurrentDirectory;
            if (!Directory.Exists(dir)) { Cli.Err(I18n.F("폴더가 없습니다: {0}", dir)); return 2; }
            var tr = DirTree.Build(dir, ct, (d, s) => Cli.Progress(Kit.Size(s) + "  " + d));
            Cli.ProgressEnd();
            var n = tr.Get(tr.Root);
            var kids = n.Kids.OrderByDescending(k => k.Size).Take(top).ToList();
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["path"] = n.Path, ["size"] = n.Size, ["files"] = n.Files, ["ownFiles"] = n.Own, ["children"] = kids.Select(k => new Dictionary<string, object> { ["path"] = k.Path, ["size"] = k.Size, ["files"] = k.Files }).ToList() }); return 0; }
            var rows = kids.Select(k => (IList<string>)new[] { Kit.Size(k.Size), (k.Size * 100.0 / Math.Max(1, n.Size)).ToString("0.0") + "%", k.Files.ToString("N0"), Path.GetFileName(k.Path) }).ToList();
            if (n.OwnFiles > 0) rows.Add(new[] { Kit.Size(n.Own), (n.Own * 100.0 / Math.Max(1, n.Size)).ToString("0.0") + "%", n.OwnFiles.ToString("N0"), I18n.T("(이 폴더의 파일)") });
            Cli.Table(new[] { I18n.T("크기"), "%", I18n.T("파일"), I18n.T("이름") }, rows);
            Cli.Out(I18n.F("{0} · 파일 {1}개", Kit.Size(n.Size), n.Files.ToString("N0")) + "  " + n.Path);
            return 0;
        }

        static int TreeCmd(List<string> a, CancellationToken ct)
        {
            int depth = int.TryParse(Cli.Opt(a, "--depth"), out var dp) ? Math.Max(0, dp) : 2;
            long min = ParseSize(Cli.Opt(a, "--min"), 100L << 20);
            bool compare = Cli.Flag(a, "--compare"), types = Cli.Flag(a, "--types");
            int files = int.TryParse(Cli.Opt(a, "--files"), out var fl) ? fl : 0;
            string dir = a.Count > 0 ? a[0] : Environment.CurrentDirectory;
            if (!Directory.Exists(dir)) { Cli.Err(I18n.F("폴더가 없습니다: {0}", dir)); return 2; }
            // 비교할 스냅숏은 이번에 훑기 전에 고름 (훑으면 새 스냅숏이 생김)
            var prev = compare ? Snapshots.List(Path.GetFullPath(dir).Length > 3 ? Path.GetFullPath(dir).TrimEnd('\\') : Path.GetFullPath(dir)).FirstOrDefault() : null;
            var old = prev != null ? Snapshots.Load(prev) : null;
            var tr = DirTree.Build(dir, ct, (d, s) => Cli.Progress(Kit.Size(s) + "  " + d));
            Cli.ProgressEnd();
            var root = tr.RootNode;
            long? Delta(DirTree.Node n) => old == null ? (long?)null : old.TryGetValue(n.Path, out var o) ? n.Size - o.size : n.Size;
            var list = new List<(DirTree.Node n, int d)>();
            void Walk(DirTree.Node n, int d) { list.Add((n, d)); if (d >= depth) return; foreach (var k in n.Kids.Where(k => k.Size >= min).OrderByDescending(k => k.Size)) Walk(k, d + 1); }
            Walk(root, 0);
            if (Cli.Json)
            {
                Cli.JsonOut(new Dictionary<string, object>
                {
                    ["root"] = tr.Root, ["cluster"] = tr.Cluster, ["comparedWith"] = prev?.At.ToString("o"),
                    ["folders"] = list.Select(x => new Dictionary<string, object> { ["path"] = x.n.Path, ["depth"] = x.d, ["size"] = x.n.Size, ["allocated"] = x.n.Alloc, ["files"] = x.n.Files, ["folders"] = x.n.Dirs, ["lastChange"] = x.n.Latest == DateTime.MinValue ? null : x.n.Latest.ToString("o"), ["change"] = Delta(x.n) }).ToList(),
                    ["types"] = types ? tr.Exts.Take(30).Select(x => new Dictionary<string, object> { ["ext"] = x.Name, ["size"] = x.Size, ["allocated"] = x.Alloc, ["files"] = x.Count }).ToList() : null,
                    ["largest"] = files > 0 ? tr.Top.Take(files).Select(f => new Dictionary<string, object> { ["path"] = f.Path, ["size"] = f.Size }).ToList() : null
                });
                return 0;
            }
            string Sg(long? d) => d == null ? "" : d == 0 ? "0" : (d > 0 ? "+" : "-") + Kit.Size(Math.Abs(d.Value));
            Cli.Table(new[] { I18n.T("크기"), I18n.T("할당"), I18n.T("파일"), I18n.T("폴더"), "%", old != null ? I18n.T("변화") : "", I18n.T("이름") },
                list.Select(x => (IList<string>)new[] { Kit.Size(x.n.Size), Kit.Size(x.n.Alloc), x.n.Files.ToString("N0"), x.n.Dirs.ToString("N0"),
                    x.n.Parent == null ? "100%" : (x.n.Size * 100.0 / Math.Max(1, x.n.Parent.Size)).ToString("0.0") + "%", Sg(Delta(x.n)), new string(' ', x.d * 2) + (x.d == 0 ? x.n.Path : Path.GetFileName(x.n.Path)) }));
            if (types)
            {
                Cli.Out("");
                Cli.Table(new[] { I18n.T("파일 종류"), I18n.T("크기"), I18n.T("파일") }, tr.Exts.Take(20).Select(x => (IList<string>)new[] { x.Name.Length == 0 ? I18n.T("(확장자 없음)") : x.Name, Kit.Size(x.Size), x.Count.ToString("N0") }));
            }
            if (files > 0)
            {
                Cli.Out("");
                Cli.Table(new[] { I18n.T("크기"), I18n.T("파일") }, tr.Top.Take(files).Select(f => (IList<string>)new[] { Kit.Size(f.Size), f.Path }));
            }
            Cli.Out(I18n.F("{0} · 할당 {1} · 파일 {2}개 · 폴더 {3}개", Kit.Size(root.Size), Kit.Size(root.Alloc), root.Files.ToString("N0"), root.Dirs.ToString("N0"))
                + (prev != null ? "  · " + I18n.F("{0} 와 비교 ({1})", prev.At.ToString("MM-dd HH:mm"), Sg(Delta(root))) : compare ? "  · " + I18n.T("비교할 예전 스냅숏이 없습니다") : ""));
            return 0;
        }

        static int ProgramsCmd()
        {
            var ps = Finder.Programs().OrderByDescending(p => p.Size).ToList();
            if (Cli.Json) { Cli.JsonOut(ps.Select(p => new Dictionary<string, object> { ["name"] = p.Name, ["publisher"] = p.Publisher, ["version"] = p.Version, ["size"] = p.Size, ["lastUsed"] = p.LastUsed?.ToString("o"), ["installed"] = p.Installed?.ToString("o"), ["dir"] = p.Dir }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("크기"), I18n.T("마지막 사용"), I18n.T("이름"), I18n.T("버전") },
                ps.Select(p => (IList<string>)new[] { p.Size > 0 ? Kit.Size(p.Size) : "—", p.LastUsed?.ToString("yyyy-MM-dd") ?? "—", p.Name, p.Version ?? "" }));
            return 0;
        }
    }
}
