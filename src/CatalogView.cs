using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace DexOrgan
{
    /// <summary>Start Action, and the separate Applications and Games views.</summary>
    internal sealed partial class MainForm
    {
        private CatalogModule appsModule;
        private CatalogModule gamesModule;
        private readonly Dictionary<string, CatalogKind> forcedKinds = new Dictionary<string, CatalogKind>();
        private readonly Dictionary<string, Bitmap> itemIcons = new Dictionary<string, Bitmap>();
        private string itemSearch = "";
        private string itemFilter = "";      // category, "" = all
        private string openItem = "";
        private bool flowReady;              // a fresh scan is waiting for confirmation
        private List<string> flowReport = new List<string>();

        // ---------- data ----------

        private CatalogModule Module(CatalogKind kind)
        {
            if (appsModule == null)
            {
                appsModule = new CatalogModule(app.DataDir, CatalogKind.Applications);
                gamesModule = new CatalogModule(app.DataDir, CatalogKind.Games);
                LoadForcedKinds();
                foreach (CatalogModule m in new CatalogModule[] { appsModule, gamesModule })
                {
                    try { ShortcutOrganizer.Recover(m); m.Arrange(); }
                    catch (Exception ex) { app.Log(ex.ToString()); }
                    if (m.Warning.Length > 0) banner = m.Warning;
                }
            }
            return kind == CatalogKind.Games ? gamesModule : appsModule;
        }

        private string KindsFile { get { return Path.Combine(app.DataDir, "catalog-kinds.dat"); } }

        private string CustomFile { get { return Path.Combine(app.DataDir, "my-records.txt"); } }

        private void LoadForcedKinds()
        {
            if (!File.Exists(KindsFile)) return;
            foreach (string line in File.ReadAllLines(KindsFile, Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                if (f.Length == 2) forcedKinds[f[0]] = f[1] == "1" ? CatalogKind.Games : CatalogKind.Applications;
            }
        }

        private IList<ScanPlace> Places()
        {
            List<ScanPlace> places = new List<ScanPlace>();
            places.Add(new ScanPlace(Path.Combine(app.Desktop, appsModule.RootName), ShortcutItem.Organized, true));
            places.Add(new ScanPlace(Path.Combine(app.Desktop, gamesModule.RootName), ShortcutItem.Organized, true));
            places.Add(new ScanPlace(app.Desktop, ShortcutItem.UserDesktop, false));
            // Only what is on the Desktop: no Start Menu and no other folders.
            if (!app.TestMode)
                places.Add(new ScanPlace(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), ShortcutItem.PublicDesktop, false));
            return places;
        }

        // ---------- the workflow ----------

        private void StartAction()
        {
            if (busy) return;
            try
            {
                Module(CatalogKind.Applications);
                app.Workflow.CreateRestorePoint(app.History, appsModule.History, gamesModule.History, app.Workflow.SelectedFolder);
            }
            catch (Exception ex) { banner = "Restore point could not be created: " + ex.Message; return; }
            Go(Page.Flow);
            Scan(null);
        }

        /// <summary>Discovery and recognition. With only == null both modules are refreshed.</summary>
        private void Scan(CatalogModule only)
        {
            if (busy) return;
            Module(CatalogKind.Applications);
            if (File.Exists(CustomFile)) Recognizer.LoadUserRecords(File.ReadAllLines(CustomFile, Encoding.UTF8));
            IList<ScanPlace> places = Places();
            Dictionary<string, ShortcutItem> known = new Dictionary<string, ShortcutItem>(StringComparer.OrdinalIgnoreCase);
            foreach (ShortcutItem i in appsModule.Items.Concat(gamesModule.Items)) known[i.Path] = i;
            Dictionary<string, CatalogKind> kinds = new Dictionary<string, CatalogKind>(forcedKinds);
            flowReady = false;
            flowReport = new List<string>();
            excludedFiles.Clear();
            Config config = DesktopConfig();
            fileConfig = config;
            string desktop = app.Workflow.SelectedFolder;
            RunInBackground("Discovering shortcuts...", delegate
            {
                DiscoveryResult found = Discovery.Run(places, known, kinds, delegate { return stopRequested; }, Progress);
                foreach (string p in found.Problems) app.Log(p);
                if (stopRequested) return "";
                Progress("Checking files and media...");
                ScanResult files = only == null ? Scanner.Scan(desktop, config) : null;
                Progress("Detecting duplicates and preparing the preview...");
                BeginInvoke(new MethodInvoker(delegate
                {
                    if (only == null || only == appsModule) appsModule.Accept(found.Items);
                    if (only == null || only == gamesModule) gamesModule.Accept(found.Items);
                    ClearItemIcons();
                    if (files != null)
                    {
                        scan = files;
                        detailRows = BuildDetails(files);
                    }
                    flowReady = only == null;
                }));
                return found.Problems.Count == 0 ? "" : found.Problems.Count + " shortcut(s) or folder(s) could not be read. See the error log.";
            });
        }

        private void ConfirmFlow()
        {
            List<ShortcutStep> appSteps = ShortcutOrganizer.Plan(app.Desktop, appsModule);
            List<ShortcutStep> gameSteps = ShortcutOrganizer.Plan(app.Desktop, gamesModule);
            int copies = appSteps.Count(s => s.Copy) + gameSteps.Count(s => s.Copy);
            List<PlanEntry> fileSteps = FileSteps();
            int programs = appSteps.Concat(gameSteps).Count(s => s.Item.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            string text = string.Format("Organize the Desktop shortcuts and selected folder?\nApplications: {0}   Games: {1}   Files: {2}\nProgram (.exe) files among them: {3}\nCopied (original stays): {4}\nApplication icons keep their original full colours; category folders get DexOrgan icons.",
                appSteps.Count, gameSteps.Count, fileSteps.Count, programs, copies);
            Ask(text, delegate
            {
                flowReady = false;
                List<ShortcutItem> all = appsModule.Items.Concat(gamesModule.Items).ToList();
                ScanResult filePlan = new ScanResult();
                filePlan.Desktop = app.Workflow.SelectedFolder;
                filePlan.Moves = fileSteps;
                Config config = fileConfig;
                RunInBackground("Organizing...", delegate
                {
                    Report a = Run(appsModule, appSteps);
                    Report g = Run(gamesModule, gameSteps);
                    Report f = new Report();
                    if (filePlan.Moves.Count > 0)
                        f = app.Organizer.Apply(filePlan, config, true, delegate { return stopRequested; },
                            delegate(int done, int count) { Progress("Organizing files: " + done + " of " + count); });
                    foreach (string m in f.Messages) app.Log(m);
                    SkinShortcuts(true);
                    ScanResult after = Scanner.Scan(filePlan.Desktop, config);
                    List<string> lines = Summary(all, a, g);
                    lines.Insert(0, "Files and media organized: " + f.Moved + ", failed: " + f.Failed + ", skipped: " + f.Skipped);
                    lines.AddRange(f.Messages);
                    File.WriteAllLines(Path.Combine(app.DataDir, "last-report.txt"), lines.ToArray(), Encoding.UTF8);
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        flowReport = lines;
                        scan = after;
                        detailRows = BuildDetails(after);
                        DecorateFolders();
                        ClearItemIcons();
                        scrollY = 0;
                    }));
                    return "Completed.";
                });
            });
        }

        private Report Run(CatalogModule module, List<ShortcutStep> steps)
        {
            Report report = new Report();
            if (steps.Count == 0) return report;
            if (module.History == null)
            {
                report.Skipped = steps.Count;
                report.Messages.Add(module.Warning);
                return report;
            }
            report = ShortcutOrganizer.Apply(app.Desktop, module, steps, true, delegate { return stopRequested; }, Progress);
            foreach (string m in report.Messages) app.Log(m);
            return report;
        }

        private static List<string> Summary(List<ShortcutItem> all, Report a, Report g)
        {
            List<string> lines = new List<string>();
            lines.Add("Total shortcuts discovered: " + all.Count);
            lines.Add("Applications recognized: " + all.Count(i => i.Role == "Application"));
            lines.Add("Games recognized: " + all.Count(i => i.Role == "Game"));
            lines.Add("Game launchers: " + all.Count(i => i.Role == "Game launcher"));
            lines.Add("Gaming utilities: " + all.Count(i => i.Role == "Gaming utility"));
            lines.Add("Other / Uncategorized: " + all.Count(i => i.Category == Recognizer.Fallback(i.Kind)));
            lines.Add("Duplicate groups: " + all.Where(i => i.DuplicateOf.Length > 0).Select(i => i.DuplicateOf).Distinct().Count());
            lines.Add("Broken shortcuts: " + all.Count(i => i.Broken));
            lines.Add("Organized: " + (a.Moved + g.Moved));
            lines.Add("Failed: " + (a.Failed + g.Failed));
            lines.Add("Skipped: " + (a.Skipped + g.Skipped));
            lines.AddRange(a.Messages.Concat(g.Messages));
            return lines;
        }

        private float DrawFlow(float x, float y, float width)
        {
            Module(CatalogKind.Applications);
            if (busy) return Note(busyText, x, y, width);
            if (flowReport.Count > 0)
            {
                ui.Text("Completed", ui.Title, Palette.Text, x, y, width, 24, StringAlignment.Near);
                y += 30;
                foreach (string line in flowReport) y = Note(line, x, y, width);
                return y;
            }
            if (!flowReady)
                return Note("No preview is waiting. Press Start Action on the main screen.", x, y, width);

            List<ShortcutStep> appSteps = ShortcutOrganizer.Plan(app.Desktop, appsModule);
            List<ShortcutStep> gameSteps = ShortcutOrganizer.Plan(app.Desktop, gamesModule);
            int total = appSteps.Count + gameSteps.Count + FileSteps().Count;
            y = Note("Waiting for confirmation. Review the list: switch items on or off, or correct them. Nothing has been changed.", x, y, width);
            ui.Pill("flow:go", new RectangleF(x, y, width - 100, 40), "CONFIRM " + total + " CHANGE(S)", true, total > 0, delegate { ConfirmFlow(); });
            ui.Pill("flow:no", new RectangleF(x + width - 92, y, 92, 40), "Cancel", false, true, delegate { flowReady = false; Go(Page.Home); });
            y += 50;
            y = DrawPreview(appsModule, appSteps, x, y, width);
            y = DrawPreview(gamesModule, gameSteps, x, y, width);
            return DrawFilePreview(x, y, width);
        }

        private float DrawPreview(CatalogModule module, List<ShortcutStep> steps, float x, float y, float width)
        {
            ui.Text(module.Kind + " (" + module.Items.Count + ")  \u2192  Desktop\\" + module.RootName, ui.Bold, Palette.Text, x, y, width, 22, StringAlignment.Near);
            y += 26;
            if (module.Items.Count == 0) return Note("Nothing was found.", x, y, width) + 6;
            Dictionary<string, ShortcutStep> byPath = steps.ToDictionary(s => s.Item.Path, StringComparer.OrdinalIgnoreCase);
            foreach (ShortcutItem item in module.Items)
            {
                ShortcutItem i = item;
                if (ui.Visible(y, 122))
                {
                    ShortcutStep step;
                    byPath.TryGetValue(i.Path, out step);
                    ui.Card(new RectangleF(x, y, width, 122), 16, step == null ? 6 : 14);
                    DrawIcon(module, i, x + 10, y + 8, 24);
                    ui.Text(i.Name, ui.Bold, Palette.Text, x + 40, y + 4, width - 92, 18, StringAlignment.Near);
                    ui.Text(i.Role + " \u00B7 " + i.Category + " \u00B7 " + i.Confidence + "%" + Flags(i), ui.Small,
                        NeedsReview(i) || i.Broken ? Palette.Warn : Palette.Dim, x + 40, y + 22, width - 92, 16, StringAlignment.Near);
                    ui.Toggle("pick:" + i.Path, x + width - 46, y + 10, "", i.Selected ? 1 : 0, delegate { i.Selected = !i.Selected; });
                    ui.Text("From: " + i.Path, ui.Small, Palette.Dim, x + 12, y + 40, width - 24, 16, StringAlignment.Near);
                    string to = step != null ? (step.Copy ? "Copy to: " : "Move to: ") + step.DestDir
                        : i.Selected ? "Stays: already in place" : "Stays: not selected";
                    ui.Text(to, ui.Small, step == null ? Palette.Dim : Palette.Text, x + 12, y + 56, width - 24, 16, StringAlignment.Near);
                    bool program = i.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    ui.Text(program ? "Program file: switch off if it needs files next to it" : "Target: " + LaunchText(i), ui.Small, Palette.Dim, x + 12, y + 72, width - 24, 16, StringAlignment.Near);
                    float at = x + 12;
                    float menuY = y + 116;  // y moves on; the click needs this row
                    float cx = at + ui.Chip("class:" + i.Path, at, y + 94, "Classify\u2026", false, delegate { ClassifyMenu(module, i, x + 12, menuY); }) + 6;
                    if (i.DuplicateOf.Length > 0)
                        ui.Chip("keep:" + i.Path, cx, y + 94, "Keep this one instead", false, delegate { module.Retain(i); });
                }
                y += 128;
            }
            return y + 6;
        }

        private static bool NeedsReview(ShortcutItem i)
        {
            return i.Confidence >= Recognizer.Threshold && i.Confidence < Recognizer.HighThreshold;
        }

        private static string Flags(ShortcutItem i)
        {
            return (NeedsReview(i) ? " \u00B7 Review" : "") + (i.DuplicateOf.Length > 0 ? " \u00B7 Duplicate" : "") + (i.Broken ? " \u00B7 Broken" : "");
        }

        private static string LaunchText(ShortcutItem i)
        {
            if (i.Url.Length > 0) return i.Url;
            if (i.Target.Length == 0) return "not readable (Store or installer shortcut)";
            return i.Target + (i.Arguments.Length == 0 ? "" : " " + i.Arguments);
        }

        // ---------- module views ----------

        private void ClearItemIcons()
        {
            foreach (Bitmap b in itemIcons.Values) if (b != null) b.Dispose();
            itemIcons.Clear();
        }

        /// <summary>The shortcut's own icon, or the category icon.</summary>
        private void DrawIcon(CatalogModule module, ShortcutItem item, float x, float y, float size)
        {
            string custom;
            if (module.ItemIcons.TryGetValue(item.Identity, out custom) && custom.StartsWith("file:", StringComparison.Ordinal))
            {
                using (SolidBrush customInk = new SolidBrush(Palette.Text)) app.Icons.Draw(ui.G, custom, x, y, size, customInk);
                return;
            }
            Bitmap b;
            if (!itemIcons.TryGetValue(item.Path, out b))
            {
                b = File.Exists(item.Path) ? FileIcons.Load(item.Path) : null;
                itemIcons[item.Path] = b;
            }
            if (b != null) { ui.G.DrawImage(b, x, y, size, size); return; }
            string name;
            if (!module.Icons.TryGetValue(item.Category, out name)) name = module.Kind == CatalogKind.Games ? "gamepad-2" : "app-window";
            using (SolidBrush ink = new SolidBrush(Palette.Text)) app.Icons.Draw(ui.G, name, x + 3, y + 3, size - 6, ink);
        }

        private void RestoreCatalog(CatalogModule module)
        {
            string txn = ShortcutOrganizer.LastRun(module);
            if (txn == null) { banner = "There is nothing to restore."; return; }
            Ask("Restore the last " + module.Kind + " organization?", delegate
            {
                flowReady = false;
                flowReport = new List<string>();
                RunInBackground("Restoring...", delegate
                {
                    Report report = ShortcutOrganizer.Rollback(app.Desktop, module, txn);
                    foreach (string m in report.Messages) app.Log(m);
                    return Summarize(report, "Restored") + " Press Refresh to update the list.";
                });
            });
        }

        private float DrawCatalog(CatalogKind kind, float x, float y, float width)
        {
            CatalogModule module = Module(kind);
            if (busy) return Note(busyText, x, y, width);
            string noun = kind == CatalogKind.Games ? "games" : "applications";

            float used = ui.Chip("cat:search", x, y, itemSearch.Length == 0 ? "Search..." : "Search: " + Shorten(itemSearch, 12), false, delegate
            {
                AskText("Search " + noun + " (empty shows all)", itemSearch, delegate(string v) { itemSearch = v; });
            });
            float menuY = y + 24;
            float used2 = ui.Chip("cat:filter", x + used + 6, y, itemFilter.Length == 0 ? "All categories" : Shorten(itemFilter, 16), false, delegate
            {
                List<string> all = new List<string>();
                all.Add("All categories");
                all.AddRange(module.Categories);
                ShowMenu(x + 20, menuY, all, itemFilter, delegate(string v) { itemFilter = v == "All categories" ? "" : v; });
            });
            ui.Chip("cat:edit", x + used + used2 + 12, y, "Manage\u2026", false, delegate { ManageMenu(module, x + 20, menuY); });
            y += 28;
            float w = ui.Chip("cat:refresh", x, y, "Refresh", false, delegate { Scan(module); });
            ui.Chip("cat:restore", x + w + 6, y, "Restore previous", false, delegate { RestoreCatalog(module); });
            y += 30;

            List<ShortcutItem> shown = module.Items.Where(i => (itemFilter.Length == 0 || i.Category == itemFilter)
                && (itemSearch.Length == 0 || i.Name.IndexOf(itemSearch, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToList();
            y = Note(module.Items.Count == 0 ? "Nothing yet. Press Start Action on the main screen."
                : shown.Count + " of " + module.Items.Count + " shortcut(s). Folder: Desktop\\" + module.RootName, x, y, width);

            foreach (ShortcutItem item in shown)
            {
                bool open = openItem == item.Path;
                float height = open ? 190 : 46;
                if (ui.Visible(y, height)) DrawItem(module, item, open, x, y, width);
                y += height + 6;
            }
            return y;
        }

        private void DrawItem(CatalogModule module, ShortcutItem item, bool open, float x, float y, float width)
        {
            ShortcutItem i = item;
            ui.Card(new RectangleF(x, y, width, open ? 190 : 46), 16, open ? 18 : 9);
            ui.AddHit("item:" + i.Path, new RectangleF(x, y, width, 46), delegate { openItem = openItem == i.Path ? "" : i.Path; });
            DrawIcon(module, i, x + 10, y + 9, 28);
            ui.Text(i.Name, ui.Bold, Palette.Text, x + 46, y + 4, width - 56, 20, StringAlignment.Near);
            string line = i.Category + " \u00B7 " + i.Confidence + "% \u00B7 " + i.SourceName + Flags(i);
            if (module.Kind == CatalogKind.Games) line = i.Role + (i.Launcher.Length > 0 ? " \u00B7 " + i.Launcher : "") + " \u00B7 " + line;
            ui.Text(line, ui.Small, NeedsReview(i) || i.Broken ? Palette.Warn : Palette.Dim, x + 46, y + 24, width - 56, 18, StringAlignment.Near);
            if (!open) return;

            ui.Text("Runs: " + LaunchText(i), ui.Small, Palette.Dim, x + 12, y + 48, width - 24, 18, StringAlignment.Near);
            ui.Text("Shortcut: " + i.Path, ui.Small, Palette.Dim, x + 12, y + 66, width - 24, 18, StringAlignment.Near);
            ui.Text("Publisher: " + i.Company + (i.Version.Length == 0 ? "" : "   Version: " + i.Version), ui.Small, Palette.Dim, x + 12, y + 84, width - 24, 18, StringAlignment.Near);
            ui.Text(i.DuplicateOf.Length > 0 ? "Retained: " + i.DuplicateOf : "Starts in: " + i.WorkingDir, ui.Small, Palette.Dim, x + 12, y + 102, width - 24, 18, StringAlignment.Near);

            float bx = x + 12;
            bx += ui.Chip("open:" + i.Path, bx, y + 128, "Open", false, delegate { Launch(i.Path, null); }) + 6;
            if (i.Target.Length > 0 && !i.Broken)
                bx += ui.Chip("where:" + i.Path, bx, y + 128, "File location", false, delegate { Launch("explorer.exe", "/select,\"" + i.Target + "\""); }) + 6;
            float at = bx;
            bx += ui.Chip("class:" + i.Path, bx, y + 128, "Classify\u2026", false, delegate { ClassifyMenu(module, i, at, y + 152); }) + 6;
            float launchAt = bx;
            if (module.Kind == CatalogKind.Games)
                bx += ui.Chip("launcher:" + i.Path, bx, y + 128, "Launcher\u2026", false, delegate { LauncherMenu(module, i, launchAt, y + 152); }) + 6;
            if (i.DuplicateOf.Length > 0)
                ui.Chip("keep:" + i.Path, bx, y + 128, "Keep this", false, delegate { module.Retain(i); });

            string assigned;
            bool hasCustomIcon = module.ItemIcons.TryGetValue(i.Identity, out assigned);
            float iconY = y + 158;
            ui.Chip("itemicon:add:" + i.Path, x + 12, iconY, hasCustomIcon ? "Replace ICO" : "Add ICO", false, delegate { ImportItemIcon(module, i); });
            if (hasCustomIcon)
                ui.Chip("itemicon:reset:" + i.Path, x + 98, iconY, "Reset icon", false, delegate { ResetItemIcon(module, i); });
        }

        private void ImportItemIcon(CatalogModule module, ShortcutItem item)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose a custom application icon";
                dialog.Filter = "Windows icon files (*.ico)|*.ico";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string iconName = app.Icons.Import(dialog.FileName);
                    module.ItemIcons[item.Identity] = iconName;
                    bool appliedToShortcut = false;
                    if (ShortcutIcon.Supports(item.Path) && (item.Source == ShortcutItem.UserDesktop || item.Source == ShortcutItem.Organized))
                    {
                        if (!module.ItemIconOriginals.ContainsKey(item.Identity))
                            module.ItemIconOriginals[item.Identity] = ShortcutIcon.Read(item.Path);
                        ShortcutIcon.Apply(item.Path, app.Icons.ResolveFile(iconName));
                        FileInfo info = new FileInfo(item.Path);
                        item.Size = info.Length;
                        item.Mtime = info.LastWriteTimeUtc.Ticks;
                        item.IconLocation = app.Icons.ResolveFile(iconName) + ",0";
                        appliedToShortcut = true;
                    }
                    module.SaveSettings();
                    module.SaveItems();
                    ClearItemIcons();
                    banner = appliedToShortcut ? "Custom icon saved and applied to this shortcut."
                        : item.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            ? "Custom icon saved for this application in DexOrgan. EXE files are not modified."
                            : "Custom icon saved. It will be applied to the organized shortcut when supported.";
                }
                catch (Exception ex)
                {
                    banner = "Could not add icon: " + ex.Message;
                    app.Log(ex.ToString());
                }
            }
        }

        private void ResetItemIcon(CatalogModule module, ShortcutItem item)
        {
            try
            {
                string original;
                if (module.ItemIconOriginals.TryGetValue(item.Identity, out original) && File.Exists(item.Path) && ShortcutIcon.Supports(item.Path))
                {
                    ShortcutIcon.Restore(item.Path, original);
                    module.ItemIconOriginals.Remove(item.Identity);
                    FileInfo info = new FileInfo(item.Path);
                    item.Size = info.Length;
                    item.Mtime = info.LastWriteTimeUtc.Ticks;
                    item.IconLocation = original;
                }
                module.ItemIcons.Remove(item.Identity);
                module.SaveSettings();
                module.SaveItems();
                ClearItemIcons();
                banner = "Custom application icon removed.";
            }
            catch (Exception ex)
            {
                banner = "Could not restore the original icon: " + ex.Message;
                app.Log(ex.ToString());
            }
        }

        private void ImportCatalogCategoryIcon(CatalogModule module, string category)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose a custom category icon";
                dialog.Filter = "Windows icon files (*.ico)|*.ico";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    module.Icons[category] = app.Icons.Import(dialog.FileName);
                    module.SaveSettings();
                    UpdateIcons();
                    banner = "Custom icon assigned to " + category + ".";
                }
                catch (Exception ex)
                {
                    banner = "Could not add category icon: " + ex.Message;
                    app.Log(ex.ToString());
                }
            }
        }

        private void Launch(string file, string arguments)
        {
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(file);
                if (arguments != null) start.Arguments = arguments;
                Process.Start(start);
            }
            catch (Exception ex)
            {
                banner = "Could not open: " + ex.Message;
                app.Log(ex.ToString());
            }
        }

        private void LauncherMenu(CatalogModule module, ShortcutItem item, float x, float y)
        {
            string[] choices = new string[] { "None", "Steam", "Epic Games", "Ubisoft Connect", "EA App", "Battle.net", "GOG Galaxy", "Riot", "Rockstar", "Minecraft" };
            ShowMenu(x, y, choices, item.Launcher, delegate(string v)
            {
                item.Launcher = v == "None" ? "" : v;
                module.Launchers[item.Identity] = item.Launcher;
                module.SaveSettings();
                module.SaveItems();
            });
        }

        private void ClassifyMenu(CatalogModule module, ShortcutItem item, float x, float y)
        {
            string other = module.Kind == CatalogKind.Games ? "Move to Applications" : "Move to Games";
            List<string> choices = new List<string>(module.Categories);
            choices.Add(other);
            ShowMenu(x, y, choices, item.Category, delegate(string v)
            {
                if (v != other) { module.Classify(item, v); return; }
                CatalogKind kind = module.Kind == CatalogKind.Games ? CatalogKind.Applications : CatalogKind.Games;
                forcedKinds[item.Identity] = kind;
                File.WriteAllLines(KindsFile, forcedKinds.Select(p => p.Key.Replace('\t', ' ') + "\t" + (int)p.Value).ToArray(), new UTF8Encoding(false));
                CatalogModule to = Module(kind);
                string customIcon;
                if (module.ItemIcons.TryGetValue(item.Identity, out customIcon))
                {
                    to.ItemIcons[item.Identity] = customIcon;
                    module.ItemIcons.Remove(item.Identity);
                }
                string originalIcon;
                if (module.ItemIconOriginals.TryGetValue(item.Identity, out originalIcon))
                {
                    to.ItemIconOriginals[item.Identity] = originalIcon;
                    module.ItemIconOriginals.Remove(item.Identity);
                }
                module.SaveSettings();
                to.SaveSettings();
                module.Items.Remove(item);
                item.Kind = kind;
                item.Category = Recognizer.Fallback(kind);
                item.Role = kind == CatalogKind.Games ? "Game" : "Application";
                to.Items.Add(item);
                module.SaveItems();
                to.Arrange();
                to.SaveItems();
            });
        }

        private bool UsableCategory(CatalogModule module, string name)
        {
            if (Validator.IsValidName(name) && !module.Categories.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
            banner = "That name cannot be used.";
            return false;
        }

        private void ManageMenu(CatalogModule module, float x, float y)
        {
            string[] choices = new string[] { "Add category", "Rename filtered category", "Icon for filtered category", "Add ICO for filtered category", "Add recognition rule",
                "Clear recognition rules", "Edit my recognition records", "Rename desktop folder" };
            ShowMenu(x, y, choices, "", delegate(string choice)
            {
                bool filtered = itemFilter.Length > 0 && itemFilter != Recognizer.Fallback(module.Kind);
                if (choice == "Add category")
                    AskText("New category", "", delegate(string v)
                    {
                        if (!UsableCategory(module, v)) return;
                        module.Categories.Add(v);
                        module.SaveSettings();
                    });
                else if (choice == "Rename filtered category")
                {
                    if (!filtered) { banner = "First choose a category in the filter."; return; }
                    AskText("New name for " + itemFilter, itemFilter, delegate(string v)
                    {
                        if (!UsableCategory(module, v)) return;
                        module.RenameCategory(itemFilter, v);
                        itemFilter = v;
                    });
                }
                else if (choice == "Icon for filtered category")
                {
                    if (!filtered) { banner = "First choose a category in the filter."; return; }
                    string current;
                    module.Icons.TryGetValue(itemFilter, out current);
                    ShowMenu(x, y, app.Icons.Names(), current, delegate(string v)
                    {
                        module.Icons[itemFilter] = v;
                        module.SaveSettings();
                        banner = "Icon saved. It is shown when a shortcut has no icon of its own.";
                    });
                }
                else if (choice == "Add ICO for filtered category")
                {
                    if (!filtered) { banner = "First choose a category in the filter."; return; }
                    ImportCatalogCategoryIcon(module, itemFilter);
                }
                else if (choice == "Add recognition rule")
                    AskText("Rule: text=Category (searched in name, path, product, publisher)", "", delegate(string v)
                    {
                        string[] f = v.Split(new char[] { '=' }, 2);
                        string category = f.Length == 2 ? module.Categories.FirstOrDefault(c => string.Equals(c, f[1].Trim(), StringComparison.OrdinalIgnoreCase)) : null;
                        if (category == null || f[0].Trim().Length == 0) { banner = "Use text=Category with an existing category."; return; }
                        module.Rules.Insert(0, new string[] { f[0].Trim(), category });
                        module.SaveSettings();
                        banner = "Rule saved. It applies from the next scan.";
                    });
                else if (choice == "Clear recognition rules")
                {
                    module.Rules.Clear();
                    module.SaveSettings();
                    banner = "Rules cleared.";
                }
                else if (choice == "Edit my recognition records")
                {
                    if (!File.Exists(CustomFile))
                        File.WriteAllLines(CustomFile, new string[] { "# app|Category|Name+alias;exe+exe;publisher", "# game|Genre|title;title" }, Encoding.UTF8);
                    Launch("notepad.exe", "\"" + CustomFile + "\"");
                }
                else
                    AskText("Desktop folder name", module.RootName, delegate(string v)
                    {
                        CatalogModule another = Module(module.Kind == CatalogKind.Games ? CatalogKind.Applications : CatalogKind.Games);
                        if (!Validator.IsValidName(v) || string.Equals(v, another.RootName, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(v, Scanner.RootFolder, StringComparison.OrdinalIgnoreCase)) { banner = "That name cannot be used."; return; }
                        module.RootName = v;
                        module.SaveSettings();
                        banner = "New runs use Desktop\\" + v + ". Existing folders are not renamed.";
                    });
            });
        }
    }
}
