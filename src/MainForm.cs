using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace StoraNow
{
    public sealed class MainForm : KitForm
    {
        // 검사 결과는 창을 다시 만들어도(테마 · DPI 바뀜) 남도록 정적으로 둔다
        static List<JunkCat> _junk;
        static bool _junkScanned;
        static List<DupGroup> _dupes;
        static List<FEntry> _large, _unused;
        static List<ProgramInfo> _progs;
        static readonly Dictionary<string, DirTree> _trees = new Dictionary<string, DirTree>(StringComparer.OrdinalIgnoreCase);
        static string _mapDir;
        static int _rangeSel;
        static string _customRoot;

        public MainForm() : base(1100, 740)
        {
            AddPage("home", "한눈에", "", BuildHome);
            AddFillPage("junk", "정크 정리", "", BuildJunk);
            AddFillPage("dupes", "중복 파일", "", BuildDupes);
            AddFillPage("large", "큰 파일", "", BuildLarge);
            AddFillPage("unused", "안 쓰는 파일", "", BuildUnused);
            AddFillPage("empty", "빈 폴더", "", BuildEmpty);
            AddFillPage("programs", "프로그램", "", BuildPrograms);
            AddFillPage("map", "폴더 크기", "", BuildMap);
            ExtraSettings = BuildMoreSettings;
            AddSettingsPage();
            if (_junk == null) _junk = Junk.All();
            var sel = Kit.Get("junk.sel", null);
            if (sel != null) { var on = new HashSet<string>(sel.Split(',')); foreach (var c in _junk) c.Default = on.Contains(c.Id); }
        }

        static bool UseRecycle => Kit.GetBool("delete.recycle", true);
        static void SaveJunkSel() => Kit.Set("junk.sel", string.Join(",", _junk.Where(c => c.Default).Select(c => c.Id)));

        // ── 공용: 검사 범위 ──
        static List<(string label, string[] roots)> Ranges()
        {
            var r = new List<(string, string[])> { ("내 폴더 (바탕 화면 · 문서 · 받은 파일 · 사진 · 동영상 · 음악)", Finder.UserFolders) };
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)) r.Add((I18n.F("{0} 드라이브 전체", d.Name.TrimEnd('\\')), new[] { d.Name }));
            if (_customRoot != null) r.Add((_customRoot, new[] { _customRoot }));
            r.Add(("폴더 고르기…", null));
            return r;
        }
        TCombo RangeCombo(Action changed = null)
        {
            var rs = Ranges();
            var c = new TCombo(T.Dpi(300), rs.Select(x => (object)x.label).ToArray());
            int sel = _customRoot != null && _rangeSel == -2 ? rs.Count - 2 : Math.Min(Math.Max(0, _rangeSel), rs.Count - 2);
            c.SelectedIndex = sel;
            c.SelectedIndexChanged += (s, e) =>
            {
                if (rs[c.SelectedIndex].roots == null)
                {
                    using (var fb = new FolderBrowserDialog { Description = I18n.T("검사할 폴더를 고르세요") })
                        if (fb.ShowDialog(this) == DialogResult.OK) { _customRoot = fb.SelectedPath; _rangeSel = -2; RefreshPage(); return; }
                    c.SelectedIndex = sel; return;
                }
                _rangeSel = _customRoot != null && c.SelectedIndex == rs.Count - 2 ? -2 : c.SelectedIndex;
                sel = c.SelectedIndex;
                changed?.Invoke();
            };
            return c;
        }
        static string[] CurRoots()
        {
            var rs = Ranges();
            if (_rangeSel == -2 && _customRoot != null) return new[] { _customRoot };
            return rs[Math.Min(Math.Max(0, _rangeSel), rs.Count - 2)].roots;
        }

        static readonly (string label, long size)[] Sizes = { ("1 KB 이상", 1L << 10), ("1 MB 이상", 1L << 20), ("10 MB 이상", 10L << 20), ("50 MB 이상", 50L << 20), ("100 MB 이상", 100L << 20), ("500 MB 이상", 500L << 20), ("1 GB 이상", 1L << 30) };
        static TCombo SizeCombo(string key, int def)
        {
            var c = new TCombo(T.Dpi(130), Sizes.Select(x => (object)x.label).ToArray());
            c.SelectedIndex = (int)Math.Min(Sizes.Length - 1, Kit.GetNum(key, def));
            c.SelectedIndexChanged += (s, e) => Kit.Set(key, c.SelectedIndex);
            return c;
        }

        /// <summary>목록 페이지 틀: 제목 · 설명 + 도구 줄 + 목록(+ 아래 상태 줄)</summary>
        Control ListPage(string title, string desc, TList list, out FlowLayoutPanel tools, out Label status)
        {
            var t = T.Cur;
            var p = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(20), T.Dpi(14)) };
            var head = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window };
            Header(head, title, desc);
            var tl = tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = t.Window, Margin = new Padding(0, 0, 0, T.Dpi(10)) };
            head.Controls.Add(tl);
            status = new Label { Dock = DockStyle.Bottom, Height = T.Fh(30), ForeColor = t.SubText, BackColor = t.Window, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            var frame = new Panel { Dock = DockStyle.Fill, BackColor = t.Border, Padding = new Padding(1) };
            list.Dock = DockStyle.Fill; list.SetRowHeight(30);
            frame.Controls.Add(list);
            p.Controls.Add(frame); p.Controls.Add(status); p.Controls.Add(head);
            p.Resize += (s, e) => tl.MaximumSize = new Size(Math.Max(100, p.ClientSize.Width - p.Padding.Horizontal), 0);
            return p;
        }

        static TButton Btn(string text, BtnKind k = BtnKind.Normal) => new TButton(text, k, "");

        /// <summary>파일 지우기 (설정: 휴지통 / 바로 삭제) → 지운 개수</summary>
        bool RemoveFiles(List<FEntry> files, out int done)
        {
            done = 0;
            if (files.Count == 0) return false;
            long sz = files.Sum(f => f.Size);
            string how = UseRecycle ? "휴지통으로 보냅니다 (되살릴 수 있음)" : "영구히 삭제합니다 (되살릴 수 없음)";
            if (!Dialogs.Confirm(this, I18n.F("파일 {0}개 ({1}) 를 {2}.", files.Count, Kit.Size(sz), I18n.T(how)), UseRecycle ? "휴지통으로" : "삭제", "취소", !UseRecycle)) return false;
            int n = 0;
            Dialogs.Progress(this, "지우는 중", async (pr, ct) => await Task.Run(() =>
            {
                var paths = files.Select(f => f.Path).ToList();
                for (int i = 0; i < paths.Count; i += 200)
                {
                    ct.ThrowIfCancellationRequested();
                    var chunk = paths.Skip(i).Take(200).ToList();
                    n += UseRecycle ? Finder.Recycle(chunk) : Finder.Delete(chunk);
                    pr((i + chunk.Count) / (double)paths.Count, Path.GetFileName(chunk.Last()));
                }
            }));
            done = n;
            return true;
        }

        // ── 한눈에 ──
        void BuildHome(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "저장 공간", "드라이브마다 남은 공간과, 무엇이 공간을 차지하는지 확인하고 정리합니다.");
            foreach (var d in DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady))
            {
                long total = d.TotalSize, free = d.AvailableFreeSpace, used = total - d.TotalFreeSpace;
                string name = d.Name.TrimEnd('\\') + (string.IsNullOrEmpty(d.VolumeLabel) ? "" : "  " + d.VolumeLabel);
                double ratio = total > 0 ? used / (double)total : 0;
                var card = new TCard(name, I18n.F("{0} 남음 · 전체 {1} · {2}", Kit.Size(free), Kit.Size(total), d.DriveFormat));
                var bar = new TProgress(T.Dpi(560)) { Value = ratio };
                if (ratio > 0.9) bar.BarColor = t.Danger; else if (ratio > 0.8) bar.BarColor = t.Warn;
                Full(card, bar);
                Full(card, L.Text(I18n.F("{0} 사용 중 ({1}%)", Kit.Size(used), (int)Math.Round(ratio * 100)), true));
                var map = Btn("폴더 크기"); string root = d.Name;
                map.Click += (s, e) => { _mapDir = root; ShowPage("map"); };
                var big = Btn("큰 파일");
                big.Click += (s, e) => { var rs = Ranges(); int i = rs.FindIndex(x => x.roots != null && x.roots.Length == 1 && x.roots[0] == root); if (i >= 0) _rangeSel = i; ShowPage("large"); };
                Full(card, L.Row(map, big));
                f.Controls.Add(card);
            }
            var jc = new TCard("빠른 정리", "임시 파일 · 캐시 · 오류 보고서 · 업데이트 찌꺼기처럼 지워도 되는 파일");
            string sum = _junkScanned ? I18n.F("지울 수 있는 파일 {0} (선택한 항목 {1})", Kit.Size(_junk.Sum(c => c.Size)), Kit.Size(_junk.Where(c => c.Default).Sum(c => c.Size))) : I18n.T("아직 검사하지 않았습니다.");
            Full(jc, L.Text(sum));
            var go = Btn(_junkScanned ? "정크 정리 열기" : "지금 검사", BtnKind.Primary);
            go.Click += (s, e) => { ShowPage("junk"); if (!_junkScanned) ScanJunk(); };
            Full(jc, go);
            f.Controls.Add(jc);
            var more = new TCard("더 찾아보기");
            var b1 = Btn("중복 파일"); b1.Click += (s, e) => ShowPage("dupes");
            var b2 = Btn("안 쓰는 파일"); b2.Click += (s, e) => ShowPage("unused");
            var b3 = Btn("프로그램 크기"); b3.Click += (s, e) => ShowPage("programs");
            Full(more, L.Row(b1, b2, b3));
            f.Controls.Add(more);
        }

        // ── 정크 정리 ──
        TList _junkList; Label _junkStatus; TButton _junkClean;
        Control BuildJunk()
        {
            var t = T.Cur;
            var list = _junkList = new TList { Checkable = true, Sortable = false };
            list.Col("항목", 300).Col("크기", 100, 1).Col("파일", 80, 1).Col("설명", 520);
            var page = ListPage("정크 정리", "지워도 되는 파일만 고릅니다. 사용 중인 파일은 건너뜁니다." + (Kit.IsAdmin || DevShot.On ? "" : " (관리자 권한이 없어 일부 항목은 검사만 됩니다)"), list, out var tools, out _junkStatus);
            var scan = Btn("검사"); scan.Click += (s, e) => ScanJunk();
            _junkClean = Btn("정리", BtnKind.Primary); _junkClean.Click += (s, e) => CleanJunk();
            var dism = Btn("Windows 구성 요소 정리"); dism.Click += (s, e) => RunDism();
            tools.Controls.Add(scan); tools.Controls.Add(_junkClean); tools.Controls.Add(dism);
            list.CheckedChanged += () => { foreach (var r in list.Rows) if (r.Tag is JunkCat c) c.Default = r.Checked; SaveJunkSel(); JunkStatus(); };
            list.RowActivated += r => { if (r.Tag is JunkCat c && c.Items.Count > 0 && c.Id != "winold") Kit.Reveal(c.Items[0]); };
            FillJunk();
            return page;
        }
        void FillJunk()
        {
            if (_junkList == null || _junkList.IsDisposed) return;
            var t = T.Cur;
            var rows = new List<TRow>();
            foreach (var g in _junk.GroupBy(c => c.Group))
            {
                rows.Add(new TRow(null, I18n.T(g.Key), _junkScanned ? Kit.Size(g.Sum(c => c.Size)) : "", "", "") { Header = true });
                foreach (var c in g)
                {
                    bool locked = c.NeedsAdmin && !Kit.IsAdmin;
                    string size = !_junkScanned ? "—" : c.Size > 0 ? Kit.Size(c.Size) : "0";
                    string desc = I18n.T(c.Desc) + (c.Note != null ? "  · " + I18n.T(c.Note) : "");
                    rows.Add(new TRow(c, I18n.T(c.Name), size, _junkScanned ? c.Count.ToString("N0") : "", desc) { Checked = c.Default, Fore = locked ? t.SubText : (Color?)null }.K(c.Name, c.Size, c.Count, c.Desc));
                }
            }
            _junkList.SetRows(rows);
            JunkStatus();
        }
        void JunkStatus()
        {
            if (_junkStatus == null || _junkStatus.IsDisposed) return;
            var on = _junk.Where(c => c.Default).ToList();
            _junkStatus.Text = _junkScanned ? I18n.F("선택한 항목 {0}개 · {1} 정리 가능", on.Count, Kit.Size(on.Sum(c => c.Size))) : I18n.T("'검사' 를 누르면 지울 수 있는 크기를 계산합니다.");
            if (_junkClean != null) _junkClean.Enabled = _junkScanned && on.Any(c => c.Size > 0 || c.Id == "recycle" && c.Count > 0);
        }
        void ScanJunk()
        {
            Dialogs.Progress(this, "정크 검사", async (pr, ct) => await Task.Run(() =>
            {
                for (int i = 0; i < _junk.Count; i++)
                {
                    pr(i / (double)_junk.Count, _junk[i].Name);
                    try { Junk.Scan(_junk[i], ct); } catch (OperationCanceledException) { throw; } catch (Exception ex) { _junk[i].Note = ex.Message; }
                }
                pr(1, null);
            }));
            _junkScanned = true;
            FillJunk();
        }
        void CleanJunk()
        {
            var on = _junk.Where(c => c.Default && (c.Size > 0 || c.Count > 0)).ToList();
            if (on.Count == 0) return;
            string extra = on.Any(c => c.Id == "winold") ? "\n\n" + I18n.T("Windows.old 를 지우면 이전 Windows 로 되돌릴 수 없습니다.") : "";
            if (!Dialogs.Confirm(this, I18n.F("{0}개 항목 · {1} 를 정리합니다. 이 파일들은 휴지통을 거치지 않고 바로 지워집니다.", on.Count, Kit.Size(on.Sum(c => c.Size))) + extra, "정리", "취소", on.Any(c => c.Id == "winold" || c.Id == "dumps"))) return;
            long freed = 0; int skipped = 0;
            Dialogs.Progress(this, "정리 중", async (pr, ct) => await Task.Run(() =>
            {
                for (int i = 0; i < on.Count; i++)
                {
                    pr(i / (double)on.Count, on[i].Name);
                    var r = Junk.Clean(on[i], ct, null);
                    freed += r.freed; skipped += r.skipped;
                    Junk.Scan(on[i], ct);
                }
            }));
            Log("정크 정리 " + Kit.Size(freed) + " (건너뜀 " + skipped + ")");
            FillJunk();
            Dialogs.Info(this, I18n.F("{0} 를 확보했습니다.", Kit.Size(freed)) + (skipped > 0 ? "\n" + I18n.F("사용 중이거나 권한이 없는 파일 {0}개는 건너뛰었습니다.", skipped) : ""));
        }
        void RunDism()
        {
            if (!Kit.IsAdmin) { Dialogs.Error(this, "관리자 권한이 필요합니다."); return; }
            if (!Dialogs.Confirm(this, "Windows 가 보관 중인 업데이트 이전 구성 요소를 정리합니다 (DISM /StartComponentCleanup).\n몇 분에서 수십 분 걸릴 수 있고, 정리한 업데이트는 제거할 수 없게 됩니다.", "시작")) return;
            int code = -1; string output = null;
            Dialogs.Progress(this, "구성 요소 정리", async (pr, ct) => { pr(0.05, "DISM 실행 중… (창을 닫지 마세요)"); code = await Task.Run(() => Junk.ComponentCleanup(out output)); }, false);
            if (code == 0) Dialogs.Info(this, "구성 요소 정리를 마쳤습니다.");
            else Dialogs.Error(this, I18n.F("DISM 이 실패했습니다 (코드 {0}).", code) + "\n" + (output ?? "").Trim().Split('\n').LastOrDefault());
        }

        static void Log(string s) { Kit.Log(s); try { File.AppendAllText(Path.Combine(Kit.DataDir, "history.tsv"), DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\t" + s + Environment.NewLine); } catch { } }

        // ── 중복 파일 ──
        Control BuildDupes()
        {
            var list = new TList { Checkable = true, Sortable = false };
            list.Col("이름", 300).Col("크기", 100, 1).Col("수정한 날", 140).Col("폴더", 460);
            var page = ListPage("중복 파일", "내용이 완전히 같은 파일을 찾습니다 (크기 → 앞뒤 일부 → 전체 해시 비교). 그룹마다 하나는 꼭 남깁니다.", list, out var tools, out var status);
            var range = RangeCombo();
            var min = SizeCombo("dupes.min", 1);
            var scan = Btn("검사", BtnKind.Primary);
            var auto = Btn("자동 선택");
            var del = Btn("선택 지우기");
            var link = Btn("하드 링크로 합치기");
            tools.Controls.AddRange(new Control[] { range, min, scan, auto, del, link });
            void Fill()
            {
                var rows = new List<TRow>();
                if (_dupes != null)
                    foreach (var g in _dupes)
                    {
                        rows.Add(new TRow(g, I18n.F("같은 파일 {0}개 · 낭비 {1}", g.Files.Count, Kit.Size(g.Waste)), Kit.Size(g.Size), "", "") { Header = true });
                        foreach (var fe in g.Files) rows.Add(new TRow(fe, Path.GetFileName(fe.Path), Kit.Size(fe.Size), fe.Write.ToString("yyyy-MM-dd HH:mm"), Path.GetDirectoryName(fe.Path)) { Checked = false });
                    }
                list.SetRows(rows);
                Status();
            }
            void Status()
            {
                if (_dupes == null) { status.Text = I18n.T("검사 범위와 최소 크기를 고르고 '검사' 를 누르세요."); return; }
                var ch = list.CheckedRows.Where(r => r.Tag is FEntry).ToList();
                status.Text = I18n.F("중복 묶음 {0}개 · 낭비 {1}", _dupes.Count, Kit.Size(_dupes.Sum(g => g.Waste))) + (ch.Count > 0 ? "   ·   " + I18n.F("선택 {0}개 ({1})", ch.Count, Kit.Size(ch.Sum(r => ((FEntry)r.Tag).Size))) : "");
                del.Enabled = link.Enabled = ch.Count > 0; auto.Enabled = _dupes.Count > 0;
            }
            list.CheckedChanged += Status;
            list.RowActivated += r => { if (r.Tag is FEntry fe) Kit.Reveal(fe.Path); };
            scan.Click += (s, e) =>
            {
                var roots = CurRoots(); long m = Sizes[min.SelectedIndex].size;
                List<DupGroup> res = null;
                if (Dialogs.Progress(this, "중복 파일 검사", async (pr, ct) => res = await Task.Run(() => Finder.Dupes(roots, m, ct, pr)))) { _dupes = res; Fill(); }
            };
            auto.Click += (s, e) =>
            {
                // 묶음마다 가장 먼저 만든(원본일 가능성이 큰) 파일 하나만 남기고 나머지 선택. 받은 파일 폴더 사본을 먼저 지움
                string dl = Path.Combine(Finder.Home, "Downloads");
                string keep = null;
                foreach (var r in list.Rows)
                {
                    if (r.Header) { keep = ((DupGroup)r.Tag).Files.OrderBy(x => x.Path.StartsWith(dl, StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenBy(x => x.Write).ThenBy(x => x.Path.Length).First().Path; continue; }
                    if (r.Tag is FEntry fe && keep != null) r.Checked = !string.Equals(fe.Path, keep, StringComparison.OrdinalIgnoreCase);
                }
                list.RefreshRows(); Status();
            };
            del.Click += (s, e) =>
            {
                var pick = SafePick(list);
                if (pick == null) return;
                if (RemoveFiles(pick, out int n))
                {
                    var gone = new HashSet<string>(pick.Where(x => !File.Exists(x.Path)).Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
                    foreach (var g in _dupes) g.Files.RemoveAll(x => gone.Contains(x.Path));
                    _dupes.RemoveAll(g => g.Files.Count < 2);
                    Log("중복 파일 " + n + "개 지움");
                    Fill();
                }
            };
            link.Click += (s, e) =>
            {
                var pick = SafePick(list);
                if (pick == null) return;
                if (!Dialogs.Confirm(this, I18n.F("선택한 {0}개 파일을 남는 파일의 하드 링크로 바꿉니다. 내용은 그대로 보이지만 공간은 한 번만 차지합니다.\n(같은 드라이브에서만 됩니다. 한쪽을 고치면 다른 쪽도 함께 바뀝니다)", pick.Count), "합치기")) return;
                int n = 0;
                foreach (var g in _dupes)
                {
                    var others = g.Files.Where(x => pick.Any(p => p.Path == x.Path)).Select(x => x.Path).ToList();
                    if (others.Count == 0) continue;
                    var keep = g.Files.First(x => !others.Contains(x.Path)).Path;
                    n += Finder.HardLink(keep, others);
                    g.Files.RemoveAll(x => others.Contains(x.Path));
                }
                _dupes.RemoveAll(g => g.Files.Count < 2);
                Log("하드 링크로 합침 " + n + "개");
                Fill();
                Dialogs.Info(this, I18n.F("{0}개 파일을 하드 링크로 합쳤습니다.", n));
            };
            Fill();
            return page;
        }

        /// <summary>선택한 중복 파일 (묶음마다 하나는 남는지 확인)</summary>
        List<FEntry> SafePick(TList list)
        {
            var res = new List<FEntry>(); bool all = false;
            DupGroup g = null; var cur = new List<TRow>();
            void Flush() { if (g == null) return; var ch = cur.Where(r => r.Checked).ToList(); if (ch.Count == cur.Count) { all = true; ch = ch.Skip(1).ToList(); } res.AddRange(ch.Select(r => (FEntry)r.Tag)); }
            foreach (var r in list.Rows)
            {
                if (r.Header) { Flush(); g = (DupGroup)r.Tag; cur.Clear(); continue; }
                cur.Add(r);
            }
            Flush();
            if (all && !Dialogs.Confirm(this, "어떤 묶음은 모든 파일이 선택되어 있습니다. 그 묶음에서는 첫 파일 하나를 남깁니다.", "계속")) return null;
            return res.Count == 0 ? null : res;
        }

        // ── 큰 파일 · 안 쓰는 파일 ──
        Control FileListPage(string key, string title, string desc, bool unused)
        {
            var list = new TList { Checkable = true };
            list.Col("이름", 300).Col("크기", 100, 1).Col(unused ? "마지막 수정" : "수정한 날", 140).Col("폴더", 460);
            var page = ListPage(title, desc, list, out var tools, out var status);
            var range = RangeCombo();
            var min = SizeCombo(key + ".min", unused ? 2 : 4);
            TCombo days = null;
            var dayOpts = new[] { 90, 180, 365, 730, 1095 };
            if (unused)
            {
                days = new TCombo(T.Dpi(140), "3개월 넘게", "6개월 넘게", "1년 넘게", "2년 넘게", "3년 넘게");
                days.SelectedIndex = (int)Kit.GetNum("unused.days", 2);
                days.SelectedIndexChanged += (s, e) => Kit.Set("unused.days", days.SelectedIndex);
            }
            var scan = Btn("검사", BtnKind.Primary);
            var del = Btn("선택 지우기");
            var open = Btn("위치 열기");
            tools.Controls.Add(range); if (days != null) tools.Controls.Add(days); tools.Controls.Add(min);
            tools.Controls.AddRange(new Control[] { scan, del, open });
            List<FEntry> Data() => unused ? _unused : _large;
            void Fill()
            {
                var d = Data();
                var rows = new List<TRow>();
                if (d != null)
                    foreach (var fe in d)
                    {
                        var when = unused ? LastUse(fe) : fe.Write;
                        rows.Add(new TRow(fe, Path.GetFileName(fe.Path), Kit.Size(fe.Size), when.ToString("yyyy-MM-dd"), Path.GetDirectoryName(fe.Path)).K(Path.GetFileName(fe.Path), fe.Size, when, fe.Path));
                    }
                list.SetRows(rows);
                Status();
            }
            void Status()
            {
                var d = Data();
                if (d == null) { status.Text = I18n.T("검사 범위를 고르고 '검사' 를 누르세요."); del.Enabled = open.Enabled = false; return; }
                var ch = list.CheckedRows.ToList();
                status.Text = I18n.F("{0}개 · {1}", d.Count, Kit.Size(d.Sum(x => x.Size))) + (ch.Count > 0 ? "   ·   " + I18n.F("선택 {0}개 ({1})", ch.Count, Kit.Size(ch.Sum(r => ((FEntry)r.Tag).Size))) : "");
                del.Enabled = ch.Count > 0; open.Enabled = d.Count > 0;
            }
            list.CheckedChanged += Status;
            list.RowActivated += r => Kit.Reveal(((FEntry)r.Tag).Path);
            open.Click += (s, e) => { var r = list.SelectedRows.FirstOrDefault() ?? list.CheckedRows.FirstOrDefault(); if (r != null) Kit.Reveal(((FEntry)r.Tag).Path); };
            scan.Click += (s, e) =>
            {
                var roots = CurRoots(); long m = Sizes[min.SelectedIndex].size; int dd = unused ? dayOpts[days.SelectedIndex] : 0;
                List<FEntry> res = null; int seen = 0;
                if (Dialogs.Progress(this, title, async (pr, ct) => res = await Task.Run(() =>
                {
                    Action<string> onDir = dir => { if ((Interlocked.Increment(ref seen) & 255) == 0) pr(-1, I18n.F("폴더 {0}개 확인 · {1}", seen, dir)); };
                    return unused ? Finder.Unused(roots, dd, m, ct, onDir, Kit.GetBool("unused.access", false)) : Finder.Large(roots, m, 1000, ct, onDir);
                })))
                { if (unused) _unused = res; else _large = res; Fill(); }
            };
            del.Click += (s, e) =>
            {
                var pick = list.CheckedRows.Select(r => (FEntry)r.Tag).ToList();
                if (RemoveFiles(pick, out int n))
                {
                    Data().RemoveAll(x => !File.Exists(x.Path));
                    Log(title + " " + n + "개 지움");
                    Fill();
                }
            };
            Fill();
            return page;
        }
        // ── 빈 폴더 ──
        static List<(string path, int subdirs, DateTime write)> _empty;
        Control BuildEmpty()
        {
            var list = new TList { Checkable = true };
            list.Col("이름", 260).Col("안의 빈 폴더", 110, 1).Col("수정한 날", 130).Col("위치", 480);
            var page = ListPage("빈 폴더", "파일이 하나도 없는 폴더를 찾습니다 (안에 빈 폴더만 있어도 포함). 숨김 · 시스템 폴더와 .git 같은 프로그램 폴더는 건드리지 않습니다.", list, out var tools, out var status);
            var range = RangeCombo();
            var scan = Btn("검사", BtnKind.Primary);
            var all = Btn("모두 선택");
            var del = Btn("선택 지우기");
            tools.Controls.AddRange(new Control[] { range, scan, all, del });
            void Fill()
            {
                list.SetRows((_empty ?? new List<(string, int, DateTime)>()).Select(x => new TRow(x.path, Path.GetFileName(x.path), x.subdirs > 0 ? x.subdirs.ToString("N0") : "", x.write == DateTime.MinValue ? "" : x.write.ToString("yyyy-MM-dd"), Path.GetDirectoryName(x.path)).K(Path.GetFileName(x.path), x.subdirs, x.write, x.path)));
                Status();
            }
            void Status()
            {
                if (_empty == null) { status.Text = I18n.T("검사 범위를 고르고 '검사' 를 누르세요."); del.Enabled = all.Enabled = false; return; }
                int ch = list.CheckedRows.Count();
                status.Text = I18n.F("빈 폴더 {0}개", _empty.Count) + (ch > 0 ? "   ·   " + I18n.F("선택 {0}개", ch) : "");
                del.Enabled = ch > 0; all.Enabled = _empty.Count > 0;
            }
            list.CheckedChanged += Status;
            list.RowActivated += r => Kit.Open((string)r.Tag);
            all.Click += (s, e) => list.CheckAll(true);
            scan.Click += (s, e) =>
            {
                var roots = CurRoots(); int seen = 0;
                List<(string, int, DateTime)> res = null;
                if (Dialogs.Progress(this, "빈 폴더", async (pr, ct) => res = await Task.Run(() => Finder.EmptyDirs(roots, ct, d => { if ((Interlocked.Increment(ref seen) & 127) == 0) pr(-1, I18n.F("폴더 {0}개 확인 · {1}", seen, d)); }))))
                { _empty = res; Fill(); }
            };
            del.Click += (s, e) =>
            {
                var pick = list.CheckedRows.Select(r => (string)r.Tag).ToList();
                if (pick.Count == 0) return;
                if (!Dialogs.Confirm(this, I18n.F("빈 폴더 {0}개를 휴지통으로 보냅니다 (되살릴 수 있음).", pick.Count), "휴지통으로", "취소")) return;
                int n = 0;
                Dialogs.Progress(this, "지우는 중", async (pr, ct) => await Task.Run(() =>
                {
                    // 그새 파일이 생긴 폴더는 건너뜀
                    var still = pick.Where(p => Directory.Exists(p) && !Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Any()).ToList();
                    Finder.Recycle(still);
                    n = still.Count(p => !Directory.Exists(p));
                }));
                _empty.RemoveAll(x => !Directory.Exists(x.path));
                Log(I18n.F("빈 폴더 {0}개 지움", n));
                Fill();
            };
            Fill();
            return page;
        }

        static DateTime LastUse(FEntry fe) { var w = fe.Write; return Kit.GetBool("unused.access", false) && fe.Access > w ? fe.Access : w; }
        Control BuildLarge() => FileListPage("large", "큰 파일", "공간을 많이 차지하는 파일을 큰 순서대로 보여 줍니다 (최대 1,000개). 두 번 누르면 위치를 엽니다.", false);
        Control BuildUnused() => FileListPage("unused", "안 쓰는 파일", "오랫동안 열거나 고치지 않은 파일과, 받은 파일 폴더에 남은 오래된 설치 파일을 찾습니다.", true);

        // ── 프로그램 ──
        Control BuildPrograms()
        {
            var t = T.Cur;
            var list = new TList();
            list.Col("이름", 260).Col("크기", 90, 1).Col("마지막 사용", 100).Col("설치한 날", 100).Col("게시자", 170).Col("버전", 120);
            var page = ListPage("프로그램", "설치된 프로그램의 크기와 마지막으로 쓴 때(Prefetch 기록)를 보여 줍니다. 오래 안 쓴 큰 프로그램부터 정리해 보세요.", list, out var tools, out var status);
            var re = Btn("새로 고침");
            var un = Btn("제거");
            var loc = Btn("설치 폴더 열기");
            tools.Controls.AddRange(new Control[] { re, un, loc });
            void Fill()
            {
                var rows = new List<TRow>();
                foreach (var p in _progs ?? new List<ProgramInfo>())
                {
                    string last = p.LastUsed.HasValue ? p.LastUsed.Value.ToString("yyyy-MM-dd") : "—";
                    bool old = p.LastUsed.HasValue && p.LastUsed.Value < DateTime.Now.AddDays(-180);
                    rows.Add(new TRow(p, p.Name, p.Size > 0 ? Kit.Size(p.Size) : "—", last, p.Installed?.ToString("yyyy-MM-dd") ?? "—", p.Publisher ?? "", p.Version ?? "") { Fore = old ? t.Warn : (Color?)null }
                        .K(p.Name, p.Size, p.LastUsed ?? DateTime.MinValue, p.Installed ?? DateTime.MinValue, p.Publisher ?? "", p.Version ?? ""));
                }
                list.SetRows(rows);
                status.Text = _progs == null ? I18n.T("불러오는 중…") : I18n.F("프로그램 {0}개 · 크기를 아는 것 합계 {1}", _progs.Count, Kit.Size(_progs.Sum(p => p.Size)));
            }
            async void Load()
            {
                re.Enabled = false; status.Text = I18n.T("불러오는 중…");
                var r = await Task.Run(() => Finder.Programs());
                if (list.IsDisposed) return;
                _progs = r; re.Enabled = true; Fill();
            }
            re.Click += (s, e) => Load();
            un.Click += async (s, e) =>
            {
                var p = list.SelectedRows.FirstOrDefault()?.Tag as ProgramInfo;
                if (p == null) { Dialogs.Info(this, "목록에서 지울 프로그램을 고르세요."); return; }
                if (string.IsNullOrEmpty(p.Uninstall)) { Dialogs.Error(this, "이 프로그램은 제거 명령이 등록되어 있지 않습니다."); return; }
                if (!Dialogs.Confirm(this, I18n.F("{0} 의 제거 프로그램을 실행합니다.", p.Name), "제거", "취소", true)) return;
                un.Enabled = false; status.Text = I18n.F("{0} 제거 중… (제거 창의 안내를 따르세요)", p.Name);
                await Task.Run(() => Finder.Uninstall(p));
                Log("프로그램 제거 실행 " + p.Name);
                if (!list.IsDisposed) { un.Enabled = true; Load(); }
            };
            loc.Click += (s, e) => { var p = list.SelectedRows.FirstOrDefault()?.Tag as ProgramInfo; if (p?.Dir != null && Directory.Exists(p.Dir)) Kit.Open(p.Dir); };
            list.RowActivated += r => { var p = (ProgramInfo)r.Tag; if (p.Dir != null && Directory.Exists(p.Dir)) Kit.Open(p.Dir); };
            if (_progs == null) Load(); else Fill();
            return page;
        }

        // ── 폴더 지도 ──
        // 폴더 크기 (TreeSize 처럼): 펼치는 나무 · 크기 막대 · 단위 · 보기 기준 · 최소 크기 · 찾기 · 스냅숏 비교 · 파일 종류 · 큰 파일 · CSV
        static readonly HashSet<string> _open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static int _mapView, _mapMode, _mapUnit, _mapMin;
        static Dictionary<string, (long size, int files)> _cmp; static Snapshots.Info _cmpInfo;
        static readonly string[] MapModes = { "크기", "할당 크기", "파일 수", "비율 (%)", "변화 (비교)" };
        static readonly string[] MapUnits = { "단위 자동", "GB", "MB", "KB" };
        static readonly string[] MapMins = { "모든 폴더", "1 MB 이상", "100 MB 이상", "1 GB 이상", "10 GB 이상" };
        static readonly long[] MapMinBytes = { 0, 1L << 20, 100L << 20, 1L << 30, 10L << 30 };

        Control BuildMap()
        {
            var t = T.Cur;
            var tree = new TList { BarColumn = 5, Sortable = false };
            tree.Col("이름", 250).Col("크기", 84, 1).Col("할당 크기", 84, 1).Col("파일", 76, 1).Col("폴더", 60, 1).Col("상위 대비", 130).Col("변화", 0, 1).Col("마지막 변경", 130);
            var page = ListPage("폴더 크기", "폴더마다 차지하는 크기를 나무로 펼쳐 봅니다. ▸ 를 누르거나 두 번 누르면 펼치고, 훑을 때마다 남는 스냅숏으로 예전과 비교합니다.", tree, out var tools, out var status);
            var frame = tree.Parent;
            var types = new TList { BarColumn = 4, Dock = DockStyle.Fill, Visible = false };
            types.Col("파일 종류", 170).Col("크기", 110, 1).Col("할당 크기", 110, 1).Col("파일", 100, 1).Col("비율", 260);
            var top = new TList { Dock = DockStyle.Fill, Visible = false };
            top.Col("파일", 300).Col("크기", 110, 1).Col("수정한 날짜", 140).Col("폴더", 400);
            types.SetRowHeight(30); top.SetRowHeight(30);
            frame.Controls.Add(types); frame.Controls.Add(top);

            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name).ToList();
            var drv = new TCombo(T.Dpi(110), drives.Select(d => (object)d.TrimEnd('\\')).Concat(new object[] { I18n.T("폴더…") }).ToArray());
            var up = Btn("위로");
            var rescan = Btn("다시 훑기");
            var reveal = Btn("탐색기에서 열기");
            var path = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(8), T.Dpi(9), 0, 0), Font = t.Font };
            var view = new TSegment(I18n.T("폴더 나무"), I18n.T("파일 종류"), I18n.T("큰 파일 200")) { SelectedIndex = _mapView };
            var mode = new TCombo(T.Dpi(130), MapModes.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = _mapMode };
            var unit = new TCombo(T.Dpi(110), MapUnits.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = _mapUnit };
            var min = new TCombo(T.Dpi(120), MapMins.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = _mapMin };
            var find = new TInput(T.Dpi(170)); find.Box.Text = "";
            Cue(find.Box, I18n.T("폴더 이름 찾기"));
            var cmp = new TCombo(T.Dpi(170), new object[] { I18n.T("비교 안 함") });
            var export = Btn("CSV 내보내기");
            tools.Controls.AddRange(new Control[] { drv, up, rescan, reveal, path });
            tools.SetFlowBreak(path, true);
            tools.Controls.AddRange(new Control[] { view, mode, unit, min, find, cmp, export });
            if (_mapDir == null) _mapDir = drives.FirstOrDefault() ?? "C:\\";

            DirTree Tree(string dir) => _trees.Values.Where(tr => dir.StartsWith(tr.Root, StringComparison.OrdinalIgnoreCase) && tr.Get(dir) != null).OrderByDescending(tr => tr.Root.Length).FirstOrDefault();
            long Metric(DirTree.Node n) => _mapMode == 1 ? n.Alloc : _mapMode == 2 ? n.Files : _mapMode == 4 ? Delta(n) ?? 0 : n.Size;
            long? Delta(DirTree.Node n)
            {
                if (_cmp == null) return null;
                return _cmp.TryGetValue(n.Path, out var o) ? n.Size - o.size : n.Size;   // 예전에 없었거나 1 MB 미만이던 폴더는 지금 크기만큼 늘어난 것으로
            }
            string Sz(long v, long rootV)
            {
                if (_mapMode == 3) return (rootV <= 0 ? 0 : v * 100.0 / rootV).ToString("0.0") + " %";
                switch (_mapUnit)
                {
                    case 1: return (v / 1073741824.0).ToString("N2") + " GB";
                    case 2: return (v / 1048576.0).ToString("N1") + " MB";
                    case 3: return (v / 1024.0).ToString("N0") + " KB";
                    default: return Kit.Size(v);
                }
            }
            string Signed(long? d) => d == null ? "" : d == 0 ? "0" : (d > 0 ? "+" : "−") + Kit.Size(Math.Abs(d.Value));
            string When(DateTime d) => d == DateTime.MinValue ? "" : d.ToString("yyyy-MM-dd HH:mm");
            var depthOf = new Dictionary<DirTree.Node, int>();

            void ShowTree(DirTree tr, DirTree.Node rootN)
            {
                var rows = new List<TRow>(); depthOf.Clear();
                long rootSize = Math.Max(1, rootN.Size), rootAlloc = Math.Max(1, rootN.Alloc);
                long minB = MapMinBytes[Math.Max(0, Math.Min(4, _mapMin))];
                TRow Row(DirTree.Node n, int depth, string name, long parentM, bool hasKids, bool open)
                {
                    long m = Metric(n);
                    double frac = parentM == 0 ? 0 : Math.Max(0, Math.Min(1, Math.Abs(m) / (double)Math.Abs(parentM)));
                    string arrow = hasKids ? (open ? "▾ " : "▸ ") : "   ";
                    var r = new TRow(n, new string('\u2003', depth) + arrow + name, Sz(n.Size, rootSize), Sz(n.Alloc, rootAlloc), n.Files.ToString("N0"), n.Dirs.ToString("N0"),
                        (frac * 100).ToString(frac < 0.1 ? "0.0" : "0") + " %", Signed(Delta(n)), When(n.Latest)) { Bar = frac };
                    depthOf[n] = depth;
                    return r;
                }
                string q = find.Box.Text.Trim();
                if (q.Length > 0)
                {
                    // 찾기: 이 위치 아래에서 이름이 맞는 폴더를 크기 순으로 (최대 2000)
                    var hits = new List<DirTree.Node>();
                    void Walk(DirTree.Node n) { foreach (var k in n.Kids) { if (Path.GetFileName(k.Path).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 && k.Size >= minB) hits.Add(k); Walk(k); } }
                    Walk(rootN);
                    long mx = Math.Max(1, hits.Count > 0 ? hits.Max(Metric) : 1);
                    foreach (var k in hits.OrderByDescending(Metric).Take(2000))
                        rows.Add(Row(k, 0, k.Path.Substring(Math.Min(k.Path.Length, rootN.Path.TrimEnd('\\').Length)).TrimStart('\\'), Metric(rootN), false, false));
                    tree.SetRows(rows);
                    status.Text = I18n.F("'{0}' 이(가) 들어간 폴더 {1}개", q, hits.Count.ToString("N0"));
                    return;
                }
                void Add(DirTree.Node n, int depth, long parentM)
                {
                    bool open = depth == 0 || _open.Contains(n.Path);
                    var kids = n.Kids.Where(k => k.Size >= minB).ToList();
                    rows.Add(Row(n, depth, depth == 0 ? n.Path : Path.GetFileName(n.Path), parentM, n.Kids.Count > 0, open));
                    if (!open) return;
                    long m = Metric(n);
                    foreach (var k in kids.OrderByDescending(Metric)) Add(k, depth + 1, m);
                    if (n.OwnFiles > 0 && n.Kids.Count > 0 && _mapMode != 4)
                    {
                        long om = _mapMode == 1 ? n.OwnAlloc : _mapMode == 2 ? n.OwnFiles : n.Own;
                        double frac = m == 0 ? 0 : om / (double)m;
                        rows.Add(new TRow(null, new string('\u2003', depth + 1) + "   " + I18n.F("(이 폴더의 파일 {0}개)", n.OwnFiles.ToString("N0")), Sz(n.Own, rootSize), Sz(n.OwnAlloc, rootAlloc), n.OwnFiles.ToString("N0"), "",
                            (frac * 100).ToString(frac < 0.1 ? "0.0" : "0") + " %", "", "") { Bar = frac, Fore = t.SubText });
                    }
                }
                Add(rootN, 0, Metric(rootN));
                tree.SetRows(rows);
                status.Text = I18n.F("{0} · 할당 {1} · 파일 {2}개 · 폴더 {3}개 · {4} 에 훑음 · 클러스터 {5}", Kit.Size(rootN.Size), Kit.Size(rootN.Alloc), rootN.Files.ToString("N0"), rootN.Dirs.ToString("N0"),
                    tr.Scanned.ToString("MM-dd HH:mm"), Kit.Size(tr.Cluster)) + (_cmpInfo != null ? " · " + I18n.F("{0} 와 비교 ({1})", _cmpInfo.At.ToString("MM-dd HH:mm"), Signed(Delta(rootN))) : "");
            }
            void ShowTypes(DirTree tr)
            {
                long total = Math.Max(1, tr.Exts.Sum(x => x.Size));
                types.SetRows(tr.Exts.Select(x => new TRow(x, x.Name.Length == 0 ? I18n.T("(확장자 없음)") : x.Name, Kit.Size(x.Size), Kit.Size(x.Alloc), x.Count.ToString("N0"), Pct(x.Size, total)) { Bar = x.Size / (double)total }
                    .K(x.Name, x.Size, x.Alloc, x.Count, x.Size)));
                status.Text = I18n.F("{0} · 파일 종류 {1}가지", tr.Root, tr.Exts.Count.ToString("N0"));
            }
            void ShowTop(DirTree tr)
            {
                top.SetRows(tr.Top.Select(f => new TRow(f, Path.GetFileName(f.Path), Kit.Size(f.Size), When(f.Write), Path.GetDirectoryName(f.Path)).K(Path.GetFileName(f.Path), f.Size, f.Write, Path.GetDirectoryName(f.Path))));
                status.Text = I18n.F("{0} 에서 가장 큰 파일 {1}개", tr.Root, tr.Top.Count);
            }
            void FillCmp(DirTree tr)
            {
                _syncing = true;
                cmp.Items.Clear(); cmp.Items.Add(I18n.T("비교 안 함"));
                var list = tr == null ? new List<Snapshots.Info>() : Snapshots.List(tr.Root).Where(i => Math.Abs((i.At - tr.Scanned).TotalSeconds) > 2).ToList();
                foreach (var i in list) cmp.Items.Add(i);
                int idx = _cmpInfo == null ? 0 : list.FindIndex(i => i.File == _cmpInfo.File) + 1;
                if (idx <= 0) { _cmp = null; _cmpInfo = null; idx = 0; }
                cmp.SelectedIndex = idx; cmp.Enabled = list.Count > 0;
                _syncing = false;
            }
            DirTree shownTree = null;
            void Show()
            {
                var tr = Tree(_mapDir);
                path.Text = _mapDir;
                up.Enabled = Path.GetDirectoryName(_mapDir) != null;
                int di = drives.FindIndex(d => _mapDir.StartsWith(d, StringComparison.OrdinalIgnoreCase));
                if (di >= 0 && drv.SelectedIndex != di) { _syncing = true; drv.SelectedIndex = di; _syncing = false; }
                if (tr != shownTree) { shownTree = tr; FillCmp(tr); }
                tree.Visible = _mapView == 0; types.Visible = _mapView == 1; top.Visible = _mapView == 2;
                int cw = _cmp == null ? 0 : T.Dpi(96); if (tree.Columns[6].Width != cw) tree.Columns[6].Width = cw;   // 변화: 비교할 때만
                mode.Enabled = min.Enabled = find.Enabled = unit.Enabled = _mapView == 0;
                var n = tr?.Get(_mapDir);
                if (n == null) { tree.SetRows(new TRow[0]); types.SetRows(new TRow[0]); top.SetRows(new TRow[0]); status.Text = I18n.T("'다시 훑기' 를 누르면 이 위치의 폴더 크기를 계산합니다."); return; }
                if (_mapView == 1) ShowTypes(tr); else if (_mapView == 2) ShowTop(tr); else ShowTree(tr, n);
            }
            void Scan(string root)
            {
                DirTree res = null;
                if (Dialogs.Progress(this, "폴더 크기 계산", async (pr, ct) => res = await Task.Run(() => DirTree.Build(root, ct, (d, sz) => pr(-1, Kit.Size(sz) + "  ·  " + d)))))
                {
                    foreach (var k in _trees.Keys.Where(k => k.StartsWith(res.Root, StringComparison.OrdinalIgnoreCase)).ToList()) _trees.Remove(k);
                    _trees[res.Root] = res; _mapDir = res.Root; _cmp = null; _cmpInfo = null; shownTree = null;
                }
                Show();
            }
            void Toggle(DirTree.Node k, bool? to = null)
            {
                if (k == null || k.Kids.Count == 0 || !depthOf.TryGetValue(k, out int dep) || dep == 0) return;
                bool open = _open.Contains(k.Path);
                if (to == open) return;
                if (open) _open.Remove(k.Path); else _open.Add(k.Path);
                Show();
            }
            drv.SelectedIndexChanged += (s, e) =>
            {
                if (_syncing) return;
                if (drv.SelectedIndex == drives.Count)
                {
                    using (var fb = new FolderBrowserDialog()) if (fb.ShowDialog(this) == DialogResult.OK) { _mapDir = fb.SelectedPath; if (Tree(_mapDir) == null) Scan(_mapDir); else Show(); return; }
                    Show(); return;
                }
                _mapDir = drives[drv.SelectedIndex];
                if (Tree(_mapDir) == null) Scan(_mapDir); else Show();
            };
            up.Click += (s, e) => { var p = Path.GetDirectoryName(_mapDir); if (p != null) { _mapDir = p; if (Tree(_mapDir) == null) Scan(_mapDir); else Show(); } };
            rescan.Click += (s, e) => Scan(_mapDir);
            reveal.Click += (s, e) => Kit.Open(_mapDir);
            view.SelectedIndexChanged += (s, e) => { _mapView = view.SelectedIndex; Show(); };
            mode.SelectedIndexChanged += (s, e) =>
            {
                if (mode.SelectedIndex == 4 && _cmp == null) { Dialogs.Info(this, "먼저 '비교' 에서 예전 스냅숏을 고르세요."); mode.SelectedIndex = _mapMode; return; }
                _mapMode = mode.SelectedIndex; Show();
            };
            unit.SelectedIndexChanged += (s, e) => { _mapUnit = unit.SelectedIndex; Show(); };
            min.SelectedIndexChanged += (s, e) => { _mapMin = min.SelectedIndex; Show(); };
            var findTimer = new System.Windows.Forms.Timer { Interval = 250 };
            findTimer.Tick += (s, e) => { findTimer.Stop(); Show(); };
            find.Box.TextChanged += (s, e) => { findTimer.Stop(); findTimer.Start(); };
            page.Disposed += (s, e) => findTimer.Dispose();
            cmp.SelectedIndexChanged += (s, e) =>
            {
                if (_syncing) return;
                var info = cmp.SelectedItem as Snapshots.Info;
                if (info == null) { _cmp = null; _cmpInfo = null; if (_mapMode == 4) { _mapMode = 0; mode.SelectedIndex = 0; } Show(); return; }
                Dictionary<string, (long, int)> d = null;
                try { d = Snapshots.Load(info); } catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                _cmp = d; _cmpInfo = d != null ? info : null;
                Show();
            };
            export.Click += (s, e) =>
            {
                var tr = Tree(_mapDir); var n = tr?.Get(_mapDir); if (n == null) return;
                using (var sf = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "StoraNow-" + (Path.GetFileName(_mapDir.TrimEnd('\\')) is string fn && fn.Length > 0 ? fn : _mapDir.Substring(0, 1)) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" })
                {
                    if (sf.ShowDialog(this) != DialogResult.OK) return;
                    var sb = new System.Text.StringBuilder("\"Path\",\"Size\",\"Allocated\",\"Files\",\"Folders\",\"% of parent\",\"Change\",\"Last change\"\r\n");
                    foreach (var r in tree.Rows)
                    {
                        if (!(r.Tag is DirTree.Node k)) continue;
                        long pm = k.Parent != null ? Math.Max(1, Metric(k.Parent)) : Math.Max(1, Metric(k));
                        sb.Append('"').Append(k.Path.Replace("\"", "\"\"")).Append("\",").Append(k.Size).Append(',').Append(k.Alloc).Append(',').Append(k.Files).Append(',').Append(k.Dirs).Append(',')
                          .Append((Metric(k) * 100.0 / pm).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(Delta(k)?.ToString() ?? "").Append(',').Append(When(k.Latest)).Append("\r\n");
                    }
                    try { File.WriteAllText(sf.FileName, sb.ToString(), new System.Text.UTF8Encoding(true)); Kit.Open(Path.GetDirectoryName(sf.FileName)); }
                    catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                }
            };
            tree.RowActivated += r => { if (r.Tag is DirTree.Node k) { if (k.Kids.Count > 0 && depthOf.TryGetValue(k, out int dp) && dp > 0) Toggle(k); else if (find.Box.Text.Length > 0) { find.Box.Text = ""; _mapDir = k.Path; Show(); } } };
            tree.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var hit = tree.HitTest(e.Location);
                if (hit.Item == null || !(tree.Rows[hit.Item.Index].Tag is DirTree.Node k) || !depthOf.TryGetValue(k, out int dp) || dp == 0) return;
                // 그릴 때와 똑같이 잼: 테마 글꼴 · TextRenderer 기본 왼쪽 여백 · 깊이만큼의 전각 공백
                var f = T.Cur.Font; var np = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                int pad = (TextRenderer.MeasureText("x", f).Width - TextRenderer.MeasureText("x", f, Size.Empty, np).Width) / 2;
                int ind = dp == 0 ? 0 : TextRenderer.MeasureText(new string(' ', dp), f, Size.Empty, np).Width;
                int ax = hit.Item.Bounds.Left + T.Dpi(8) + pad + ind, aw = TextRenderer.MeasureText("▸", f, Size.Empty, np).Width;
                if (e.X >= ax - T.Dpi(6) && e.X <= ax + aw + T.Dpi(6)) Toggle(k);
            };
            tree.KeyDown += (s, e) =>
            {
                if (tree.SelectedIndices.Count == 0 || !(tree.Rows[tree.SelectedIndices[0]].Tag is DirTree.Node k)) return;
                if (e.KeyCode == Keys.Right) { Toggle(k, true); e.Handled = true; }
                else if (e.KeyCode == Keys.Left) { if (_open.Contains(k.Path)) Toggle(k, false); else if (k.Parent != null) { int i = tree.Rows.ToList().FindIndex(r => r.Tag == k.Parent); if (i >= 0) { tree.SelectedIndices.Clear(); tree.SelectedIndices.Add(i); tree.EnsureVisible(i); } } e.Handled = true; }
            };
            tree.RowMenu = r =>
            {
                if (!(r.Tag is DirTree.Node k)) return null;
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                if (k.Kids.Count > 0) m.Items.Add(I18n.T(_open.Contains(k.Path) ? "접기" : "펼치기"), null, (s, e) => Toggle(k));
                m.Items.Add(I18n.T("이 폴더를 맨 위로"), null, (s, e) => { find.Box.Text = ""; _mapDir = k.Path; Show(); });
                m.Items.Add(I18n.T("탐색기에서 열기"), null, (s, e) => Kit.Open(k.Path));
                m.Items.Add(I18n.T("이 폴더에서 큰 파일 찾기"), null, (s, e) => { _customRoot = k.Path; _rangeSel = -2; ShowPage("large"); });
                return m;
            };
            top.RowActivated += r => { if (r.Tag is FEntry f) Select(f.Path); };
            top.RowMenu = r =>
            {
                if (!(r.Tag is FEntry f)) return null;
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                m.Items.Add(I18n.T("탐색기에서 보기"), null, (s, e) => Select(f.Path));
                return m;
            };
            Show();
            return page;
        }
        static bool _syncing;
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        /// <summary>입력칸 안내 글자 (EM_SETCUEBANNER)</summary>
        static void Cue(TextBox b, string text) { if (b.IsHandleCreated) SendMessage(b.Handle, 0x1501, (IntPtr)1, text); else b.HandleCreated += (s, e) => SendMessage(b.Handle, 0x1501, (IntPtr)1, text); }
        static void Select(string path) { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } }
        static string Pct(long v, long total) => (v * 100.0 / total).ToString(v * 100.0 / total < 10 ? "0.0" : "0") + "%";

        // ── 설정 ──
        void BuildMoreSettings(FlowLayoutPanel f)
        {
            var c = new TCard("지우기", "중복 · 큰 파일 · 안 쓰는 파일을 지울 때");
            var rb = new TCheck("휴지통으로 보내기 (되살릴 수 있음)") { Checked = UseRecycle };
            rb.CheckedChanged += (s, e) => Kit.Set("delete.recycle", rb.Checked);
            Full(c, rb);
            Full(c, Sub("정크 정리는 다시 만들어지는 임시 파일만 다루므로 휴지통을 거치지 않고 바로 지웁니다."));
            f.Controls.Add(c);
            var u = new TCard("안 쓰는 파일", "'마지막 사용' 을 판단하는 기준");
            var acc = new TCheck("마지막으로 연 시간(접근 시간)도 따지기") { Checked = Kit.GetBool("unused.access", false) };
            acc.CheckedChanged += (s, e) => Kit.Set("unused.access", acc.Checked);
            Full(u, acc);
            Full(u, Sub("기본은 마지막으로 고친 때만 봅니다. 백신 · 검색 색인이 파일을 읽을 때도 접근 시간이 바뀌어서, 켜면 거의 모든 파일이 최근에 쓴 것으로 보일 수 있습니다."));
            f.Controls.Add(u);
        }

        // DevShot 용: 예시 결과 채우기
        public static void DemoData()
        {
            _junkScanned = true;
            var rnd = new Random(7);
            foreach (var c in _junk = Junk.All()) { c.Size = (long)(rnd.NextDouble() * 900 * (1 << 20)); c.Count = rnd.Next(3, 4000); }
            _junk.First(c => c.Id == "wintemp").Note = "관리자 권한이 없어 일부만 검사";
            string home = @"C:\Users\minji";   // 화면용 가짜 이름 (실제 사용자 이름이 찍히지 않게)
            FEntry F(string p, long mb, int daysAgo) => new FEntry { Path = Path.Combine(home, p), Size = mb << 20, Write = DateTime.Now.AddDays(-daysAgo), Access = DateTime.Now.AddDays(-daysAgo), Create = DateTime.Now.AddDays(-daysAgo - 3) };
            _large = new List<FEntry> { F(@"Videos\여행 2025.mp4", 8200, 300), F(@"Downloads\ubuntu-24.04-desktop-amd64.iso", 6100, 410), F(@"Documents\Backups\phone-backup.zip", 4300, 90), F(@"Videos\OBS\녹화 2026-10-02.mkv", 2900, 60), F(@"Downloads\Setup\VisualStudioSetup.exe", 1900, 700), F(@"Pictures\RAW\IMG_0412.CR3", 64, 20) };
            _unused = _large.Where(x => x.Write < DateTime.Now.AddDays(-365)).ToList();
            _empty = new List<(string, int, DateTime)>
            {
                (Path.Combine(home, @"Documents\새 폴더"), 0, DateTime.Now.AddDays(-210)), (Path.Combine(home, @"Documents\프로젝트\old-build"), 6, DateTime.Now.AddDays(-480)),
                (Path.Combine(home, @"Downloads\압축 풀기"), 2, DateTime.Now.AddDays(-35)), (Path.Combine(home, @"Pictures\Screenshots 2024"), 0, DateTime.Now.AddDays(-620)),
                (Path.Combine(home, @"Videos\Captures"), 0, DateTime.Now.AddDays(-90)),
            };
            _dupes = new List<DupGroup>
            {
                new DupGroup { Size = 512L << 20, Files = { F(@"Videos\clip.mp4", 512, 100), F(@"Downloads\clip (1).mp4", 512, 40) } },
                new DupGroup { Size = 34L << 20, Files = { F(@"Documents\보고서.pdf", 34, 200), F(@"Desktop\보고서.pdf", 34, 199), F(@"Downloads\보고서 (2).pdf", 34, 30) } },
            };
            _progs = new List<ProgramInfo>
            {
                new ProgramInfo { Name = "Steam", Publisher = "Valve Corporation", Version = "2.10.91.91", Size = 1200L << 20, LastUsed = DateTime.Now.AddDays(-2), Installed = DateTime.Now.AddDays(-400) },
                new ProgramInfo { Name = "Adobe Photoshop 2025", Publisher = "Adobe Inc.", Version = "26.0", Size = 4800L << 20, LastUsed = DateTime.Now.AddDays(-260), Installed = DateTime.Now.AddDays(-500) },
                new ProgramInfo { Name = "Visual Studio Code", Publisher = "Microsoft Corporation", Version = "1.105.0", Size = 420L << 20, LastUsed = DateTime.Now.AddDays(-1), Installed = DateTime.Now.AddDays(-300) },
            };
            // 폴더 크기 (나무): 몇 단계 펼친 모습이 보이게
            var tr = new DirTree("C:\\") { Cluster = 4096 };
            var rnd7 = new Random(7);
            DirTree.Node Mk(DirTree.Node par, string name, double gb, int files)
            {
                var k = new DirTree.Node { Path = par == null ? name : (par.Path.EndsWith("\\") ? par.Path : par.Path + "\\") + name, Parent = par, Scanned = DateTime.Now,
                    Own = (long)(gb * (1L << 30)), OwnFiles = files, Latest = DateTime.Now.AddHours(-rnd7.Next(1, 900)) };
                k.OwnAlloc = k.Own + files * 2048L; tr.Map[k.Path] = k; par?.Kids.Add(k);
                return k;
            }
            var root = Mk(null, "C:\\", 0.02, 4);
            var users = Mk(root, "Users", 0, 2); var me = Mk(users, "Studio", 0.3, 40);
            Mk(Mk(me, "Videos", 2.1, 120), "Captures", 54.6, 812); Mk(me, "Downloads", 18.4, 2310); Mk(me, "Documents", 6.2, 15400); Mk(me, "Pictures", 22.8, 31200);
            var appd = Mk(me, "AppData", 1.1, 900); Mk(appd, "Local", 19.7, 182000); Mk(appd, "Roaming", 4.3, 41000);
            Mk(users, "Public", 0.4, 120);
            var pf = Mk(root, "Program Files", 0.1, 10); Mk(pf, "Steam", 162.4, 48300); Mk(pf, "Adobe", 9.8, 21000); Mk(pf, "Microsoft Office", 4.1, 12000);
            Mk(root, "Program Files (x86)", 12.1, 37000); Mk(root, "ProgramData", 6.4, 52000);
            var win = Mk(root, "Windows", 3.2, 2100); Mk(win, "WinSxS", 11.9, 98000); Mk(win, "System32", 7.6, 21000); Mk(win, "SoftwareDistribution", 3.4, 1300);
            Mk(root, "$Recycle.Bin", 1.2, 64);
            foreach (var n in tr.Map.Values.OrderByDescending(n => n.Path.Length).ToList())
            {
                n.Size += n.Own; n.Alloc += n.OwnAlloc; n.Files += n.OwnFiles;
                if (n.Parent != null) { n.Parent.Size += n.Size; n.Parent.Alloc += n.Alloc; n.Parent.Files += n.Files; n.Parent.Dirs += n.Dirs + 1; if (n.Latest > n.Parent.Latest) n.Parent.Latest = n.Latest; }
            }
            tr.Exts = new List<DirTree.Ext>();
            foreach (var (x, gb, c) in new[] { (".mp4", 61.2, 930), (".pak", 88.4, 410), (".dll", 24.7, 61000), (".jpg", 18.9, 29800), (".exe", 9.6, 3100), (".vhdx", 12.0, 2), (".png", 6.1, 22000), ("", 4.4, 9000), (".zip", 7.7, 140), (".mkv", 3.3, 12) })
                tr.Exts.Add(new DirTree.Ext { Name = x, Size = (long)(gb * (1L << 30)), Alloc = (long)(gb * (1L << 30)) + c * 2048L, Count = c });
            tr.Exts = tr.Exts.OrderByDescending(x => x.Size).ToList();
            tr.Top = new List<FEntry>
            {
                new FEntry { Path = @"C:\Program Files\Steam\steamapps\common\Space Game\Data\world.pak", Size = 38L << 30, Write = DateTime.Now.AddDays(-3) },
                new FEntry { Path = @"C:\Users\Studio\Videos\Captures\2026-11-30 raid.mp4", Size = 9L << 30, Write = DateTime.Now.AddDays(-9) },
                new FEntry { Path = @"C:\Users\Studio\Downloads\ubuntu-26.04-desktop-amd64.iso", Size = 6L << 30, Write = DateTime.Now.AddDays(-40) },
                new FEntry { Path = @"C:\Users\Studio\AppData\Local\Docker\wsl\disk\docker_data.vhdx", Size = 12L << 30, Write = DateTime.Now.AddHours(-5) },
            }.OrderByDescending(f => f.Size).ToList();
            _trees[tr.Root] = tr; _mapDir = "C:\\";
            _open.Clear(); _open.Add(users.Path); _open.Add(me.Path); _open.Add(pf.Path);
        }
    }
}
