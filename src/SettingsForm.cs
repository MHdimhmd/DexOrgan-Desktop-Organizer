using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DexOrgan
{
    /// <summary>The Settings view (inside the main window).</summary>
    internal sealed partial class MainForm
    {
        private static readonly string[] SectionNames = new string[] { "Appearance", "Desktop Icons", "Performance Profile", "Transparency", "Animations",
            "Folder Organization", "Categories", "Classification Rules", "Custom Icons", "File Paths", "Logging", "Application Information" };

        private readonly HashSet<string> openSections = new HashSet<string>();
        private string iconSearch = "";

        private static Config Copy(Config source)
        {
            Config c = new Config();
            c.Deserialize(source.Serialize());
            c.Profile = source.Profile;
            c.IconTheme = source.IconTheme;
            c.Transparency = source.Transparency;
            c.Animations = source.Animations;
            c.CreateFolders = source.CreateFolders;
            c.FolderIconsEnabled = source.FolderIconsEnabled;
            c.SystemIconsEnabled = source.SystemIconsEnabled;
            c.Shortcuts = source.Shortcuts;
            return c;
        }

        private static string SortingKey(Config c)
        {
            return c.Serialize() + c.CreateFolders + c.Shortcuts;
        }

        /// <summary>Applies a change to a copy; it is kept only if the result is valid.</summary>
        private void Change(Action<Config> edit)
        {
            if (busy) return;
            try
            {
                Config next = Copy(app.Config);
                edit(next);
                string problem = next.Validate();
                if (problem != null) { banner = problem; return; }
                bool sortingChanged = SortingKey(next) != SortingKey(app.Config);
                app.Store.Save(next);
                app.Config = next;
                if (sortingChanged) { scan = null; detailRows = new List<Row>(); }
            }
            catch (Exception ex)
            {
                banner = "Not saved: " + ex.Message;
                app.Log(ex.ToString());
            }
        }

        private void AskText(string title, string value, Action<string> done)
        {
            string text = App.Prompt(this, title, value);
            if (text != null) done(text);
        }

        private static string Shorten(string text, int max)
        {
            return text.Length <= max ? text : text.Substring(0, max) + "\u2026";
        }

        private static long Number(string text)
        {
            long n;
            return long.TryParse(text, out n) && n >= 0 ? n : 0;
        }

        private float DrawSettings(float x, float y, float width)
        {
            foreach (string name in SectionNames)
            {
                string section = name;
                bool open = openSections.Contains(section);
                ui.Card(new RectangleF(x, y, width, 32), 16, open ? 18 : 9);
                ui.Text((open ? "\u25BE" : "\u25B8") + "  " + section, ui.Normal, Palette.Text, x + 14, y, width - 28, 32, StringAlignment.Near);
                ui.AddHit("section:" + section, new RectangleF(x, y, width, 32), delegate
                {
                    if (!openSections.Remove(section)) openSections.Add(section);
                });
                y += 38;
                if (open) y = DrawSection(section, x + 8, y, width - 16) + 6;
            }
            return y;
        }

        private float Note(string text, float x, float y, float width)
        {
            return y + ui.Paragraph(text, ui.Small, Palette.Dim, x, y, width, StringAlignment.Near) + 4;
        }

        private float DrawSection(string section, float x, float y, float width)
        {
            Config c = app.Config;
            switch (section)
            {
                case "Appearance":
                    return Note("Dark capsule glass. Windows 11 rounds the corners; on Windows 10 the capsule shape is drawn by DexOrgan itself.", x, y, width);

                case "Desktop Icons":
                    return DrawDesktopIcons(x, y, width);

                case "Performance Profile":
                {
                    float px = x;
                    foreach (string p in new string[] { Config.Light, Config.Balanced, Config.Ultra })
                    {
                        string value = p;
                        px += ui.Chip("profile:" + value, px, y, value, c.Profile == value, delegate { Change(delegate(Config n) { n.Profile = value; }); }) + 8;
                    }
                    return Note("Light: static, no effects. Balanced: short transitions. Ultra: liquid motion, strongest while you move the window.", x, y + 30, width);
                }

                case "Transparency":
                {
                    RectangleF track = new RectangleF(x, y + 8, width - 50, 6);
                    ui.Card(track, 3, 40);
                    float knob = track.X + track.Width * c.Transparency / 60f;
                    using (SolidBrush b = new SolidBrush(Palette.Accent)) ui.G.FillEllipse(b, knob - 8, y + 3, 16, 16);
                    ui.Text(c.Transparency + "%", ui.Small, Palette.Text, track.Right + 10, y, 40, 22, StringAlignment.Near);
                    HitArea slider = ui.AddHit("slider", new RectangleF(x - 8, y, track.Width + 16, 22), null);
                    slider.Drag = delegate(PointF at)
                    {
                        app.Config.Transparency = (int)Math.Max(0, Math.Min(60, (at.X - track.X) / track.Width * 60));
                    };
                    slider.Release = delegate { app.Store.Save(app.Config); };
                    return Note("How much shows through the capsule. The Light profile is always solid.", x, y + 26, width);
                }

                case "Animations":
                    ui.Toggle("anim", x, y, "Allow animations", Anim("anim", c.Animations ? 1 : 0),
                        delegate { Change(delegate(Config n) { n.Animations = !n.Animations; }); });
                    return Note("The Light profile never animates.", x, y + 28, width);

                case "Folder Organization":
                    ui.Toggle("folders2", x, y, "Create category folders on Desktop", Anim("folders2", c.CreateFolders ? 1 : 0),
                        delegate { Change(delegate(Config n) { n.CreateFolders = !n.CreateFolders; }); });
                    ui.Toggle("shortcuts", x, y + 28, "Also organize shortcuts (.lnk, .url)", Anim("shortcuts", c.Shortcuts ? 1 : 0),
                        delegate { Change(delegate(Config n) { n.Shortcuts = !n.Shortcuts; }); });
                    float made = ui.Chip("icons", x, y + 56, "Refresh folder icons", false, delegate { UpdateIcons(); });
                    ui.Chip("noicons", x + made + 8, y + 56, "Restore original folder icons", false, delegate { RemoveFolderIcons(); });
                    return Note("Only the top level of the Desktop is read. Your own folders are never moved.", x, y + 84, width);

                case "Categories":
                    return DrawCategories(x, y, width);

                case "Classification Rules":
                    return DrawRules(x, y, width);

                case "Custom Icons":
                    return DrawIcons(x, y, width);

                case "File Paths":
                {
                    y = Note("Desktop: " + app.Desktop, x, y, width);
                    y = Note("Settings, history and icons: " + app.DataDir, x, y, width);
                    ui.Chip("opendata", x, y, "Open data folder", false, delegate { Process.Start("explorer.exe", "\"" + app.DataDir + "\""); });
                    return y + 28;
                }

                case "Logging":
                {
                    y = Note("File operations are listed under Logs. Errors are written to: " + app.LogFile, x, y, width);
                    float w = ui.Chip("openlog", x, y, "Open error log", false, delegate
                    {
                        if (File.Exists(app.LogFile)) Process.Start("notepad.exe", "\"" + app.LogFile + "\"");
                        else banner = "There are no errors yet.";
                    });
                    ui.Chip("clearlog", x + w + 8, y, "Clear error log", false, delegate { File.Delete(app.LogFile); banner = "Error log cleared."; });
                    return y + 28;
                }

                default:
                {
                    y = Note("DexOrgan " + App.Version + "  \u00B7  Desktop Organizer  \u00B7  XEVR", x, y, width);
                    using (Process me = Process.GetCurrentProcess())
                        y = Note("Memory in use right now: " + SizeText(me.WorkingSet64), x, y, width);
                    ui.Chip("defaults", x, y, "Restore all default settings", false, delegate
                    {
                        Ask("Restore default categories, rules and appearance? History is kept.", delegate
                        {
                            Change(delegate(Config n)
                            {
                                Config d = Config.Defaults();
                                n.Categories = d.Categories;
                                n.Rules = d.Rules;
                                n.Profile = d.Profile;
                                n.IconTheme = d.IconTheme;
                                n.Transparency = d.Transparency;
                                n.Animations = d.Animations;
                                n.CreateFolders = d.CreateFolders;
                                n.FolderIconsEnabled = d.FolderIconsEnabled;
                                n.SystemIconsEnabled = d.SystemIconsEnabled;
                                n.Shortcuts = d.Shortcuts;
                            });
                            UpdateIcons();
                        });
                    });
                    return y + 28;
                }
            }
        }

        private void IconButton(string key, float x, float y, string current, Action<string> pick)
        {
            RectangleF r = new RectangleF(x, y, 24, 22);
            ui.Card(r, 7, ui.Hover == key ? 45 : 18);
            using (SolidBrush b = new SolidBrush(Palette.Text)) app.Icons.Draw(ui.G, current, x + 4, y + 3, 16, b);
            ui.AddHit(key, r, delegate { ShowMenu(x, y + 24, app.Icons.Names(), current, pick); });
        }

        private float DrawCategories(float x, float y, float width)
        {
            Config c = app.Config;
            for (int i = 0; i < c.Categories.Count; i++)
            {
                int ci = i;
                Category cat = c.Categories[ci];
                if (!ui.Visible(y - 400, 800 + cat.Subs.Count * 26)) { y += 34 + cat.Subs.Count * 26 + 26; continue; }

                IconButton("cicon" + ci, x, y, cat.Icon, delegate(string v) { Change(delegate(Config n) { n.Categories[ci].Icon = v; }); UpdateIcons(); });
                ui.Chip("cicoadd" + ci, x + 27, y, "ICO+", false, delegate { ImportCategoryIcon(ci, -1); });
                ui.Chip("cname" + ci, x + 76, y, cat.Name + "  \u270E", false, delegate
                {
                    AskText("Category name", cat.Name, delegate(string v)
                    {
                        Change(delegate(Config n)
                        {
                            foreach (Rule r in n.Rules) if (r.Category == cat.Name) r.Category = v;
                            n.Categories[ci].Name = v;
                        });
                    });
                });
                ui.Toggle("con" + ci, x + width - 74, y, "", Anim("con" + ci, cat.Enabled ? 1 : 0),
                    delegate { Change(delegate(Config n) { n.Categories[ci].Enabled = !n.Categories[ci].Enabled; }); });
                ui.Chip("cdel" + ci, x + width - 26, y, "\u00D7", false, delegate
                {
                    Ask("Delete the category \"" + cat.Name + "\" and its rules? Nothing on disk is touched.", delegate
                    {
                        Change(delegate(Config n)
                        {
                            n.Categories.RemoveAt(ci);
                            n.Rules.RemoveAll(r => r.Category == cat.Name);
                        });
                    });
                });
                y += 28;

                for (int j = 0; j < cat.Subs.Count; j++)
                {
                    int si = j;
                    SubCategory sub = cat.Subs[si];
                    string id = ci + ":" + si;
                    IconButton("sicon" + id, x + 24, y, sub.Icon, delegate(string v) { Change(delegate(Config n) { n.Categories[ci].Subs[si].Icon = v; }); UpdateIcons(); });
                    ui.Chip("sicoadd" + id, x + 51, y, "ICO+", false, delegate { ImportCategoryIcon(ci, si); });
                    ui.Chip("sname" + id, x + 100, y, sub.Name + "  \u270E", false, delegate
                    {
                        AskText("Subcategory name", sub.Name, delegate(string v)
                        {
                            Change(delegate(Config n)
                            {
                                foreach (Rule r in n.Rules) if (r.Category == cat.Name && r.Sub == sub.Name) r.Sub = v;
                                n.Categories[ci].Subs[si].Name = v;
                            });
                        });
                    });
                    ui.Chip("sdel" + id, x + width - 26, y, "\u00D7", false, delegate
                    {
                        Change(delegate(Config n)
                        {
                            n.Categories[ci].Subs.RemoveAt(si);
                            n.Rules.RemoveAll(r => r.Category == cat.Name && r.Sub == sub.Name);
                        });
                    });
                    y += 26;
                }
                ui.Chip("sadd" + ci, x + 24, y, "+ Subcategory", false, delegate
                {
                    AskText("New subcategory", "", delegate(string v) { Change(delegate(Config n) { n.Categories[ci].Subs.Add(new SubCategory(v, "folder")); }); });
                });
                y += 32;
            }
            ui.Chip("cadd", x, y, "+ Category", false, delegate
            {
                AskText("New category", "", delegate(string v)
                {
                    Change(delegate(Config n)
                    {
                        Category added = new Category(v, "folder");
                        added.Subs.Add(new SubCategory("Files", "folder"));
                        n.Categories.Add(added);
                    });
                });
            });
            return y + 28;
        }

        private void ImportCategoryIcon(int categoryIndex, int subcategoryIndex)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose an ICO for this category";
                dialog.Filter = "Windows icon files (*.ico)|*.ico";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string icon = app.Icons.Import(dialog.FileName);
                    Change(delegate(Config n)
                    {
                        if (subcategoryIndex < 0) n.Categories[categoryIndex].Icon = icon;
                        else n.Categories[categoryIndex].Subs[subcategoryIndex].Icon = icon;
                    });
                    UpdateIcons();
                    banner = "Custom icon imported and assigned.";
                }
                catch (Exception ex)
                {
                    banner = "Could not add category icon: " + ex.Message;
                    app.Log(ex.ToString());
                }
            }
        }

        private float DrawRules(float x, float y, float width)
        {
            Config c = app.Config;
            y = Note("Higher priority wins; on a tie the more specific rule wins. Programs and scripts are never moved.", x, y, width);
            ui.Chip("radd", x, y, "+ Rule", false, delegate
            {
                Category first = app.Config.Categories.FirstOrDefault(k => k.Subs.Count > 0);
                if (first == null) return;
                AskText("Extensions, for example: .txt .log", "", delegate(string v)
                {
                    Change(delegate(Config n)
                    {
                        Rule r = new Rule();
                        r.PriorityValue = 200;
                        r.Extensions = v;
                        r.Category = first.Name;
                        r.Sub = first.Subs[0].Name;
                        n.Rules.Insert(0, r);
                    });
                });
            });
            y += 28;
            for (int i = 0; i < c.Rules.Count; i++)
            {
                int ri = i;
                Rule r = c.Rules[ri];
                if (!ui.Visible(y, 82)) { y += 88; continue; }
                ui.Card(new RectangleF(x, y, width, 82), 14, 8);

                ui.Toggle("ron" + ri, x + 8, y + 5, "", Anim("ron" + ri, r.Enabled ? 1 : 0),
                    delegate { Change(delegate(Config n) { n.Rules[ri].Enabled = !n.Rules[ri].Enabled; }); });
                float menuY = y + 30; // y keeps changing; the click needs this row's value
                float w = ui.Chip("rpri" + ri, x + 52, y + 5, "Priority " + r.Priority, false, delegate
                {
                    AskText("Priority (higher wins)", r.PriorityValue.ToString(), delegate(string v)
                    {
                        Change(delegate(Config n) { n.Rules[ri].PriorityValue = (int)Math.Min(100000, Number(v)); });
                    });
                });
                ui.Chip("rto" + ri, x + 58 + w, y + 5, "\u2192 " + r.Category + " / " + r.Sub, false, delegate
                {
                    List<string> targets = app.Config.Categories.SelectMany(k => k.Subs.Select(s => k.Name + " / " + s.Name)).ToList();
                    ShowMenu(x + 60, menuY, targets, r.Category + " / " + r.Sub, delegate(string v)
                    {
                        string[] parts = v.Split(new string[] { " / " }, StringSplitOptions.None);
                        Change(delegate(Config n) { n.Rules[ri].Category = parts[0]; n.Rules[ri].Sub = parts[1]; });
                    });
                });
                ui.Chip("rdel" + ri, x + width - 30, y + 5, "\u00D7", false, delegate { Change(delegate(Config n) { n.Rules.RemoveAt(ri); }); });

                ui.Chip("rext" + ri, x + 8, y + 31, "Extensions: " + r.Extensions, false, delegate
                {
                    AskText("Extensions", r.Extensions, delegate(string v) { Change(delegate(Config n) { n.Rules[ri].Extensions = v; }); });
                });
                float used = ui.Chip("rkey" + ri, x + 8, y + 56, "Words: " + Shorten(r.Keywords.Length == 0 ? "any" : r.Keywords, 24), false, delegate
                {
                    AskText("Name words, separated by commas (empty = any)", r.Keywords, delegate(string v) { Change(delegate(Config n) { n.Rules[ri].Keywords = v; }); });
                });
                string sizes = r.MinKB == 0 && r.MaxKB == 0 ? "any" : r.MinKB + "-" + (r.MaxKB == 0 ? "" : r.MaxKB.ToString()) + " KB";
                float used2 = ui.Chip("rsize" + ri, x + 14 + used, y + 56, "Size: " + sizes, false, delegate
                {
                    AskText("Size in KB as min-max (0 = no limit)", r.MinKB + "-" + r.MaxKB, delegate(string v)
                    {
                        string[] parts = v.Split('-');
                        Change(delegate(Config n)
                        {
                            n.Rules[ri].MinKB = Number(parts[0].Trim());
                            n.Rules[ri].MaxKB = parts.Length > 1 ? Number(parts[1].Trim()) : 0;
                        });
                    });
                });
                ui.Chip("rage" + ri, x + 20 + used + used2, y + 56, r.MinAgeDays == 0 ? "Age: any" : "Older than " + r.MinAgeDays + " d", false, delegate
                {
                    AskText("Only files not changed for this many days (0 = any)", r.MinAgeDays.ToString(), delegate(string v)
                    {
                        Change(delegate(Config n) { n.Rules[ri].MinAgeDays = (int)Math.Min(100000, Number(v)); });
                    });
                });
                y += 88;
            }
            return y;
        }


        private float DrawDesktopIcons(float x, float y, float width)
        {
            Config c = app.Config;
            y = Note("Choose one coordinated desktop icon family. Aero Glass recreates the layered, translucent blue glass, reflective highlights and beveled edges of Windows 7/8. Minimal uses clean, restrained outlines.", x, y, width);
            ui.Text("GLOBAL ICON STYLE", ui.Small, Palette.Dim, x, y, width, 18, StringAlignment.Near);
            y += 20;
            float glass = ui.Chip("theme:glass", x, y, "Aero Glass · Windows 7/8", c.IconTheme == Config.Glass, delegate
            {
                Change(delegate(Config n) { n.IconTheme = Config.Glass; });
                UpdateIcons();
            });
            ui.Chip("theme:minimal", x + glass + 8, y, "Minimal · Mono B/W", c.IconTheme == Config.Minimal, delegate
            {
                Change(delegate(Config n) { n.IconTheme = Config.Minimal; });
                UpdateIcons();
            });
            y += 34;
            ui.Toggle("foldericonstyle", x, y, "Use themed icons for all category folders", Anim("foldericonstyle", c.FolderIconsEnabled ? 1 : 0), delegate
            {
                Change(delegate(Config n) { n.FolderIconsEnabled = !n.FolderIconsEnabled; });
                UpdateIcons();
            });
            y += 30;
            ui.Toggle("systemiconstyle", x, y, "Customize This PC and Recycle Bin", Anim("systemiconstyle", c.SystemIconsEnabled ? 1 : 0), delegate
            {
                Change(delegate(Config n) { n.SystemIconsEnabled = !n.SystemIconsEnabled; });
                UpdateIcons();
            });
            y += 34;
            float apply = ui.Chip("applydesktopicons", x, y, "Apply selected icon style", false, delegate { UpdateIcons(); });
            ui.Chip("restoredesktopicons", x + apply + 8, y, "Restore folder / system icons", false, delegate
            {
                Ask("Restore the original Windows desktop icons and remove DexOrgan folder icons? Your selected theme is kept.", delegate
                {
                    RestoreAllDesktopIcons();
                });
            });
            y += 32;
            return Note("Aero Glass is translucent, reflective and beveled like Windows 7/8. Minimal is only black and white, with simple flat outlines and no gradients. Recycle Bin uses separate Empty and Full artwork. Use ICO+ beside any file category or subcategory to assign your own icon. Use Applications / Games > Manage > Add ICO for a category, or open an app card and choose Add ICO for that individual app. A custom icon on an EXE is shown inside DexOrgan; the EXE binary itself is never modified.", x, y, width);
        }

        private void RestoreAllDesktopIcons()
        {
            Change(delegate(Config n)
            {
                n.FolderIconsEnabled = false;
                n.SystemIconsEnabled = false;
            });
            RemoveFolderIcons();
            if (!app.TestMode)
            {
                try { SystemDesktopIcons.Restore(app.DataDir); }
                catch (Exception ex) { app.Log("System icon restore: " + ex); banner = "Could not restore Windows icons: " + ex.Message; }
            }
        }

        private float DrawIcons(float x, float y, float width)
        {
            float w = ui.Chip("isearch", x, y, iconSearch.Length == 0 ? "Search icons..." : "Search: " + iconSearch, false, delegate
            {
                AskText("Search icons (empty shows all)", iconSearch, delegate(string v) { iconSearch = v; });
            });
            float w2 = ui.Chip("iimport", x + w + 8, y, "Import PNG / ICO", false, delegate { ImportIcon(); });
            ui.Chip("irestore", x + w + w2 + 16, y, "Restore defaults", false, delegate
            {
                Change(delegate(Config n)
                {
                    Config d = Config.Defaults();
                    foreach (Category cat in n.Categories)
                    {
                        cat.Icon = d.IconFor(cat.Name, "");
                        foreach (SubCategory s in cat.Subs) s.Icon = d.IconFor(cat.Name, s.Name);
                    }
                });
            });
            y += 32;

            List<string> names = app.Icons.Names().Where(n => n.IndexOf(iconSearch, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            int columns = Math.Max(1, (int)(width / 92));
            float cell = width / columns;
            using (SolidBrush ink = new SolidBrush(Palette.Text))
            {
                for (int i = 0; i < names.Count; i++)
                {
                    float ix = x + (i % columns) * cell, iy = y + (i / columns) * 56;
                    if (!ui.Visible(iy, 52)) continue;
                    ui.Card(new RectangleF(ix + 2, iy, cell - 4, 52), 12, 8);
                    app.Icons.Draw(ui.G, names[i], ix + cell / 2 - 11, iy + 6, 22, ink);
                    ui.Text(names[i].StartsWith("file:") ? names[i].Substring(5) : names[i], ui.Small, Palette.Dim, ix + 4, iy + 32, cell - 8, 16, StringAlignment.Center);
                }
            }
            y += ((names.Count + columns - 1) / columns) * 56;
            return Note("Imported ICO / PNG files can be assigned to each file category and subcategory, to an Applications / Games category, or to an individual app. Folder icons are applied in Explorer; custom .lnk / .url icons can also be applied to the shortcut. EXE files themselves are never modified.", x, y + 2, width);
        }

        private void ImportIcon()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "Images (*.png;*.ico)|*.png;*.ico";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    banner = "Imported " + app.Icons.Import(dialog.FileName).Substring(5) + ". It is now in every icon list.";
                }
                catch (Exception ex)
                {
                    banner = "Import failed: " + ex.Message;
                    app.Log(ex.ToString());
                }
            }
        }
    }
}
