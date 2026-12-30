using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DexOrgan
{
    internal sealed class PlanEntry
    {
        public string Source;
        public string DestDir;
        public string Category;
        public string Sub;
        public long Size;
        public long Mtime;
        public bool Renamed;          // the name is taken at the destination
        public string Target = "";    // what a shortcut points to
    }

    internal sealed class KeptItem
    {
        public string Name;
        public string Reason;
        public KeptItem(string name, string reason) { Name = name; Reason = reason; }
    }

    internal sealed class ScanResult
    {
        public const int ClutteredFrom = 20;
        public string Desktop;
        public List<PlanEntry> Moves = new List<PlanEntry>();
        public List<KeptItem> Kept = new List<KeptItem>();
        public List<string> NewFolders = new List<string>();
        public int Organized;         // files already inside Desktop\Folders
        public int Unknown;
        public long Bytes;            // size of the loose files on the Desktop

        public int Total { get { return Moves.Count + Kept.Count; } }

        /// <summary>Organized files / (organized files + files waiting to be organized).</summary>
        public int Percent
        {
            get
            {
                int all = Organized + Moves.Count;
                return all == 0 ? 100 : Organized * 100 / all;
            }
        }

        public string Status
        {
            get
            {
                if (Moves.Count == 0) return "Desktop is organized";
                return Moves.Count < ClutteredFrom ? "Desktop needs organization" : "Desktop is heavily cluttered";
            }
        }
    }

    internal static class Scanner
    {
        public const string RootFolder = "Folders";
        public const string UserFolders = "My Folders";

        private static PlanEntry Folder(string desktop, string path, Config config, out string reason)
        {
            reason = "folder (stays)";
            // Never our own folders, and never the folder this program is running from.
            if (!config.Everything || config.Skip.Contains(Path.GetFileName(path))) return null;
            if (AppDomain.CurrentDomain.BaseDirectory.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)) return null;
            PlanEntry e = new PlanEntry();
            e.Source = path;
            e.Category = UserFolders;
            e.Sub = "";
            e.DestDir = Path.Combine(Path.Combine(desktop, RootFolder), UserFolders);
            e.Mtime = Directory.GetLastWriteTimeUtc(path).Ticks;
            if (!config.CreateFolders && !Directory.Exists(e.DestDir)) { reason = "folder creation is off"; return null; }
            return e;
        }

        public static string DestinationFor(string desktop, Rule rule)
        {
            return Path.Combine(Path.Combine(Path.Combine(desktop, RootFolder), rule.Category), rule.Sub);
        }

        /// <summary>Looks at one item. Returns a plan entry, or null and the reason it stays.</summary>
        public static PlanEntry Inspect(string desktop, string path, Config config, out string reason)
        {
            reason = "cannot read";
            try
            {
                FileAttributes a = File.GetAttributes(path);
                string name = Path.GetFileName(path);
                string lower = name.ToLowerInvariant();
                if ((a & FileAttributes.ReparsePoint) != 0) { reason = "link or cloud placeholder"; return null; }
                if ((a & FileAttributes.Directory) != 0)
                {
                    if ((a & (FileAttributes.Hidden | FileAttributes.System)) != 0) { reason = "hidden or system"; return null; }
                    return Folder(desktop, path, config, out reason);
                }
                if (lower == "desktop.ini" || lower == "thumbs.db" || lower.StartsWith("~$")) { reason = "protected name"; return null; }
                if ((a & (FileAttributes.Hidden | FileAttributes.System)) != 0) { reason = "hidden or system"; return null; }

                FileInfo info = new FileInfo(path);
                FileFacts facts = new FileFacts();
                facts.Name = name;
                facts.Size = info.Length;
                facts.AgeDays = (int)Math.Max(0, (DateTime.UtcNow - info.LastWriteTimeUtc).TotalDays);
                Rule rule = Categorizer.Classify(config, facts, out reason);
                string ext = Path.GetExtension(lower);
                // Programs and shortcuts belong to the Applications and Games modules.
                // Only genuinely unrecognized types go to Other. Protected executables,
                // disabled rules/categories and disabled shortcuts must remain untouched.
                if (rule == null && config.Everything && reason == "unknown type"
                    && !Categorizer.IsExecutable(ext) && ext != ".lnk" && ext != ".url")
                {
                    Category other = config.Find("Other");
                    SubCategory unknown = other == null ? null : other.Subs.FirstOrDefault(x => x.Name == "Unknown Files");
                    if (other != null && other.Enabled && unknown != null)
                    {
                        rule = new Rule();
                        rule.Category = other.Name;
                        rule.Sub = unknown.Name;
                    }
                    else reason = "Other category or its Unknown Files folder is unavailable";
                }
                if (rule == null) return null;

                PlanEntry e = new PlanEntry();
                e.Source = path;
                e.DestDir = DestinationFor(desktop, rule);
                e.Category = rule.Category;
                e.Sub = rule.Sub;
                e.Size = info.Length;
                e.Mtime = info.LastWriteTimeUtc.Ticks;
                if (!config.CreateFolders && !Directory.Exists(e.DestDir)) { reason = "folder creation is off"; return null; }
                return e;
            }
            catch (IOException ex) { reason = ex.Message; }
            catch (UnauthorizedAccessException ex) { reason = ex.Message; }
            catch (ArgumentException ex) { reason = ex.Message; }
            catch (NotSupportedException ex) { reason = ex.Message; }
            return null;
        }

        private static int CountFiles(string root)
        {
            int count = 0;
            Stack<string> pending = new Stack<string>();
            if (Directory.Exists(root)) pending.Push(root);
            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                if (Path.GetFileName(dir) == UserFolders) continue;   // the user's own folders are not counted
                try
                {
                    foreach (string file in Directory.EnumerateFiles(dir))
                        if (!string.Equals(Path.GetFileName(file), "desktop.ini", StringComparison.OrdinalIgnoreCase)) count++;
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                        if (!Validator.IsLink(sub)) pending.Push(sub);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return count;
        }

        /// <summary>Reads the top level of the Desktop. Never changes anything.</summary>
        public static ScanResult Scan(string desktop, Config config)
        {
            ScanResult result = new ScanResult();
            result.Desktop = desktop;
            foreach (string path in Directory.EnumerateFileSystemEntries(desktop).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase))
            {
                string reason;
                PlanEntry e = Inspect(desktop, path, config, out reason);
                try
                {
                    FileInfo info = new FileInfo(path);
                    if (info.Exists) result.Bytes += info.Length;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }

                if (e == null)
                {
                    result.Kept.Add(new KeptItem(Path.GetFileName(path), reason));
                    if (reason == "unknown type") result.Unknown++;
                    continue;
                }
                e.Renamed = File.Exists(Path.Combine(e.DestDir, Path.GetFileName(path)));
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) e.Target = Shortcuts.TargetName(path);
                result.Moves.Add(e);
                if (!Directory.Exists(e.DestDir))
                {
                    string relative = e.DestDir.Substring(desktop.TrimEnd('\\').Length + 1);
                    if (!result.NewFolders.Contains(relative)) result.NewFolders.Add(relative);
                }
            }
            result.Organized = CountFiles(Path.Combine(desktop, RootFolder));
            return result;
        }
    }
}
