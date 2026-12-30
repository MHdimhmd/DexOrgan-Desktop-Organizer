// Console test runner. Build and run with tests\build_tests.bat.
// "TestRunner.exe --measure ..\dist\DexOrgan.exe" measures the real application.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace DexOrgan
{
    internal static class TestRunner
    {
        private const string RegistryKey = @"Software\DexOrgan\TestRunner";
        private static int failures;
        private static string root;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
            if (!ok) failures++;
        }

        private static string NewDesktop()
        {
            string desktop = Path.Combine(root, Guid.NewGuid().ToString("N").Substring(0, 8), "Desktop");
            Directory.CreateDirectory(desktop);
            return desktop;
        }

        // Path.Combine with several parts, on .NET 4.0 as well.
        private static string P(params string[] parts) { return Path.Combine(parts); }

        private static void Put(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }

        private static bool Has(string path, string content)
        {
            return File.Exists(path) && File.ReadAllText(path) == content;
        }

        private static Rule Classify(Config c, string name, long size)
        {
            FileFacts f = new FileFacts();
            f.Name = name;
            f.Size = size;
            string reason;
            return Categorizer.Classify(c, f, out reason);
        }

        private static string SubOf(string name)
        {
            Rule r = Classify(Config.Defaults(), name, 10);
            return r == null ? null : r.Sub;
        }

        private static bool IsV150Rule(Rule r)
        {
            string ext = r.Extensions.Trim().ToLowerInvariant();
            string target = r.Category + "|" + r.Sub;
            switch (target)
            {
                case "University|Assignments": case "University|Research": case "University|Notes":
                    return ext == ".pdf .doc .docx .txt .md .rtf .odt .ppt .pptx .epub";
                case "University|Books": return ext == ".epub .mobi .djvu";
                case "Media|Photos": case "My Media|Photos": return ext == ".jpg .jpeg .png .gif .bmp .webp .heic .tif .tiff .raw .svg";
                case "Media|Videos": case "My Media|Videos": return ext == ".mp4 .mkv .avi .mov .wmv .webm .m4v";
                case "Media|Music": case "My Media|Music": return ext == ".mp3 .wav .flac .aac .ogg .m4a .wma";
                case "Documents|PDF": return ext == ".pdf";
                case "Documents|Text": return ext == ".txt .md .log .csv";
                case "Documents|Other Documents": return ext == ".rtf .odt .ods .odp .xps";
                case "Office|Word": return ext == ".doc .docx .dotx";
                case "Office|Excel": return ext == ".xls .xlsx .xlsm";
                case "Office|PowerPoint": return ext == ".ppt .pptx";
                case "Programming|Source Code": return ext == ".c .cpp .cc .h .hpp .cs .java .py .rs .go .ts .html .css .json .xml .yaml .yml .sql .kt .swift .rb .php";
                case "Programming|Projects": return ext == ".sln .vcxproj .csproj .code-workspace";
                case "Archives|ZIP": return ext == ".zip";
                case "Archives|RAR": return ext == ".rar";
                case "Archives|7Z": return ext == ".7z";
                case "Applications|Shortcuts": return ext == ".lnk .url";
                default: return false;
            }
        }

        private static Report Apply(Organizer organizer, string desktop, Config config)
        {
            return organizer.Apply(Scanner.Scan(desktop, config), config, true, null, null);
        }

        private static void Categorization()
        {
            Check(SubOf("a.JPG") == "Photos", "extension, any case");
            Check(SubOf("x.pdf") == "PDF" && SubOf("b.docx") == "Word", "documents");
            Check(SubOf("Homework3.docx") == "Assignments" && SubOf("LectureNotes.pdf") == "Notes", "keywords");
            Check(SubOf("wallpaper.pdf") == "PDF" && SubOf("newspaper.txt") == "Text", "keywords are whole words");
            Check(SubOf("setup.exe") == null && SubOf("driver.sys") == null, "programs and system drivers stay protected");
            Check(SubOf("run.ps1") == "Scripts & Config", "script files get a programming category");
            Check(SubOf("z.weird") == null && SubOf("noext") == null, "unknown files stay without Everything mode");
            Check(SubOf("q.lnk") == null, "shortcuts are opt-in");

            Check(SubOf("phone.avif") == "Photos" && SubOf("camera.cr3") == "Photos", "modern and camera image formats");
            Check(SubOf("movie.mts") == "Videos" && SubOf("clip.3gp") == "Videos", "additional video formats");
            Check(SubOf("source.ts") == "Source Code", "TypeScript is not misclassified as video");
            Check(SubOf("camera.jp2") == "Photos" && SubOf("render.exr") == "Photos", "additional image and render formats");
            Check(SubOf("track.opus") == "Music" && SubOf("recording.aiff") == "Music", "additional audio formats");
            Check(SubOf("captions.srt") == "Subtitles", "subtitle files");
            Check(SubOf("design.psd") == "Design Assets" && SubOf("scene.blend") == "3D Models", "creative and 3D assets");
            Check(SubOf("edit.prproj") == "Video Projects" && SubOf("song.flp") == "Audio Projects", "media project files");
            Rule dll = Classify(Config.Defaults(), "plugin.dll", 10);
            Check(dll != null && dll.Category == "Programming" && dll.Sub == "Libraries", "DLL files are organized as libraries");
            Check(SubOf("setup.msi") == "Installers", "installer packages");
            Check(Classify(Config.Defaults(), "sheet.ods", 10).Category == "Office"
                && Classify(Config.Defaults(), "slides.odp", 10).Category == "Office", "OpenDocument Office formats");
            Check(SubOf("archive.tar.zst") == "Other Archives", "additional compound archive formats");
            Check(SubOf("backup.tar.gz") == "Other Archives", "compound archive extensions");

            Config c = Config.Defaults();
            Check(c.IconTheme == Config.Glass && c.FolderIconsEnabled && c.SystemIconsEnabled,
                "Glass folder and system icon families are enabled by default");
            Check(c.Categories.All(x => !string.IsNullOrWhiteSpace(c.IconFor(x.Name, "")))
                && c.Categories.SelectMany(x => x.Subs.Select(y => c.IconFor(x.Name, y.Name))).All(x => !string.IsNullOrWhiteSpace(x)),
                "every built-in category and subcategory has a non-empty icon with fallback");
            Check(c.IconFor("Media", "") == "image" && c.IconFor("Media", "Photos") == "image"
                && c.IconFor("Media", "Videos") == "video", "Media, Photos and Videos have dedicated icons");
            Check(c.IconFor("Missing Category", "") == "folder", "unknown category gets a folder icon fallback");
            Rule big = new Rule();
            big.PriorityValue = 200; big.Extensions = ".png"; big.MinKB = 2; big.Category = "Other"; big.Sub = "Unknown Files";
            c.Rules.Add(big);
            Check(Classify(c, "p.png", 5000).Category == "Other", "priority beats list order");
            Check(Classify(c, "p.png", 100).Sub == "Photos", "size condition");
            big.PriorityValue = 50; big.MinKB = 1;
            Check(Classify(c, "p.png", 5000).Category == "Other", "tie: the more specific rule wins");
            c.Find("Other").Enabled = false;
            Check(Classify(c, "p.png", 5000).Sub == "Photos", "disabled category");
        }

        private static void ScanOrganizeUndo()
        {
            string desktop = NewDesktop();
            Config config = Config.Defaults();
            string photos = P(desktop, "Folders", "Media", "Photos");
            Put(P(photos, "a.png"), "old");
            Put(P(desktop, "a.png"), "new");
            Put(P(desktop, "\u06AF\u0632\u0627\u0631\u0634.pdf"), "persian");
            Put(P(desktop, "tool.exe"), "x");
            Put(P(desktop, "mystery.zzz"), "x");
            Put(P(desktop, "hidden.txt"), "x");
            File.SetAttributes(P(desktop, "hidden.txt"), FileAttributes.Hidden);
            Directory.CreateDirectory(P(desktop, "My Folder"));

            ScanResult scan = Scanner.Scan(desktop, config);
            Check(scan.Moves.Count == 2 && scan.Unknown == 1 && scan.Organized == 1, "scan counts");
            Check(Has(P(desktop, "a.png"), "new"), "scanning moves nothing");

            string data = P(root, "data1");
            Organizer organizer = new Organizer(new HistoryStore(data));
            bool refused = false;
            try { organizer.Apply(scan, config, false, null, null); }
            catch (InvalidOperationException) { refused = true; }
            Check(refused, "approval is required");

            Report r = organizer.Apply(scan, config, true, null, null);
            Check(r.Moved == 2 && r.Failed == 0, "files moved");
            Check(Has(P(photos, "a.png"), "old") && Has(P(photos, "a (2).png"), "new"), "nothing is overwritten");
            Check(File.Exists(P(desktop, "tool.exe")) && File.Exists(P(desktop, "mystery.zzz")), "others untouched");

            Put(P(desktop, "a.png"), "occupier");
            HistoryStore again = new HistoryStore(data); // as after a restart
            Check(again.Entries.Count == 2 && again.Entries.All(e => e.Status == HistoryEntry.Completed), "history persists");
            Report undo = new Organizer(again).Undo(again.Transactions()[0]);
            Check(undo.Moved == 2, "undo");
            Check(Has(P(desktop, "a.png"), "occupier") && Has(P(desktop, "a (2).png"), "new"), "restore never overwrites");
        }

        private static void Everything()
        {
            string desktop = NewDesktop();
            Config config = Config.Defaults();
            config.Everything = true;
            config.Skip.Add("Folders");
            Put(P(desktop, "mystery.zzz"), "x");
            Put(P(desktop, "plugin.dll"), "dll");
            Put(P(desktop, "photo.avif"), "photo");
            Put(P(desktop, "movie.mts"), "video");
            Put(P(desktop, "sound.opus"), "audio");
            Put(P(desktop, "driver.sys"), "driver");
            Put(P(desktop, "Stuff", "inside.txt"), "kept");
            Organizer organizer = new Organizer(new HistoryStore(P(root, "data7")));
            Report r = organizer.Apply(Scanner.Scan(desktop, config), config, true, null, null);
            Check(r.Moved == 6 && Has(P(desktop, "Folders", "My Folders", "Stuff", "inside.txt"), "kept"), "unknown, media, DLL files and folders move");
            Check(File.Exists(P(desktop, "Folders", "Programming", "Libraries", "plugin.dll")), "DLL is placed in Programming/Libraries");
            Check(File.Exists(P(desktop, "Folders", "Media", "Photos", "photo.avif"))
                && File.Exists(P(desktop, "Folders", "Media", "Videos", "movie.mts"))
                && File.Exists(P(desktop, "Folders", "Media", "Music", "sound.opus")), "photo, video and audio files are organized into media folders");
            Check(File.Exists(P(desktop, "driver.sys")), "system drivers stay untouched");
            HistoryStore history = new HistoryStore(P(root, "data7"));
            new Organizer(history).Undo(history.Transactions()[0]);
            Check(Has(P(desktop, "Stuff", "inside.txt"), "kept") && File.Exists(P(desktop, "mystery.zzz"))
                && File.Exists(P(desktop, "plugin.dll")) && File.Exists(P(desktop, "photo.avif"))
                && File.Exists(P(desktop, "movie.mts")) && File.Exists(P(desktop, "sound.opus")), "all moved files and folders can be restored");
        }

        private static void ConfigMigration()
        {
            string data = P(root, "migration-data");
            Directory.CreateDirectory(data);
            Config old = Config.Defaults();

            // Simulate user customizations that must survive: a renamed category and its icon,
            // plus a category intentionally deleted before upgrading.
            Category media = old.Categories.First(x => x.Name == "Media");
            media.Name = "My Media";
            media.Icon = "monitor";
            foreach (Rule rule in old.Rules) if (rule.Category == "Media") rule.Category = "My Media";
            old.Categories.RemoveAll(x => x.Name == "Archives");
            old.Rules.RemoveAll(r => r.Category == "Archives");

            // Remove all 1.5.1 additions to produce a faithful 1.5.0 configuration.
            media.Subs.RemoveAll(x => x.Name == "Design Assets" || x.Name == "3D Models"
                || x.Name == "Video Projects" || x.Name == "Audio Projects" || x.Name == "Subtitles");
            old.Categories.First(x => x.Name == "Programming").Subs.RemoveAll(x => x.Name == "Libraries" || x.Name == "Scripts & Config");
            old.Rules.RemoveAll(r => !IsV150Rule(r));
            string legacy = old.Serialize().Replace("DEXORGAN-CONFIG\t3", "DEXORGAN-CONFIG\t1")
                .Replace("THEME\tGlass\n", "").Replace("FOLDER_ICONS\t1\n", "").Replace("SYSTEM_ICONS\t1\n", "").Replace("SYSTEM_ICONS\t0\n", "");
            File.WriteAllText(P(data, "config.txt"), legacy, Encoding.UTF8);

            SettingsStore store = new SettingsStore(data, RegistryKey + "\\Migration");
            Config upgraded = store.Load();
            Check(upgraded.Find("My Media").Subs.Any(x => x.Name == "Design Assets"), "v1 settings gain new media folders after category rename");
            Check(upgraded.Find("Programming").Subs.Any(x => x.Name == "Libraries"), "v1 settings gain the Libraries folder");
            Check(Classify(upgraded, "plugin.dll", 1) != null, "v1 settings gain new DLL rules");
            Check(Classify(upgraded, "phone.avif", 1) != null, "v1 settings gain additional media rules");
            Check(upgraded.Find("My Media").Icon == "monitor", "migration preserves custom category icons");
            Check(upgraded.Find("Archives") == null, "migration does not recreate a category the user deleted");
            Check(File.ReadAllText(P(data, "config.txt"), Encoding.UTF8).StartsWith("DEXORGAN-CONFIG\t3"), "upgraded settings are saved as v3");
        }

        private static void ChangedAndDisabled()
        {
            string desktop = NewDesktop();
            Config config = Config.Defaults();
            Put(P(desktop, "a.png"), "A");
            ScanResult scan = Scanner.Scan(desktop, config);
            Put(P(desktop, "a.png"), "AAAA");
            Report r = new Organizer(new HistoryStore(P(root, "data2"))).Apply(scan, config, true, null, null);
            Check(r.Moved == 0 && r.Skipped == 1, "a file changed after the scan is skipped");

            config.CreateFolders = false;
            Check(Scanner.Scan(desktop, config).Moves.Count == 0, "folder creation off: nothing planned");
            Check(!Directory.Exists(P(desktop, "Folders")), "folder creation off: nothing created");

            Config all = Config.Defaults();
            all.Everything = true;
            all.Find("Other").Subs.RemoveAll(x => x.Name == "Unknown Files");
            Put(P(desktop, "mystery.zzz"), "unknown");
            string reason;
            Check(Scanner.Inspect(desktop, P(desktop, "mystery.zzz"), all, out reason) == null,
                "Everything mode respects a deleted Unknown Files destination");
        }

        private static void Recovery()
        {
            string desktop = NewDesktop();
            string data = P(root, "data3");
            HistoryStore history = new HistoryStore(data);
            Put(P(desktop, "s1.txt"), "1");
            string moved = P(desktop, "d", "s2.txt");
            Put(moved, "2");
            history.Add("t", P(desktop, "s1.txt"), P(desktop, "d", "s1.txt"), 1, 0);
            history.Add("t", P(desktop, "s2.txt"), moved, 1, File.GetLastWriteTimeUtc(moved).Ticks);
            history.Save();
            new Organizer(new HistoryStore(data)).Recover();
            HistoryStore after = new HistoryStore(data);
            Check(after.Entries[0].Status == HistoryEntry.Failed && after.Entries[1].Status == HistoryEntry.Completed, "interrupted moves are settled");
            Check(Has(P(desktop, "s1.txt"), "1") && Has(moved, "2"), "recovery touches no file");
        }

        private static void CopyAndLocks()
        {
            string dir = NewDesktop();
            Put(P(dir, "src"), "new");
            Put(P(dir, "dst"), "old");
            bool refused = false;
            try { Organizer.CopyVerifyDelete(P(dir, "src"), P(dir, "dst")); }
            catch (Exception) { refused = true; }
            Check(refused && Has(P(dir, "src"), "new") && Has(P(dir, "dst"), "old"), "cross-drive copy never overwrites");
            Organizer.CopyVerifyDelete(P(dir, "src"), P(dir, "dst2"));
            Check(!File.Exists(P(dir, "src")) && Has(P(dir, "dst2"), "new"), "cross-drive copy, verify, remove");
            Check(Directory.GetFiles(dir, "dexorgan-*.tmp").Length == 0, "no temporary files left");

            using (FileStream hold = new FileStream(P(dir, "dst"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check(Validator.IsLocked(P(dir, "dst")), "an open file is detected");
        }

        private static void Settings()
        {
            string data = P(root, "data4");
            SettingsStore store = new SettingsStore(data, RegistryKey);
            Config c = store.Load();
            Check(c.Profile == Config.Balanced, "default profile is Balanced");
            c.Profile = Config.Ultra;
            c.IconTheme = Config.Minimal;
            c.CreateFolders = false;
            c.FolderIconsEnabled = false;
            c.SystemIconsEnabled = true;
            c.Categories[0].Icon = "monitor";
            c.Rules[0].Keywords = "exam";
            store.Save(c);
            Config back = new SettingsStore(data, RegistryKey).Load();
            Check(back.Profile == Config.Ultra && !back.CreateFolders, "registry settings persist");
            Check(back.IconTheme == Config.Minimal && !back.FolderIconsEnabled && back.SystemIconsEnabled,
                "Glass/Minimal theme and desktop icon toggles persist");
            Check(back.Categories[0].Icon == "monitor" && back.Rules[0].Keywords == "exam", "categories, rules and icons persist");
            back.Categories[0].Name = @"a\b";
            Check(back.Validate() != null, "unsafe folder names are refused");
            Config exe = Config.Defaults();
            exe.Rules[0].Extensions = "exe";
            Check(exe.Validate() != null, "programs can never get a rule");
            Config dll = Config.Defaults();
            Rule library = new Rule(); library.Extensions = ".dll"; library.Category = "Programming"; library.Sub = "Libraries";
            dll.Rules.Add(library);
            Check(dll.Validate() == null, "DLL rules are valid");
        }

        private static ShortcutItem Item(string name, string target, string arguments, string url)
        {
            ShortcutItem i = new ShortcutItem();
            i.Name = name;
            i.Target = target;
            i.Arguments = arguments;
            i.Url = url;
            Recognizer.Recognize(i);
            return i;
        }

        private static void Recognition()
        {
            ShortcutItem a = Item("Adobe Photoshop 2024", @"C:\A\Photoshop.exe", "", "");
            Check(a.Kind == CatalogKind.Applications && a.Category == "Adobe & Creative", "application by name and exe");
            Check(Item("My tool", @"C:\A\tool.exe", "", "").Category == Recognizer.Other, "unknown programs go to Other");
            Check(Item("Project notes", @"C:\A\x.exe", "", "").Category == Recognizer.Other, "generic words are not forced");
            Check(Item("Dirt Cleaner", @"C:\A\d.exe", "", "").Kind == CatalogKind.Applications, "one shared word is not a game");
            Recognizer.LoadUserRecords(new string[] { "app|Education|My Tutor;mytutor;" });
            Check(Item("My Tutor", @"C:\A\mytutor.exe", "", "").Category == "Education", "user records");
            Check(Item("Steam", @"C:\Steam\steam.exe", "", "").Role == "Game launcher", "Steam is a launcher");
            ShortcutItem cs = Item("Counter-Strike 2", "", "", "steam://rungameid/730");
            Check(cs.Role == "Game" && cs.Category == "Action" && cs.Launcher == "Steam", "a Steam game is a game");
            Check(cs.Identity == Item("CS2", @"C:\Steam\steam.exe", "-applaunch 730", "").Identity, "same game, same identity");
            Check(Item("A", @"C:\x.exe", "-one", "").Identity != Item("A", @"C:\x.exe", "-two", "").Identity, "arguments keep shortcuts apart");
        }

        private static void ShortcutRead()
        {
            string dir = NewDesktop();
            string lnk = P(dir, "\u0622\u0632\u0645\u0627\u06CC\u0634.lnk");
            string exe = P(Environment.SystemDirectory, "notepad.exe");
            ShellLink.Write(lnk, exe, "/a");
            string target, arguments, work;
            string icon;
            ShellLink.Read(lnk, out target, out arguments, out work, out icon);
            Check(string.Equals(target, exe, StringComparison.OrdinalIgnoreCase) && arguments == "/a", "read a .lnk with a non-English name");

            Check(IconSkin.Apply(lnk, P(root, "skins"), false) && IconSkin.IsSkinned(lnk), "one-tone shortcut icon");
            ShellLink.Read(lnk, out target, out arguments, out work, out icon);
            Check(string.Equals(target, exe, StringComparison.OrdinalIgnoreCase) && arguments == "/a", "changing the icon keeps target and arguments");
            IconSkin.Restore(lnk);
            Check(!IconSkin.IsSkinned(lnk), "original icon restored");

            ShellLink.Write(P(dir, "Gone.lnk"), P(dir, "gone.exe"), "");
            List<ScanPlace> places = new List<ScanPlace>();
            places.Add(new ScanPlace(dir, ShortcutItem.UserDesktop, false));
            DiscoveryResult found = Discovery.Run(places, new Dictionary<string, ShortcutItem>(), new Dictionary<string, CatalogKind>(), null, null);
            Check(found.Items.Count == 2 && found.Items.Count(i => i.Broken) == 1, "broken shortcuts are reported");
        }

        private static void CustomIconSettings()
        {
            string data = P(root, "custom-icon-data");
            Directory.CreateDirectory(data);
            CatalogModule module = new CatalogModule(data, CatalogKind.Applications);
            module.ItemIcons["identity:test-application"] = "file:custom.ico";
            module.ItemIconOriginals["identity:test-application"] = "C:\\old.ico,2";
            module.SaveSettings();
            CatalogModule loaded = new CatalogModule(data, CatalogKind.Applications);
            string icon, original;
            Check(loaded.ItemIcons.TryGetValue("identity:test-application", out icon) && icon == "file:custom.ico",
                "individual application ICO assignment persists across restarts");
            Check(loaded.ItemIconOriginals.TryGetValue("identity:test-application", out original) && original == "C:\\old.ico,2",
                "original application shortcut icon location persists for restore");

            string url = P(root, "custom-icon.url");
            Put(url, "[InternetShortcut]\r\nURL=https://example.invalid/app\r\n");
            string ico = P(root, "custom-shortcut.ico");
            FolderIcons.WriteIco(ico, delegate(System.Drawing.Graphics g) { g.Clear(System.Drawing.Color.Black); });
            ShortcutIcon.Apply(url, ico);
            Check(ShortcutIcon.Read(url).StartsWith(ico, StringComparison.OrdinalIgnoreCase),
                "custom ICO can be assigned to a URL shortcut");
            ShortcutIcon.Restore(url, "");
            Check(ShortcutIcon.Read(url) == "", "URL shortcut custom icon can be removed cleanly");
        }

        private static void ShortcutRun()
        {
            string desktop = NewDesktop();
            string start = P(root, "start5");
            Put(P(desktop, "Counter-Strike 2.url"), "[InternetShortcut]\r\nURL=steam://rungameid/730\r\n");
            Put(P(start, "Hades.url"), "[InternetShortcut]\r\nURL=steam://rungameid/1145360\r\n");
            Put(P(start, "Counter-Strike 2.url"), "[InternetShortcut]\r\nURL=steam://rungameid/730\r\n");
            List<ScanPlace> places = new List<ScanPlace>();
            places.Add(new ScanPlace(desktop, ShortcutItem.UserDesktop, false));
            places.Add(new ScanPlace(start, ShortcutItem.UserStart, true));
            CatalogModule games = new CatalogModule(P(root, "data5"), CatalogKind.Games);
            games.Accept(Discovery.Run(places, new Dictionary<string, ShortcutItem>(), new Dictionary<string, CatalogKind>(), null, null).Items);
            Check(games.Items.Count == 3 && games.Items.Count(i => i.DuplicateOf.Length > 0) == 1, "duplicates are kept and marked");
            games.Retain(games.Items.First(i => i.DuplicateOf.Length > 0));
            Check(games.Items.Count(i => i.DuplicateOf.Length > 0) == 1, "the retained duplicate can be changed");
            games.Retain(games.Items.First(i => i.DuplicateOf.Length > 0));

            List<ShortcutStep> steps = ShortcutOrganizer.Plan(desktop, games);
            Check(steps.Count == 2 && !Directory.Exists(P(desktop, "Games")), "preview creates nothing");
            Report r = ShortcutOrganizer.Apply(desktop, games, steps, true, null, null);
            Check(r.Moved == 2 && File.Exists(P(desktop, "Games", "Action", "Counter-Strike 2.url")), "desktop shortcut moved");
            Check(File.Exists(P(start, "Hades.url")) && File.Exists(P(desktop, "Games", "Indie", "Hades.url")), "Start Menu shortcut copied");
            ShortcutOrganizer.Rollback(desktop, games, ShortcutOrganizer.LastRun(games));
            Check(File.Exists(P(desktop, "Counter-Strike 2.url")) && File.Exists(P(start, "Hades.url")), "rollback restores");
            Check(!Directory.Exists(P(desktop, "Games")), "emptied folders are removed");

            Put(P(desktop, "mytool.exe"), "x");
            CatalogModule apps = new CatalogModule(P(root, "data6"), CatalogKind.Applications);
            apps.Accept(Discovery.Run(places, new Dictionary<string, ShortcutItem>(), new Dictionary<string, CatalogKind>(), null, null).Items);
            ShortcutOrganizer.Apply(desktop, apps, ShortcutOrganizer.Plan(desktop, apps), true, null, null);
            string moved = P(desktop, "Applications", "Other", "mytool.exe");
            Check(File.Exists(moved), "a loose program goes to Applications\\Other");
            string ico = P(root, "test.ico");
            FolderIcons.WriteIco(ico, delegate(System.Drawing.Graphics g) { g.Clear(System.Drawing.Color.Blue); });
            Check(FolderIcons.Apply(P(desktop, "Applications", "Other"), ico), "folder icon is set");
            ShortcutOrganizer.Rollback(desktop, apps, ShortcutOrganizer.LastRun(apps));
            Check(File.Exists(P(desktop, "mytool.exe")) && !Directory.Exists(P(desktop, "Applications")), "restore also removes our icon file");
        }

        private static int Measure(string exe)
        {
            string desktop = NewDesktop();
            for (int i = 0; i < 200; i++) Put(P(desktop, "file" + i + ".txt"), "x");
            ProcessStartInfo start = new ProcessStartInfo(Path.GetFullPath(exe));
            start.UseShellExecute = false;
            start.EnvironmentVariables["DEXORGAN_DESKTOP"] = desktop;
            using (Process p = Process.Start(start))
            {
                Thread.Sleep(4000);
                p.Refresh();
                TimeSpan before = p.TotalProcessorTime;
                Thread.Sleep(10000);
                p.Refresh();
                Console.WriteLine("Working set: " + (p.WorkingSet64 / 1048576.0).ToString("0.0") + " MB");
                Console.WriteLine("CPU time during 10 idle seconds: " + (p.TotalProcessorTime - before).TotalMilliseconds.ToString("0") + " ms");
                p.CloseMainWindow();
                bool exited = p.WaitForExit(5000);
                Check(exited, "closing the window ends the process");
                if (!exited) p.Kill();
            }
            return failures;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            root = P(Path.GetTempPath(), "dexorgan-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);
            try
            {
                if (args.Length == 2 && args[0] == "--measure") return Measure(args[1]);
                Action[] tests = new Action[] { Categorization, ScanOrganizeUndo, ChangedAndDisabled, Recovery, CopyAndLocks, Settings, ConfigMigration, Recognition, ShortcutRead, CustomIconSettings, ShortcutRun, Everything };
                foreach (Action test in tests)
                {
                    Console.WriteLine(test.Method.Name);
                    try { test(); }
                    catch (Exception ex) { Check(false, ex.ToString()); }
                }
                Console.WriteLine("Desktop reported by Windows: " + KnownFolders.Desktop());
                Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : failures + " FAILED");
                return failures == 0 ? 0 : 1;
            }
            finally
            {
                try
                {
                    foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(root, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Registry.CurrentUser.DeleteSubKeyTree(RegistryKey, false);
            }
        }
    }
}
