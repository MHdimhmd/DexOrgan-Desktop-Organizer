using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DexOrgan
{
    /// <summary>Changes only the displayed icon of a .lnk or .url shortcut; executable files are never modified.</summary>
    internal static class ShortcutIcon
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);

        public static bool Supports(string path)
        {
            return path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".url", StringComparison.OrdinalIgnoreCase);
        }

        public static string Read(string path)
        {
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string icon; int index;
                ShellLink.GetIcon(path, out icon, out index);
                return string.IsNullOrEmpty(icon) ? "" : icon + "," + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                string icon = ""; string index = "0";
                foreach (string line in File.ReadAllLines(path, Encoding.Default))
                {
                    if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) icon = line.Substring(9).Trim();
                    else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) index = line.Substring(10).Trim();
                }
                return icon.Length == 0 ? "" : icon + "," + index;
            }
            return "";
        }

        public static void Apply(string path, string iconPath)
        {
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                ShellLink.SetIcon(path, iconPath, 0);
            else if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                List<string> lines = File.ReadAllLines(path, Encoding.Default).ToList();
                lines.RemoveAll(line => line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase));
                int section = lines.FindIndex(line => line.Trim().Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase));
                if (section < 0) { lines.Insert(0, "[InternetShortcut]"); section = 0; }
                lines.Insert(section + 1, "IconFile=" + iconPath);
                lines.Insert(section + 2, "IconIndex=0");
                File.WriteAllLines(path, lines.ToArray(), Encoding.Default);
            }
            else throw new InvalidOperationException("Only .lnk and .url shortcuts can receive a custom Windows icon.");

            SHChangeNotify(0x00002000, 0x0005, path, IntPtr.Zero);
        }

        public static void Restore(string path, string original)
        {
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string icon = ""; int index = 0;
                if (!string.IsNullOrEmpty(original))
                {
                    int comma = original.LastIndexOf(',');
                    if (comma >= 0)
                    {
                        icon = original.Substring(0, comma);
                        int.TryParse(original.Substring(comma + 1), out index);
                    }
                    else icon = original;
                }
                ShellLink.SetIcon(path, icon, index);
            }
            else if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                List<string> lines = File.ReadAllLines(path, Encoding.Default).ToList();
                lines.RemoveAll(line => line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(original))
                {
                    int comma = original.LastIndexOf(',');
                    string icon = comma >= 0 ? original.Substring(0, comma) : original;
                    string index = comma >= 0 ? original.Substring(comma + 1) : "0";
                    int section = lines.FindIndex(line => line.Trim().Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase));
                    if (section < 0) { lines.Insert(0, "[InternetShortcut]"); section = 0; }
                    lines.Insert(section + 1, "IconFile=" + icon);
                    lines.Insert(section + 2, "IconIndex=" + index);
                }
                File.WriteAllLines(path, lines.ToArray(), Encoding.Default);
            }
            SHChangeNotify(0x00002000, 0x0005, path, IntPtr.Zero);
        }
    }
}
