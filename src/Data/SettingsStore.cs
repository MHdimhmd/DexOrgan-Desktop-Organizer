using System;
using System.Drawing;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace DexOrgan
{
    /// <summary>Scalar settings live in the Registry; categories and rules in a text file.</summary>
    internal sealed class SettingsStore
    {
        private readonly string key;
        private readonly string file;
        public string Warning;

        public SettingsStore(string dataDir, string registryKey)
        {
            Directory.CreateDirectory(dataDir);
            file = Path.Combine(dataDir, "config.txt");
            key = registryKey;
        }

        public Config Load()
        {
            Config c = Config.Defaults();
            bool migrated = false;
            if (File.Exists(file))
            {
                try
                {
                    string saved = File.ReadAllText(file, Encoding.UTF8);
                    string header = saved.Replace("\r", "").Split('\n')[0];
                    c.Deserialize(saved);
                    if (header == "DEXORGAN-CONFIG\t1")
                    {
                        c.MergeBuiltInDefaults();
                        migrated = true;
                    }
                }
                catch (Exception ex)
                {
                    // Keep the damaged file for inspection instead of overwriting it.
                    string bad = file + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bad";
                    File.Move(file, bad);
                    Warning = "Categories and rules were damaged and reset to defaults. Old file: " + bad + " (" + ex.Message + ")";
                    c = Config.Defaults();
                }
            }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key))
            {
                c.Profile = Convert.ToString(k.GetValue("Profile", c.Profile));
                c.Transparency = ReadInt(k, "Transparency", c.Transparency);
                c.Animations = ReadInt(k, "Animations", 1) != 0;
                c.CreateFolders = ReadInt(k, "CreateFolders", 1) != 0;
                c.Shortcuts = ReadInt(k, "Shortcuts", 0) != 0;
            }
            c.Validate();
            if (migrated)
            {
                try
                {
                    Save(c);
                    Warning = "File categories were updated. Existing custom icons and settings were preserved.";
                }
                catch (Exception ex)
                {
                    Warning = "New file categories are active for this session, but the settings upgrade could not be saved: " + ex.Message;
                }
            }
            return c;
        }

        private static int ReadInt(RegistryKey k, string name, int fallback)
        {
            object v = k.GetValue(name);
            return v is int ? (int)v : fallback;
        }

        public void Save(Config c)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("Profile", c.Profile);
                k.SetValue("Transparency", c.Transparency);
                k.SetValue("Animations", c.Animations ? 1 : 0);
                k.SetValue("CreateFolders", c.CreateFolders ? 1 : 0);
                k.SetValue("Shortcuts", c.Shortcuts ? 1 : 0);
            }
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, c.Serialize(), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }

        public void SaveWindow(Rectangle r, bool maximized)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("WindowX", r.X);
                k.SetValue("WindowY", r.Y);
                k.SetValue("WindowW", r.Width);
                k.SetValue("WindowH", r.Height);
                k.SetValue("Maximized", maximized ? 1 : 0);
            }
        }

        public bool LoadWindow(out Rectangle r, out bool maximized)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key))
            {
                r = new Rectangle(ReadInt(k, "WindowX", 0), ReadInt(k, "WindowY", 0), ReadInt(k, "WindowW", 0), ReadInt(k, "WindowH", 0));
                maximized = ReadInt(k, "Maximized", 0) != 0;
                return r.Width > 0 && r.Height > 0;
            }
        }
    }
}
