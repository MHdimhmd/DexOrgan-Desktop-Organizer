using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DexOrgan
{
    /// <summary>Everything that lives as long as the program: paths, settings, history.</summary>
    internal sealed class App : IDisposable
    {
        public const string Version = "1.5.5";

        public readonly string Desktop;
        public readonly string DataDir;
        public readonly bool TestMode;
        public readonly SettingsStore Store;
        public readonly IconStore Icons;
        public readonly HistoryStore History;   // null when the file is damaged
        public readonly WorkflowStore Workflow;
        public readonly Organizer Organizer;
        public readonly string StartupMessage;
        public Config Config;

        public App()
        {
            string over = Environment.GetEnvironmentVariable("DEXORGAN_DESKTOP");
            TestMode = !string.IsNullOrEmpty(over);
            Desktop = Path.GetFullPath(TestMode ? over : KnownFolders.Desktop());

            string data = Environment.GetEnvironmentVariable("DEXORGAN_DATA");
            if (string.IsNullOrEmpty(data))
                data = TestMode ? Path.Combine(Path.GetDirectoryName(Desktop), "dexorgan-test-data")
                                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DexOrgan");
            DataDir = Path.GetFullPath(data);
            Directory.CreateDirectory(DataDir);

            Store = new SettingsStore(DataDir, TestMode ? @"Software\DexOrgan\Test" : @"Software\DexOrgan");
            Config = Store.Load();
            Workflow = new WorkflowStore(DataDir, Desktop);
            Icons = new IconStore(DataDir);
            string iconStartupWarning = "";
            if (!TestMode)
            {
                try
                {
                    if (Config.SystemIconsEnabled) SystemDesktopIcons.Apply(DataDir, Config.IconTheme, FolderIcons.WallpaperIsLight());
                    else SystemDesktopIcons.Restore(DataDir);
                }
                catch (Exception ex)
                {
                    Log("Desktop system icon startup: " + ex);
                    iconStartupWarning = "Desktop system icons could not be applied: " + ex.Message;
                }
            }
            StartupMessage = string.IsNullOrEmpty(iconStartupWarning) ? Store.Warning
                : iconStartupWarning + (string.IsNullOrEmpty(Store.Warning) ? "" : "\n" + Store.Warning);
            try
            {
                History = new HistoryStore(DataDir);
                Organizer = new Organizer(History);
                Report recovered = Organizer.Recover();
                if (recovered.Moved + recovered.Failed + recovered.Messages.Count > 0)
                {
                    foreach (string m in recovered.Messages) Log(m);
                    StartupMessage = string.Format("Recovered after an interruption: {0} finished, {1} not finished.", recovered.Moved, recovered.Failed);
                }
            }
            catch (Exception ex)
            {
                History = null;
                Organizer = null;
                StartupMessage = "History cannot be used, so organizing is turned off. " + ex.Message;
                Log(ex.ToString());
            }
        }

        public string LogFile { get { return Path.Combine(DataDir, "log.txt"); } }

        public void Log(string message)
        {
            WriteLog(LogFile, message);
        }

        /// <summary>Appends to the error log and keeps it small.</summary>
        public static void WriteLog(string file, string message)
        {
            try
            {
                if (File.Exists(file) && new FileInfo(file).Length > 200000)
                {
                    string all = File.ReadAllText(file);
                    File.WriteAllText(file, all.Substring(all.Length / 2), Encoding.UTF8);
                }
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            Icons.Dispose();
        }

        /// <summary>A small native dialog for typing a value. Returns null on cancel.</summary>
        public static string Prompt(IWin32Window owner, string title, string value)
        {
            float dpi;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            using (Form form = new Form())
            using (TextBox box = new TextBox())
            using (Button ok = new Button())
            using (Button cancel = new Button())
            {
                form.Text = title;
                form.Font = new Font("Segoe UI", 9f);
                form.AutoScaleMode = AutoScaleMode.None;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.CenterParent;
                form.ClientSize = new Size((int)(360 * dpi), (int)(86 * dpi));
                box.SetBounds((int)(12 * dpi), (int)(14 * dpi), (int)(336 * dpi), (int)(24 * dpi));
                box.Text = value;
                ok.SetBounds((int)(192 * dpi), (int)(48 * dpi), (int)(75 * dpi), (int)(26 * dpi));
                ok.Text = "OK";
                ok.DialogResult = DialogResult.OK;
                cancel.SetBounds((int)(273 * dpi), (int)(48 * dpi), (int)(75 * dpi), (int)(26 * dpi));
                cancel.Text = "Cancel";
                cancel.DialogResult = DialogResult.Cancel;
                form.Controls.Add(box);
                form.Controls.Add(ok);
                form.Controls.Add(cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }
}
