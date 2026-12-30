using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace DexOrgan
{
    /// <summary>The single capsule window: chrome, input, animation and drawing.</summary>
    internal sealed partial class MainForm : Form
    {
        private enum Page { Home, Settings, Logs, Apps, Games, Flow }

        private const float HeaderHeight = 62;

        private readonly App app;
        private readonly Ui ui = new Ui();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly Dictionary<string, Spring> springs = new Dictionary<string, Spring>();
        private readonly Spring liquidX = new Spring(0);
        private readonly Spring liquidY = new Spring(0);
        private readonly float dpi;
        private readonly Image logo;
        private Bitmap canvas;
        private Page page = Page.Home;
        private float scrollY;
        private float contentHeight;
        private float time;
        private bool active = true;
        private bool busy;
        private volatile bool stopRequested;
        private bool closeWhenIdle;
        private string busyText = "";
        private string banner = "";
        private string confirmText;
        private Action confirmAction;
        private HitArea pressed;
        private Point lastLocation;
        private ContextMenuStrip menu;

        public MainForm(App app)
        {
            this.app = app;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;

            Text = "DexOrgan";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = true;
            KeyPreview = true;
            MinimumSize = new Size(Px(400), Px(560));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (ArgumentException) { }
            Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png");
            if (resource != null) logo = Image.FromStream(resource);
            RestoreWindow();

            timer.Interval = 16;
            timer.Tick += delegate { Frame(); };
            banner = app.StartupMessage ?? "";
            try
            {
                if (app.Config.FolderIconsEnabled) DecorateFolders();
                else RemoveFolderIconsFromDesktop();
            }
            catch (Exception ex) { app.Log("Folder icon startup: " + ex); }
            lastLocation = Location;
        }

        private int Px(float logical) { return (int)Math.Round(logical * dpi); }

        private float LogicalWidth { get { return ClientSize.Width / dpi; } }

        private float LogicalHeight { get { return ClientSize.Height / dpi; } }

        private bool Animated { get { return app.Config.Animations && app.Config.Profile != Config.Light; } }

        private bool UltraLive
        {
            get { return Animated && app.Config.Profile == Config.Ultra && active && Visible && WindowState != FormWindowState.Minimized; }
        }

        // ---------- window behaviour ----------

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000;                        // WS_EX_LAYERED
                p.Style |= 0x20000 | 0x10000 | 0x80000;      // minimize box, maximize box, system menu
                return p;
            }
        }

        private void RestoreWindow()
        {
            Rectangle r;
            bool maximized;
            bool saved = app.Store.LoadWindow(out r, out maximized);
            bool onScreen = false;
            if (saved)
            {
                foreach (Screen s in Screen.AllScreens)
                {
                    Rectangle title = new Rectangle(r.X + Px(40), r.Y, Math.Max(1, r.Width - Px(80)), Px(HeaderHeight));
                    if (s.WorkingArea.IntersectsWith(title)) onScreen = true;
                }
            }
            if (onScreen)
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = r;
                if (maximized) WindowState = FormWindowState.Maximized;
            }
            else
            {
                StartPosition = FormStartPosition.CenterScreen;
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                Size = new Size(Math.Min(Px(480), work.Width), Math.Min(Px(780), work.Height));
            }
        }

        private void SaveWindow()
        {
            Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            app.Store.SaveWindow(r, WindowState == FormWindowState.Maximized);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            const int WM_GETMINMAXINFO = 0x24;
            if (m.Msg == WM_NCHITTEST)
            {
                long value = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF)));
                m.Result = new IntPtr(HitTest(p.X / dpi, p.Y / dpi));
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_GETMINMAXINFO)
            {
                // A borderless window would otherwise cover the taskbar when maximized.
                Screen screen = Screen.FromHandle(m.HWnd);
                Native.MINMAXINFO info = (Native.MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.MINMAXINFO));
                info.MaxPosition.X = screen.WorkingArea.X - screen.Bounds.X;
                info.MaxPosition.Y = screen.WorkingArea.Y - screen.Bounds.Y;
                info.MaxSize.X = screen.WorkingArea.Width;
                info.MaxSize.Y = screen.WorkingArea.Height;
                System.Runtime.InteropServices.Marshal.StructureToPtr(info, m.LParam, false);
            }
        }

        private int HitTest(float x, float y)
        {
            const int Client = 1, Caption = 2, Left = 10, Right = 11, Top = 12, Bottom = 15, BottomRight = 17;
            float w = LogicalWidth, h = LogicalHeight;
            if (WindowState == FormWindowState.Normal)
            {
                if (x > w - 34 && y > h - 34) return BottomRight;
                if (x < 12) return Left;
                if (x > w - 12) return Right;
                if (y < 10) return Top;
                if (y > h - 12) return Bottom;
            }
            if (confirmText == null && y < HeaderHeight && FindHit(new PointF(x, y)) == null) return Caption;
            return Client;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Dwm.RoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Redraw();

            // One-time compatibility cleanup: restore shortcut icons made monochrome by older builds.
            string legacySkins = Path.Combine(app.DataDir, "skins");
            if (!app.TestMode && Directory.Exists(legacySkins))
            {
                try
                {
                    if (Directory.GetFiles(legacySkins, "*.ico", SearchOption.TopDirectoryOnly).Length > 0)
                    {
                        Module(CatalogKind.Applications);
                        RunInBackground("Restoring original application icon colours...", delegate
                        {
                            SkinShortcuts(true);
                            return "Original application icon colours restored.";
                        });
                    }
                }
                catch (Exception ex) { app.Log("Legacy icon restoration: " + ex.Message); }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (app != null) Redraw();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            SaveWindow();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (app == null) return;
            int dx = Location.X - lastLocation.X, dy = Location.Y - lastLocation.Y;
            lastLocation = Location;
            // Jumps to or from the minimized position are not dragging.
            if (!UltraLive || Math.Abs(dx) > 400 || Math.Abs(dy) > 400) return;
            liquidX.Velocity += Math.Max(-6f, Math.Min(6f, -dx * 0.18f));
            liquidY.Velocity += Math.Max(-6f, Math.Min(6f, -dy * 0.18f));
            timer.Start();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            active = true;
            Redraw();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            active = false;
            Redraw();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy)
            {
                // Finish the current file, then close.
                stopRequested = true;
                closeWhenIdle = true;
                busyText = "Finishing the current file, then closing...";
                e.Cancel = true;
                Redraw();
                return;
            }
            SaveWindow();
            timer.Stop();
            base.OnFormClosing(e);
        }

        // ---------- animation and drawing ----------

        /// <summary>A value that springs toward target (jumps there when animation is off).</summary>
        private float Anim(string key, float target)
        {
            Spring s;
            if (!springs.TryGetValue(key, out s))
            {
                s = new Spring(target);
                springs[key] = s;
            }
            s.Target = target;
            if (!Animated) s.Snap();
            else if (s.Moving && !timer.Enabled) timer.Start();
            return s.Value;
        }

        private void Frame()
        {
            bool moving = false;
            foreach (Spring s in springs.Values) moving |= s.Step();
            moving |= liquidX.Step();
            moving |= liquidY.Step();
            if (UltraLive) { time += 0.016f; moving = true; }
            Render();
            bool pendingSpring = false;
            foreach (Spring s in springs.Values) pendingSpring |= s.Moving;
            if (!moving && !pendingSpring) timer.Stop(); // nothing changes: no work at all
        }

        private void Redraw()
        {
            if (!Animated)
            {
                foreach (Spring s in springs.Values) s.Snap();
                liquidX.Snap();
                liquidY.Snap();
                timer.Stop();
            }
            Render();
            if (UltraLive) timer.Start();
        }

        private void Render()
        {
            if (!IsHandleCreated || WindowState == FormWindowState.Minimized || Width <= 0 || Height <= 0) return;
            if (canvas == null || canvas.Width != Width || canvas.Height != Height)
            {
                if (canvas != null) canvas.Dispose();
                canvas = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            }
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.ScaleTransform(dpi, dpi);

                float w = LogicalWidth, h = LogicalHeight;
                RectangleF capsule = new RectangleF(8, 8, w - 16, h - 16);
                GlassRenderer.DrawCapsule(g, capsule, app.Config, WindowState == FormWindowState.Maximized, time, liquidX.Value, liquidY.Value);

                ui.G = g;
                ui.Hits.Clear();
                ui.Clip = RectangleF.Empty;

                float width = Math.Min(w - 60, 500);
                float x = (w - width) / 2;
                DrawHeader(x, width);

                float top = HeaderHeight + 4;
                if (banner.Length > 0) top = DrawBanner(x, top, width);

                RectangleF body = new RectangleF(x - 4, top, width + 8, Math.Max(10, h - top - 42));
                GraphicsState state = g.Save();
                g.SetClip(body);
                ui.Clip = body;
                float slide = Animated ? (1 - Anim("page", 1)) * 18 : 0;
                float start = top + 6 - scrollY + slide;
                float end;
                if (page == Page.Home) end = DrawHome(x, start, width);
                else if (page == Page.Settings) end = DrawSettings(x, start, width);
                else if (page == Page.Logs) end = DrawLogs(x, start, width);
                else if (page == Page.Flow) end = DrawFlow(x, start, width);
                else end = DrawCatalog(page == Page.Games ? CatalogKind.Games : CatalogKind.Applications, x, start, width);
                contentHeight = end - start + 12;
                g.Restore(state);
                ui.Clip = RectangleF.Empty;

                float max = Math.Max(0, contentHeight - body.Height);
                if (scrollY > max) scrollY = max;
                if (max > 0) DrawScrollbar(body, max);

                ui.Text(app.TestMode ? "X E V R   \u00B7   TEST MODE: sample folder" : "X E V R", ui.Small,
                    app.TestMode ? Palette.Warn : Color.FromArgb(150, Palette.Dim), x, h - 38, width, 20, StringAlignment.Center);
                if (WindowState == FormWindowState.Normal) DrawGrip(w, h);
                if (confirmText != null) DrawConfirm(capsule, x, width);
            }
            GlassRenderer.Present(Handle, canvas);
        }

        private void DrawHeader(float x, float width)
        {
            float left = x;
            if (page != Page.Home)
            {
                left += ui.Chip("back", x, 29, "\u2039 Back", false, delegate { Go(Page.Home); }) + 8;
            }
            else if (logo != null)
            {
                ui.G.DrawImage(logo, x, 28, 24, 24);
                left += 32;
            }
            float right = x + width;
            WindowButton("win:close", right - 24, "\u00D7", delegate { Close(); });
            WindowButton("win:max", right - 50, WindowState == FormWindowState.Maximized ? "\u2750" : "\u25A1", delegate
            {
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            });
            WindowButton("win:min", right - 76, "\u2013", delegate { WindowState = FormWindowState.Minimized; });
            float chips = right - 84 - 62;
            ui.Chip("settings", chips, 29, "Settings", page == Page.Settings, delegate { Go(Page.Settings); });
            ui.Chip("logs", chips - 46, 29, "Logs", page == Page.Logs, delegate { Go(Page.Logs); });
            string title = page == Page.Home ? "DexOrgan" : page == Page.Settings ? "Settings" : page == Page.Logs ? "History"
                : page == Page.Games ? "Games" : page == Page.Flow ? "Start Action" : "Applications";
            ui.Text(title, ui.Title, Palette.Text, left, 28, chips - 50 - left, 24, StringAlignment.Near);
        }

        private void WindowButton(string key, float x, string symbol, Action click)
        {
            RectangleF r = new RectangleF(x, 29, 23, 22);
            if (ui.Hover == key)
            {
                using (GraphicsPath p = GlassRenderer.Round(r, 8))
                using (SolidBrush b = new SolidBrush(key == "win:close" ? Color.FromArgb(220, 196, 60, 70) : Color.FromArgb(40, 255, 255, 255)))
                    ui.G.FillPath(b, p);
            }
            ui.Text(symbol, ui.Title, Palette.Text, r.X - 4, r.Y - 1, r.Width + 8, r.Height, StringAlignment.Center);
            ui.AddHit(key, r, click);
        }

        private float DrawBanner(float x, float y, float width)
        {
            float textHeight = Math.Min(96, ui.G.MeasureString(banner, ui.Small, (int)(width - 24)).Height);
            RectangleF r = new RectangleF(x, y, width, textHeight + 14);
            using (GraphicsPath p = GlassRenderer.Round(r, 14))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(30, Palette.Warn)))
            using (Pen pen = new Pen(Color.FromArgb(110, Palette.Warn)))
            {
                ui.G.FillPath(fill, p);
                ui.G.DrawPath(pen, p);
            }
            using (SolidBrush b = new SolidBrush(Palette.Text))
                ui.G.DrawString(banner, ui.Small, b, new RectangleF(x + 12, y + 7, width - 24, textHeight));
            ui.AddHit("banner", r, delegate { banner = ""; });
            return r.Bottom + 4;
        }

        private void DrawScrollbar(RectangleF body, float max)
        {
            float thumb = Math.Max(30, body.Height * body.Height / (body.Height + max));
            float y = body.Y + (body.Height - thumb) * (scrollY / max);
            using (GraphicsPath p = GlassRenderer.Round(new RectangleF(body.Right + 4, y, 4, thumb), 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                ui.G.FillPath(b, p);
            float ratio = max / Math.Max(1, body.Height - thumb);
            HitArea h = ui.AddHit("scroll", new RectangleF(body.Right, body.Y, 12, body.Height), null);
            h.Drag = delegate(PointF at) { scrollY = Math.Max(0, Math.Min(max, (at.Y - body.Y - thumb / 2) * ratio)); };
        }

        private void DrawGrip(float w, float h)
        {
            using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1.5f))
            {
                ui.G.DrawArc(pen, w - 46, h - 46, 30, 30, 20, 50);
                ui.G.DrawArc(pen, w - 42, h - 42, 22, 22, 20, 50);
            }
        }

        private void DrawConfirm(RectangleF capsule, float x, float width)
        {
            ui.Hits.Clear(); // only the question can be clicked
            using (GraphicsPath p = GlassRenderer.Round(capsule, 46))
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(175, 3, 6, 12)))
                ui.G.FillPath(shade, p);
            float textHeight = ui.G.MeasureString(confirmText, ui.Normal, (int)(width - 40)).Height;
            RectangleF card = new RectangleF(x, capsule.Y + (capsule.Height - textHeight - 84) / 2, width, textHeight + 84);
            using (GraphicsPath p = GlassRenderer.Round(card, 24))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(27, 33, 51)))
            using (Pen pen = new Pen(Color.FromArgb(60, 255, 255, 255)))
            {
                ui.G.FillPath(b, p);
                ui.G.DrawPath(pen, p);
            }
            ui.Paragraph(confirmText, ui.Normal, Palette.Text, card.X + 20, card.Y + 16, width - 40, StringAlignment.Near);
            ui.Pill("win:no", new RectangleF(card.Right - 236, card.Bottom - 48, 104, 34), "Cancel", false, true, delegate { Answer(false); });
            ui.Pill("win:yes", new RectangleF(card.Right - 124, card.Bottom - 48, 104, 34), "Confirm", true, true, delegate { Answer(true); });
        }

        private void Ask(string text, Action action)
        {
            confirmText = text;
            confirmAction = action;
        }

        private void Answer(bool yes)
        {
            Action action = confirmAction;
            confirmText = null;
            confirmAction = null;
            if (yes && action != null) action();
        }

        private void Go(Page next)
        {
            if (page == next) return;
            page = next;
            scrollY = 0;
            logGroups = null;
            openItem = "";
            itemSearch = "";
            itemFilter = "";
            Spring s;
            if (springs.TryGetValue("page", out s)) s.Value = 0;
            if (Animated) liquidX.Velocity += app.Config.Profile == Config.Ultra ? 3f : 1.2f;
            if (Animated) timer.Start();
        }

        // ---------- input ----------

        private HitArea FindHit(PointF at)
        {
            for (int i = ui.Hits.Count - 1; i >= 0; i--)
                if (ui.Hits[i].Bounds.Contains(at)) return ui.Hits[i];
            return null;
        }

        private PointF Logical(MouseEventArgs e) { return new PointF(e.X / dpi, e.Y / dpi); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressed != null && pressed.Drag != null && e.Button == MouseButtons.Left)
            {
                pressed.Drag(Logical(e));
                Redraw();
                return;
            }
            HitArea h = FindHit(Logical(e));
            string key = h == null ? "" : h.Key;
            if (key == ui.Hover) return;
            ui.Hover = key;
            Cursor = h == null || key == "banner" ? Cursors.Default : Cursors.Hand;
            Redraw();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (ui.Hover.Length == 0) return;
            ui.Hover = "";
            Redraw();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = FindHit(Logical(e));
            if (pressed != null && pressed.Drag != null)
            {
                pressed.Drag(Logical(e));
                Redraw();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            HitArea was = pressed;
            pressed = null;
            if (was == null || e.Button != MouseButtons.Left) return;
            if (was.Release != null) was.Release();
            HitArea now = FindHit(Logical(e));
            if (was.Click != null && now != null && now.Key == was.Key && (!busy || was.Key.StartsWith("win:"))) was.Click();
            if (!IsDisposed) Redraw();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (confirmText != null) return;
            scrollY = Math.Max(0, scrollY - e.Delta / 120f * 56);
            Redraw();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                if (confirmText != null) Answer(false);
                else Go(Page.Home);
            }
            else if (e.KeyCode == Keys.Enter && confirmText != null) Answer(true);
            else if (e.KeyCode == Keys.F5 && !busy && confirmText == null)
            {
                if (page == Page.Apps) Scan(Module(CatalogKind.Applications));
                else if (page == Page.Games) Scan(Module(CatalogKind.Games));
                else StartScan();
            }
            else if (e.KeyCode == Keys.PageDown) scrollY += 200;
            else if (e.KeyCode == Keys.PageUp) scrollY = Math.Max(0, scrollY - 200);
            else return;
            Redraw();
        }

        // ---------- helpers ----------

        /// <summary>Drop-down list next to the thing that was clicked.</summary>
        private void ShowMenu(float x, float y, IList<string> items, string current, Action<string> pick)
        {
            if (menu != null) menu.Dispose();
            menu = new ContextMenuStrip();
            foreach (string item in items)
            {
                string value = item;
                ToolStripMenuItem entry = new ToolStripMenuItem(value.StartsWith("file:") ? value.Substring(5) + " (imported)" : value);
                entry.Checked = value == current;
                entry.Click += delegate { pick(value); Redraw(); };
                menu.Items.Add(entry);
            }
            menu.Show(this, new Point(Px(x), Px(y)));
        }

        /// <summary>Runs file work off the UI thread so the window stays responsive.</summary>
        private void RunInBackground(string text, Func<string> work)
        {
            if (busy) return; // one workflow at a time
            busy = true;
            stopRequested = false;
            busyText = text;
            Redraw();
            Thread thread = new Thread(delegate()
            {
                string message;
                try { message = work(); }
                catch (Exception ex)
                {
                    message = ex.Message;
                    app.Log(ex.ToString());
                }
                BeginInvoke(new MethodInvoker(delegate
                {
                    busy = false;
                    busyText = "";
                    banner = message ?? "";
                    logGroups = null;
                    if (closeWhenIdle) { Close(); return; }
                    Redraw();
                    Native.Trim();
                }));
            });
            thread.SetApartmentState(ApartmentState.STA); // needed for reading shortcuts
            thread.IsBackground = true;
            thread.Start();
        }

        private void Progress(string text)
        {
            BeginInvoke(new MethodInvoker(delegate
            {
                if (!busy || closeWhenIdle) return;
                busyText = text;
                Redraw();
            }));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                ui.Dispose();
                if (canvas != null) canvas.Dispose();
                if (logo != null) logo.Dispose();
                if (menu != null) menu.Dispose();
                ClearItemIcons();
            }
            base.Dispose(disposing);
        }
    }
}
