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
        public static void Run(string[] args, Func<KitForm> make, Action<KitForm, string> beforeShot = null)
        {
            string dir = args[1];
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string[] only = args.Length > 2 ? args[2].Split(',') : null;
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
                        using (var bmp = new Bitmap(f.Width, f.Height))
                        {
                            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(f.Location, Point.Empty, f.Size);
                            bmp.Save(Path.Combine(dir, Kit.Meta.Name + "-" + k + "-" + th + ".png"), ImageFormat.Png);
                        }
                    }
                    f.MarkRebuilding(); f.Close(); f.Dispose(); Pump(200);
                }
            }
            finally { Kit.Set("theme", keepTheme); }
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
