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

    /// <summary>폴더 크기 나무: 한 번 훑고 나면 어느 하위 폴더든 바로 열어 볼 수 있다 (폴더 지도)</summary>
    public sealed class DirTree
    {
        public sealed class Node { public string Path; public long Size, Own; public int Files, OwnFiles; public List<Node> Kids = new List<Node>(); public DateTime Scanned; }
        public readonly string Root;
        public readonly Dictionary<string, Node> Map = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
        public DirTree(string root) { Root = root; }

        public static DirTree Build(string root, CancellationToken ct, Action<string, long> progress = null)
        {
            root = Path.GetFullPath(root); if (root.Length > 3) root = root.TrimEnd(Path.DirectorySeparatorChar);
            var t = new DirTree(root);
            var cd = new ConcurrentDictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
            long total = 0; int tick = 0;
            FastFs.Walk(new[] { root }, e =>
            {
                string d = Path.GetDirectoryName(e.Path) ?? root;
                var a = cd.GetOrAdd(d, _ => new long[2]);
                Interlocked.Add(ref a[0], e.Size); Interlocked.Increment(ref a[1]);
                long tt = Interlocked.Add(ref total, e.Size);
                if (progress != null && (Interlocked.Increment(ref tick) & 4095) == 0) progress(d, tt);
            }, ct, null, d => cd.GetOrAdd(d, _ => new long[2]));
            foreach (var kv in cd) t.Map[kv.Key] = new Node { Path = kv.Key, Own = kv.Value[0], Size = kv.Value[0], OwnFiles = (int)kv.Value[1], Files = (int)kv.Value[1], Scanned = DateTime.Now };
            if (!t.Map.ContainsKey(root)) t.Map[root] = new Node { Path = root, Scanned = DateTime.Now };
            foreach (var n in t.Map.Values.OrderByDescending(n => n.Path.Length).ToList())
            {
                if (string.Equals(n.Path, root, StringComparison.OrdinalIgnoreCase)) continue;
                string par = Path.GetDirectoryName(n.Path);
                if (par != null && t.Map.TryGetValue(par, out var pn)) { pn.Size += n.Size; pn.Files += n.Files; pn.Kids.Add(n); }
            }
            return t;
        }
        public Node Get(string path) => Map.TryGetValue(path, out var n) ? n : null;
    }
}