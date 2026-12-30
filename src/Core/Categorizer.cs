using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DexOrgan
{
    internal sealed class FileFacts
    {
        public string Name;
        public long Size;
        public int AgeDays;
    }

    internal interface IFileRule
    {
        bool Matches(FileFacts file);
        int Priority { get; }
        int Specificity { get; }
    }

    internal sealed class Rule : IFileRule
    {
        public bool Enabled = true;
        public int PriorityValue = 50;
        public string Extensions = "";   // ".pdf .txt"
        public string Keywords = "";     // "thesis, lab report"
        public long MinKB;
        public long MaxKB;
        public int MinAgeDays;
        public string Category = "";
        public string Sub = "";

        public int Priority { get { return PriorityValue; } }

        public int Specificity
        {
            get
            {
                int n = 0;
                if (Keywords.Trim().Length > 0) n += 4;
                if (MinKB > 0 || MaxKB > 0) n += 2;
                if (MinAgeDays > 0) n += 1;
                return n;
            }
        }

        public IEnumerable<string> ExtensionList()
        {
            return Extensions.Split(new char[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public bool Matches(FileFacts file)
        {
            // EndsWith also supports compound suffixes such as .tar.gz and .tar.bz2.
            string name = Path.GetFileName(file.Name);
            if (!ExtensionList().Any(ext => name.Length > ext.Length && name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))) return false;
            if (MinKB > 0 && file.Size < MinKB * 1024) return false;
            if (MaxKB > 0 && file.Size > MaxKB * 1024) return false;
            if (MinAgeDays > 0 && file.AgeDays < MinAgeDays) return false;
            if (Keywords.Trim().Length == 0) return true;
            List<string> words = Categorizer.Words(Path.GetFileNameWithoutExtension(file.Name));
            return Keywords.Split(',').Any(k => Categorizer.HasKeyword(words, k));
        }
    }

    internal sealed class SubCategory
    {
        public string Name;
        public string Icon;
        public SubCategory(string name, string icon) { Name = name; Icon = icon; }
    }

    internal sealed class Category
    {
        public string Name;
        public string Icon;
        public bool Enabled = true;
        public List<SubCategory> Subs = new List<SubCategory>();
        public Category(string name, string icon) { Name = name; Icon = icon; }
    }

    internal sealed class Config
    {
        public const string Light = "Light";
        public const string Balanced = "Balanced";
        public const string Ultra = "Ultra";
        public const string Glass = "Glass";
        public const string Minimal = "Minimal";

        public string Profile = Balanced;
        public string IconTheme = Glass;
        public int Transparency = 20;    // percent, 0..60
        public bool Animations = true;
        public bool CreateFolders = true;
        public bool FolderIconsEnabled = true;
        public bool SystemIconsEnabled = true;
        public bool Shortcuts = false;
        public bool Everything;   // set by Start Action: unknown files and folders are moved too
        public readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // folders that stay
        public List<Category> Categories = new List<Category>();
        public List<Rule> Rules = new List<Rule>();

        public Category Find(string name)
        {
            return Categories.FirstOrDefault(c => c.Name == name);
        }

        public string IconFor(string category, string sub)
        {
            Category c = Find(category);
            if (c == null) return "folder";
            SubCategory s = string.IsNullOrEmpty(sub) ? null : c.Subs.FirstOrDefault(x => x.Name == sub);
            // A deleted, blank, or damaged custom icon must never leave a category iconless.
            if (s != null && !string.IsNullOrWhiteSpace(s.Icon)) return s.Icon;
            if (!string.IsNullOrWhiteSpace(c.Icon)) return c.Icon;
            return "folder";
        }

        private void Add(string name, string icon, params string[] subs)
        {
            Category c = new Category(name, icon);
            for (int i = 0; i + 1 < subs.Length; i += 2) c.Subs.Add(new SubCategory(subs[i], subs[i + 1]));
            Categories.Add(c);
        }

        private void AddRule(int priority, string extensions, string category, string sub, string keywords)
        {
            Rule r = new Rule();
            r.PriorityValue = priority;
            r.Extensions = extensions;
            r.Category = category;
            r.Sub = sub;
            r.Keywords = keywords;
            Rules.Add(r);
        }

        public static Config Defaults()
        {
            Config c = new Config();
            c.Add("Media", "image", "Photos", "image", "Videos", "video", "Music", "music",
                "Design Assets", "image", "3D Models", "app-window", "Video Projects", "video", "Audio Projects", "music", "Subtitles", "file-text");
            c.Add("Documents", "file-text", "PDF", "file-text", "Text", "file-text", "Other Documents", "file-text");
            c.Add("Office", "briefcase-business", "Word", "file-text", "Excel", "file-text", "PowerPoint", "monitor");
            c.Add("Programming", "code-2", "Source Code", "code-2", "Development Tools", "wrench", "Projects", "folder",
                "Libraries", "code-2", "Scripts & Config", "file-text");
            c.Add("University", "graduation-cap", "Notes", "file-text", "Books", "graduation-cap", "Assignments", "file-text", "Research", "graduation-cap");
            c.Add("Applications", "app-window", "Installers", "download", "Shortcuts", "app-window");
            c.Add("Archives", "archive", "ZIP", "archive", "RAR", "archive", "7Z", "archive", "Other Archives", "archive");
            c.Add("Other", "folder", "Unknown Files", "folder");

            string docs = ".pdf .doc .docx .txt .md .rtf .odt .ppt .pptx .epub";
            c.AddRule(103, docs, "University", "Assignments", "assignment, homework, hw, lab report, coursework");
            c.AddRule(102, docs, "University", "Research", "research, thesis, paper, dissertation");
            c.AddRule(101, docs, "University", "Notes", "lecture, note, lesson");
            c.AddRule(60, ".epub .mobi .djvu", "University", "Books", "");
            // Keep the original groups intact for existing v1 configurations; broader formats are added separately.
            c.AddRule(50, ".jpg .jpeg .png .gif .bmp .webp .heic .tif .tiff .raw .svg", "Media", "Photos", "");
            c.AddRule(50, ".mp4 .mkv .avi .mov .wmv .webm .m4v", "Media", "Videos", "");
            c.AddRule(50, ".mp3 .wav .flac .aac .ogg .m4a .wma", "Media", "Music", "");
            c.AddRule(50, ".jpe .jfif .avif .heif .heic .jxl .apng .ico .icns .cur .cr2 .cr3 .nef .arw .dng .orf .rw2 .pef .raf .srw .nrw .jp2 .j2k .jpf .jpx .jpm .pcx .tga .dds .exr .hdr .qoi .pbm .pgm .ppm .pnm .jng", "Media", "Photos", "");
            c.AddRule(50, ".ase .aseprite .ora .clip .sai .sai2 .procreate", "Media", "Design Assets", "");
            c.AddRule(50, ".mpeg .mpg .mpe .mpv .m2v .m2ts .mts .3gp .3g2 .flv .f4v .vob .ogv .ogm .divx .asf .rm .rmvb .mxf .m2t .mp4v .qt .dv .dif .y4m .yuv .wtv .dvr-ms .mod .tod .r3d .braw .ari .mpegts", "Media", "Videos", "");
            c.AddRule(50, ".oga .aiff .aif .aifc .mid .midi .kar .rmi .amr .opus .ape .alac .ac3 .eac3 .dts .truehd .mlp .mka .mpc .wv .tta .caf .3ga .au .snd .ra .ram .voc .spx .weba .m3u .m3u8 .pls .asx .xspf .wpl .cue .aax .dsf .dff .m4b .m4p .m4r .mp1 .mp2 .mpga .w64 .rf64 .tak .xm .it .s3m .umx", "Media", "Music", "");
            c.AddRule(50, ".psd .psb .ai .eps .indd .xcf .kra .afdesign .afphoto .sketch .xd .fig .ttf .otf .woff .woff2 .eot .fon .fnt", "Media", "Design Assets", "");
            c.AddRule(50, ".blend .obj .fbx .stl .3mf .amf .ply .gltf .glb .dae .3ds .max .ma .mb .abc .usd .usdz .skp .step .stp .iges .igs .gcode .uasset .unitypackage", "Media", "3D Models", "");
            c.AddRule(50, ".prproj .aep .drp .veg .kdenlive .mlt .fcpxml .edl .ppj .otio .sqp .vsp .pds .wfp .capcut", "Media", "Video Projects", "");
            c.AddRule(50, ".flp .als .aup .aup3 .logicx .sesx .rpp .band .ptx .reason .npr .ove .sng .song", "Media", "Audio Projects", "");
            c.AddRule(50, ".srt .ass .ssa .sub .vtt .smi .sami", "Media", "Subtitles", "");
            c.AddRule(50, ".pdf", "Documents", "PDF", "");
            c.AddRule(50, ".txt .md .log .csv", "Documents", "Text", "");
            c.AddRule(50, ".rtf .odt .ods .odp .xps", "Documents", "Other Documents", "");
            c.AddRule(50, ".tex .pages .pub .one .oxps .tsv .rtfd", "Documents", "Other Documents", "");
            c.AddRule(50, ".doc .docx .dotx", "Office", "Word", "");
            c.AddRule(50, ".docm .dot .dotm .wps .wpd", "Office", "Word", "");
            c.AddRule(50, ".xls .xlsx .xlsm", "Office", "Excel", "");
            c.AddRule(50, ".xlsb .xlt .xltx .xltm .numbers", "Office", "Excel", "");
            c.AddRule(60, ".ods .fods .ots", "Office", "Excel", "");
            c.AddRule(50, ".ppt .pptx", "Office", "PowerPoint", "");
            c.AddRule(50, ".pptm .pps .ppsx .ppsm .pot .potx .potm .key", "Office", "PowerPoint", "");
            c.AddRule(60, ".odp .fodp .otp", "Office", "PowerPoint", "");
            c.AddRule(50, ".c .cpp .cc .h .hpp .cs .java .py .rs .go .ts .html .css .json .xml .yaml .yml .sql .kt .swift .rb .php", "Programming", "Source Code", "");
            c.AddRule(50, ".js .jsx .tsx .vue .svelte .dart .lua .pl .pm .m .mm .r .ipynb .scala .groovy .ex .exs .erl .hrl .clj .cljs .elm .hs .lhs .fs .fsx .vb .v .sv .vhd .vhdl", "Programming", "Source Code", "");
            c.AddRule(50, ".sln .vcxproj .csproj .code-workspace", "Programming", "Projects", "");
            c.AddRule(50, ".slnx .cmake .mk .make .gradle .gradle.kts .pom .props .targets .vcxproj.filters .vcproj .workspace .slnf", "Programming", "Development Tools", "");
            c.AddRule(50, ".dll .ocx .ax .tlb .lib .a .so .dylib .la .pdb .exp .ilk .o", "Programming", "Libraries", "");
            c.AddRule(50, ".bat .cmd .ps1 .psm1 .psd1 .ps1xml .sh .bash .zsh .fish .vbs .vbe .wsf .wsh .jse .reg .ini .cfg .conf .toml .properties .config", "Programming", "Scripts & Config", "");
            c.AddRule(50, ".msi .msp .msix .appx .appxbundle .msixbundle .msu .appinstaller .appxupload .msixupload", "Applications", "Installers", "");
            c.AddRule(50, ".zip", "Archives", "ZIP", "");
            c.AddRule(50, ".rar", "Archives", "RAR", "");
            c.AddRule(50, ".7z", "Archives", "7Z", "");
            c.AddRule(50, ".tar .tgz .tar.gz .tbz .tbz2 .tar.bz2 .txz .tar.xz .tzst .tar.zst .tar.lz .tar.lz4 .tar.br .gz .bz .bz2 .xz .z .zst .lz .lzma .lz4 .br .cab .iso .img .wim .esd .swm .vhd .vhdx .vdi .vmdk .qcow2 .dmg .arj .ace .lzh .jar .war .apk .deb .rpm .xar .zoo .pak", "Archives", "Other Archives", "");
            c.AddRule(50, ".lnk .url", "Applications", "Shortcuts", "");
            return c;
        }

        /// <summary>
        /// Resolves the name of a built-in category when a user has renamed it.
        /// </summary>
        private static bool SameExtensions(Rule left, Rule right)
        {
            return left.ExtensionList().Select(x => x.ToLowerInvariant()).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(right.ExtensionList().Select(x => x.ToLowerInvariant()).OrderBy(x => x, StringComparer.Ordinal));
        }

        private string ResolveBuiltInCategory(Config defaults, string name)
        {
            if (Find(name) != null) return name;
            // A user may have renamed a built-in category. Match one of its original rule signatures
            // so new defaults are added to that renamed category instead of creating a duplicate.
            foreach (Rule anchor in defaults.Rules.Where(r => string.Equals(r.Category, name, StringComparison.OrdinalIgnoreCase)))
            {
                Rule match = Rules.FirstOrDefault(r => SameExtensions(r, anchor) && Find(r.Category) != null);
                if (match != null) return match.Category;
            }
            return name;
        }

        private string ResolveBuiltInSubcategory(Config defaults, string category, string sub, string resolvedCategory)
        {
            Category current = Find(resolvedCategory);
            if (current != null && current.Subs.Any(x => string.Equals(x.Name, sub, StringComparison.OrdinalIgnoreCase))) return sub;
            foreach (Rule anchor in defaults.Rules.Where(r => string.Equals(r.Category, category, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.Sub, sub, StringComparison.OrdinalIgnoreCase)))
            {
                Rule match = Rules.FirstOrDefault(r => string.Equals(r.Category, resolvedCategory, StringComparison.OrdinalIgnoreCase)
                    && SameExtensions(r, anchor));
                if (match != null && current != null && current.Subs.Any(x => string.Equals(x.Name, match.Sub, StringComparison.OrdinalIgnoreCase)))
                    return match.Sub;
            }
            return sub;
        }

        private static bool IsVersion150Rule(Rule rule)
        {
            string ext = rule.Extensions.Trim().ToLowerInvariant();
            string target = rule.Category + "|" + rule.Sub;
            switch (target)
            {
                case "University|Assignments":
                case "University|Research":
                case "University|Notes":
                    return ext == ".pdf .doc .docx .txt .md .rtf .odt .ppt .pptx .epub";
                case "University|Books": return ext == ".epub .mobi .djvu";
                case "Media|Photos": return ext == ".jpg .jpeg .png .gif .bmp .webp .heic .tif .tiff .raw .svg";
                case "Media|Videos": return ext == ".mp4 .mkv .avi .mov .wmv .webm .m4v";
                case "Media|Music": return ext == ".mp3 .wav .flac .aac .ogg .m4a .wma";
                case "Documents|PDF": return ext == ".pdf";
                case "Documents|Text": return ext == ".txt .md .log .csv";
                case "Documents|Other Documents": return ext == ".rtf .odt .ods .odp .xps";
                case "Office|Word": return ext == ".doc .docx .dotx";
                case "Office|Excel": return ext == ".xls .xlsx .xlsm";
                case "Office|PowerPoint": return ext == ".ppt .pptx";
                case "Programming|Source Code":
                    return ext == ".c .cpp .cc .h .hpp .cs .java .py .rs .go .ts .html .css .json .xml .yaml .yml .sql .kt .swift .rb .php";
                case "Programming|Projects": return ext == ".sln .vcxproj .csproj .code-workspace";
                case "Archives|ZIP": return ext == ".zip";
                case "Archives|RAR": return ext == ".rar";
                case "Archives|7Z": return ext == ".7z";
                case "Applications|Shortcuts": return ext == ".lnk .url";
                default: return false;
            }
        }

        /// <summary>
        /// Adds only the new 1.5.1 subcategories and rules. Existing user-deleted categories,
        /// subcategories and rules are deliberately not recreated; custom names and icons survive.
        /// </summary>
        public void MergeBuiltInDefaults()
        {
            Config defaults = Defaults();
            string[,] addedSubcategories = new string[,]
            {
                { "Media", "Design Assets" }, { "Media", "3D Models" },
                { "Media", "Video Projects" }, { "Media", "Audio Projects" }, { "Media", "Subtitles" },
                { "Programming", "Libraries" }, { "Programming", "Scripts & Config" },
                { "Archives", "Other Archives" }
            };
            for (int i = 0; i < addedSubcategories.GetLength(0); i++)
            {
                string sourceCategory = addedSubcategories[i, 0];
                string sourceSub = addedSubcategories[i, 1];
                string categoryName = ResolveBuiltInCategory(defaults, sourceCategory);
                Category current = Find(categoryName);
                if (current == null) continue;  // the user may have intentionally deleted this category
                string subName = ResolveBuiltInSubcategory(defaults, sourceCategory, sourceSub, categoryName);
                if (current.Subs.Any(x => string.Equals(x.Name, subName, StringComparison.OrdinalIgnoreCase))) continue;
                Category defaultCategory = defaults.Find(sourceCategory);
                SubCategory defaultSub = defaultCategory.Subs.First(x => x.Name == sourceSub);
                current.Subs.Add(new SubCategory(subName, defaultSub.Icon));
            }

            foreach (Rule source in defaults.Rules)
            {
                if (IsVersion150Rule(source)) continue;
                string categoryName = ResolveBuiltInCategory(defaults, source.Category);
                Category currentCategory = Find(categoryName);
                if (currentCategory == null) continue;  // do not resurrect deleted categories
                string subName = ResolveBuiltInSubcategory(defaults, source.Category, source.Sub, categoryName);
                if (!currentCategory.Subs.Any(x => string.Equals(x.Name, subName, StringComparison.OrdinalIgnoreCase))) continue;
                bool exists = Rules.Any(current =>
                    string.Equals(current.Category, categoryName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(current.Sub, subName, StringComparison.OrdinalIgnoreCase)
                    && SameExtensions(current, source));
                if (exists) continue; // preserve custom priority, keyword, enabled and size settings

                Rule copy = new Rule();
                copy.Enabled = source.Enabled;
                copy.PriorityValue = source.PriorityValue;
                copy.Extensions = source.Extensions;
                copy.Keywords = source.Keywords;
                copy.MinKB = source.MinKB;
                copy.MaxKB = source.MaxKB;
                copy.MinAgeDays = source.MinAgeDays;
                copy.Category = categoryName;
                copy.Sub = subName;
                Rules.Add(copy);
            }
            string problem = Validate();
            if (problem != null) throw new InvalidDataException(problem);
        }

        /// <summary>Returns null if the settings are usable, otherwise the reason.</summary>
        public string Validate()
        {
            if (Profile != Light && Profile != Balanced && Profile != Ultra) Profile = Balanced;
            if (IconTheme != Glass && IconTheme != Minimal) IconTheme = Glass;
            Transparency = Math.Max(0, Math.Min(60, Transparency));
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
            foreach (Category c in Categories)
            {
                if (!Validator.IsValidName(c.Name)) return "\"" + c.Name + "\" cannot be used as a folder name.";
                if (!names.Add(c.Name)) return "The category \"" + c.Name + "\" appears twice.";
                HashSet<string> subs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (SubCategory s in c.Subs)
                {
                    if (!Validator.IsValidName(s.Name)) return "\"" + s.Name + "\" cannot be used as a folder name.";
                    if (!subs.Add(s.Name)) return "\"" + s.Name + "\" appears twice in " + c.Name + ".";
                    targets.Add(c.Name + "\n" + s.Name);
                }
            }
            foreach (Rule r in Rules)
            {
                List<string> exts = new List<string>();
                foreach (string raw in r.ExtensionList())
                {
                    string e = raw.ToLowerInvariant();
                    if (!e.StartsWith(".")) e = "." + e;
                    if (!Validator.IsValidExtension(e)) return "\"" + raw + "\" is not a valid extension.";
                    if (Categorizer.IsExecutable(e)) return e + " files are protected executables or system components and cannot be auto-sorted.";
                    exts.Add(e);
                }
                if (exts.Count == 0) return "A rule needs at least one extension.";
                r.Extensions = string.Join(" ", exts.ToArray());
                r.Keywords = r.Keywords.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                if (!targets.Contains(r.Category + "\n" + r.Sub)) return "A rule points to a folder that does not exist.";
                if (r.MinKB < 0 || r.MaxKB < 0 || r.MinAgeDays < 0) return "Rule limits cannot be negative.";
            }
            return null;
        }

        private static string B(bool value) { return value ? "1" : "0"; }

        /// <summary>Plain tab-separated text. Names cannot contain tabs.</summary>
        public string Serialize()
        {
            StringBuilder b = new StringBuilder("DEXORGAN-CONFIG\t3\n");
            b.Append("THEME\t").Append(IconTheme).Append('\n');
            b.Append("FOLDER_ICONS\t").Append(B(FolderIconsEnabled)).Append('\n');
            b.Append("SYSTEM_ICONS\t").Append(B(SystemIconsEnabled)).Append('\n');
            foreach (Category c in Categories)
            {
                b.Append("C\t").Append(c.Name).Append('\t').Append(c.Icon).Append('\t').Append(B(c.Enabled)).Append('\n');
                foreach (SubCategory s in c.Subs) b.Append("S\t").Append(s.Name).Append('\t').Append(s.Icon).Append('\n');
            }
            foreach (Rule r in Rules)
            {
                string[] cells = new string[] { "R", B(r.Enabled), r.PriorityValue.ToString(CultureInfo.InvariantCulture), r.Extensions, r.Keywords,
                    r.MinKB.ToString(CultureInfo.InvariantCulture), r.MaxKB.ToString(CultureInfo.InvariantCulture),
                    r.MinAgeDays.ToString(CultureInfo.InvariantCulture), r.Category, r.Sub };
                b.Append(string.Join("\t", cells)).Append('\n');
            }
            return b.ToString();
        }

        /// <summary>Replaces categories and rules with the ones in the text.</summary>
        public void Deserialize(string text)
        {
            string[] lines = text.Replace("\r", "").Split('\n');
            if (lines[0] != "DEXORGAN-CONFIG\t1" && lines[0] != "DEXORGAN-CONFIG\t2" && lines[0] != "DEXORGAN-CONFIG\t3")
                throw new InvalidDataException("Not a DexOrgan configuration file.");
            Categories.Clear();
            Rules.Clear();
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                string[] f = lines[i].Split('\t');
                if (f[0] == "THEME" && f.Length == 2) IconTheme = f[1];
                else if (f[0] == "FOLDER_ICONS" && f.Length == 2) FolderIconsEnabled = f[1] == "1";
                else if (f[0] == "SYSTEM_ICONS" && f.Length == 2) SystemIconsEnabled = f[1] == "1";
                else if (f[0] == "C" && f.Length == 4)
                {
                    Category c = new Category(f[1], f[2]);
                    c.Enabled = f[3] == "1";
                    Categories.Add(c);
                }
                else if (f[0] == "S" && f.Length == 3 && Categories.Count > 0)
                {
                    Categories[Categories.Count - 1].Subs.Add(new SubCategory(f[1], f[2]));
                }
                else if (f[0] == "R" && f.Length == 10)
                {
                    Rule r = new Rule();
                    r.Enabled = f[1] == "1";
                    r.PriorityValue = int.Parse(f[2], CultureInfo.InvariantCulture);
                    r.Extensions = f[3];
                    r.Keywords = f[4];
                    r.MinKB = long.Parse(f[5], CultureInfo.InvariantCulture);
                    r.MaxKB = long.Parse(f[6], CultureInfo.InvariantCulture);
                    r.MinAgeDays = int.Parse(f[7], CultureInfo.InvariantCulture);
                    r.Category = f[8];
                    r.Sub = f[9];
                    Rules.Add(r);
                }
                else throw new InvalidDataException("Bad line " + (i + 1) + " in the configuration file.");
            }
            string problem = Validate();
            if (problem != null) throw new InvalidDataException(problem);
        }
    }

    internal static class Categorizer
    {
        // These are actual runnable programs or operating-system components. DLLs, installers
        // and text scripts have dedicated categories and are intentionally not blocked here.
        private static readonly string[] ProtectedExecutables = new string[] {
            ".exe", ".com", ".scr", ".sys", ".drv", ".cpl", ".efi"
        };

        public static bool IsExecutable(string extension)
        {
            return ProtectedExecutables.Contains(extension, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Lower-case words, split at non-letters and camelCase, so "paper" does not match "wallpaper".</summary>
        public static List<string> Words(string text)
        {
            List<string> words = new List<string>();
            StringBuilder current = new StringBuilder();
            bool previousLower = false;
            foreach (char ch in text)
            {
                bool letter = char.IsLetter(ch);
                if (!letter || (char.IsUpper(ch) && previousLower))
                {
                    if (current.Length > 0) words.Add(current.ToString());
                    current.Length = 0;
                }
                if (letter) current.Append(char.ToLowerInvariant(ch));
                previousLower = letter && char.IsLower(ch);
            }
            if (current.Length > 0) words.Add(current.ToString());
            return words;
        }

        public static bool HasKeyword(List<string> words, string keyword)
        {
            List<string> key = Words(keyword);
            if (key.Count == 0) return false;
            for (int i = 0; i + key.Count <= words.Count; i++)
            {
                bool all = true;
                for (int j = 0; j < key.Count; j++)
                {
                    if (words[i + j] != key[j] && words[i + j] != key[j] + "s") { all = false; break; }
                }
                if (all) return true;
            }
            return false;
        }

        /// <summary>The winning rule, or null with the reason why the file stays.</summary>
        public static Rule Classify(Config config, FileFacts file, out string reason)
        {
            reason = null;
            string ext = Path.GetExtension(file.Name).ToLowerInvariant();
            if (IsExecutable(ext)) { reason = "protected program or system file"; return null; }
            if ((ext == ".lnk" || ext == ".url") && !config.Shortcuts) { reason = "shortcut (turned off)"; return null; }
            if (ext.Length == 0 || ext.Length == file.Name.Length) { reason = "unknown type"; return null; }
            // Higher priority wins, then the more specific rule, then list order (OrderBy is stable).
            foreach (Rule r in config.Rules.OrderByDescending(x => x.Priority).ThenByDescending(x => x.Specificity))
            {
                if (!r.Matches(file)) continue;
                if (!r.Enabled) { reason = "matching rule is disabled"; return null; }
                Category c = config.Find(r.Category);
                if (c == null) { reason = "category is unavailable"; return null; }
                if (!c.Enabled) { reason = "category is disabled"; return null; }
                return r;
            }
            reason = "unknown type";
            return null;
        }
    }
}
