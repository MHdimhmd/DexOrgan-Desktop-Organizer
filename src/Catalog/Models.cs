using System;
using System.Collections.Generic;

namespace DexOrgan
{
    internal enum CatalogKind { Applications = 0, Games = 1 }

    /// <summary>One discovered shortcut.</summary>
    internal sealed class ShortcutItem
    {
        // Where it was found. The lower number is preferred when duplicates exist.
        public const int Organized = 0, UserDesktop = 1, PublicDesktop = 2, UserStart = 3, CommonStart = 4;

        public string Path = "";
        public string Name = "";
        public int Source;
        public long Size;
        public long Mtime;
        public string Target = "";
        public string Arguments = "";
        public string WorkingDir = "";
        public string Url = "";
        public string Product = "";
        public string Company = "";
        public string Description = "";
        public string IconLocation = "";
        public string OriginalName = "";
        public string Version = "";

        public bool Broken;
        public CatalogKind Kind;
        public string Category = "";
        public int Confidence;
        public string Role = "";        // Application, Game launcher, Game, Gaming utility
        public string Launcher = "";
        public string DuplicateOf = ""; // path of the shortcut that is retained
        public bool Selected;

        public string Identity
        {
            get
            {
                // A program file is its own thing, not a duplicate of the shortcuts that point to it.
                if (Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "exe:" + Name.ToLowerInvariant() + ":" + Size;
                string game = Recognizer.GameId(Target, Arguments, Url);
                if (game.Length > 0) return game;
                if (Url.Length > 0) return Url.ToLowerInvariant();
                if (Target.Length > 0) return Target.Trim().Trim('"').ToLowerInvariant() + "|" + Arguments.Trim();
                return "name:" + Name.ToLowerInvariant();
            }
        }

        public string SourceName
        {
            get
            {
                if (Source == Organized) return "Organized";
                if (Source == UserDesktop) return "Desktop";
                if (Source == PublicDesktop) return "Public Desktop";
                if (Source == UserStart) return "Start Menu";
                return "Start Menu (all users)";
            }
        }
    }
}
