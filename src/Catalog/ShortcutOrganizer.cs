using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DexOrgan
{
    internal sealed class ShortcutStep
    {
        public ShortcutItem Item;
        public string DestDir;
        public bool Copy;   // Start Menu and Public Desktop originals stay where they are
    }

    /// <summary>Moves desktop shortcuts and loose executable files. Installed program folders are never scanned.</summary>
    internal static class ShortcutOrganizer
    {
        public static List<ShortcutStep> Plan(string desktop, CatalogModule module)
        {
            List<ShortcutStep> steps = new List<ShortcutStep>();
            foreach (ShortcutItem i in module.Items)
            {
                if (!i.Selected) continue;
                string dir = Path.Combine(Path.Combine(desktop, module.RootName), i.Category);
                if (string.Equals(Path.GetDirectoryName(i.Path), dir, StringComparison.OrdinalIgnoreCase)) continue;
                ShortcutStep s = new ShortcutStep();
                s.Item = i;
                s.DestDir = dir;
                s.Copy = i.Source > ShortcutItem.PublicDesktop;
                steps.Add(s);
            }
            return steps;
        }

        private static bool IsShortcut(string path)
        {
            return path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }

        private static string CopyUnique(string source, string dir, Action<string> intent)
        {
            string name = Path.GetFileNameWithoutExtension(source), ext = Path.GetExtension(source);
            for (int n = 1; n < 1000; n++)
            {
                string target = Path.Combine(dir, n == 1 ? name + ext : name + " (" + n + ")" + ext);
                if (target.Length > Validator.MaxPath) throw new PathTooLongException("The destination path is too long.");
                if (File.Exists(target) || Directory.Exists(target)) continue;
                intent(target);
                File.Copy(source, target, false);
                return target;
            }
            throw new IOException("No free file name.");
        }

        public static Report Apply(string desktop, CatalogModule module, List<ShortcutStep> steps, bool approved, Func<bool> cancel, Action<string> progress)
        {
            if (!approved) throw new InvalidOperationException("The plan is not approved.");
            if (module.History == null) throw new InvalidOperationException("History is not available.");
            HistoryStore history = module.History;
            Report report = new Report();
            string txn = Guid.NewGuid().ToString("N");
            int done = 0;
            foreach (ShortcutStep step in steps)
            {
                if (cancel != null && cancel()) { report.Messages.Add("Stopped before finishing."); break; }
                ShortcutItem item = step.Item;
                if (progress != null) progress("Organizing " + module.Kind + ": " + (++done) + " of " + steps.Count);
                if (!IsShortcut(item.Path) || !Validator.SameFile(item.Path, item.Size, item.Mtime))
                {
                    report.Skipped++;
                    report.Messages.Add("Skipped (changed since the scan): " + item.Name);
                    continue;
                }
                HistoryEntry entry = null;
                Action<string> intent = delegate(string target)
                {
                    if (entry == null)
                    {
                        entry = history.Add(txn, item.Path, target, item.Size, item.Mtime);
                        entry.Type = step.Copy ? "Copy" : "Move";
                    }
                    entry.Dest = target;
                    history.Save();
                };
                try
                {
                    // Preserve the original Shell icon only for shortcuts with a custom icon.
                    string customIcon;
                    bool hasCustomIcon = module.ItemIcons.TryGetValue(item.Identity, out customIcon)
                        && customIcon.StartsWith("file:", StringComparison.Ordinal);
                    if (hasCustomIcon && ShortcutIcon.Supports(item.Path) && !module.ItemIconOriginals.ContainsKey(item.Identity))
                    {
                        module.ItemIconOriginals[item.Identity] = ShortcutIcon.Read(item.Path);
                        module.SaveSettings();
                    }
                    Organizer.EnsureFolder(desktop, step.DestDir);
                    string final;
                    if (step.Copy) final = CopyUnique(item.Path, step.DestDir, intent);
                    else
                    {
                        try { final = Organizer.MoveUnique(item.Path, step.DestDir, Path.GetFileName(item.Path), intent); }
                        catch (IOException)
                        {
                            // The shared Desktop usually needs administrator rights to remove a file.
                            if (item.Source != ShortcutItem.PublicDesktop) throw;
                            final = CopyUnique(item.Path, step.DestDir, intent);
                            entry.Type = "Copy";
                            report.Messages.Add(item.Name + ": copied only. Removing it from the shared Desktop needs administrator rights.");
                        }
                    }
                    if (!Validator.SameFile(final, item.Size, item.Mtime)) throw new IOException("The result could not be verified.");
                    if (ShortcutIcon.Supports(final) && hasCustomIcon)
                    {
                        try
                        {
                            string iconPath = Path.Combine(module.IconFilesDirectory, Path.GetFileName(customIcon.Substring(5)));
                            if (!File.Exists(iconPath)) throw new FileNotFoundException("The selected custom application icon is missing.", iconPath);
                            ShortcutIcon.Apply(final, iconPath);
                            FileInfo iconInfo = new FileInfo(final);
                            item.Size = iconInfo.Length;
                            item.Mtime = iconInfo.LastWriteTimeUtc.Ticks;
                            entry.Size = item.Size;
                            entry.Mtime = item.Mtime;
                            item.IconLocation = iconPath + ",0";
                        }
                        catch (Exception iconError)
                        {
                            // Icon failure must not turn a verified file move into a failed transaction.
                            report.Messages.Add(item.Name + ": custom icon was not applied: " + iconError.Message);
                        }
                    }
                    entry.Status = HistoryEntry.Completed;
                    item.Path = final;
                    item.Source = ShortcutItem.Organized;
                    item.Selected = false;
                    report.Moved++;
                }
                catch (Exception ex)
                {
                    report.Failed++;
                    report.Messages.Add(item.Name + ": " + ex.Message);
                    if (entry != null) { entry.Status = HistoryEntry.Failed; entry.Error = ex.Message; }
                }
                if (entry != null) history.Save();
            }
            module.SaveItems();
            return report;
        }

        /// <summary>The newest run that can still be rolled back, or null.</summary>
        public static string LastRun(CatalogModule module)
        {
            if (module.History == null) return null;
            HistoryEntry e = module.History.Entries.LastOrDefault(x => x.Status == HistoryEntry.Completed);
            return e == null ? null : e.Txn;
        }

        public static Report Rollback(string desktop, CatalogModule module, string txn)
        {
            Report report = new Report();
            List<HistoryEntry> list = module.History.Of(txn);
            list.Reverse();
            foreach (HistoryEntry e in list)
            {
                if (e.Status != HistoryEntry.Completed) continue;
                try
                {
                    if (!File.Exists(e.Dest))
                    {
                        report.Missing++;
                        report.Messages.Add("Missing, cannot restore: " + e.Dest);
                        e.Status = HistoryEntry.Missing;
                    }
                    else if (e.Type == "Copy")
                    {
                        // Only our own unchanged copy is removed, and only while the original exists.
                        if (!File.Exists(e.Source) || (!Validator.SameFile(e.Dest, e.Size, e.Mtime) && !IconSkin.IsSkinned(e.Dest)))
                        {
                            report.Skipped++;
                            report.Messages.Add("Kept (changed, or the original is gone): " + e.Dest);
                            continue;
                        }
                        File.Delete(e.Dest);
                        ShortcutItem copiedItem = module.Items.FirstOrDefault(i => string.Equals(i.Path, e.Dest, StringComparison.OrdinalIgnoreCase));
                        if (copiedItem != null && module.ItemIconOriginals.Remove(copiedItem.Identity)) module.SaveSettings();
                        e.Status = HistoryEntry.Restored;
                        report.Moved++;
                    }
                    else
                    {
                        ShortcutItem mapped = module.Items.FirstOrDefault(i => string.Equals(i.Path, e.Dest, StringComparison.OrdinalIgnoreCase));
                        string originalIcon;
                        if (mapped != null && ShortcutIcon.Supports(e.Dest)
                            && module.ItemIconOriginals.TryGetValue(mapped.Identity, out originalIcon))
                        {
                            ShortcutIcon.Restore(e.Dest, originalIcon);
                            module.ItemIconOriginals.Remove(mapped.Identity);
                            module.SaveSettings();
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(e.Source));
                        HistoryEntry current = e;
                        Organizer.MoveUnique(e.Dest, Path.GetDirectoryName(e.Source), Path.GetFileName(e.Source), delegate(string target)
                        {
                            current.RestoreTo = target;
                            module.History.Save();
                        });
                        e.Status = HistoryEntry.Restored;
                        report.Moved++;
                    }
                    RemoveEmpty(desktop, module.RootName, Path.GetDirectoryName(e.Dest));
                }
                catch (Exception ex)
                {
                    e.Error = ex.Message;
                    report.Failed++;
                    report.Messages.Add(Path.GetFileName(e.Dest) + ": " + ex.Message);
                }
                module.History.Save();
            }
            return report;
        }

        /// <summary>Removes an emptied category folder and then an emptied root folder.</summary>
        private static void RemoveEmpty(string desktop, string rootName, string dir)
        {
            string root = Path.Combine(desktop, rootName);
            foreach (string folder in new string[] { dir, root })
            {
                if (!folder.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                if (!Directory.Exists(folder)) continue;
                // Our own icon file does not count as content.
                if (Directory.EnumerateFileSystemEntries(folder).All(p => Path.GetFileName(p).ToLowerInvariant() == "desktop.ini")) FolderIcons.Remove(folder);
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder, false);
            }
        }

        /// <summary>Settles entries a crash left unfinished. Touches no file.</summary>
        public static void Recover(CatalogModule module)
        {
            if (module.History == null) return;
            bool changed = false;
            foreach (HistoryEntry e in module.History.Entries)
            {
                if (e.Status == HistoryEntry.Pending)
                {
                    bool done = Validator.SameFile(e.Dest, e.Size, e.Mtime) && (e.Type == "Copy" || !File.Exists(e.Source));
                    e.Status = done ? HistoryEntry.Completed : HistoryEntry.Failed;
                    changed = true;
                }
                else if (e.Status == HistoryEntry.Completed && e.Type == "Move" && e.RestoreTo.Length > 0
                    && !File.Exists(e.Dest) && File.Exists(e.RestoreTo))
                {
                    e.Status = HistoryEntry.Restored;
                    changed = true;
                }
            }
            if (changed) module.History.Save();
        }
    }
}
