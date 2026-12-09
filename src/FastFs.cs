// 빠른 파일 나열: FindFirstFileEx(기본 정보 + 큰 묶음 읽기)로 FileInfo 를 만들지 않고 크기 · 시간 · 속성만 읽는다.
// 긴 경로(\\?\) 지원, 바로 가기 폴더(재분석 지점)는 따라가지 않음(무한 반복 · 중복 계산 방지), 여러 스레드로 병렬.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace StoraNow
{
    public struct FEntry
    {
        public string Path;
        public long Size;
        public DateTime Write, Access, Create;
        public FileAttributes Attr;
    }

    public static class FastFs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct WIN32_FIND_DATA
        {
            public FileAttributes dwFileAttributes;
            public long ftCreationTime, ftLastAccessTime, ftLastWriteTime;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileEx(string name, int infoLevel, out WIN32_FIND_DATA data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFile(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        static readonly IntPtr Invalid = new IntPtr(-1);

        static string Long(string p) => p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        static DateTime Ft(long ft) { try { return ft <= 0 ? DateTime.MinValue : DateTime.FromFileTime(ft); } catch { return DateTime.MinValue; } }

        /// <summary>폴더 하나의 항목 (하위 폴더 이름 · 파일)</summary>
        public static void List(string dir, List<string> subdirs, Action<FEntry> file)
        {
            var h = FindFirstFileEx(Long(Path.Combine(dir, "*")), 1 /*Basic*/, out var d, 0, IntPtr.Zero, 2 /*LARGE_FETCH*/);
            if (h == Invalid) return;
            try
            {
                do
                {
                    string n = d.cFileName;
                    if (n == "." || n == "..") continue;
                    if ((d.dwFileAttributes & FileAttributes.Directory) != 0)
                    {
                        if ((d.dwFileAttributes & FileAttributes.ReparsePoint) == 0 && n.Length > 0 && n.Trim('.').Length > 0) subdirs?.Add(Path.Combine(dir, n));
                    }
                    else file?.Invoke(new FEntry { Path = Path.Combine(dir, n), Size = ((long)d.nFileSizeHigh << 32) | d.nFileSizeLow, Write = Ft(d.ftLastWriteTime), Access = Ft(d.ftLastAccessTime), Create = Ft(d.ftCreationTime), Attr = d.dwFileAttributes });
                } while (FindNextFile(h, out d));
            }
            finally { FindClose(h); }
        }

        /// <summary>폴더 전체를 병렬로 훑기. file 은 여러 스레드에서 불림. skipDir(경로) 가 true 면 그 폴더는 건너뜀</summary>
        public static void Walk(IEnumerable<string> roots, Action<FEntry> file, CancellationToken ct, Func<string, bool> skipDir = null, Action<string> onDir = null)
        {
            var q = new ConcurrentStack<string>(roots.Where(Directory.Exists));
            int busy = 0;
            int n = Math.Max(2, Math.Min(16, Environment.ProcessorCount));
            var tasks = new Task[n];
            for (int i = 0; i < n; i++)
                tasks[i] = Task.Factory.StartNew(() =>
                {
                    var subs = new List<string>();
                    while (!ct.IsCancellationRequested)
                    {
                        if (q.TryPop(out var dir))
                        {
                            Interlocked.Increment(ref busy);
                            try
                            {
                                if (skipDir != null && skipDir(dir)) continue;
                                onDir?.Invoke(dir);
                                subs.Clear();
                                try { List(dir, subs, file); } catch { }
                                if (subs.Count > 0) q.PushRange(subs.ToArray());
                            }
                            finally { Interlocked.Decrement(ref busy); }
                        }
                        else if (Volatile.Read(ref busy) == 0 && q.IsEmpty) break;
                        else Thread.Sleep(1);
                    }
                }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            try { Task.WaitAll(tasks); } catch (AggregateException) { }
            ct.ThrowIfCancellationRequested();
        }

        /// <summary>폴더 크기 · 파일 수 (minAgeDays 보다 오래된 파일만 셀 때)</summary>
        public static (long size, int count) DirSize(string dir, CancellationToken ct, double minAgeDays = 0, Func<FEntry, bool> filter = null)
        {
            long size = 0; int count = 0;
            var cut = DateTime.Now.AddDays(-minAgeDays);
            Walk(new[] { dir }, e =>
            {
                if (minAgeDays > 0 && e.Write > cut) return;
                if (filter != null && !filter(e)) return;
                Interlocked.Add(ref size, e.Size); Interlocked.Increment(ref count);
            }, ct);
            return (size, count);
        }

        /// <summary>바로 아래 폴더들의 크기 (폴더 크기 지도용). progress(지금 폴더)</summary>
        public static List<(string path, long size, int files, bool isFile)> Children(string dir, CancellationToken ct, Action<string> progress = null)
        {
            var subs = new List<string>(); var files = new List<FEntry>();
            List(dir, subs, f => files.Add(f));
            var res = new ConcurrentBag<(string, long, int, bool)>();
            foreach (var f in files) res.Add((f.Path, f.Size, 1, true));
            Parallel.ForEach(subs, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = 4 }, s =>
            {
                progress?.Invoke(s);
                long sz = 0; int c = 0;
                Walk(new[] { s }, e => { Interlocked.Add(ref sz, e.Size); Interlocked.Increment(ref c); }, ct);
                res.Add((s, sz, c, false));
            });
            return res.OrderByDescending(x => x.Item2).ToList();
        }
    }

    /// <summary>
    /// 폴더 크기 나무 (TreeSize 처럼): 한 번 훑으면 모든 하위 폴더의 크기 · 할당 크기 · 파일 · 폴더 수 · 마지막 변경을 바로 본다.
    /// 파일 종류별 합계와 가장 큰 파일도 함께 모으고, 훑을 때마다 스냅숏을 남겨 예전과 비교한다.
    /// </summary>
    public sealed class DirTree
    {
        public sealed class Node
        {
            public string Path; public long Size, Own, Alloc, OwnAlloc; public int Files, OwnFiles, Dirs; public DateTime Latest;
            public Node Parent; public List<Node> Kids = new List<Node>(); public DateTime Scanned;
            public string Name => Parent == null ? Path : System.IO.Path.GetFileName(Path);
        }
        public sealed class Ext { public string Name; public long Size, Alloc; public int Count; }
        public readonly string Root;
        public readonly Dictionary<string, Node> Map = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
        public List<Ext> Exts = new List<Ext>();
        public List<FEntry> Top = new List<FEntry>();
        public long Cluster = 4096;
        public DateTime Scanned = DateTime.Now;
        public DirTree(string root) { Root = root; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetDiskFreeSpace(string root, out uint spc, out uint bps, out uint free, out uint total);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetCompressedFileSize(string path, out uint high);

        /// <summary>디스크에서 실제로 차지하는 크기: 클러스터 단위로 올림, 압축 · 스파스 파일은 실제 크기</summary>
        static long AllocOf(FEntry e, long cluster)
        {
            if (e.Size <= 0) return 0;
            long sz = e.Size;
            if ((e.Attr & (FileAttributes.Compressed | FileAttributes.SparseFile)) != 0)
            {
                uint lo = GetCompressedFileSize(e.Path.StartsWith(@"\\?\") ? e.Path : @"\\?\" + e.Path, out uint hi);
                if (lo != 0xFFFFFFFF || Marshal.GetLastWin32Error() == 0) sz = ((long)hi << 32) | lo;
            }
            return (sz + cluster - 1) / cluster * cluster;
        }

        public static DirTree Build(string root, CancellationToken ct, Action<string, long> progress = null)
        {
            root = Path.GetFullPath(root); if (root.Length > 3) root = root.TrimEnd(Path.DirectorySeparatorChar);
            var t = new DirTree(root);
            try { if (GetDiskFreeSpace(Path.GetPathRoot(root), out uint spc, out uint bps, out _, out _) && spc * bps > 0) t.Cluster = (long)spc * bps; } catch { }
            long cl = t.Cluster;
            var cd = new ConcurrentDictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);   // 크기 · 개수 · 할당 · 마지막 변경(ticks)
            var ex = new ConcurrentDictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);   // 크기 · 개수 · 할당
            var top = new List<FEntry>(); long topMin = 0; var topLock = new object();
            long total = 0; int tick = 0;
            FastFs.Walk(new[] { root }, e =>
            {
                string d = Path.GetDirectoryName(e.Path) ?? root;
                long al = AllocOf(e, cl);
                var a = cd.GetOrAdd(d, _ => new long[4]);
                Interlocked.Add(ref a[0], e.Size); Interlocked.Increment(ref a[1]); Interlocked.Add(ref a[2], al);
                long w = e.Write.Ticks; for (long cur; w > (cur = Interlocked.Read(ref a[3])) && Interlocked.CompareExchange(ref a[3], w, cur) != cur;) { }
                string xn = Path.GetExtension(e.Path).ToLowerInvariant(); if (xn.Length > 12) xn = "";
                var x = ex.GetOrAdd(xn, _ => new long[3]);
                Interlocked.Add(ref x[0], e.Size); Interlocked.Increment(ref x[1]); Interlocked.Add(ref x[2], al);
                if (e.Size > Interlocked.Read(ref topMin))
                    lock (topLock)
                    {
                        top.Add(e);
                        if (top.Count >= 400) { top.Sort((p, q) => q.Size.CompareTo(p.Size)); top.RemoveRange(200, top.Count - 200); Interlocked.Exchange(ref topMin, top[199].Size); }
                    }
                long tt = Interlocked.Add(ref total, e.Size);
                if (progress != null && (Interlocked.Increment(ref tick) & 4095) == 0) progress(d, tt);
            }, ct, null, d => cd.GetOrAdd(d, _ => new long[4]));
            foreach (var kv in cd)
                t.Map[kv.Key] = new Node { Path = kv.Key, Own = kv.Value[0], Size = kv.Value[0], OwnFiles = (int)kv.Value[1], Files = (int)kv.Value[1], OwnAlloc = kv.Value[2], Alloc = kv.Value[2],
                    Latest = kv.Value[3] > 0 ? new DateTime(kv.Value[3]) : DateTime.MinValue, Scanned = t.Scanned };
            if (!t.Map.ContainsKey(root)) t.Map[root] = new Node { Path = root, Scanned = t.Scanned };
            foreach (var n in t.Map.Values.OrderByDescending(n => n.Path.Length).ToList())
            {
                if (string.Equals(n.Path, root, StringComparison.OrdinalIgnoreCase)) continue;
                string par = Path.GetDirectoryName(n.Path);
                if (par != null && t.Map.TryGetValue(par, out var pn))
                {
                    pn.Size += n.Size; pn.Files += n.Files; pn.Alloc += n.Alloc; pn.Dirs += n.Dirs + 1; pn.Kids.Add(n); n.Parent = pn;
                    if (n.Latest > pn.Latest) pn.Latest = n.Latest;
                }
            }
            t.Exts = ex.Select(kv => new Ext { Name = kv.Key, Size = kv.Value[0], Count = (int)kv.Value[1], Alloc = kv.Value[2] }).OrderByDescending(x => x.Size).ToList();
            top.Sort((p, q) => q.Size.CompareTo(p.Size)); if (top.Count > 200) top.RemoveRange(200, top.Count - 200);
            t.Top = top;
            try { Snapshots.Save(t); } catch { }
            return t;
        }
        public Node Get(string path) => Map.TryGetValue(path, out var n) ? n : null;
        public Node RootNode => Get(Root);
    }

    /// <summary>훑은 결과의 스냅숏 (폴더별 크기 · 파일 수, 1MB 이상 폴더만, gzip) — 나중에 '비교' 로 늘고 준 곳을 본다</summary>
    public static class Snapshots
    {
        public sealed class Info { public string File, Root; public DateTime At; public override string ToString() => At.ToString("yyyy-MM-dd HH:mm"); }
        static string Dir => Path.Combine(NowKit.Kit.DataDir, "snapshots");
        static string Key(string root)
        {
            using (var h = System.Security.Cryptography.SHA1.Create())
                return BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(root.ToLowerInvariant()))).Replace("-", "").Substring(0, 12);
        }

        public static void Save(DirTree t)
        {
            Directory.CreateDirectory(Dir);
            string f = Path.Combine(Dir, Key(t.Root) + "_" + t.Scanned.ToString("yyyyMMdd-HHmmss") + ".tsv.gz");
            using (var fs = File.Create(f)) using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest)) using (var w = new StreamWriter(gz, new System.Text.UTF8Encoding(false)))
            {
                w.WriteLine("#root\t" + t.Root);
                foreach (var n in t.Map.Values) if (n.Size >= 1 << 20 || n.Parent == null) w.WriteLine(n.Path + "\t" + n.Size + "\t" + n.Files);
            }
            // 위치마다 최근 8개만
            foreach (var old in List(t.Root).Skip(8)) try { File.Delete(old.File); } catch { }
        }

        /// <summary>이 위치의 스냅숏 (최근 것부터)</summary>
        public static List<Info> List(string root)
        {
            var res = new List<Info>();
            if (!Directory.Exists(Dir)) return res;
            foreach (var f in Directory.GetFiles(Dir, Key(root) + "_*.tsv.gz"))
            {
                var s = Path.GetFileName(f); int u = s.IndexOf('_');
                if (DateTime.TryParseExact(s.Substring(u + 1, 15), "yyyyMMdd-HHmmss", null, System.Globalization.DateTimeStyles.None, out var at)) res.Add(new Info { File = f, Root = root, At = at });
            }
            return res.OrderByDescending(x => x.At).ToList();
        }

        /// <summary>경로 → (크기, 파일 수)</summary>
        public static Dictionary<string, (long size, int files)> Load(Info i)
        {
            var d = new Dictionary<string, (long, int)>(StringComparer.OrdinalIgnoreCase);
            using (var fs = File.OpenRead(i.File)) using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress)) using (var r = new StreamReader(gz))
            {
                string l;
                while ((l = r.ReadLine()) != null)
                {
                    if (l.StartsWith("#")) continue;
                    var p = l.Split('\t'); if (p.Length < 3) continue;
                    if (long.TryParse(p[1], out var sz) && int.TryParse(p[2], out var fc)) d[p[0]] = (sz, fc);
                }
            }
            return d;
        }
    }
}