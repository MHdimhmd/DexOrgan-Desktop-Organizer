using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DexOrgan
{
    /// <summary>
    /// Legacy icon skin support. Current DexOrgan builds only restore icons made monochrome by older builds.
    /// The original icon setting is saved next to the generated .ico, so it can be restored after a shortcut moved.
    /// </summary>
    internal static class IconSkin
    {
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(Native.SIZE size, int flags, out IntPtr bitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
            public int Color0, Color1, Color2, Color3;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int eventId, uint flags, string item, IntPtr item2);

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFO info, uint usage);

        private const int Side = 256;

        /// <summary>The large icon Explorer shows for a file, or null.</summary>
        private static Bitmap Large(string path)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory factory;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory) != 0) return null;
            IntPtr handle = IntPtr.Zero;
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            try
            {
                Native.SIZE size = new Native.SIZE();
                size.CX = Side;
                size.CY = Side;
                if (factory.GetImage(size, 0x4, out handle) != 0) return null;   // icon only
                BITMAPINFO info = new BITMAPINFO();
                info.Size = 40;
                info.Width = Side;
                info.Height = -Side;   // top-down
                info.Planes = 1;
                info.BitCount = 32;
                byte[] bits = new byte[Side * Side * 4];
                if (GetDIBits(dc, handle, 0, Side, bits, ref info, 0) == 0) return null;
                Bitmap result = new Bitmap(Side, Side, PixelFormat.Format32bppPArgb);
                BitmapData data = result.LockBits(new Rectangle(0, 0, Side, Side), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(bits, 0, data.Scan0, bits.Length);
                result.UnlockBits(data);
                return result;
            }
            finally
            {
                if (handle != IntPtr.Zero) Native.DeleteObject(handle);
                Native.ReleaseDC(IntPtr.Zero, dc);
                Marshal.ReleaseComObject(factory);
            }
        }

        /// <summary>One-tone version that keeps the shapes: near white, or near black. visible receives the used area.</summary>
        private static Bitmap OneTone(Bitmap source, bool black, out Rectangle visible)
        {
            byte[] bits = new byte[Side * Side * 4];
            Rectangle all = new Rectangle(0, 0, Side, Side);
            BitmapData read = source.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(read.Scan0, bits, 0, bits.Length);
            source.UnlockBits(read);

            int low = 255, high = 0, left = Side, top = Side, right = 0, bottom = 0;
            for (int i = 0; i < bits.Length; i += 4)
            {
                if (bits[i + 3] < 24) continue;
                int light = (bits[i + 2] * 299 + bits[i + 1] * 587 + bits[i] * 114) / 1000;
                low = Math.Min(low, light);
                high = Math.Max(high, light);
                int x = (i / 4) % Side, y = (i / 4) / Side;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
            visible = right < left ? all : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            for (int i = 0; i < bits.Length; i += 4)
            {
                int light = (bits[i + 2] * 299 + bits[i + 1] * 587 + bits[i] * 114) / 1000;
                double t = high - low < 24 ? 1.0 : Math.Max(0, Math.Min(1.0, (light - low) / (double)(high - low)));
                byte tone = (byte)(black ? t * 130 : 130 + t * 125);
                bits[i] = tone;
                bits[i + 1] = tone;
                bits[i + 2] = tone;
            }
            Bitmap result = new Bitmap(Side, Side, PixelFormat.Format32bppArgb);
            BitmapData write = result.LockBits(all, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(bits, 0, write.Scan0, bits.Length);
            result.UnlockBits(write);
            return result;
        }

        private static void ReadIcon(string shortcut, out string path, out int index)
        {
            if (shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { ShellLink.GetIcon(shortcut, out path, out index); return; }
            path = "";
            index = 0;
            foreach (string line in File.ReadAllLines(shortcut, Encoding.Default))
            {
                if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) path = line.Substring(9);
                else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) int.TryParse(line.Substring(10), out index);
            }
        }

        private static void WriteIcon(string shortcut, string path, int index)
        {
            DateTime changed = File.GetLastWriteTimeUtc(shortcut);
            if (shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) ShellLink.SetIcon(shortcut, path, index);
            else
            {
                List<string> lines = new List<string>();
                foreach (string line in File.ReadAllLines(shortcut, Encoding.Default))
                {
                    if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase) || line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) continue;
                    lines.Add(line);
                    if (path.Length > 0 && line.Trim().Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase))
                    {
                        lines.Add("IconFile=" + path);
                        lines.Add("IconIndex=" + index.ToString(CultureInfo.InvariantCulture));
                    }
                }
                File.WriteAllLines(shortcut, lines.ToArray(), Encoding.Default);
            }
            File.SetLastWriteTimeUtc(shortcut, changed);
            SHChangeNotify(0x2000, 5, shortcut, IntPtr.Zero);
        }

        private static bool IsOurs(string icon)
        {
            return icon.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) && File.Exists(icon + ".txt")
                && Path.GetFileName(Path.GetDirectoryName(icon)) == "skins";
        }

        public static bool IsSkinned(string shortcut)
        {
            try
            {
                string path;
                int index;
                ReadIcon(shortcut, out path, out index);
                return IsOurs(path);
            }
            catch (Exception) { return false; }
        }

        public static bool Apply(string shortcut, string store, bool black)
        {
            Restore(shortcut);   // always start from the original icon
            string oldPath;
            int oldIndex;
            ReadIcon(shortcut, out oldPath, out oldIndex);
            using (Bitmap large = Large(shortcut))
            {
                if (large == null) return false;
                Rectangle used;
                using (Bitmap tone = OneTone(large, black, out used))
                {
                    Directory.CreateDirectory(store);
                    string ico = Path.Combine(store, Guid.NewGuid().ToString("N") + ".ico");
                    FolderIcons.WriteIco(ico, delegate(Graphics g)
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        float scale = 26f / Math.Max(used.Width, used.Height);
                        float w = used.Width * scale, h = used.Height * scale;
                        g.DrawImage(tone, new RectangleF((32 - w) / 2, (32 - h) / 2, w, h), used, GraphicsUnit.Pixel);
                    });
                    File.WriteAllText(ico + ".txt", oldPath + "\t" + oldIndex.ToString(CultureInfo.InvariantCulture), Encoding.UTF8);
                    WriteIcon(shortcut, ico, 0);
                    return true;
                }
            }
        }

        public static void Restore(string shortcut)
        {
            string path;
            int index;
            ReadIcon(shortcut, out path, out index);
            if (!IsOurs(path)) return;
            string metadata = path + ".txt";
            string[] f = File.ReadAllText(metadata, Encoding.UTF8).Split('\t');
            WriteIcon(shortcut, f[0], f.Length > 1 ? int.Parse(f[1], CultureInfo.InvariantCulture) : 0);
            // Every shortcut gets its own generated icon, so the obsolete monochrome files can be removed.
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(metadata)) File.Delete(metadata);
        }
    }
}
