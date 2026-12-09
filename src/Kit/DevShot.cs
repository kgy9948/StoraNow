// (개발 · 검수용) 모든 페이지를 라이트 · 다크로 띄워 화면을 PNG 로 저장:  앱.exe --shot <폴더> [페이지,페이지…]
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NowKit.UI;

namespace NowKit
{
    public static class DevShot
    {
        /// <summary>찍는 중 (권한 안내 같은 환경 알림 숨김)</summary>
        public static bool On;

        public static void Run(string[] args, Func<KitForm> make, Action<KitForm, string> beforeShot = null)
        {
            On = true;
            string dir = args[1];
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string[] only = args.Length > 2 && !args[2].StartsWith("--") ? args[2].Split(',') : null;   // --en 만 줘도 모든 페이지
            string keepTheme = Kit.Get("theme", "auto");
            I18n.Init(args.Contains("--en") ? "en" : "ko");
            try
            {
                foreach (var th in new[] { "light", "dark" })
                {
                    Kit.Set("theme", th); Kit.ApplyTheme();
                    var f = make();
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(40, 40); f.TopMost = true;
                    f.Show(); Pump(600);
                    var keys = f.NavKeys().Where(k => only == null || only.Contains(k)).ToList();
                    foreach (var k in keys)
                    {
                        f.ShowPage(k); Pump(500);
                        beforeShot?.Invoke(f, k); Pump(300);
                        if (args.Contains("--dump")) File.WriteAllText(Path.Combine(dir, Kit.Meta.Name + "-" + k + "-" + th + ".txt"), Dump(f, 0));
                        Shot(f, Path.Combine(dir, Kit.Meta.Name + "-" + k + "-" + th + ".png"));
                        if (!args.Contains("--dlg")) continue;
                        foreach (var d in f.DevDialogs(k))
                        {
                            // 대화 상자는 모달이라 타이머가 그 안에서 찍고 닫음
                            var path = Path.Combine(dir, Kit.Meta.Name + "-" + k + "-" + d.Key + "-" + th + ".png");
                            var tm = new System.Windows.Forms.Timer { Interval = 900 };
                            tm.Tick += (s, e) =>
                            {
                                tm.Stop();
                                var dlg = Application.OpenForms.Cast<Form>().LastOrDefault(x => x != f && x.Visible);
                                if (dlg == null) return;
                                Shot(dlg, path);
                                dlg.DialogResult = DialogResult.Cancel; dlg.Close();
                            };
                            tm.Start();
                            try { d.Value(); } catch (Exception ex) { File.WriteAllText(path + ".err.txt", ex.ToString()); }
                            tm.Dispose(); Pump(200);
                        }
                    }
                    f.MarkRebuilding(); f.Close(); f.Dispose(); Pump(200);
                }
            }
            finally { Kit.Set("theme", keepTheme); }
        }
        static void Shot(Form f, string path)
        {
            var r = Frame(f);
            using (var bmp = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(path, ImageFormat.Png);
            }
        }
        // Windows 10 · 11 의 보이지 않는 크기 조절 테두리(그림자 영역)를 빼고 실제 창 테두리만
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
        struct RECT { public int L, T, R, B; }
        static Rectangle Frame(Form f)
        {
            try { if (DwmGetWindowAttribute(f.Handle, 9, out var r, 16) == 0 && r.R > r.L) return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); } catch { }
            return f.Bounds;
        }
        static string Dump(Control c, int d)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(new string(' ', d * 2)).Append(c.GetType().Name).Append(' ').Append(c.Bounds).Append(c.Visible ? "" : " HIDDEN").Append(' ').Append((c.Text ?? "").Replace((char)10, (char)32)).AppendLine();
            if (d < 9) foreach (Control x in c.Controls) sb.Append(Dump(x, d + 1));
            return sb.ToString();
        }
        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }
    }
}
