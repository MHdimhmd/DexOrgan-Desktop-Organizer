using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DexOrgan")]
[assembly: AssemblyDescription("Desktop Organizer")]
[assembly: AssemblyCompany("XEVR")]
[assembly: AssemblyProduct("DexOrgan")]
[assembly: AssemblyVersion("1.5.4.0")]
[assembly: AssemblyFileVersion("1.5.4.0")]

namespace DexOrgan
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // One instance only: two would fight over the history file.
            bool test = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DEXORGAN_DESKTOP"));
            bool first;
            using (Mutex mutex = new Mutex(true, test ? "DexOrgan.Test" : "DexOrgan", out first))
            {
                if (!first)
                {
                    MessageBox.Show("DexOrgan is already running.", "DexOrgan");
                    return;
                }
                try
                {
                    using (App app = new App())
                    {
                        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                        Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                        {
                            app.Log(e.Exception.ToString());
                            MessageBox.Show(e.Exception.Message, "DexOrgan");
                        };
                        Application.Run(new MainForm(app));
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.ToString(), "DexOrgan could not start");
                }
                GC.KeepAlive(mutex);
            }
        }
    }
}
