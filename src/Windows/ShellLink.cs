using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace DexOrgan
{
    /// <summary>Reads .lnk files through the Windows Shell Link API. Nothing is ever executed or resolved.</summary>
    internal static class ShellLink
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class LinkObject { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, int flags);
            void GetIDList(out IntPtr idList);
            void SetIDList(IntPtr idList);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
            void Resolve(IntPtr window, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        public static void Read(string lnk, out string target, out string arguments, out string workingDir, out string iconLocation)
        {
            object com = new LinkObject();
            try
            {
                ((IPersistFile)com).Load(lnk, 0);
                IShellLinkW link = (IShellLinkW)com;
                StringBuilder b = new StringBuilder(1024);
                link.GetPath(b, b.Capacity, IntPtr.Zero, 4); // raw path
                target = Environment.ExpandEnvironmentVariables(b.ToString());
                b = new StringBuilder(2048);
                link.GetArguments(b, b.Capacity);
                arguments = b.ToString();
                b = new StringBuilder(1024);
                link.GetWorkingDirectory(b, b.Capacity);
                workingDir = Environment.ExpandEnvironmentVariables(b.ToString());
                b = new StringBuilder(1024);
                int index;
                link.GetIconLocation(b, b.Capacity, out index);
                iconLocation = b.Length == 0 ? "" : b + "," + index;
            }
            finally
            {
                Marshal.ReleaseComObject(com);
            }
        }

        public static void GetIcon(string lnk, out string path, out int index)
        {
            object com = new LinkObject();
            try
            {
                ((IPersistFile)com).Load(lnk, 0);
                StringBuilder b = new StringBuilder(1024);
                ((IShellLinkW)com).GetIconLocation(b, b.Capacity, out index);
                path = b.ToString();
            }
            finally
            {
                Marshal.ReleaseComObject(com);
            }
        }

        /// <summary>Changes only the icon; target, arguments and working folder stay.</summary>
        public static void SetIcon(string lnk, string path, int index)
        {
            object com = new LinkObject();
            try
            {
                ((IPersistFile)com).Load(lnk, 2);   // read and write
                ((IShellLinkW)com).SetIconLocation(path, index);
                ((IPersistFile)com).Save(lnk, true);
            }
            finally
            {
                Marshal.ReleaseComObject(com);
            }
        }

        /// <summary>Writes a new .lnk (used by the tests).</summary>
        public static void Write(string lnk, string target, string arguments)
        {
            object com = new LinkObject();
            try
            {
                IShellLinkW link = (IShellLinkW)com;
                link.SetPath(target);
                link.SetArguments(arguments);
                ((IPersistFile)com).Save(lnk, true);
            }
            finally
            {
                Marshal.ReleaseComObject(com);
            }
        }
    }
}
