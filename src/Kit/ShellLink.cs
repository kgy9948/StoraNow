// 바로 가기(.lnk) 만들기 · 읽기 (IShellLink COM, dynamic 없이)
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NowKit
{
    public static class ShellLink
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr pfd, int flags);
            void GetIDList(out IntPtr ppidl); void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short h); void SetHotkey(short h);
            void GetShowCmd(out int c); void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, out int i);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, int r);
            void Resolve(IntPtr hwnd, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        interface IPersistFile
        {
            void GetClassID(out Guid c); [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string f, int mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string f, bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string f);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string f);
        }

        public static void Create(string lnk, string target, string args = "", string desc = "", string icon = null)
        {
            var l = (IShellLinkW)new CShellLink();
            try
            {
                l.SetPath(target); l.SetArguments(args ?? ""); l.SetDescription(desc ?? "");
                l.SetWorkingDirectory(Path.GetDirectoryName(target)); l.SetIconLocation(icon ?? target, 0);
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                ((IPersistFile)l).Save(lnk, true);
            }
            finally { Marshal.FinalReleaseComObject(l); }
        }

        public static string Target(string lnk)
        {
            var l = (IShellLinkW)new CShellLink();
            try { ((IPersistFile)l).Load(lnk, 0); var sb = new StringBuilder(1024); l.GetPath(sb, sb.Capacity, IntPtr.Zero, 0); return sb.ToString(); }
            catch { return null; }
            finally { Marshal.FinalReleaseComObject(l); }
        }
    }
}
