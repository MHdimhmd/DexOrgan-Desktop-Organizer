using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;

namespace DexOrgan
{
    /// <summary>The loose-files part of Start Action, and the icons of the folders it fills.</summary>
    internal sealed partial class MainForm
    {
        private readonly HashSet<string> excludedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Config fileConfig;   // shortcuts are handled by the Applications and Games modules
        private bool lightWallpaper;

        /// <summary>For Start Action: eligible files in the selected organization folder are planned.</summary>
        private Config DesktopConfig()
        {
            Module(CatalogKind.Applications);
            Config c = Copy(app.Config);
            c.Shortcuts = false;
            c.Everything = true;
            c.Skip.Add(Scanner.RootFolder);
            c.Skip.Add(appsModule.RootName);
            c.Skip.Add(gamesModule.RootName);
            return c;
        }

        private List<PlanEntry> FileSteps()
        {
            if (scan == null || app.Organizer == null) return new List<PlanEntry>();
            return scan.Moves.Where(m => !excludedFiles.Contains(m.Source)).ToList();
        }

        private float DrawFilePreview(float x, float y, float width)
        {
            int count = scan == null ? 0 : scan.Moves.Count;
            ui.Text("Files and media (" + count + ")  \u2192  " + app.Workflow.SelectedFolder + "\\" + Scanner.RootFolder, ui.Bold, Palette.Text, x, y, width, 22, StringAlignment.Near);
            y += 26;
            if (count == 0) return Note("No loose files to move.", x, y, width) + 6;
            foreach (PlanEntry entry in scan.Moves)
            {
                PlanEntry m = entry;
                if (ui.Visible(y, 44))
                {
                    bool on = !excludedFiles.Contains(m.Source);
                    ui.Card(new RectangleF(x, y, width, 44), 14, on ? 14 : 6);
                    ui.Text(Path.GetFileName(m.Source), ui.Bold, Palette.Text, x + 12, y + 3, width - 68, 20, StringAlignment.Near);
                    ui.Text(m.Category + " / " + m.Sub, ui.Small, Palette.Dim, x + 12, y + 23, width - 68, 16, StringAlignment.Near);
                    ui.Toggle("file:" + m.Source, x + width - 46, y + 11, "", on ? 1 : 0, delegate
                    {
                        if (!excludedFiles.Remove(m.Source)) excludedFiles.Add(m.Source);
                    });
                }
                y += 50;
            }
            return y + 6;
        }

        private static string DefaultIcon(string category)
        {
            if (category == "Adobe & Creative" || category == "Graphics & 3D") return "image";
            if (category == "Microsoft Office") return "briefcase-business";
            if (category == "Programming & Development") return "code-2";
            if (category == "Browsers & Internet") return "monitor";
            if (category == "Media & Entertainment") return "video";
            if (category == "Utilities & System Tools" || category == "System Administration" || category == Recognizer.Utilities) return "wrench";
            if (category == "Education" || category == "Scientific Tools") return "graduation-cap";
            if (category == "Security & Networking" || category == "Communication" || category == "Engineering & CAD"
                || category == "Database Management") return "app-window";
            if (category == "File Management") return "archive";
            return "folder";
        }

        private void Decorate(string folder, string icon)
        {
            if (!Directory.Exists(folder) || Validator.IsLink(folder)) return;
            try
            {
                string safe = new string(icon.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '_').ToArray());
                // Style and contrast are encoded in the icon filename so Explorer reloads on a style change.
                Color tone = lightWallpaper ? Color.FromArgb(24, 24, 24) : Color.FromArgb(250, 250, 250);
                string theme = app.Config.IconTheme == Config.Minimal ? Config.Minimal : Config.Glass;
                string ico = Path.Combine(Path.Combine(app.DataDir, "foldericons"), safe + "-" + theme.ToLowerInvariant() + "-aero154" + (theme == Config.Minimal ? (lightWallpaper ? "-black.ico" : "-white.ico") : ".ico"));
                if (!File.Exists(ico))
                    FolderIcons.WriteIco(ico, delegate(Graphics g) { DrawFolder(g, icon, tone, theme); });
                FolderIcons.Apply(folder, ico);
            }
            catch (Exception ex)
            {
                app.Log("Folder icon for " + folder + ": " + ex.Message);
            }
        }

        /// <summary>Windows 7/8 Aero Glass and Minimal folder families for Explorer.</summary>
        private void DrawFolder(Graphics g, string icon, Color tone, string theme)
        {
            float scale = g.Transform.Elements[0];
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (GraphicsPath tab = new GraphicsPath())
            using (GraphicsPath body = new GraphicsPath())
            {
                tab.AddPolygon(new PointF[] {
                    new PointF(3f, 10f), new PointF(5f, 6.5f), new PointF(12.5f, 6.5f),
                    new PointF(15.5f, 9.5f), new PointF(25f, 9.5f), new PointF(28.5f, 12f),
                    new PointF(28.5f, 24f), new PointF(5f, 24f), new PointF(3f, 21f)
                });
                body.AddPolygon(new PointF[] {
                    new PointF(3f, 12f), new PointF(29f, 12f), new PointF(27f, 27.5f),
                    new PointF(6f, 29f), new PointF(3f, 25.5f)
                });

                if (theme == Config.Glass)
                {
                    // Aero Glass: luminous blue glass, a beveled silver-blue rim,
                    // translucent face, inner reflection and a darker lower bevel.
                    GraphicsState shadowState = g.Save();
                    g.TranslateTransform(0f, 0.9f);
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(78, 0, 12, 42)))
                        g.FillPath(shadow, body);
                    g.Restore(shadowState);

                    using (LinearGradientBrush rear = new LinearGradientBrush(new RectangleF(3f, 6f, 26f, 19f),
                        Color.FromArgb(240, 230, 249, 255), Color.FromArgb(232, 54, 126, 205), LinearGradientMode.Vertical))
                    using (Pen rearRim = new Pen(Color.FromArgb(245, 216, 241, 255), Math.Max(1f / scale, 0.9f)))
                    {
                        rearRim.LineJoin = LineJoin.Round;
                        g.FillPath(rear, tab);
                        g.DrawPath(rearRim, tab);
                    }

                    using (LinearGradientBrush glass = new LinearGradientBrush(new RectangleF(3f, 11f, 26f, 18f),
                        Color.FromArgb(212, 192, 231, 255), Color.FromArgb(176, 16, 91, 171), LinearGradientMode.Vertical))
                    using (Pen rim = new Pen(Color.FromArgb(248, 226, 248, 255), Math.Max(1.05f / scale, 1.0f)))
                    using (Pen innerRim = new Pen(Color.FromArgb(145, 116, 196, 244), Math.Max(0.55f / scale, 0.55f)))
                    {
                        rim.LineJoin = LineJoin.Round;
                        innerRim.LineJoin = LineJoin.Round;
                        g.FillPath(glass, body);
                        g.DrawPath(rim, body);
                        GraphicsState clip = g.Save();
                        g.SetClip(body);
                        using (GraphicsPath reflection = new GraphicsPath())
                        using (LinearGradientBrush shine = new LinearGradientBrush(new RectangleF(4f, 12f, 24f, 10f),
                            Color.FromArgb(156, 255, 255, 255), Color.FromArgb(0, 210, 238, 255), LinearGradientMode.Vertical))
                        {
                            reflection.AddBezier(4f, 13f, 10f, 9f, 20f, 12f, 28f, 13f);
                            reflection.AddLine(28f, 13f, 27f, 18f);
                            reflection.AddBezier(27f, 18f, 19f, 16f, 10f, 16f, 4f, 20f);
                            reflection.CloseFigure();
                            g.FillPath(shine, reflection);
                        }
                        using (LinearGradientBrush lower = new LinearGradientBrush(new RectangleF(5f, 23f, 22f, 5f),
                            Color.FromArgb(0, 15, 61, 125), Color.FromArgb(92, 5, 42, 102), LinearGradientMode.Vertical))
                            g.FillRectangle(lower, 5f, 23f, 22f, 5f);
                        using (Pen glint = new Pen(Color.FromArgb(175, 255, 255, 255), Math.Max(0.55f / scale, 0.55f)))
                        {
                            g.DrawLine(glint, 6f, 13f, 24f, 13f);
                            g.DrawLine(innerRim, 5f, 26.5f, 25f, 25.5f);
                        }
                        g.Restore(clip);
                    }
                    using (LinearGradientBrush topGlaze = new LinearGradientBrush(new RectangleF(4f, 7f, 21f, 5f),
                        Color.FromArgb(220, 255, 255, 255), Color.FromArgb(35, 178, 225, 255), LinearGradientMode.Vertical))
                    using (Pen topEdge = new Pen(Color.FromArgb(210, 250, 255, 255), Math.Max(0.65f / scale, 0.65f)))
                    {
                        g.FillEllipse(topGlaze, 5f, 7f, 20f, 4.5f);
                        g.DrawLine(topEdge, 7f, 8f, 17f, 8f);
                    }
                }
                else
                {
                    // Minimal: two-tone monochrome outline, no fills, gradients or glass highlights.
                    Color opposite = tone.R < 100 ? Color.White : Color.Black;
                    using (Pen halo = new Pen(opposite, Math.Max(2.7f / scale, 2.1f)))
                    using (Pen outline = new Pen(tone, Math.Max(1.15f / scale, 1.0f)))
                    {
                        halo.LineJoin = LineJoin.Round; outline.LineJoin = LineJoin.Round;
                        g.DrawPath(halo, tab); g.DrawPath(outline, tab);
                        g.DrawPath(halo, body); g.DrawPath(outline, body);
                        g.DrawLine(halo, 5f, 14f, 27f, 14f);
                        g.DrawLine(outline, 5f, 14f, 27f, 14f);
                    }
                }
            }

            if (!string.Equals(icon, "folder", StringComparison.OrdinalIgnoreCase))
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(16f, 20.5f);
                g.ScaleTransform(0.66f, 0.66f);
                if (theme == Config.Glass)
                {
                    using (SolidBrush bubble = new SolidBrush(Color.FromArgb(74, 5, 31, 78)))
                    using (Pen bubbleRim = new Pen(Color.FromArgb(145, 220, 246, 255), Math.Max(0.6f / scale, 0.55f)))
                    {
                        g.FillEllipse(bubble, -7.5f, -7.5f, 15f, 15f);
                        g.DrawEllipse(bubbleRim, -7.5f, -7.5f, 15f, 15f);
                    }
                }
                using (SolidBrush ink = new SolidBrush(theme == Config.Glass ? Color.FromArgb(255, 247, 252, 255) : tone))
                    app.Icons.Draw(g, icon, -6.5f, -6.5f, 13f, ink);
                g.Restore(state);
            }
        }

        /// <summary>
        /// Compatibility cleanup for shortcuts skinned by older releases. New versions never
        /// recolour application shortcuts; their original full-colour Shell icons are retained.
        /// </summary>
        private void SkinShortcuts(bool restoreOnly)
        {
            if (!restoreOnly) return;
            List<string> files = new List<string>();
            AddShortcuts(files, app.Desktop, SearchOption.TopDirectoryOnly);
            AddShortcuts(files, Path.Combine(app.Desktop, appsModule.RootName), SearchOption.AllDirectories);
            AddShortcuts(files, Path.Combine(app.Desktop, gamesModule.RootName), SearchOption.AllDirectories);
            int done = 0;
            foreach (string file in files)
            {
                if (stopRequested) break;
                Progress("Icons: " + (++done) + " of " + files.Count);
                try
                {
                    IconSkin.Restore(file);
                }
                catch (Exception ex) { app.Log("Icon of " + file + ": " + ex.Message); }
            }
        }

        private void AddShortcuts(List<string> files, string folder, SearchOption depth)
        {
            if (!Directory.Exists(folder)) return;
            try
            {
                files.AddRange(Directory.GetFiles(folder, "*", depth).Where(p => p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    || p.EndsWith(".url", StringComparison.OrdinalIgnoreCase)));
            }
            catch (IOException ex) { app.Log(ex.Message); }
            catch (UnauthorizedAccessException ex) { app.Log(ex.Message); }
        }

        private void UpdateIcons()
        {
            Module(CatalogKind.Applications);
            if (app.Config.FolderIconsEnabled) DecorateFolders();
            else RemoveFolderIconsFromDesktop();
            if (!app.TestMode)
            {
                try
                {
                    if (app.Config.SystemIconsEnabled) SystemDesktopIcons.Apply(app.DataDir, app.Config.IconTheme, FolderIcons.WallpaperIsLight());
                    else SystemDesktopIcons.Restore(app.DataDir);
                }
                catch (Exception ex)
                {
                    app.Log("Desktop system icons: " + ex);
                    banner = "System icon update failed: " + ex.Message;
                }
            }
            RunInBackground("Updating desktop icons...", delegate
            {
                SkinShortcuts(true);
                return "Desktop icon style updated. Application and game shortcut icons keep their original colours.";
            });
        }

        /// <summary>Icons for every folder DexOrgan fills that exists on the Desktop.</summary>
        private void DecorateFolders()
        {
            if (!app.Config.FolderIconsEnabled) return;
            Module(CatalogKind.Applications);
            lightWallpaper = FolderIcons.WallpaperIsLight();
            foreach (CatalogModule module in new CatalogModule[] { appsModule, gamesModule })
            {
                string root = Path.Combine(app.Desktop, module.RootName);
                Decorate(root, module.Kind == CatalogKind.Games ? "gamepad-2" : "app-window");
                foreach (string category in module.Categories)
                {
                    string icon;
                    if (!module.Icons.TryGetValue(category, out icon) || string.IsNullOrWhiteSpace(icon))
                        icon = module.Kind == CatalogKind.Games ? "gamepad-2" : DefaultIcon(category);
                    Decorate(Path.Combine(root, category), icon);
                }
            }
            string files = Path.Combine(app.Desktop, Scanner.RootFolder);
            // The organizer's root and user-folder bucket always have their own folder glyph.
            Decorate(files, "folder");
            Decorate(Path.Combine(files, Scanner.UserFolders), "folder");
            foreach (Category c in app.Config.Categories)
            {
                string dir = Path.Combine(files, c.Name);
                // IconFor supplies a safe fallback for empty/missing custom icon values.
                Decorate(dir, app.Config.IconFor(c.Name, ""));
                foreach (SubCategory sub in c.Subs)
                    Decorate(Path.Combine(dir, sub.Name), app.Config.IconFor(c.Name, sub.Name));
            }
        }

        private void RemoveFolderIcons()
        {
            RemoveFolderIconsFromDesktop();
            RunInBackground("Restoring folder icons...", delegate { SkinShortcuts(true); return "Original folder icons restored."; });
        }

        private void RemoveFolderIconsFromDesktop()
        {
            Module(CatalogKind.Applications);
            foreach (string name in new string[] { appsModule.RootName, gamesModule.RootName, Scanner.RootFolder })
            {
                string root = Path.Combine(app.Desktop, name);
                if (!Directory.Exists(root)) continue;
                List<string> folders = new List<string>();
                folders.Add(root);
                folders.AddRange(Directory.GetDirectories(root, "*", SearchOption.AllDirectories));
                foreach (string folder in folders) FolderIcons.Remove(folder);
            }
        }
    }
}
