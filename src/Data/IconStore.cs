using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace DexOrgan
{
    /// <summary>Built-in icons are Segoe MDL2 Assets glyphs; imported PNG/ICO files are copied to the data folder.</summary>
    internal sealed class IconStore : IDisposable
    {
        private const int CacheLimit = 64;
        private static readonly string[,] Glyphs = new string[,] {
            { "image", "\uE8B9" }, { "file-text", "\uE8A5" }, { "video", "\uE714" }, { "music", "\uE8D6" }, { "code-2", "\uE943" },
            { "briefcase-business", "\uE821" }, { "graduation-cap", "\uE7BE" }, { "app-window", "\uE71D" }, { "gamepad-2", "\uE7FC" },
            { "archive", "\uE7B8" }, { "download", "\uE896" }, { "wrench", "\uE90F" }, { "monitor", "\uE7F4" }, { "folder", "\uE8B7" } };

        private readonly string dir;
        private readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        private readonly Font glyphFont = new Font("Segoe MDL2 Assets", 14f, FontStyle.Regular, GraphicsUnit.Pixel);

        public IconStore(string dataDir)
        {
            dir = Path.Combine(dataDir, "icons");
        }

        public List<string> Names()
        {
            List<string> names = new List<string>();
            for (int i = 0; i < Glyphs.GetLength(0); i++) names.Add(Glyphs[i, 0]);
            if (Directory.Exists(dir))
                names.AddRange(Directory.EnumerateFiles(dir).Select(f => "file:" + Path.GetFileName(f)));
            return names;
        }

        private static string Glyph(string name)
        {
            for (int i = 0; i < Glyphs.GetLength(0); i++)
                if (Glyphs[i, 0] == name) return Glyphs[i, 1];
            return "\uE8B7";
        }

        private static Bitmap Decode(string path)
        {
            using (MemoryStream s = new MemoryStream(File.ReadAllBytes(path)))
            {
                if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    using (Icon icon = new Icon(s, 48, 48)) return icon.ToBitmap();
                }
                using (Image image = Image.FromStream(s)) return new Bitmap(image, 48, 48);
            }
        }

        private Bitmap Load(string name)
        {
            Bitmap b;
            if (cache.TryGetValue(name, out b)) return b;
            try
            {
                b = Decode(Path.Combine(dir, Path.GetFileName(name.Substring(5))));
            }
            catch (Exception) { b = null; }
            if (cache.Count >= CacheLimit) ClearCache();
            cache[name] = b;
            return b;
        }

        public void Draw(Graphics g, string name, float x, float y, float size, Brush brush)
        {
            if (name.StartsWith("file:"))
            {
                Bitmap b = Load(name);
                if (b != null) { g.DrawImage(b, x, y, size, size); return; }
            }
            using (StringFormat f = new StringFormat())
            {
                f.Alignment = StringAlignment.Center;
                f.LineAlignment = StringAlignment.Center;
                g.DrawString(Glyph(name), glyphFont, brush, new RectangleF(x - 3, y - 2, size + 6, size + 6), f);
            }
        }

        /// <summary>Returns the full path of an imported icon stored in DexOrgan's private icon directory.</summary>
        public string ResolveFile(string name)
        {
            if (string.IsNullOrEmpty(name) || !name.StartsWith("file:", StringComparison.Ordinal))
                throw new InvalidDataException("The selected value is not an imported icon.");
            string file = Path.GetFileName(name.Substring(5));
            string full = Path.GetFullPath(Path.Combine(dir, file));
            string prefix = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                throw new FileNotFoundException("The imported icon could not be found.", full);
            return full;
        }

        /// <summary>Validates and copies an image; returns its icon name.</summary>
        public string Import(string source)
        {
            string ext = Path.GetExtension(source).ToLowerInvariant();
            if (ext != ".png" && ext != ".ico") throw new InvalidDataException("Choose a PNG or ICO file.");
            if (new FileInfo(source).Length > 1024 * 1024) throw new InvalidDataException("The image must be smaller than 1 MB.");
            using (Bitmap check = Decode(source)) { }
            Directory.CreateDirectory(dir);
            string stem = new string(Path.GetFileNameWithoutExtension(source).Where(char.IsLetterOrDigit).Take(30).ToArray());
            if (stem.Length == 0) stem = "icon";
            string name = stem + ext;
            for (int n = 2; File.Exists(Path.Combine(dir, name)); n++) name = stem + n + ext;
            File.Copy(source, Path.Combine(dir, name), false);
            return "file:" + name;
        }

        private void ClearCache()
        {
            foreach (Bitmap b in cache.Values)
                if (b != null) b.Dispose();
            cache.Clear();
        }

        public void Dispose()
        {
            ClearCache();
            glyphFont.Dispose();
        }
    }
}
