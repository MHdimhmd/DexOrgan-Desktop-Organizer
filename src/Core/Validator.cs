using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DexOrgan
{
    internal static class Validator
    {
        /// <summary>The classic Windows path limit; longer targets are refused and the file stays.</summary>
        public const int MaxPath = 259;

        private static readonly Regex Reserved = new Regex(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\..*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex Extension = new Regex(@"^\.[a-z0-9_+\-]{1,20}(?:\.[a-z0-9_+\-]{1,20}){0,2}$");

        public static bool IsValidName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 60 || name != name.Trim() || name.EndsWith(".")) return false;
            if (name.IndexOfAny(new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
            if (name.Any(ch => ch < 32)) return false;
            return !Reserved.IsMatch(name);
        }

        public static bool IsValidExtension(string extension)
        {
            return Extension.IsMatch(extension);
        }

        /// <summary>True for symbolic links and junctions (not for ordinary OneDrive folders).</summary>
        public static bool IsLink(string path)
        {
            Native.WIN32_FIND_DATA data;
            IntPtr handle = Native.FindFirstFileW(path, out data);
            if (handle == new IntPtr(-1)) return true; // unknown = unsafe
            Native.FindClose(handle);
            bool reparse = (data.FileAttributes & (uint)FileAttributes.ReparsePoint) != 0;
            return reparse && (data.Reserved0 & 0x20000000u) != 0;
        }

        public static bool IsLocked(string path)
        {
            if (Directory.Exists(path)) return false;   // a busy folder makes the move itself fail
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
                return false;
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        /// <summary>True when the file looks like the one that was being moved (2 s time tolerance).</summary>
        public static bool SameFile(string path, long size, long mtimeTicks)
        {
            if (Directory.Exists(path)) return size == 0;
            FileInfo info = new FileInfo(path);
            return info.Exists && info.Length == size && Math.Abs(info.LastWriteTimeUtc.Ticks - mtimeTicks) <= TimeSpan.TicksPerSecond * 2;
        }
    }
}
