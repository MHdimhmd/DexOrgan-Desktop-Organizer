using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DexOrgan
{
    /// <summary>The data of one module (Applications or Games): items, categories, corrections and history.</summary>
    internal sealed class CatalogModule
    {
        public readonly CatalogKind Kind;
        public string RootName;
        public readonly List<string> Categories = new List<string>();
        public readonly List<string[]> Rules = new List<string[]>();      // text, category
        public readonly Dictionary<string, string> Fixes = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Keep = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Launchers = new Dictionary<string, string>();   // identity -> launcher
        public readonly Dictionary<string, string> Icons = new Dictionary<string, string>();       // category -> icon
        public readonly Dictionary<string, string> ItemIcons = new Dictionary<string, string>();   // item identity -> imported file: icon
        public readonly Dictionary<string, string> ItemIconOriginals = new Dictionary<string, string>(); // item identity -> original shortcut icon location
        public readonly string IconFilesDirectory;
        public List<ShortcutItem> Items = new List<ShortcutItem>();
        public readonly HistoryStore History;   // null when damaged
        public string Warning = "";

        private readonly string dir;

        public CatalogModule(string dataDir, CatalogKind kind)
        {
            Kind = kind;
            dir = Path.Combine(Path.Combine(dataDir, "catalog"), kind == CatalogKind.Games ? "games" : "apps");
            IconFilesDirectory = Path.Combine(dataDir, "icons");
            Directory.CreateDirectory(dir);
            RootName = kind.ToString();
            Categories.AddRange(kind == CatalogKind.Games ? Recognizer.GameCategories : Recognizer.ApplicationCategories);
            try { LoadSettings(); LoadItems(); }
            catch (Exception ex) { Warning = Kind + " data could not be read: " + ex.Message; }
            try { History = new HistoryStore(dir); }
            catch (Exception ex) { Warning = Kind + " history cannot be used, organizing is off: " + ex.Message; }
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static string EncodeCell(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static string DecodeCell(string value)
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }

        private static void WriteAtomic(string file, IEnumerable<string> lines)
        {
            string tmp = file + ".tmp";
            File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }

        private void LoadSettings()
        {
            string file = Path.Combine(dir, "settings.dat");
            if (!File.Exists(file)) return;
            List<string> categories = new List<string>();
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                if (f[0] == "ROOT" && f.Length == 2 && Validator.IsValidName(f[1])) RootName = f[1];
                else if (f[0] == "CAT" && f.Length == 2 && Validator.IsValidName(f[1])) categories.Add(f[1]);
                else if (f[0] == "RULE" && f.Length == 3) Rules.Add(new string[] { f[1], f[2] });
                else if (f[0] == "FIX" && f.Length == 3) Fixes[f[1]] = f[2];
                else if (f[0] == "KEEP" && f.Length == 3) Keep[f[1]] = f[2];
                else if (f[0] == "LAUNCH" && f.Length == 3) Launchers[f[1]] = f[2];
                else if (f[0] == "ICON" && f.Length == 3) Icons[f[1]] = f[2];
                else if (f[0] == "ITEMICON" && f.Length == 3)
                {
                    try { ItemIcons[DecodeCell(f[1])] = f[2]; } catch (FormatException) { }
                }
                else if (f[0] == "ITEMICON_ORIGINAL" && f.Length == 3)
                {
                    try { ItemIconOriginals[DecodeCell(f[1])] = DecodeCell(f[2]); } catch (FormatException) { }
                }
            }
            if (categories.Count == 0) return;
            Categories.Clear();
            Categories.AddRange(categories);
            if (Kind == CatalogKind.Applications) Categories.Remove(Recognizer.Uncategorized);   // the old name of "Other"
            if (!Categories.Contains(Recognizer.Fallback(Kind))) Categories.Add(Recognizer.Fallback(Kind));
        }

        public void SaveSettings()
        {
            List<string> lines = new List<string>();
            lines.Add("ROOT\t" + RootName);
            lines.AddRange(Categories.Select(c => "CAT\t" + c));
            lines.AddRange(Rules.Select(r => "RULE\t" + Clean(r[0]) + "\t" + r[1]));
            lines.AddRange(Fixes.Select(p => "FIX\t" + Clean(p.Key) + "\t" + p.Value));
            lines.AddRange(Keep.Select(p => "KEEP\t" + Clean(p.Key) + "\t" + p.Value));
            lines.AddRange(Launchers.Select(p => "LAUNCH\t" + Clean(p.Key) + "\t" + p.Value));
            lines.AddRange(Icons.Select(p => "ICON\t" + p.Key + "\t" + p.Value));
            lines.AddRange(ItemIcons.Select(p => "ITEMICON\t" + EncodeCell(p.Key) + "\t" + p.Value));
            lines.AddRange(ItemIconOriginals.Select(p => "ITEMICON_ORIGINAL\t" + EncodeCell(p.Key) + "\t" + EncodeCell(p.Value)));
            WriteAtomic(Path.Combine(dir, "settings.dat"), lines);
        }

        private void LoadItems()
        {
            string file = Path.Combine(dir, "items.dat");
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                if (f.Length != 21) continue;
                ShortcutItem i = new ShortcutItem();
                i.Path = f[0]; i.Name = f[1];
                i.Source = int.Parse(f[2], CultureInfo.InvariantCulture);
                i.Size = long.Parse(f[3], CultureInfo.InvariantCulture);
                i.Mtime = long.Parse(f[4], CultureInfo.InvariantCulture);
                i.Target = f[5]; i.Arguments = f[6]; i.WorkingDir = f[7]; i.Url = f[8];
                i.Product = f[9]; i.Company = f[10]; i.Description = f[11];
                i.Broken = f[12] == "1";
                i.Category = f[13];
                i.Confidence = int.Parse(f[14], CultureInfo.InvariantCulture);
                i.Role = f[15]; i.Launcher = f[16]; i.DuplicateOf = f[17];
                i.IconLocation = f[18]; i.OriginalName = f[19]; i.Version = f[20];
                i.Kind = Kind;
                Items.Add(i);
            }
        }

        public void SaveItems()
        {
            WriteAtomic(Path.Combine(dir, "items.dat"), Items.Select(i => string.Join("\t", new string[] {
                Clean(i.Path), Clean(i.Name), i.Source.ToString(CultureInfo.InvariantCulture), i.Size.ToString(CultureInfo.InvariantCulture),
                i.Mtime.ToString(CultureInfo.InvariantCulture), Clean(i.Target), Clean(i.Arguments), Clean(i.WorkingDir), Clean(i.Url),
                Clean(i.Product), Clean(i.Company), Clean(i.Description), i.Broken ? "1" : "0", i.Category,
                i.Confidence.ToString(CultureInfo.InvariantCulture), i.Role, i.Launcher, Clean(i.DuplicateOf),
                Clean(i.IconLocation), Clean(i.OriginalName), Clean(i.Version) })));
        }

        /// <summary>User rules and manual corrections override the built-in recognition.</summary>
        private void ApplyUserChoices(ShortcutItem item)
        {
            string haystack = (item.Name + "\n" + item.Target + "\n" + item.Product + "\n" + item.Company).ToLowerInvariant();
            foreach (string[] rule in Rules)
                if (rule[0].Length > 0 && haystack.Contains(rule[0].ToLowerInvariant())) { item.Category = rule[1]; item.Confidence = 100; break; }
            string fix;
            if (Fixes.TryGetValue(item.Identity, out fix)) { item.Category = fix; item.Confidence = 100; }
            string launcher;
            if (Launchers.TryGetValue(item.Identity, out launcher)) item.Launcher = launcher;
            if (!Categories.Contains(item.Category)) item.Category = Recognizer.Fallback(Kind);
        }

        /// <summary>A game started plainly is also the same game as any other plain shortcut with its title.</summary>
        private static string TitleKey(ShortcutItem i)
        {
            bool plain = i.Url.Length > 0 || i.Arguments.Trim().Length == 0 || Regex.IsMatch(i.Arguments.Trim(), @"^-applaunch \d+$");
            return i.Role == "Game" && plain ? "title:" + Recognizer.Normalize(i.Name) : "";
        }

        private List<List<ShortcutItem>> Groups()
        {
            List<List<ShortcutItem>> groups = new List<List<ShortcutItem>>();
            Dictionary<string, List<ShortcutItem>> index = new Dictionary<string, List<ShortcutItem>>();
            foreach (ShortcutItem item in Items)
            {
                string identity = item.Identity, title = TitleKey(item);
                List<ShortcutItem> a, b;
                index.TryGetValue(identity, out a);
                b = null;
                if (title.Length > 0) index.TryGetValue(title, out b);
                List<ShortcutItem> group = a ?? b;
                if (group == null) { group = new List<ShortcutItem>(); groups.Add(group); }
                if (a != null && b != null && a != b)
                {
                    group.AddRange(b);
                    groups.Remove(b);
                    foreach (string key in index.Keys.ToList()) if (index[key] == b) index[key] = group;
                }
                group.Add(item);
                index[identity] = group;
                if (title.Length > 0) index[title] = group;
            }
            return groups;
        }

        private bool Chosen(ShortcutItem item)
        {
            string path;
            return Keep.TryGetValue(item.Identity, out path) && path == item.Path;
        }

        /// <summary>Marks duplicates and chooses which shortcuts are selected by default.</summary>
        public void Arrange()
        {
            foreach (List<ShortcutItem> group in Groups())
            {
                ShortcutItem keeper = group.OrderByDescending(i => Chosen(i)).ThenBy(i => i.Broken).ThenBy(i => i.Source).First();
                foreach (ShortcutItem i in group)
                {
                    i.DuplicateOf = i == keeper ? "" : keeper.Path;
                    // Everything on the Desktop is moved, duplicates and broken ones too.
                    i.Selected = i.Source <= ShortcutItem.PublicDesktop
                        || (i == keeper && !i.Broken && i.Category != Recognizer.Fallback(Kind));
                }
            }
            Items = Items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Source).ToList();
        }

        /// <summary>Makes this shortcut the retained one of its duplicate group.</summary>
        public void Retain(ShortcutItem item)
        {
            foreach (List<ShortcutItem> group in Groups())
                if (group.Contains(item))
                    foreach (ShortcutItem other in group) Keep.Remove(other.Identity);
            Keep[item.Identity] = item.Path;
            SaveSettings();
            Arrange();
            SaveItems();
        }

        /// <summary>Takes this module's items out of a fresh discovery.</summary>
        public void Accept(IEnumerable<ShortcutItem> found)
        {
            Items = found.Where(i => i.Kind == Kind).ToList();
            foreach (ShortcutItem i in Items) ApplyUserChoices(i);
            Arrange();
            SaveItems();
        }

        /// <summary>A null category forgets the correction.</summary>
        public void Classify(ShortcutItem item, string category)
        {
            Fixes[item.Identity] = category;
            item.Category = category;
            item.Confidence = 100;
            item.Selected = true;
            SaveSettings();
            SaveItems();
        }

        public void RenameCategory(string from, string to)
        {
            int at = Categories.IndexOf(from);
            if (at < 0 || from == Recognizer.Fallback(Kind)) return;
            Categories[at] = to;
            foreach (string[] r in Rules) if (r[1] == from) r[1] = to;
            foreach (string key in Fixes.Keys.ToList()) if (Fixes[key] == from) Fixes[key] = to;
            foreach (ShortcutItem i in Items) if (i.Category == from) i.Category = to;
            string icon;
            if (Icons.TryGetValue(from, out icon)) { Icons.Remove(from); Icons[to] = icon; }
            SaveSettings();
            SaveItems();
        }
    }
}
