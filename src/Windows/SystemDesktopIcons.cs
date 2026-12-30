using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace DexOrgan
{
    /// <summary>
    /// Creates the Windows 7/8-inspired Aero Glass and Minimal system icon family.
    /// Overrides are per-user only. Both registry locations used by Explorer are
    /// backed up so disabling the feature can restore the user's previous values.
    /// </summary>
    internal static class SystemDesktopIcons
    {
        private const string ThisPcClsid = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        private const string RecycleBinClsid = "{645FF040-5081-101B-9F08-00AA002F954E}";
        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const int SHCNE_UPDATEIMAGE = 0x00008000;
        private const uint SHCNF_IDLIST = 0;
        private const uint SHCNF_DWORD = 0x0003;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        private static string BackupFile(string dataDir)
        {
            return Path.Combine(dataDir, "system-icon-registry-backup.dat");
        }

        private static string ExplorerBackupFile(string dataDir)
        {
            return Path.Combine(dataDir, "system-icon-explorer-backup.dat");
        }

        private static string ThisPcClassesKey
        {
            get { return @"Software\Classes\CLSID\" + ThisPcClsid + @"\DefaultIcon"; }
        }

        private static string RecycleBinClassesKey
        {
            get { return @"Software\Classes\CLSID\" + RecycleBinClsid + @"\DefaultIcon"; }
        }

        // Explorer keeps per-user desktop-icon overrides here as well. This is
        // especially important for the Recycle Bin's automatic Empty/Full switch.
        private static string ThisPcExplorerKey
        {
            get { return @"Software\Microsoft\Windows\CurrentVersion\Explorer\CLSID\" + ThisPcClsid + @"\DefaultIcon"; }
        }

        private static string RecycleBinExplorerKey
        {
            get { return @"Software\Microsoft\Windows\CurrentVersion\Explorer\CLSID\" + RecycleBinClsid + @"\DefaultIcon"; }
        }

        private static string B64(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static string FromB64(string value)
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }

        private static void CaptureValue(StringBuilder output, string keyPath, string valueName)
        {
            bool exists = false;
            string kind = RegistryValueKind.String.ToString();
            string value = "";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath, false))
            {
                if (key != null)
                {
                    try
                    {
                        object raw = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (raw != null)
                        {
                            exists = true;
                            kind = key.GetValueKind(valueName).ToString();
                            if (raw is string[]) value = string.Join("\u0001", (string[])raw);
                            else if (raw is byte[]) value = Convert.ToBase64String((byte[])raw);
                            else value = Convert.ToString(raw);
                        }
                    }
                    catch (Exception) { }
                }
            }
            output.Append(B64(keyPath)).Append('\t').Append(B64(valueName)).Append('\t')
                .Append(exists ? "1" : "0").Append('\t').Append(kind).Append('\t').Append(B64(value)).Append('\n');
        }

        private static void WriteBackup(string path, string header, string[] keys)
        {
            if (File.Exists(path)) return;
            StringBuilder output = new StringBuilder(header + "\n");
            foreach (string key in keys)
            {
                CaptureValue(output, key, "");
                if (key.IndexOf(RecycleBinClsid, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    CaptureValue(output, key, "Empty");
                    CaptureValue(output, key, "Full");
                    CaptureValue(output, key, "standard");
                }
            }
            string temp = path + ".tmp";
            File.WriteAllText(temp, output.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        private static void SaveOriginalValues(string dataDir)
        {
            // Keep the v1 backup format so users upgrading from 1.5.2 can still
            // restore the exact values that the previous build captured.
            WriteBackup(BackupFile(dataDir), "DEXORGAN-SYSTEM-ICONS\t1",
                new string[] { ThisPcClassesKey, RecycleBinClassesKey });
            WriteBackup(ExplorerBackupFile(dataDir), "DEXORGAN-SYSTEM-ICONS-EXPLORER\t1",
                new string[] { ThisPcExplorerKey, RecycleBinExplorerKey });
        }

        private static object DecodeValue(string value, RegistryValueKind kind)
        {
            if (kind == RegistryValueKind.DWord) return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.QWord) return long.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.Binary) return Convert.FromBase64String(value);
            if (kind == RegistryValueKind.MultiString) return value.Length == 0 ? new string[0] : value.Split('\u0001');
            return value;
        }

        private static void RestoreValue(string keyPath, string valueName, bool exists, string kindName, string value)
        {
            RegistryKey opened = Registry.CurrentUser.OpenSubKey(keyPath, true);
            if (opened == null && exists) opened = Registry.CurrentUser.CreateSubKey(keyPath);
            if (opened == null) return; // The key and value did not exist before DexOrgan.
            using (RegistryKey key = opened)
            {
                if (!exists)
                {
                    key.DeleteValue(valueName, false);
                    return;
                }
                RegistryValueKind kind;
                if (!Enum.TryParse<RegistryValueKind>(kindName, out kind)) kind = RegistryValueKind.String;
                key.SetValue(valueName, DecodeValue(value, kind), kind);
            }
        }

        private static bool SetIcon(string keyPath, string valueName, string iconPath)
        {
            // The Shell expects the icon location as path,index. Keeping the path
            // unquoted is also required for reliable Recycle Bin Empty/Full updates.
            string desired = Path.GetFullPath(iconPath) + ",0";
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                if (key == null) throw new IOException("Could not open the per-user Explorer icon registry key.");
                object current = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (current is string && string.Equals((string)current, desired, StringComparison.OrdinalIgnoreCase)) return false;
                key.SetValue(valueName, desired, RegistryValueKind.String);
                object verified = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (!(verified is string) || !string.Equals((string)verified, desired, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Windows did not retain the custom icon location for " + keyPath + ".");
                return true;
            }
        }

        public static void Apply(string dataDir, string theme)
        {
            Apply(dataDir, theme, FolderIcons.WallpaperIsLight());
        }

        public static void Apply(string dataDir, string theme, bool lightWallpaper)
        {
            Directory.CreateDirectory(dataDir);
            SaveOriginalValues(dataDir);
            string style = theme == Config.Minimal ? Config.Minimal : Config.Glass;
            string iconDir = Path.Combine(dataDir, "systemicons");
            Directory.CreateDirectory(iconDir);

            // New filenames force Explorer to discard any icon cached by older builds.
            string contrast = style == Config.Minimal ? (lightWallpaper ? "black" : "white") : "aero";
            string pc = Path.Combine(iconDir, "thispc-" + style.ToLowerInvariant() + "-" + contrast + "-aero154.ico");
            string empty = Path.Combine(iconDir, "recycle-" + style.ToLowerInvariant() + "-" + contrast + "-empty-aero154.ico");
            string full = Path.Combine(iconDir, "recycle-" + style.ToLowerInvariant() + "-" + contrast + "-full-aero154.ico");
            if (!File.Exists(pc)) FolderIcons.WriteIco(pc, delegate(Graphics g) { DrawThisPc(g, style, lightWallpaper); });
            if (!File.Exists(empty)) FolderIcons.WriteIco(empty, delegate(Graphics g) { DrawRecycleBin(g, style, false, lightWallpaper); });
            if (!File.Exists(full)) FolderIcons.WriteIco(full, delegate(Graphics g) { DrawRecycleBin(g, style, true, lightWallpaper); });
            if (!File.Exists(pc) || !File.Exists(empty) || !File.Exists(full)
                || new FileInfo(pc).Length < 64 || new FileInfo(empty).Length < 64 || new FileInfo(full).Length < 64)
                throw new IOException("One or more This PC / Recycle Bin ICO files could not be created correctly.");

            SetIcon(ThisPcClassesKey, "", pc);
            SetIcon(ThisPcExplorerKey, "", pc);

            SetIcon(RecycleBinClassesKey, "", empty);
            SetIcon(RecycleBinClassesKey, "Empty", empty);
            SetIcon(RecycleBinClassesKey, "Full", full);
            SetIcon(RecycleBinExplorerKey, "", empty);
            SetIcon(RecycleBinExplorerKey, "Empty", empty);
            SetIcon(RecycleBinExplorerKey, "Full", full);

            // Always notify: Explorer may still be showing a cached shell icon even
            // when the registry strings already match the selected theme.
            NotifyExplorer();
        }

        private static void RestoreBackup(string path, string expectedHeader)
        {
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0 || lines[0] != expectedHeader)
                throw new InvalidDataException("The saved Windows icon backup is not valid; it was left untouched: " + Path.GetFileName(path));
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                string[] f = lines[i].Split('\t');
                if (f.Length != 5) throw new InvalidDataException("The saved Windows icon backup is incomplete: " + Path.GetFileName(path));
                RestoreValue(FromB64(f[0]), FromB64(f[1]), f[2] == "1", f[3], FromB64(f[4]));
            }
            File.Delete(path);
        }

        public static void Restore(string dataDir)
        {
            // Restore the Explorer-specific override first, then the merged Classes
            // override. Both backups are kept if any registry operation fails.
            RestoreBackup(ExplorerBackupFile(dataDir), "DEXORGAN-SYSTEM-ICONS-EXPLORER\t1");
            RestoreBackup(BackupFile(dataDir), "DEXORGAN-SYSTEM-ICONS\t1");
            NotifyExplorer();
        }

        private static void NotifyExplorer()
        {
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            // Invalidate the Shell image-list cache so the desktop does not keep
            // displaying the pre-DexOrgan This PC / Recycle Bin artwork.
            SHChangeNotify(SHCNE_UPDATEIMAGE, SHCNF_DWORD, new IntPtr(-1), IntPtr.Zero);
        }

        private static GraphicsPath RoundRect(float x, float y, float w, float h, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(x, y, d, d, 180f, 90f);
            p.AddArc(x + w - d, y, d, d, 270f, 90f);
            p.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            p.AddArc(x, y + h - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        private static void DrawAeroMonitor(Graphics g)
        {
            using (GraphicsPath shadow = RoundRect(2.5f, 3.5f, 27f, 20.5f, 3.2f))
            using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(90, 0, 14, 45)))
            {
                g.TranslateTransform(0f, 1f);
                g.FillPath(shadowBrush, shadow);
                g.TranslateTransform(0f, -1f);
            }
            using (GraphicsPath bezel = RoundRect(2.5f, 2.5f, 27f, 20.5f, 3f))
            using (LinearGradientBrush metal = new LinearGradientBrush(new RectangleF(2.5f, 2.5f, 27f, 20.5f),
                Color.FromArgb(250, 245, 253, 255), Color.FromArgb(235, 72, 113, 172), LinearGradientMode.Vertical))
            using (Pen outer = new Pen(Color.FromArgb(250, 238, 250, 255), 0.9f))
            using (GraphicsPath screen = RoundRect(4.5f, 4.5f, 23f, 16f, 1.7f))
            using (LinearGradientBrush display = new LinearGradientBrush(new RectangleF(4.5f, 4.5f, 23f, 16f),
                Color.FromArgb(255, 6, 25, 68), Color.FromArgb(255, 28, 118, 212), LinearGradientMode.ForwardDiagonal))
            using (Pen glassEdge = new Pen(Color.FromArgb(235, 184, 226, 255), 0.8f))
            using (Pen silver = new Pen(Color.FromArgb(245, 237, 249, 255), 1.15f))
            {
                g.FillPath(metal, bezel);
                g.DrawPath(outer, bezel);
                g.FillPath(display, screen);
                g.DrawPath(glassEdge, screen);
                GraphicsState state = g.Save();
                g.SetClip(screen);
                using (GraphicsPath reflection = new GraphicsPath())
                using (LinearGradientBrush shine = new LinearGradientBrush(new RectangleF(5f, 5f, 21f, 8f),
                    Color.FromArgb(145, 255, 255, 255), Color.FromArgb(0, 130, 205, 255), LinearGradientMode.Vertical))
                {
                    reflection.AddPolygon(new PointF[] { new PointF(5f, 5f), new PointF(18f, 5f), new PointF(11f, 17f), new PointF(5f, 17f) });
                    g.FillPath(shine, reflection);
                }
                using (Pen glint = new Pen(Color.FromArgb(175, 220, 244, 255), 0.65f))
                    g.DrawLine(glint, 7f, 6f, 24f, 6f);
                g.Restore(state);
                using (SolidBrush led = new SolidBrush(Color.FromArgb(255, 107, 233, 255)))
                    g.FillEllipse(led, 15.1f, 20.1f, 1.8f, 1.3f);
                g.DrawLine(silver, 16f, 23.2f, 16f, 27.2f);
                g.DrawLine(silver, 10f, 28.3f, 22f, 28.3f);
                using (Pen baseShadow = new Pen(Color.FromArgb(95, 0, 0, 0), 0.8f))
                    g.DrawLine(baseShadow, 9f, 29.5f, 23f, 29.5f);
            }
        }

        private static Color MonoInk(bool lightWallpaper)
        {
            return lightWallpaper ? Color.FromArgb(18, 18, 18) : Color.FromArgb(250, 250, 250);
        }

        private static Color MonoHalo(bool lightWallpaper)
        {
            return lightWallpaper ? Color.FromArgb(255, 255, 255) : Color.FromArgb(0, 0, 0);
        }

        private static void DrawMinimalMonitor(Graphics g, bool lightWallpaper)
        {
            // Quiet monochrome pictogram: one screen contour and a simple stand.
            // No fill, blue accent, gradients, bevels or glass reflections.
            using (GraphicsPath screen = RoundRect(3.5f, 4f, 25f, 17.5f, 1.2f))
            using (GraphicsPath stand = new GraphicsPath())
            using (Pen halo = new Pen(MonoHalo(lightWallpaper), 2.6f))
            using (Pen ink = new Pen(MonoInk(lightWallpaper), 1.3f))
            {
                halo.LineJoin = LineJoin.Round;
                ink.LineJoin = LineJoin.Round;
                stand.AddLine(16f, 21.7f, 16f, 27f);
                stand.AddLine(10.5f, 28f, 21.5f, 28f);
                g.DrawPath(halo, screen);
                g.DrawPath(ink, screen);
                g.DrawPath(halo, stand);
                g.DrawPath(ink, stand);
            }
        }

        private static void DrawThisPc(Graphics g, string theme, bool lightWallpaper)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (theme == Config.Glass) DrawAeroMonitor(g);
            else DrawMinimalMonitor(g, lightWallpaper);
        }

        private static void DrawPaper(Graphics g, float x, float y, float w, float h, float angle)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(x + w / 2f, y + h / 2f);
            g.RotateTransform(angle);
            using (GraphicsPath sheet = RoundRect(-w / 2f, -h / 2f, w, h, 1.0f))
            using (LinearGradientBrush fill = new LinearGradientBrush(new RectangleF(-w / 2f, -h / 2f, w, h),
                Color.FromArgb(250, 255, 255, 255), Color.FromArgb(220, 170, 203, 239), LinearGradientMode.Vertical))
            using (Pen edge = new Pen(Color.FromArgb(240, 255, 255, 255), 0.55f))
            using (Pen fold = new Pen(Color.FromArgb(185, 91, 136, 190), 0.45f))
            {
                g.FillPath(fill, sheet);
                g.DrawPath(edge, sheet);
                g.DrawLine(fold, -w / 2f + 2f, -h / 2f + 3f, w / 2f - 2f, -h / 2f + 3f);
                g.DrawLine(fold, -w / 2f + 2f, 0f, w / 2f - 3f, 0f);
            }
            g.Restore(state);
        }

        private static void DrawRecycleMark(Graphics g, bool glass, bool lightWallpaper)
        {
            Color color = glass ? Color.FromArgb(245, 247, 253, 255) : MonoInk(lightWallpaper);
            using (SolidBrush mark = new SolidBrush(color))
            using (Font font = new Font("Segoe UI Symbol", glass ? 9.5f : 8.7f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString("\u267b", font, mark, new RectangleF(9f, 14f, 14f, 10f), format);
            }
        }

        private static void DrawMonoPaper(Graphics g, float x, float y, float w, float h, float angle, bool lightWallpaper)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(x + w / 2f, y + h / 2f);
            g.RotateTransform(angle);
            using (GraphicsPath sheet = RoundRect(-w / 2f, -h / 2f, w, h, 0.6f))
            using (SolidBrush fill = new SolidBrush(MonoHalo(lightWallpaper)))
            using (Pen edge = new Pen(MonoInk(lightWallpaper), 0.65f))
            {
                g.FillPath(fill, sheet);
                g.DrawPath(edge, sheet);
                g.DrawLine(edge, -w / 2f + 1.5f, 0f, w / 2f - 1.5f, 0f);
            }
            g.Restore(state);
        }

        private static void DrawRecycleBin(Graphics g, string theme, bool full, bool lightWallpaper)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            bool glass = theme == Config.Glass;

            if (full)
            {
                if (glass)
                {
                    DrawPaper(g, 9f, 4f, 8f, 8f, -10f);
                    DrawPaper(g, 15f, 2.5f, 8f, 9f, 9f);
                    DrawPaper(g, 19f, 6f, 7f, 7f, 17f);
                }
                else
                {
                    DrawMonoPaper(g, 10f, 4.5f, 8f, 7.5f, -8f, lightWallpaper);
                    DrawMonoPaper(g, 17f, 4f, 7f, 7.5f, 10f, lightWallpaper);
                }
            }

            using (GraphicsPath body = new GraphicsPath())
            {
                body.AddPolygon(new PointF[] { new PointF(7.5f, 10f), new PointF(24.5f, 10f),
                    new PointF(22f, 28f), new PointF(10f, 28f) });
                if (glass)
                {
                    using (LinearGradientBrush inner = new LinearGradientBrush(new RectangleF(7f, 10f, 18f, 18f),
                        Color.FromArgb(85, 207, 240, 255), Color.FromArgb(120, 36, 111, 190), LinearGradientMode.Vertical))
                    using (Pen rim = new Pen(Color.FromArgb(245, 225, 247, 255), 1.1f))
                    using (Pen edge = new Pen(Color.FromArgb(185, 255, 255, 255), 0.65f))
                    {
                        g.FillPath(inner, body); g.DrawPath(rim, body);
                        GraphicsState state = g.Save(); g.SetClip(body);
                        using (LinearGradientBrush reflection = new LinearGradientBrush(new RectangleF(8f, 11f, 7f, 16f),
                            Color.FromArgb(115, 255, 255, 255), Color.FromArgb(0, 225, 246, 255), LinearGradientMode.Horizontal))
                            g.FillRectangle(reflection, 8f, 11f, 7f, 16f);
                        using (Pen vertical = new Pen(Color.FromArgb(115, 239, 250, 255), 0.7f))
                        { g.DrawLine(vertical, 10f, 13f, 11.5f, 25f); g.DrawLine(vertical, 22f, 13f, 20.5f, 25f); }
                        g.Restore(state);
                        g.DrawEllipse(edge, 7f, 8.7f, 18f, 3.7f);
                        using (Pen baseRim = new Pen(Color.FromArgb(220, 222, 245, 255), 0.75f))
                            g.DrawArc(baseRim, 10f, 25f, 12f, 5f, 5f, 170f);
                    }
                    using (LinearGradientBrush lid = new LinearGradientBrush(new RectangleF(5.5f, 6.2f, 21f, 4f),
                        Color.FromArgb(248, 255, 255, 255), Color.FromArgb(205, 89, 153, 214), LinearGradientMode.Vertical))
                    using (Pen lidEdge = new Pen(Color.FromArgb(250, 244, 252, 255), 1.0f))
                    using (GraphicsPath cover = RoundRect(6f, 7f, 20f, 2.3f, 1.0f))
                    using (Pen handle = new Pen(Color.FromArgb(245, 232, 246, 255), 1.3f))
                    {
                        g.FillPath(lid, cover); g.DrawPath(lidEdge, cover);
                        g.DrawLine(handle, 12.5f, 6f, 19.5f, 6f);
                        g.DrawLine(handle, 14f, 6f, 14f, 5f); g.DrawLine(handle, 18f, 6f, 18f, 5f);
                    }
                    DrawRecycleMark(g, true, lightWallpaper);
                }
                else
                {
                    // Minimal is a genuinely separate, monochrome line icon.
                    using (Pen halo = new Pen(MonoHalo(lightWallpaper), 3.0f))
                    using (Pen ink = new Pen(MonoInk(lightWallpaper), 1.35f))
                    using (Pen fine = new Pen(MonoInk(lightWallpaper), 0.85f))
                    {
                        halo.LineJoin = LineJoin.Round; ink.LineJoin = LineJoin.Round;
                        g.DrawPath(halo, body); g.DrawPath(ink, body);
                        g.DrawEllipse(halo, 7f, 8.5f, 18f, 3.6f); g.DrawEllipse(ink, 7f, 8.5f, 18f, 3.6f);
                        g.DrawLine(halo, 6f, 8.5f, 26f, 8.5f); g.DrawLine(ink, 6f, 8.5f, 26f, 8.5f);
                        g.DrawLine(halo, 12f, 6.1f, 20f, 6.1f); g.DrawLine(ink, 12f, 6.1f, 20f, 6.1f);
                        g.DrawLine(halo, 13.5f, 6.1f, 13.5f, 5f); g.DrawLine(ink, 13.5f, 6.1f, 13.5f, 5f);
                        g.DrawLine(halo, 18.5f, 6.1f, 18.5f, 5f); g.DrawLine(ink, 18.5f, 6.1f, 18.5f, 5f);
                        g.DrawLine(fine, 10.5f, 13f, 11.5f, 25f);
                        g.DrawLine(fine, 16f, 13f, 16f, 25f);
                        g.DrawLine(fine, 21.5f, 13f, 20.5f, 25f);
                    }
                    DrawRecycleMark(g, false, lightWallpaper);
                }
            }
        }

    }
}
