using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DexOrgan
{
    internal sealed class KnownApp
    {
        public string Category;
        public string[] Aliases;      // normalized names; the first one is the main name
        public string[] Executables;  // lower case, without ".exe"
        public string Publisher;      // normalized, may be empty
        public bool ExactOnly;        // generic words: a partial name match is not enough
    }

    /// <summary>Confidence-based recognition. Below the threshold an item stays Uncategorized.</summary>
    internal static class Recognizer
    {
        public const string Uncategorized = "Uncategorized";   // games of unknown genre
        public const string Other = "Other";                   // programs that are not recognized

        public static string Fallback(CatalogKind kind)
        {
            return kind == CatalogKind.Games ? Uncategorized : Other;
        }
        public const string Launchers = "Game Launchers";
        public const string Utilities = "Gaming Utilities";
        public const int Threshold = 50;       // below: Uncategorized
        public const int HighThreshold = 75;   // below (but accepted): shown for review

        public static readonly string[] ApplicationCategories = new string[] { "Adobe & Creative", "Microsoft Office", "Programming & Development",
            "Browsers & Internet", "Media & Entertainment", "Graphics & 3D", "Utilities & System Tools", "Security & Networking", "Communication",
            "Engineering & CAD", "Education", "Database Management", "Scientific Tools", "File Management", "System Administration", Other };

        public static readonly string[] GameCategories = new string[] { Launchers, "Action", "Adventure", "Racing", "Sports", "Strategy",
            "Simulation", "RPG", "Indie", Utilities, Uncategorized };

        private static readonly List<KnownApp> Apps = BuildApps();

        // One entry: "Name+alias;exe+exe;publisher". A leading "=" means exact names only.
        private static void Add(List<KnownApp> list, string category, params string[] entries)
        {
            foreach (string entry in entries)
            {
                bool exact = entry.StartsWith("=");
                string[] f = entry.TrimStart('=').Split(';');
                KnownApp a = new KnownApp();
                a.Category = category;
                a.ExactOnly = exact;
                a.Aliases = f[0].Split('+').Select(x => Normalize(x)).ToArray();
                a.Executables = f[1].ToLowerInvariant().Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
                a.Publisher = f.Length > 2 ? Normalize(f[2]) : "";
                list.Add(a);
            }
        }

        private static List<KnownApp> BuildApps()
        {
            List<KnownApp> l = new List<KnownApp>();
            Add(l, "Adobe & Creative", "Photoshop+Adobe Photoshop;photoshop;Adobe", "Illustrator+Adobe Illustrator;illustrator;Adobe",
                "Premiere Pro+Adobe Premiere Pro;adobe premiere pro;Adobe", "After Effects+Adobe After Effects;afterfx;Adobe",
                "Lightroom+Adobe Lightroom+Lightroom Classic;lightroom;Adobe", "Acrobat+Adobe Acrobat+Acrobat Reader;acrobat+acrord32;Adobe",
                "=Audition+Adobe Audition;adobe audition;Adobe", "Media Encoder+Adobe Media Encoder;adobe media encoder;Adobe",
                "InDesign+Adobe InDesign;indesign;Adobe");
            Add(l, "Microsoft Office", "=Word+Microsoft Word;winword;Microsoft", "=Excel+Microsoft Excel;excel;Microsoft",
                "PowerPoint+Microsoft PowerPoint;powerpnt;Microsoft", "=Outlook+Microsoft Outlook;outlook;Microsoft",
                "=Access+Microsoft Access;msaccess;Microsoft", "OneNote;onenote;Microsoft", "=Teams+Microsoft Teams;teams+ms-teams;Microsoft",
                "=Visio+Microsoft Visio;visio;Microsoft", "=Project+Microsoft Project;winproj;Microsoft", "Microsoft 365;;Microsoft");
            Add(l, "Programming & Development", "Visual Studio;devenv;Microsoft", "Visual Studio Code+VS Code;code;Microsoft",
                "=Cursor;cursor", "IntelliJ IDEA;idea64+idea;JetBrains", "PyCharm;pycharm64+pycharm;JetBrains",
                "WebStorm;webstorm64+webstorm;JetBrains", "CLion;clion64+clion;JetBrains", "Android Studio;studio64;Google",
                "Eclipse;eclipse", "NetBeans;netbeans64+netbeans", "GitHub Desktop;githubdesktop;GitHub",
                "Docker Desktop;docker desktop;Docker", "Postman;postman", "Notepad++;notepad++");
            Add(l, "Browsers & Internet", "Google Chrome+Chrome;chrome;Google", "Mozilla Firefox+Firefox;firefox;Mozilla",
                "Microsoft Edge+Edge;msedge;Microsoft", "=Opera+Opera Browser;opera;Opera", "Opera GX+Opera GX Browser;;Opera",
                "Brave+Brave Browser;brave;Brave", "Vivaldi;vivaldi;Vivaldi", "Tor Browser;;Tor");
            Add(l, "Media & Entertainment", "VLC+VLC media player;vlc;VideoLAN", "MPC-HC;mpc-hc64+mpc-hc", "PotPlayer;potplayermini64+potplayermini",
                "Spotify;spotify;Spotify", "Discord;discord;Discord", "Telegram+Telegram Desktop;telegram", "WhatsApp;whatsapp",
                "OBS Studio;obs64+obs32", "HandBrake;handbrake", "Audacity;audacity");
            Add(l, "Graphics & 3D", "Blender;blender;Blender", "AutoCAD;acad;Autodesk", "3ds Max;3dsmax;Autodesk", "=Maya+Autodesk Maya;maya;Autodesk",
                "SketchUp;sketchup", "Unity Hub;unity hub;Unity", "Unreal Engine+Unreal Editor;unrealeditor+ue4editor;Epic Games",
                "GIMP;gimp-2.10+gimp-3+gimp", "Inkscape;inkscape", "Krita;krita", "Figma;figma;Figma");
            Add(l, "Utilities & System Tools", "7-Zip+7-Zip File Manager;7zfm", "WinRAR;winrar", "=Everything;everything;voidtools",
                "PowerToys;powertoys;Microsoft", "CCleaner;ccleaner64+ccleaner", "Revo Uninstaller;revouninpro+revouninstaller",
                "CrystalDiskInfo;diskinfo64+diskinfo32", "CrystalDiskMark;diskmark64+diskmark32", "CPU-Z;cpuz+cpuz_x64", "GPU-Z;gpu-z",
                "HWiNFO;hwinfo64+hwinfo32", "=Rufus;rufus", "AnyDesk;anydesk", "TeamViewer;teamviewer", "VMware Workstation;vmware;VMware",
                "VirtualBox+Oracle VM VirtualBox;virtualbox");
            Add(l, "Security & Networking", "Wireshark;wireshark", "Nmap+Zenmap;zenmap+nmap", "PuTTY;putty", "WinSCP;winscp",
                "FileZilla;filezilla", "OpenVPN;openvpn-gui+openvpnconnect", "WireGuard;wireguard", "Cisco Packet Tracer;packettracer;Cisco",
                "Burp Suite;burpsuitecommunity+burpsuitepro", "Malwarebytes;mbam+malwarebytes");
            Add(l, "Communication", "Zoom+Zoom Workplace;zoom;Zoom", "Slack;slack;Slack", "Notion;notion", "Obsidian;obsidian",
                "Trello;trello", "Todoist;todoist");
            Add(l, "Engineering & CAD", "SolidWorks;sldworks", "MATLAB;matlab", "Proteus;pds", "Autodesk Revit+Revit;revit;Autodesk");
            Add(l, "Education", "Anki;anki", "GeoGebra;geogebra");
            Add(l, "Database Management", "DBeaver;dbeaver", "SQL Server Management Studio;ssms;Microsoft", "MySQL Workbench;mysqlworkbench", "pgAdmin;pgadmin4");
            Add(l, "Scientific Tools", "RStudio;rstudio", "OriginPro;origin64", "SPSS;stats");
            Add(l, "File Management", "Total Commander;totalcmd64+totalcmd", "FreeFileSync;freefilesync");
            Add(l, "System Administration", "Windows Terminal;windowsterminal", "Process Explorer;procexp64+procexp");
            return l;
        }

        // Known game titles and their genre. A title here never means the game is installed.
        private static readonly string[] Games = new string[] {
            "Action|counter strike;counter strike 2;counter strike global offensive;cs go;valorant;fortnite;apex legends;call of duty;pubg;overwatch;overwatch 2;battlefield;doom;hitman;rainbow six;rainbow six siege",
            "Adventure|grand theft auto;gta;red dead redemption;far cry;watch dogs;assassin s creed;tomb raider;uncharted;god of war;the last of us;subnautica",
            "Racing|forza horizon;forza motorsport;need for speed;assetto corsa;asphalt;dirt rally;f1;euro truck simulator",
            "Sports|ea sports fc;fc 24;fc 25;fc 26;fifa;efootball;nba 2k;football manager;rocket league",
            "Strategy|age of empires;civilization;sid meier s civilization;starcraft;warcraft;dota;league of legends;total war",
            "Simulation|the sims;cities skylines;microsoft flight simulator;flight simulator;farming simulator",
            "RPG|the witcher;cyberpunk;elden ring;dark souls;skyrim;fallout;baldur s gate;diablo;genshin impact;final fantasy;minecraft",
            "Indie|hollow knight;stardew valley;terraria;celeste;hades;undertale;cuphead;among us" };

        private static readonly string[] Filler = new string[] { "edition", "goty", "definitive", "remastered", "deluxe", "complete", "ultimate",
            "ii", "iii", "iv", "v", "vi" };

        // Records added by the user, kept apart from the built-in ones.
        private static List<KnownApp> userApps = new List<KnownApp>();
        private static List<string> userGames = new List<string>();

        /// <summary>Lines: "app|Category|Name+alias;exe+exe;publisher" or "game|Genre|title;title". Bad lines are ignored.</summary>
        public static void LoadUserRecords(IEnumerable<string> lines)
        {
            List<KnownApp> apps = new List<KnownApp>();
            List<string> games = new List<string>();
            foreach (string line in lines)
            {
                string[] f = line.Split('|');
                if (f.Length != 3 || line.StartsWith("#")) continue;
                if (f[0] == "app" && f[2].Contains(";")) Add(apps, f[1], f[2]);
                else if (f[0] == "game") games.Add(f[1] + "|" + string.Join(";", f[2].Split(';').Select(x => Normalize(x)).ToArray()));
            }
            userApps = apps;
            userGames = games;
        }

        // With other evidence a title may appear anywhere. By name alone a single word must be the whole name.
        private static bool TitleMatches(string name, string title, bool evidence)
        {
            if (title.Length == 0) return false;
            if (evidence || title.Contains(" ")) return HasPhrase(name, title);
            if (name == title) return true;
            if (!name.StartsWith(title + " ", StringComparison.Ordinal)) return false;
            return name.Substring(title.Length + 1).Split(' ').All(t => t.All(char.IsDigit) || Filler.Contains(t));
        }

        private static string Genre(string name, bool evidence)
        {
            foreach (string line in userGames.Concat(Games))
            {
                string[] f = line.Split('|');
                if (f[1].Split(';').Any(t => TitleMatches(name, t, evidence))) return f[0];
            }
            return null;
        }

        private static readonly string[] GamingTools = new string[] { "msi afterburner", "rivatuner", "overwolf", "curseforge", "vortex", "ds4windows",
            "rewasd", "cheat engine", "razer cortex", "geforce experience", "playnite", "nexus mod manager" };

        /// <summary>Lower-case words of letters and digits, without years, version numbers and architecture tags.</summary>
        public static string Normalize(string text)
        {
            string t = Regex.Replace((text ?? "").ToLowerInvariant(), @"\b(x64|x86|64[- ]?bit|32[- ]?bit)\b|\b\d+(\.\d+)+\b|\b(19|20)\d\d\b", " ");
            StringBuilder b = new StringBuilder();
            foreach (char ch in t) b.Append(char.IsLetterOrDigit(ch) || ch == '+' ? ch : ' ');
            return string.Join(" ", b.ToString().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private static bool HasPhrase(string text, string phrase)
        {
            return phrase.Length > 0 && (" " + text + " ").IndexOf(" " + phrase + " ", StringComparison.Ordinal) >= 0;
        }

        private static string ExeName(string target)
        {
            if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "";
            try { return Path.GetFileNameWithoutExtension(target).ToLowerInvariant(); }
            catch (ArgumentException) { return ""; }
        }

        /// <summary>A stable id for a single game started through a launcher, or "".</summary>
        public static string GameId(string target, string arguments, string url)
        {
            Match m = Regex.Match(url, @"^steam://(rungameid|run)/(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) return "steam:" + m.Groups[2].Value;
            if (Regex.IsMatch(url, @"^(com\.epicgames\.launcher://apps/|uplay://launch/|origin2?://|link2ea://|battlenet://)", RegexOptions.IgnoreCase))
                return url.ToLowerInvariant();
            string exe = ExeName(target);
            m = Regex.Match(arguments, @"-applaunch\s+(\d+)", RegexOptions.IgnoreCase);
            if (exe == "steam" && m.Success) return "steam:" + m.Groups[1].Value;
            if (Regex.IsMatch(arguments, @"/command=runGame|--launch-product=|--exec=.?launch", RegexOptions.IgnoreCase))
                return exe + " " + arguments.ToLowerInvariant();
            return "";
        }

        private static string LauncherName(string target, string url)
        {
            string exe = ExeName(target);
            string path = target.ToLowerInvariant();
            string u = url.ToLowerInvariant();
            if (u.StartsWith("steam:") || exe == "steam" || path.Contains(@"\steamapps\")) return "Steam";
            if (u.StartsWith("com.epicgames") || exe == "epicgameslauncher" || path.Contains(@"\epic games\")) return "Epic Games";
            if (u.StartsWith("uplay:") || exe == "upc" || exe == "ubisoftconnect" || path.Contains(@"\ubisoft game launcher\")) return "Ubisoft Connect";
            if (u.StartsWith("origin") || u.StartsWith("link2ea:") || exe == "eadesktop" || exe == "ealauncher" || path.Contains(@"\ea games\")) return "EA App";
            if (u.StartsWith("battlenet:") || exe == "battle.net" || exe == "battle.net launcher") return "Battle.net";
            if (exe == "galaxyclient" || path.Contains(@"\gog games\") || path.Contains(@"\gog galaxy\")) return "GOG Galaxy";
            if (exe == "riotclientservices" || path.Contains(@"\riot games\")) return "Riot";
            if (path.Contains(@"\rockstar games\")) return "Rockstar";
            if (exe == "minecraftlauncher" || exe == "minecraft launcher") return "Minecraft";
            return "";
        }

        private static bool IsLauncher(ShortcutItem item, string name)
        {
            string exe = ExeName(item.Target);
            if (exe == "steam" || exe == "epicgameslauncher" || exe == "upc" || exe == "ubisoftconnect" || exe == "eadesktop" || exe == "ealauncher"
                || exe == "battle.net" || exe == "battle.net launcher" || exe == "galaxyclient" || exe == "riotclientservices"
                || exe == "minecraftlauncher" || exe == "minecraft launcher") return true;
            if (exe == "launcher" && item.Target.ToLowerInvariant().Contains(@"\rockstar games\launcher\")) return true;
            // Store shortcuts have no readable target, so only the exact name counts.
            return item.Target.Length == 0 && item.Url.Length == 0 && (name == "minecraft launcher" || name == "steam" || name == "ea app");
        }

        private static void Set(ShortcutItem item, CatalogKind kind, string role, string category, int confidence)
        {
            item.Kind = kind;
            item.Role = role;
            item.Category = category;
            item.Confidence = confidence;
        }

        public static void Recognize(ShortcutItem item)
        {
            string name = Normalize(item.Name);
            item.Launcher = LauncherName(item.Target, item.Url);
            bool gameId = GameId(item.Target, item.Arguments, item.Url).Length > 0;

            if (!gameId && GamingTools.Any(t => HasPhrase(name, t))) { Set(item, CatalogKind.Games, "Gaming utility", Utilities, 85); return; }
            if (!gameId && IsLauncher(item, name)) { Set(item, CatalogKind.Games, "Game launcher", Launchers, 95); return; }

            string path = item.Target.ToLowerInvariant();
            bool gameFolder = path.Contains(@"\steamapps\common\") || path.Contains(@"\epic games\") || path.Contains(@"\gog games\")
                || path.Contains(@"\gog galaxy\games\") || path.Contains(@"\riot games\") || path.Contains(@"\ea games\")
                || path.Contains(@"\ubisoft game launcher\games\") || path.Contains(@"\xboxgames\");
            if (path.Contains(@"\ue_") || path.Contains(@"\engine\binaries\")) gameFolder = false; // Unreal Engine tools
            if (gameId || gameFolder) { Set(item, CatalogKind.Games, "Game", Genre(name, true) ?? Uncategorized, gameId ? 95 : 85); return; }

            KnownApp best = null;
            int bestScore = 0;
            string exe = ExeName(item.Target);
            string product = Normalize(item.Product), company = Normalize(item.Company), description = Normalize(item.Description);
            foreach (KnownApp a in userApps.Concat(Apps))
            {
                int score = 0;
                int length = 0;
                if (exe.Length > 0 && a.Executables.Contains(exe)) score += 60;
                else if (a.Executables.Contains(ExeName(item.OriginalName).ToLowerInvariant())) score += 30;
                if (a.Aliases.Contains(name)) score += 55;
                else if (!a.ExactOnly && a.Aliases.Any(x => HasPhrase(name, x))) score += 40;
                if (a.Aliases.Contains(product)) score += 35;
                else if (!a.ExactOnly && a.Aliases.Any(x => HasPhrase(product, x))) score += 25;
                if (a.Aliases.Contains(description)) score += 20;
                if (score == 0) continue;
                if (HasPhrase(company, a.Publisher)) score += 15;
                foreach (string alias in a.Aliases) if (HasPhrase(name, alias)) length = Math.Max(length, alias.Length);
                int rank = score * 100 + length; // "Opera GX" beats "Opera"
                if (rank > bestScore) { bestScore = rank; best = a; }
            }
            int confidence = Math.Min(99, bestScore / 100);
            if (best != null && confidence >= Threshold) { Set(item, CatalogKind.Applications, "Application", best.Category, confidence); return; }
            // A known game title without any other evidence.
            string genre = Genre(name, false);
            if (genre != null) { Set(item, CatalogKind.Games, "Game", genre, 60); return; }
            Set(item, CatalogKind.Applications, "Unknown", Other, confidence);
        }
    }
}
