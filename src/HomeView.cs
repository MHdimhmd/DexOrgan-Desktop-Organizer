using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DexOrgan
{
    internal sealed partial class MainForm
    {
        private sealed class Row
        {
            public string Icon;       // null for a section title
            public string Text;
            public string Note;
            public float Indent;
        }

        private ScanResult scan;
        private bool detailsOpen;    // collapsed at every start
        private bool iconOptionsExpanded; // quick icon controls on the Home page
        private List<Row> detailRows = new List<Row>();

        private static string SizeText(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1048576) return (n / 1024.0).ToString("0") + " KB";
            if (n < 1073741824) return (n / 1048576.0).ToString("0.0") + " MB";
            return (n / 1073741824.0).ToString("0.00") + " GB";
        }

        private void StartScan()
        {
            Config config = DesktopConfig();
            string desktop = app.Workflow.SelectedFolder;
            scan = null;
            detailRows = new List<Row>();
            RunInBackground("Scanning...", delegate
            {
                ScanResult result = Scanner.Scan(desktop, config);
                BeginInvoke(new MethodInvoker(delegate
                {
                    scan = result;
                    detailRows = BuildDetails(result);
                }));
                return "";
            });
        }

        private static string Summarize(Report report, string verb)
        {
            string text = report.Summary(verb);
            foreach (string m in report.Messages.Take(3)) text += "\n" + m;
            if (report.Messages.Count > 3) text += "\nSee Logs for the rest.";
            return text;
        }

        private static void Section(List<Row> rows, string title, List<Row> items)
        {
            if (items.Count == 0) return;
            Row head = new Row();
            head.Text = title.ToUpperInvariant() + " (" + items.Count + ")";
            rows.Add(head);
            rows.AddRange(items);
        }

        private static Row Item(string icon, string text, string note)
        {
            Row r = new Row();
            r.Icon = icon;
            r.Text = text;
            r.Note = note;
            return r;
        }

        private List<Row> BuildDetails(ScanResult result)
        {
            Config c = app.Config;
            List<Row> rows = new List<Row>();
            Section(rows, "Files to move", result.Moves.Select(m => Item(c.IconFor(m.Category, m.Sub), Path.GetFileName(m.Source),
                string.IsNullOrEmpty(m.Target) ? m.Category + " / " + m.Sub : "\u2192 " + m.Target)).ToList());
            Section(rows, "Categories used", result.Moves.Select(m => m.Category).Distinct()
                .Select(n => Item(c.IconFor(n, ""), n, "")).ToList());
            Section(rows, "Folders to create", result.NewFolders.Select(f => Item("folder", f, "")).ToList());
            Section(rows, "Name conflicts, will be numbered", result.Moves.Where(m => m.Renamed)
                .Select(m => Item("file-text", Path.GetFileName(m.Source), "")).ToList());

            List<Row> tree = new List<Row>();
            foreach (var category in result.Moves.GroupBy(m => m.Category))
            {
                tree.Add(Item(c.IconFor(category.Key, ""), Scanner.RootFolder + " \\ " + category.Key, ""));
                foreach (var sub in category.GroupBy(m => m.Sub))
                {
                    Row r = Item(c.IconFor(category.Key, sub.Key), sub.Key, sub.Count() + " file(s)");
                    r.Indent = 22;
                    tree.Add(r);
                }
            }
            Section(rows, "Destination structure", tree);
            Section(rows, "Left untouched", result.Kept.Select(k => Item("file-text", k.Name, k.Reason)).ToList());
            if (rows.Count == 0) rows.Add(Item("folder", "The selected folder is empty.", ""));
            return rows;
        }

        private float DrawHome(float x, float y, float width)
        {
            float middle = x + width / 2;

            // Always-visible master switch; the small chevron reveals appearance and per-group controls.
            y = DrawHomeIconControls(x, y, width) + 8;

            // The one primary action: applications and games.
            ui.Pill("action", new RectangleF(x, y, width, 52), "START ACTION", true, !busy, delegate { StartAction(); });
            y += 58;
            y = DrawOrganizationScope(x, y, width);
            y = DrawRestorePoint(x, y, width);
            y = Note("Sorts apps and games from the Desktop, and files/media from the selected folder. Nothing moves until you confirm.", x + 8, y, width - 16);
            float half2 = (width - 8) / 2;
            ui.Pill("apps", new RectangleF(x, y, half2, 36), "Applications", false, !busy, delegate { Go(Page.Apps); });
            ui.Pill("games", new RectangleF(x + half2 + 8, y, half2, 36), "Games", false, !busy, delegate { Go(Page.Games); });
            y += 50;
            ui.Text("Selected folder files", ui.Bold, Palette.Dim, x, y, width, 20, StringAlignment.Center);
            y += 26;

            // Status ring: the share of files that are already organized.
            RectangleF ring = new RectangleF(middle - 48, y + 4, 96, 96);
            float percent = Anim("percent", scan == null ? 0 : scan.Percent);
            using (Pen back = new Pen(Color.FromArgb(28, 255, 255, 255), 8))
            using (Pen front = new Pen(Palette.Accent, 8))
            {
                front.StartCap = LineCap.Round;
                front.EndCap = LineCap.Round;
                ui.G.DrawEllipse(back, ring);
                if (percent > 0.5f) ui.G.DrawArc(front, ring, -90, Math.Min(360, percent * 3.6f));
            }
            ui.Text(scan == null ? "\u2013" : scan.Percent + "%", ui.Big, Palette.Text, ring.X, ring.Y, ring.Width, ring.Height, StringAlignment.Center);
            y += 110;

            string status = busy ? busyText : scan == null ? "Scan required" : scan.Status;
            ui.Text(status, ui.Title, Palette.Text, x, y, width, 24, StringAlignment.Center);
            y += 28;
            string formula = scan == null
                ? "Press START ACTION or refresh to see the file status."
                : string.Format("Organized {0}% = {1} in Folders \u00F7 ({1} in Folders + {2} waiting). Heavily cluttered: {3} or more waiting.",
                    scan.Percent, scan.Organized, scan.Moves.Count, ScanResult.ClutteredFrom);
            y += ui.Paragraph(formula, ui.Small, Palette.Dim, x + 10, y, width - 20, StringAlignment.Center) + 8;

            string[,] stats = new string[,] {
                { "Desktop items", scan == null ? "\u2013" : scan.Total.ToString() },
                { "Ready to organize", scan == null ? "\u2013" : scan.Moves.Count.ToString() },
                { "Unknown files", scan == null ? "\u2013" : scan.Unknown.ToString() },
                { "Loose file size", scan == null ? "\u2013" : SizeText(scan.Bytes) } };
            float half = (width - 8) / 2;
            for (int i = 0; i < 4; i++)
            {
                float sx = x + (i % 2) * (half + 8);
                float sy = y + (i / 2) * 54;
                ui.Card(new RectangleF(sx, sy, half, 48), 16, 10);
                ui.Text(stats[i, 0], ui.Small, Palette.Dim, sx + 12, sy + 5, half - 20, 16, StringAlignment.Near);
                ui.Text(stats[i, 1], ui.Title, Palette.Text, sx + 12, sy + 21, half - 20, 24, StringAlignment.Near);
            }
            y += 114;

            ui.Pill("scan", new RectangleF(x, y, width, 42), "Refresh file status", false, !busy, delegate { StartScan(); });
            y += 52;

            y = DrawDetails(x, y, width) + 10;

            string label = "Create category folders on Desktop";
            float labelWidth = ui.G.MeasureString(label, ui.Normal).Width + 46;
            ui.Toggle("folders", middle - labelWidth / 2, y, label, Anim("folders", app.Config.CreateFolders ? 1 : 0),
                delegate { Change(delegate(Config c) { c.CreateFolders = !c.CreateFolders; }); });
            y += 32;

return y;
        }

        private float DrawOrganizationScope(float x, float y, float width)
        {
            string folder = app.Workflow.SelectedFolder;
            ui.Card(new RectangleF(x, y, width, 62), 15, 9);
            ui.Text("ORGANIZATION FOLDER", ui.Small, Palette.Dim, x + 12, y + 5, width - 24, 16, StringAlignment.Near);
            string shown = folder;
            if (shown.Length > 42) shown = "\u2026" + shown.Substring(shown.Length - 41);
            ui.Text(shown, ui.Normal, Palette.Text, x + 12, y + 23, width - 112, 28, StringAlignment.Near);
            ui.Pill("scope:browse", new RectangleF(x + width - 96, y + 18, 84, 32), "BROWSE", false, !busy, delegate { ChooseOrganizationFolder(); });
            y += 68;
            return y;
        }

        private float DrawRestorePoint(float x, float y, float width)
        {
            if (appsModule == null) Module(CatalogKind.Applications);
            ui.Card(new RectangleF(x, y, width, 62), 15, 9);
            ui.Text("RESTORE POINT", ui.Small, Palette.Dim, x + 12, y + 5, width - 24, 16, StringAlignment.Near);
            string status = app.Workflow.CheckpointTime == null
                ? "No restore point yet"
                : "Saved " + app.Workflow.CheckpointTime;
            ui.Text(status, ui.Normal, Palette.Text, x + 12, y + 25, width - 174, 24, StringAlignment.Near);
            ui.Pill("restore:create", new RectangleF(x + width - 162, y + 8, 150, 22), "CREATE POINT", false, !busy, delegate { CreateRestorePoint(); });
            bool canRestore = app.Workflow.CanRestore(app.History, appsModule == null ? null : appsModule.History, gamesModule == null ? null : gamesModule.History);
            ui.Pill("restore:run", new RectangleF(x + width - 162, y + 34, 150, 22), "RESTORE", false, !busy && canRestore, delegate { RestoreToPoint(); });
            return y + 68;
        }

        private void ChooseOrganizationFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose the folder whose top-level files DexOrgan should organize.";
                dialog.ShowNewFolderButton = false;
                dialog.SelectedPath = app.Workflow.SelectedFolder;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    app.Workflow.SetFolder(dialog.SelectedPath);
                    scan = null;
                    detailRows.Clear();
                    scrollY = 0;
                    banner = "Organization folder updated.";
                }
                catch (Exception ex) { banner = "Could not save folder: " + ex.Message; }
            }
        }

        private void CreateRestorePoint()
        {
            try
            {
                Module(CatalogKind.Applications);
                app.Workflow.CreateRestorePoint(app.History, appsModule.History, gamesModule.History, app.Workflow.SelectedFolder);
                banner = "Restore point created. Future DexOrgan organization moves can be rolled back to this point.";
            }
            catch (Exception ex) { banner = "Could not create restore point: " + ex.Message; }
            Invalidate();
        }

        private void RestoreToPoint()
        {
            if (!app.Workflow.CanRestore(app.History, appsModule == null ? null : appsModule.History, gamesModule == null ? null : gamesModule.History)) return;
            Ask("Restore DexOrgan changes recorded after " + app.Workflow.CheckpointTime + "? Items are restored only when doing so is safe and will not overwrite existing files.", delegate
            {
                RunInBackground("Restoring...", delegate
                {
                    Report report = app.Workflow.Restore(app.Organizer, app.History, appsModule, gamesModule, app.Desktop);
                    foreach (string m in report.Messages) app.Log(m);
                    ScanResult refreshed = Scanner.Scan(app.Workflow.SelectedFolder, DesktopConfig());
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        scan = refreshed;
                        detailRows = BuildDetails(refreshed);
                        banner = "Restore finished: " + report.Moved + " restored, " + report.Failed + " failed.";
                        DecorateFolders();
                    }));
                    return "Restore completed.";
                });
            });
        }

        private float DrawHomeIconControls(float x, float y, float width)
        {
            Config c = app.Config;
            bool enabled = c.FolderIconsEnabled || c.SystemIconsEnabled;
            RectangleF header = new RectangleF(x, y, width, 38);
            ui.Card(header, 15, enabled ? 13 : 7);
            ui.Text("Desktop icons", ui.Normal, Palette.Text, x + 13, y + 1, width - 130, 34, StringAlignment.Near);
            ui.Toggle("homeicons:master", x + width - 92, y + 8, "", Anim("homeicons:master", enabled ? 1 : 0), delegate
            {
                bool next = !(app.Config.FolderIconsEnabled || app.Config.SystemIconsEnabled);
                Change(delegate(Config n)
                {
                    n.FolderIconsEnabled = next;
                    n.SystemIconsEnabled = next;
                });
                UpdateIcons();
            });
            ui.Text(enabled ? "ON" : "OFF", ui.Small, enabled ? Palette.Accent : Palette.Dim,
                x + width - 51, y + 8, 24, 20, StringAlignment.Center);
            ui.Text(iconOptionsExpanded ? "\u25BE" : "\u25B8", ui.Bold, Palette.Text,
                x + width - 23, y + 1, 18, 34, StringAlignment.Center);
            ui.AddHit("homeicons:details", new RectangleF(x + width - 24, y, 24, 38), delegate
            {
                iconOptionsExpanded = !iconOptionsExpanded;
            });

            y += 44;
            if (!iconOptionsExpanded) return y;

            float detailsHeight = 112;
            ui.Card(new RectangleF(x, y, width, detailsHeight), 15, 9);
            ui.Text("ICON APPEARANCE", ui.Small, Palette.Dim, x + 12, y + 5, width - 24, 18, StringAlignment.Near);
            float aero = ui.Chip("homeicons:theme:aero", x + 12, y + 27, "Aero Glass · Win 7/8", c.IconTheme == Config.Glass, delegate
            {
                Change(delegate(Config n) { n.IconTheme = Config.Glass; });
                UpdateIcons();
            });
            ui.Chip("homeicons:theme:minimal", x + 20 + aero, y + 27, "Minimal · B/W", c.IconTheme == Config.Minimal, delegate
            {
                Change(delegate(Config n) { n.IconTheme = Config.Minimal; });
                UpdateIcons();
            });
            ui.Toggle("homeicons:folders", x + 12, y + 57, "Category folders", Anim("homeicons:folders", c.FolderIconsEnabled ? 1 : 0), delegate
            {
                Change(delegate(Config n) { n.FolderIconsEnabled = !n.FolderIconsEnabled; });
                UpdateIcons();
            });
            ui.Toggle("homeicons:system", x + 12, y + 83, "This PC + Recycle Bin", Anim("homeicons:system", c.SystemIconsEnabled ? 1 : 0), delegate
            {
                Change(delegate(Config n) { n.SystemIconsEnabled = !n.SystemIconsEnabled; });
                UpdateIcons();
            });
            return y + detailsHeight + 6;
        }

        private float DrawDetails(float x, float y, float width)
        {
            const float RowHeight = 22;
            float open = Anim("details", detailsOpen ? 1 : 0);
            float full = scan == null ? 26 : detailRows.Count * RowHeight + 8;
            float bodyHeight = Math.Max(0, full * open);

            RectangleF card = new RectangleF(x, y, width, 34 + bodyHeight);
            ui.Card(card, 17, 10);
            ui.Text((detailsOpen ? "\u25BE" : "\u25B8") + "  Details", ui.Normal, Palette.Text, x + 14, y, width - 28, 34, StringAlignment.Near);
            ui.AddHit("details", new RectangleF(x, y, width, 34), delegate { detailsOpen = !detailsOpen; });

            if (bodyHeight > 1)
            {
                GraphicsState state = ui.G.Save();
                ui.G.SetClip(new RectangleF(x, y + 34, width, bodyHeight), CombineMode.Intersect);
                float ry = y + 36;
                if (scan == null) ui.Text("Scan first.", ui.Small, Palette.Dim, x, ry, width, RowHeight, StringAlignment.Center);
                else
                {
                    using (SolidBrush ink = new SolidBrush(Palette.Text))
                    {
                        foreach (Row row in detailRows)
                        {
                            if (ui.Visible(ry, RowHeight)) // only draw what can be seen
                            {
                                if (row.Icon == null) ui.Text(row.Text, ui.Small, Palette.Dim, x + 14, ry + 2, width - 28, RowHeight, StringAlignment.Near);
                                else
                                {
                                    float left = x + 14 + row.Indent;
                                    app.Icons.Draw(ui.G, row.Icon, left, ry + 3, 15, ink);
                                    float noteWidth = string.IsNullOrEmpty(row.Note) ? 0 : Math.Min(width * .45f, ui.G.MeasureString(row.Note, ui.Small).Width + 6);
                                    ui.Text(row.Text, ui.Normal, Palette.Text, left + 22, ry, x + width - 14 - noteWidth - left - 22, RowHeight, StringAlignment.Near);
                                    if (noteWidth > 0) ui.Text(row.Note, ui.Small, Palette.Dim, x + width - 12 - noteWidth, ry, noteWidth, RowHeight, StringAlignment.Far);
                                }
                            }
                            ry += RowHeight;
                        }
                    }
                }
                ui.G.Restore(state);
            }
            return card.Bottom;
        }
    }
}
