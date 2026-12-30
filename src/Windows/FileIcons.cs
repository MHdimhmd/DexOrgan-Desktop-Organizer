using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DexOrgan
{
    internal static class FileIcons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr Icon;
            public int Index;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string TypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, int size, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        /// <summary>The 32 px icon Explorer shows for a file, or null.</summary>
        public static Bitmap Load(string path)
        {
            SHFILEINFO info = new SHFILEINFO();
            SHGetFileInfo(path, 0, ref info, Marshal.SizeOf(typeof(SHFILEINFO)), 0x100); // SHGFI_ICON, large
            if (info.Icon == IntPtr.Zero) return null;
            try
            {
                using (Icon icon = Icon.FromHandle(info.Icon)) return icon.ToBitmap();
            }
            catch (ArgumentException) { return null; }
            finally { DestroyIcon(info.Icon); }
        }
    }
}
