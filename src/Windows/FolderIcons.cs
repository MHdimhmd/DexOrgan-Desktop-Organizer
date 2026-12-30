using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace DexOrgan
{
    /// <summary>Gives a folder its own Explorer icon through desktop.ini. A desktop.ini made by someone else is never touched.</summary>
    internal static class FolderIcons
    {
        private const string Marker = "; DexOrgan";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int eventId, uint flags, string item, IntPtr item2);

        /// <summary>True when the wallpaper (or the plain desktop colour) is light. Only reads.</summary>
        public static bool WallpaperIsLight()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    string path = k == null ? "" : Convert.ToString(k.GetValue("WallPaper", ""));
                    if (path.Length > 0 && File.Exists(path))
                    {
                        using (MemoryStream s = new MemoryStream(File.ReadAllBytes(path)))
                        using (Image image = Image.FromStream(s))
                        using (Bitmap small = new Bitmap(image, 32, 32))
                        {
                            double sum = 0;
                            for (int y = 0; y < 32; y++)
                                for (int x = 0; x < 32; x++)
                                {
                                    Color c = small.GetPixel(x, y);
                                    sum += Luminance(c.R, c.G, c.B);
                                }
                            return sum / 1024 > 140;
                        }
                    }
                }
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"))
                {
                    string[] f = Convert.ToString(k == null ? "" : k.GetValue("Background", "")).Split(' ');
                    if (f.Length == 3) return Luminance(int.Parse(f[0]), int.Parse(f[1]), int.Parse(f[2])) > 140;
                }
            }
            catch (Exception) { }   // unreadable wallpaper: assume a dark one
            return false;
        }

        private static double Luminance(int r, int g, int b)
        {
            return 0.299 * r + 0.587 * g + 0.114 * b;
        }

        private static bool IsOurs(string ini)
        {
            return File.ReadAllText(ini).IndexOf(Marker, StringComparison.Ordinal) >= 0;
        }

        public static bool Apply(string folder, string icoPath)
        {
            string ini = Path.Combine(folder, "desktop.ini");
            if (File.Exists(ini))
            {
                if (!IsOurs(ini)) return false;
                File.SetAttributes(ini, FileAttributes.Normal);
            }
            File.WriteAllText(ini, Marker + "\r\n[.ShellClassInfo]\r\nIconResource=" + icoPath + ",0\r\n", Encoding.Unicode);
            File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            // Explorer reads desktop.ini only in folders marked read-only; files inside stay writable.
            File.SetAttributes(folder, File.GetAttributes(folder) | FileAttributes.ReadOnly);
            SHChangeNotify(0x1000, 5, folder, IntPtr.Zero);
            return true;
        }

        public static void Remove(string folder)
        {
            string ini = Path.Combine(folder, "desktop.ini");
            if (!File.Exists(ini) || !IsOurs(ini)) return;
            File.SetAttributes(ini, FileAttributes.Normal);
            File.Delete(ini);
            File.SetAttributes(folder, File.GetAttributes(folder) & ~FileAttributes.ReadOnly);
            SHChangeNotify(0x1000, 5, folder, IntPtr.Zero);
        }

        /// <summary>Writes an .ico with PNG images. draw paints in a 32 x 32 coordinate space.</summary>
        public static void WriteIco(string path, Action<Graphics> draw)
        {
            int[] sizes = new int[] { 256, 48, 32, 16 };
            List<byte[]> images = new List<byte[]>();
            foreach (int size in sizes)
            {
                using (Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        g.ScaleTransform(size / 32f, size / 32f);
                        draw(g);
                    }
                    using (MemoryStream s = new MemoryStream())
                    {
                        bitmap.Save(s, ImageFormat.Png);
                        images.Add(s.ToArray());
                    }
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (BinaryWriter w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte side = (byte)(sizes[i] == 256 ? 0 : sizes[i]);
                    w.Write(side);
                    w.Write(side);
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(images[i].Length);
                    w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] image in images) w.Write(image);
            }
        }
    }
}
