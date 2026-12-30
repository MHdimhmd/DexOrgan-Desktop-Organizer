using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace DexOrgan
{
    internal sealed class ScanPlace
    {
        public string Folder;
        public int Source;
        public bool Deep;
        public ScanPlace(string folder, int source, bool deep) { Folder = folder; Source = source; Deep = deep; }
    }

    internal sealed class DiscoveryResult
    {
        public List<ShortcutItem> Items = new List<ShortcutItem>();
        public List<string> Problems = new List<string>();
        public int Ignored;   // uninstallers, help files, web links, documents
    }

    /// <summary>Reads shortcuts. It never starts a program and never changes a file.</summary>
    internal static class Discovery
    {
        private static readonly Regex Noise = new Regex(@"\b(uninstall|uninstaller for|read ?me|help|documentation|release notes|license|manual|website|web site)\b", RegexOptions.IgnoreCase);

        public static DiscoveryResult Run(IList<ScanPlace> places, IDictionary<string, ShortcutItem> known,
            IDictionary<string, CatalogKind> kinds, Func<bool> cancel, Action<string> progress)
        {
            DiscoveryResult result = new DiscoveryResult();
            if (progress != null) progress("Discovering shortcuts...");
            List<KeyValuePair<string, int>> files = Find(places, result, cancel);
            int done = 0;
            foreach (KeyValuePair<string, int> pair in files)
            {
                if (cancel != null && cancel()) break;
                string file = pair.Key;
                if (progress != null && done++ % 10 == 0)
                    progress("Resolving, reading metadata, recognizing: " + done + " of " + files.Count);
                try
                {
                    ShortcutItem item = Read(file, pair.Value, known);
                    if (item == null) { result.Ignored++; continue; }
                    Recognizer.Recognize(item);
                    if (Noise.IsMatch(item.Name))   // uninstallers and help files are not the program itself
                    {
                        item.Kind = CatalogKind.Applications;
                        item.Category = Recognizer.Other;
                        item.Role = "Unknown";
                    }
                    CatalogKind forced;
                    if (kinds.TryGetValue(item.Identity, out forced) && forced != item.Kind)
                    {
                        item.Kind = forced;
                        item.Category = Recognizer.Fallback(forced);
                        item.Role = forced == CatalogKind.Games ? "Game" : "Application";
                    }
                    result.Items.Add(item);
                }
                catch (Exception ex)
                {
                    result.Problems.Add(file + ": " + ex.Message); // the shortcut stays where it is
                }
            }
            return result;
        }

        private static List<KeyValuePair<string, int>> Find(IList<ScanPlace> places, DiscoveryResult result, Func<bool> cancel)
        {
            List<KeyValuePair<string, int>> files = new List<KeyValuePair<string, int>>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ScanPlace place in places)
            {
                if (string.IsNullOrEmpty(place.Folder) || !Directory.Exists(place.Folder)) continue;
                Stack<string> pending = new Stack<string>();
                pending.Push(place.Folder);
                while (pending.Count > 0)
                {
                    if (cancel != null && cancel()) return files;
                    string folder = pending.Pop();
                    try
                    {
                        foreach (string file in Directory.GetFiles(folder))
                        {
                            bool shortcut = file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".url", StringComparison.OrdinalIgnoreCase);
                            // Loose programs: on the Desktop itself, or directly in one of our category folders.
                            bool program = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                && (place.Source == ShortcutItem.UserDesktop || place.Source == ShortcutItem.PublicDesktop
                                    || (place.Source == ShortcutItem.Organized && string.Equals(Path.GetDirectoryName(folder), place.Folder, StringComparison.OrdinalIgnoreCase)))
                                && !IsSelf(file);
                            if (!shortcut && !program) continue;
                            if (seen.Add(file)) files.Add(new KeyValuePair<string, int>(file, place.Source));
                        }
                        if (place.Deep)
                            foreach (string sub in Directory.GetDirectories(folder))
                                if (!Validator.IsLink(sub)) pending.Push(sub);
                    }
                    catch (IOException ex) { result.Problems.Add(folder + ": " + ex.Message); }
                    catch (UnauthorizedAccessException ex) { result.Problems.Add(folder + ": " + ex.Message); }
                }
            }
            return files;
        }

        private static bool IsSelf(string file)
        {
            Assembly self = Assembly.GetEntryAssembly();
            return self != null && string.Equals(self.Location, file, StringComparison.OrdinalIgnoreCase);
        }

        private static ShortcutItem Read(string file, int source, IDictionary<string, ShortcutItem> known)
        {
            FileInfo info = new FileInfo(file);
            ShortcutItem item = new ShortcutItem();
            item.Path = file;
            item.Name = Path.GetFileNameWithoutExtension(file);
            item.Source = source;
            item.Size = info.Length;
            item.Mtime = info.LastWriteTimeUtc.Ticks;
            bool onDesktop = source <= ShortcutItem.PublicDesktop;   // there, nothing is left behind
            if (!onDesktop && Noise.IsMatch(item.Name)) return null;

            ShortcutItem old;
            if (known.TryGetValue(file, out old) && old.Size == item.Size && old.Mtime == item.Mtime)
            {
                // Unchanged since the last scan: no need to open it or the program again.
                item.Target = old.Target; item.Arguments = old.Arguments; item.WorkingDir = old.WorkingDir; item.Url = old.Url;
                item.Product = old.Product; item.Company = old.Company; item.Description = old.Description;
                item.IconLocation = old.IconLocation; item.OriginalName = old.OriginalName; item.Version = old.Version;
            }
            else if (file.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                string line = File.ReadAllLines(file).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase));
                item.Url = line == null ? "" : line.Substring(4).Trim();
            }
            else if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                item.Target = file;
            }
            else
            {
                ShellLink.Read(file, out item.Target, out item.Arguments, out item.WorkingDir, out item.IconLocation);
            }

            // Ordinary web links are not applications.
            if (!onDesktop && file.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && Recognizer.GameId("", "", item.Url).Length == 0) return null;

            if (item.Target.Length > 0)
            {
                bool program = item.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                if (!onDesktop && (!program || Path.GetFileName(item.Target).StartsWith("unins", StringComparison.OrdinalIgnoreCase))) return null;
                bool local = item.Target.Length > 2 && item.Target[1] == ':';
                item.Broken = local && !File.Exists(item.Target) && !Directory.Exists(item.Target);
                if (local && program && !item.Broken && item.Product.Length == 0 && item.Company.Length == 0)
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(item.Target);
                    item.Product = v.ProductName ?? "";
                    item.Company = v.CompanyName ?? "";
                    item.Description = v.FileDescription ?? "";
                    item.OriginalName = v.OriginalFilename ?? "";
                    item.Version = v.ProductVersion ?? "";
                }
            }
            return item;
        }
    }
}
