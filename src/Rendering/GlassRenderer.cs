using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace DexOrgan
{
    internal static class Palette
    {
        public static readonly Color Text = Color.FromArgb(238, 241, 248);
        public static readonly Color Dim = Color.FromArgb(154, 164, 184);
        public static readonly Color Accent = Color.FromArgb(124, 199, 255);
        public static readonly Color Ink = Color.FromArgb(7, 18, 31);
        public static readonly Color Warn = Color.FromArgb(232, 184, 74);
    }

    internal static class GlassRenderer
    {
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>A rounded shape whose corners breathe and whose sides bulge like liquid.</summary>
        private static GraphicsPath Liquid(RectangleF r, float radius, float wave, float bx, float by)
        {
            float a = radius * 2 + wave * 22;
            float b = radius * 2 - wave * 14;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, a, a, 180, 90);
            p.AddBezier(r.X + a / 2, r.Y, r.X + r.Width * .35f, r.Y + by, r.X + r.Width * .65f, r.Y + by, r.Right - b / 2, r.Y);
            p.AddArc(r.Right - b, r.Y, b, b, 270, 90);
            p.AddBezier(r.Right, r.Y + b / 2, r.Right + bx, r.Y + r.Height * .35f, r.Right + bx, r.Y + r.Height * .65f, r.Right, r.Bottom - a / 2);
            p.AddArc(r.Right - a, r.Bottom - a, a, a, 0, 90);
            p.AddBezier(r.Right - a / 2, r.Bottom, r.X + r.Width * .65f, r.Bottom + by, r.X + r.Width * .35f, r.Bottom + by, r.X + b / 2, r.Bottom);
            p.AddArc(r.X, r.Bottom - b, b, b, 90, 90);
            p.AddBezier(r.X, r.Bottom - b / 2, r.X + bx, r.Y + r.Height * .65f, r.X + bx, r.Y + r.Height * .35f, r.X, r.Y + a / 2);
            p.CloseFigure();
            return p;
        }

        public static void DrawCapsule(Graphics g, RectangleF r, Config config, bool maximized, float time, float liquidX, float liquidY)
        {
            bool light = config.Profile == Config.Light;
            bool ultra = config.Profile == Config.Ultra && config.Animations;
            float radius = maximized ? 22f : 46f;
            float wave = ultra ? (float)Math.Sin(time * 0.9) * 0.5f : 0f;
            float bx = light ? 0 : Math.Max(-7f, Math.Min(7f, liquidX));
            float by = light ? 0 : Math.Max(-7f, Math.Min(7f, liquidY));
            int alpha = light ? 255 : (int)(255 * (100 - config.Transparency) / 100f);

            using (GraphicsPath path = Liquid(r, radius, wave, bx, by))
            {
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(alpha, 24, 29, 44))) g.FillPath(fill, path);
                if (!light)
                {
                    using (LinearGradientBrush top = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height * .3f + 2),
                        Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    {
                        g.SetClip(path);
                        g.FillRectangle(top, r.X, r.Y, r.Width, r.Height * .3f);
                        if (ultra)
                        {
                            float x = r.X - 260 + ((time * 70f) % (r.Width + 520)) + liquidX * 6;
                            RectangleF band = new RectangleF(x, r.Y, 150, r.Height);
                            using (LinearGradientBrush shine = new LinearGradientBrush(band, Color.Transparent, Color.Transparent, 15f))
                            {
                                ColorBlend blend = new ColorBlend();
                                blend.Positions = new float[] { 0f, .5f, 1f };
                                blend.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(24, 190, 225, 255), Color.FromArgb(0, 255, 255, 255) };
                                shine.InterpolationColors = blend;
                                g.FillRectangle(shine, band);
                            }
                        }
                        g.ResetClip();
                    }
                }
                using (Pen border = new Pen(Color.FromArgb(light ? 70 : 55, 255, 255, 255), 1f)) g.DrawPath(border, path);
            }
        }

        /// <summary>Shows the bitmap as the window, with per-pixel transparency.</summary>
        public static void Present(IntPtr window, Bitmap bitmap)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr memory = Native.CreateCompatibleDC(screen);
            IntPtr handle = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            try
            {
                handle = bitmap.GetHbitmap(Color.FromArgb(0));
                previous = Native.SelectObject(memory, handle);
                Native.SIZE size = new Native.SIZE();
                size.CX = bitmap.Width;
                size.CY = bitmap.Height;
                Native.POINT source = new Native.POINT();
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;
                Native.UpdateLayeredWindow(window, screen, IntPtr.Zero, ref size, memory, ref source, 0, ref blend, 2);
            }
            finally
            {
                if (previous != IntPtr.Zero) Native.SelectObject(memory, previous);
                if (handle != IntPtr.Zero) Native.DeleteObject(handle);
                Native.DeleteDC(memory);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    internal sealed class HitArea
    {
        public string Key;
        public RectangleF Bounds;
        public Action Click;
        public Action<PointF> Drag;
        public Action Release;
    }

    /// <summary>A tiny owner-drawn toolkit: each frame draws the widgets and records their click areas.</summary>
    internal sealed class Ui : IDisposable
    {
        public Graphics G;
        public readonly List<HitArea> Hits = new List<HitArea>();
        public string Hover = "";
        public RectangleF Clip = RectangleF.Empty;

        public readonly Font Normal = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        public readonly Font Small = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        public readonly Font Bold = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        public readonly Font Title = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
        public readonly Font Big = new Font("Segoe UI", 24f, FontStyle.Bold, GraphicsUnit.Pixel);

        public void Dispose()
        {
            Normal.Dispose();
            Small.Dispose();
            Bold.Dispose();
            Title.Dispose();
            Big.Dispose();
        }

        /// <summary>False when a row is scrolled out of view and need not be drawn.</summary>
        public bool Visible(float y, float height)
        {
            return Clip.IsEmpty || (y + height >= Clip.Top && y <= Clip.Bottom);
        }

        public HitArea AddHit(string key, RectangleF r, Action click)
        {
            HitArea h = new HitArea();
            h.Key = key;
            h.Bounds = Clip.IsEmpty ? r : RectangleF.Intersect(r, Clip);
            h.Click = click;
            if (h.Bounds.Width > 0 && h.Bounds.Height > 0) Hits.Add(h);
            return h;
        }

        public void Text(string text, Font font, Color color, float x, float y, float w, float h, StringAlignment align)
        {
            if (w <= 0) return;
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat f = new StringFormat(StringFormatFlags.NoWrap))
            {
                f.Alignment = align;
                f.LineAlignment = StringAlignment.Center;
                f.Trimming = StringTrimming.EllipsisCharacter;
                G.DrawString(text, font, b, new RectangleF(x, y, w, h), f);
            }
        }

        /// <summary>Wrapped text; returns the height used.</summary>
        public float Paragraph(string text, Font font, Color color, float x, float y, float w, StringAlignment align)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat f = new StringFormat())
            {
                f.Alignment = align;
                SizeF size = G.MeasureString(text, font, (int)w, f);
                float h = (float)Math.Ceiling(size.Height) + 2;
                G.DrawString(text, font, b, new RectangleF(x, y, w, h), f);
                return h;
            }
        }

        public void Card(RectangleF r, float radius, int alpha)
        {
            using (GraphicsPath p = GlassRenderer.Round(r, radius))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
            using (Pen pen = new Pen(Color.FromArgb(32, 255, 255, 255)))
            {
                G.FillPath(b, p);
                G.DrawPath(pen, p);
            }
        }

        public void Pill(string key, RectangleF r, string text, bool primary, bool enabled, Action click)
        {
            bool hot = enabled && Hover == key;
            Color fill = primary ? Color.FromArgb(enabled ? (hot ? 255 : 225) : 80, Palette.Accent)
                                 : Color.FromArgb(hot ? 45 : 22, 255, 255, 255);
            using (GraphicsPath p = GlassRenderer.Round(r, r.Height / 2))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen pen = new Pen(Color.FromArgb(primary ? 0 : 40, 255, 255, 255)))
            {
                G.FillPath(b, p);
                G.DrawPath(pen, p);
            }
            Color ink = primary ? Palette.Ink : (enabled ? Palette.Text : Palette.Dim);
            Text(text, Bold, ink, r.X + 4, r.Y, r.Width - 8, r.Height, StringAlignment.Center);
            if (enabled) AddHit(key, r, click);
        }

        /// <summary>A small button; returns its width.</summary>
        public float Chip(string key, float x, float y, string text, bool selected, Action click)
        {
            float w = Math.Min(320f, G.MeasureString(text, Small).Width + 18);
            RectangleF r = new RectangleF(x, y, w, 22);
            Color fill = selected ? Color.FromArgb(230, Palette.Accent) : Color.FromArgb(Hover == key ? 45 : 20, 255, 255, 255);
            using (GraphicsPath p = GlassRenderer.Round(r, 11))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen pen = new Pen(Color.FromArgb(35, 255, 255, 255)))
            {
                G.FillPath(b, p);
                G.DrawPath(pen, p);
            }
            Text(text, Small, selected ? Palette.Ink : Palette.Text, x + 2, y, w - 4, 22, StringAlignment.Center);
            AddHit(key, r, click);
            return w;
        }

        public void Toggle(string key, float x, float y, string label, float knob, Action click)
        {
            RectangleF track = new RectangleF(x, y + 2, 34, 18);
            float t = Math.Max(0f, Math.Min(1f, knob));
            Color color = Color.FromArgb(255, (int)(70 + t * 54), (int)(78 + t * 121), (int)(100 + t * 155));
            using (GraphicsPath p = GlassRenderer.Round(track, 9))
            using (SolidBrush b = new SolidBrush(color))
                G.FillPath(b, p);
            float stretch = Math.Abs(knob - t) * 20; // elastic overshoot of the spring
            using (SolidBrush white = new SolidBrush(Color.White))
                G.FillEllipse(white, x + 2 + knob * 16 - stretch / 2, y + 4, 14 + stretch, 14);
            float w = label.Length == 0 ? 0 : G.MeasureString(label, Normal).Width + 4;
            if (w > 0) Text(label, Normal, Palette.Text, x + 42, y, w, 22, StringAlignment.Near);
            AddHit(key, new RectangleF(x, y, 42 + w, 22), click);
        }
    }
}
