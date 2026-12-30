using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DexOrgan
{
    internal static class KnownFolders
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint flags, IntPtr token, out IntPtr path);

        /// <summary>The real Desktop, including OneDrive redirection.</summary>
        public static string Desktop()
        {
            Guid id = new Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
            IntPtr raw;
            int hr = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out raw);
            try
            {
                if (hr < 0 || raw == IntPtr.Zero)
                    throw new IOException("Windows did not return the Desktop folder (0x" + hr.ToString("x8") + ").");
                return Marshal.PtrToStringUni(raw);
            }
            finally
            {
                if (raw != IntPtr.Zero) Marshal.FreeCoTaskMem(raw);
            }
        }
    }
}
