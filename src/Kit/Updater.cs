// 자체 자동 업데이트: GitHub 저장소의 최신 릴리스를 확인해 새 설치 파일(<앱>-<버전>-Setup.exe)을 미리 받아 두고,
// 창을 닫을 때 조용히 설치한다 (작업을 끊지 않음). '지금 업데이트' 를 누르면 바로 설치 후 다시 연다.
// 포터블 실행이면 <앱>-<버전>-Portable.zip 을 받아 같은 폴더에 덮어쓴다 (--apply-update).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NowKit
{
    public sealed class ReleaseInfo
    {
        public string Tag = "", Url = "", Notes = "", SetupUrl, PortableUrl, Error;
        public long SetupSize, PortableSize;
        public Version Ver;
        public DateTime Published;   // 릴리스 날짜 (API 로 읽었을 때만)
        public string VerText => Ver?.ToString(3) ?? Tag;
        public List<KeyValuePair<string, string>> Assets = new List<KeyValuePair<string, string>>();
    }

    public static class Updater
    {
        static HttpClient _http;
        public static HttpClient Http
        {
            get
            {
                if (_http != null) return _http;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("NAMU.LABS-" + (Kit.Meta?.Name ?? "Now") + "/" + Kit.Version);
                return _http;
            }
        }

        public static Version Parse(string tag)
        {
            var m = Regex.Match(tag ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
            return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0) : null;
        }
        public static Version Current => Parse(Kit.Version) ?? new Version(0, 0, 0);

        /// <summary>저장소의 최신 릴리스 (prefix = 설치 파일 이름 앞부분)</summary>
        public static async Task<ReleaseInfo> LatestAsync(string repo, string prefix)
        {
            var r = new ReleaseInfo { Url = "https://github.com/" + repo + "/releases" };
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" + repo + "/releases/latest"))
                {
                    req.Headers.Accept.ParseAdd("application/vnd.github+json");
                    using (var resp = await Http.SendAsync(req).ConfigureAwait(false))
                    {
                        if ((int)resp.StatusCode == 404) { r.Error = "아직 릴리스가 없습니다"; return r; }
                        if (!resp.IsSuccessStatusCode) return await PageFallback(repo, prefix, r, (int)resp.StatusCode == 403 ? "GitHub 요청 한도를 넘었습니다. 잠시 뒤 다시 확인하세요" : "HTTP " + (int)resp.StatusCode).ConfigureAwait(false);
                        var j = MiniJson.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
                        r.Tag = MiniJson.Str(j, "tag_name") ?? "";
                        r.Ver = Parse(r.Tag);
                        r.Url = MiniJson.Str(j, "html_url") ?? r.Url;
                        r.Notes = MiniJson.Str(j, "body") ?? "";
                        if (DateTime.TryParse(MiniJson.Str(j, "published_at") ?? "", null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var pub)) r.Published = pub;
                        foreach (var a in MiniJson.Arr(MiniJson.Get(j, "assets")) ?? new List<object>())
                        {
                            string n = MiniJson.Str(a, "name") ?? "", u = MiniJson.Str(a, "browser_download_url");
                            long sz = (long)MiniJson.Num(a, 0, "size");
                            r.Assets.Add(new KeyValuePair<string, string>(n, u));
                            if (Regex.IsMatch(n, "^" + Regex.Escape(prefix) + @"-[\d.]+-Setup\.exe$", RegexOptions.IgnoreCase)) { r.SetupUrl = u; r.SetupSize = sz; }
                            else if (Regex.IsMatch(n, "^" + Regex.Escape(prefix) + @"-[\d.]+-Portable\.zip$", RegexOptions.IgnoreCase)) { r.PortableUrl = u; r.PortableSize = sz; }
                        }
                        if (r.Ver == null) r.Error = "릴리스 태그에서 버전을 읽지 못했습니다: " + r.Tag;
                    }
                }
            }
            catch (Exception ex) { r.Error = ex is TaskCanceledException ? "응답 시간 초과" : ex.GetBaseException().Message; }
            return r;
        }

        static HttpClient _noRedirect;
        /// <summary>API 한도(시간당 60회)에 걸리면: 릴리스 페이지(/releases/latest → 태그)와 자산 목록 HTML 로 대신 읽는다</summary>
        static async Task<ReleaseInfo> PageFallback(string repo, string prefix, ReleaseInfo r, string apiError)
        {
            try
            {
                if (_noRedirect == null)
                {
                    _noRedirect = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
                    _noRedirect.DefaultRequestHeaders.UserAgent.ParseAdd("NAMU.LABS-" + (Kit.Meta?.Name ?? "Now") + "/" + Kit.Version);
                }
                using (var resp = await _noRedirect.GetAsync("https://github.com/" + repo + "/releases/latest").ConfigureAwait(false))
                {
                    string loc = resp.Headers.Location?.ToString() ?? "";
                    var m = Regex.Match(loc, @"/releases/tag/([^/?#]+)");
                    if (!m.Success) { r.Error = loc.EndsWith("/releases") ? "아직 릴리스가 없습니다" : apiError; return r; }
                    r.Tag = Uri.UnescapeDataString(m.Groups[1].Value); r.Ver = Parse(r.Tag); r.Url = "https://github.com/" + repo + "/releases/tag/" + m.Groups[1].Value;
                }
                string html = await Http.GetStringAsync("https://github.com/" + repo + "/releases/expanded_assets/" + Uri.EscapeDataString(r.Tag)).ConfigureAwait(false);
                foreach (Match a in Regex.Matches(html, "href=\"(/" + Regex.Escape(repo) + "/releases/download/[^\"]+)\""))
                {
                    string u = "https://github.com" + a.Groups[1].Value, n = Uri.UnescapeDataString(u.Substring(u.LastIndexOf('/') + 1));
                    if (r.Assets.Any(x => x.Key == n)) continue;
                    r.Assets.Add(new KeyValuePair<string, string>(n, u));
                    if (Regex.IsMatch(n, "^" + Regex.Escape(prefix) + @"-[\d.]+-Setup\.exe$", RegexOptions.IgnoreCase)) r.SetupUrl = u;
                    else if (Regex.IsMatch(n, "^" + Regex.Escape(prefix) + @"-[\d.]+-Portable\.zip$", RegexOptions.IgnoreCase)) r.PortableUrl = u;
                }
                r.Notes = "";
                r.Error = r.Ver == null ? "릴리스 태그에서 버전을 읽지 못했습니다: " + r.Tag : null;
            }
            catch (Exception ex) { r.Error = apiError + " (" + ex.GetBaseException().Message + ")"; }
            return r;
        }

        /// <summary>파일 받기 (진행률 0~1). 이미 같은 크기로 받아 둔 파일이 있으면 그대로</summary>
        public static async Task<string> DownloadAsync(string url, string path, long size, IProgress<double> progress, CancellationToken ct = default(CancellationToken))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (size > 0 && File.Exists(path) && new FileInfo(path).Length == size) { progress?.Report(1); return path; }
            string part = path + ".part";
            using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? size, done = 0;
                using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
                {
                    var buf = new byte[1 << 16]; int n; long lastTick = 0;
                    while ((n = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        await dst.WriteAsync(buf, 0, n, ct).ConfigureAwait(false); done += n;
                        if (total > 0 && Environment.TickCount - lastTick > 100) { lastTick = Environment.TickCount; progress?.Report(done / (double)total); }
                    }
                }
                if (total > 0 && done != total) throw new IOException("받은 크기가 맞지 않습니다 (" + done + " / " + total + ")");
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(part, path);
            progress?.Report(1);
            return path;
        }

        public static string TempDir => Path.Combine(Path.GetTempPath(), "NAMU.LABS", "update");

        /// <summary>모든 사용자용(Program Files)으로 설치돼 있나</summary>
        public static bool InstalledForAll => Kit.ExePath.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase)
            || Kit.ExePath.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), StringComparison.OrdinalIgnoreCase);

        // ── 자동 업데이트 상태 (KitForm 이 씀) ──
        public static ReleaseInfo Pending;          // 받아 둔 새 버전
        public static string PendingFile;           // 받아 둔 설치 파일 (또는 포터블 zip)
        public static event Action StateChanged;
        public static string LastError;
        static int _busy;

        public static bool AutoCheck => Kit.GetBool("update.auto", true);
        public static bool AutoInstall => Kit.GetBool("update.install", true);

        /// <summary>하루(20시간)에 한 번 · 또는 force 면 지금 확인하고, 새 버전이면 미리 받아 둔다</summary>
        public static async Task CheckAsync(bool force)
        {
            if (!Kit.Meta.SelfUpdate) return;
            if (!force && (!AutoCheck || (DateTime.UtcNow - new DateTime((long)Kit.GetNum("update.last", 0), DateTimeKind.Utc)).TotalHours < 20)) return;
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                var r = await LatestAsync(Kit.Meta.Repo, Kit.Meta.AssetPrefix ?? Kit.Meta.Name).ConfigureAwait(false);
                Kit.Set("update.last", (double)DateTime.UtcNow.Ticks);
                LastError = r.Error;
                if (r.Error != null || r.Ver == null || r.Ver <= Current) { if (r.Error == null) Pending = null; StateChanged?.Invoke(); return; }
                string url = Kit.Portable ? r.PortableUrl : r.SetupUrl; long size = Kit.Portable ? r.PortableSize : r.SetupSize;
                if (url == null) { LastError = "이 릴리스에 설치 파일이 없습니다"; StateChanged?.Invoke(); return; }
                string name = Path.GetFileName(new Uri(url).LocalPath);
                PendingFile = await DownloadAsync(url, Path.Combine(TempDir, name), size, null).ConfigureAwait(false);
                Pending = r;
                Kit.Log("새 버전 받아 둠: " + r.VerText);
                StateChanged?.Invoke();
            }
            catch (Exception ex) { LastError = ex.GetBaseException().Message; Kit.Log("업데이트 확인 실패: " + ex.Message); StateChanged?.Invoke(); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        /// <summary>받아 둔 새 버전 설치를 시작 (이 프로세스는 곧 끝낼 것). relaunch = 설치 후 다시 열기</summary>
        public static bool ApplyPending(bool relaunch)
        {
            if (Pending == null || PendingFile == null || !File.Exists(PendingFile)) return false;
            try
            {
                if (PendingFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    string dir = Path.Combine(TempDir, Kit.Meta.Name + "-" + Pending.VerText);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    ZipFile.ExtractToDirectory(PendingFile, dir);
                    string exe = Directory.GetFiles(dir, Path.GetFileName(Kit.ExePath), SearchOption.AllDirectories).FirstOrDefault();
                    if (exe == null) return false;
                    Process.Start(new ProcessStartInfo(exe, "--apply-update " + Process.GetCurrentProcess().Id + " " + Kit.Quote(Kit.ExeDir) + (relaunch ? " --relaunch" : "")) { UseShellExecute = false });
                }
                else
                {
                    string a = "/S" + (InstalledForAll ? " /allusers" : " /me") + (relaunch ? " /run" : "");
                    Process.Start(new ProcessStartInfo(PendingFile, a) { UseShellExecute = true });
                }
                Kit.Log("업데이트 설치 시작: " + Pending.VerText);
                return true;
            }
            catch (Exception ex) { Kit.Log("업데이트 설치 실패: " + ex.Message); LastError = ex.Message; return false; }
        }

        /// <summary>포터블 업데이트 (--apply-update pid dir [--relaunch]): 옛 프로세스가 끝나길 기다렸다가 내 폴더 파일들을 dir 로 복사</summary>
        public static bool HandleApplyUpdate(string[] args)
        {
            if (args.Length < 3 || args[0] != "--apply-update") return false;
            try { if (int.TryParse(args[1], out int pid)) Process.GetProcessById(pid).WaitForExit(30000); } catch { }
            string target = args[2], src = Kit.ExeDir;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                    {
                        string rel = f.Substring(src.Length).TrimStart('\\'), dst = Path.Combine(target, rel);
                        if (rel.StartsWith("data\\", StringComparison.OrdinalIgnoreCase)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(f, dst, true);
                    }
                    break;
                }
                catch (IOException) { Thread.Sleep(500); }
            }
            if (args.Contains("--relaunch")) Kit.Open(Path.Combine(target, Path.GetFileName(Kit.ExePath)));
            return true;
        }
    }
}
