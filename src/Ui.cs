using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KeychronDpi
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(23, 25, 30);
        public static readonly Color Card = Color.FromArgb(38, 41, 48);
        public static readonly Color CardHover = Color.FromArgb(50, 54, 63);
        public static readonly Color Line = Color.FromArgb(42, 46, 54);
        public static readonly Color Track = Color.FromArgb(52, 56, 65);
        public static readonly Color Text = Color.FromArgb(240, 242, 246);
        public static readonly Color TextDim = Color.FromArgb(200, 205, 214);
        public static readonly Color Muted = Color.FromArgb(138, 146, 160);
        public static readonly Color Accent = Color.FromArgb(91, 140, 255);
        public static readonly Color AccentDim = Color.FromArgb(45, 64, 110);
        public static readonly Color Battery = Color.FromArgb(96, 202, 143);
        public static readonly Color Error = Color.FromArgb(255, 110, 110);

        // Translucent whites used for the frosted-glass surfaces. These blend
        // against the live backdrop the form paints, so they must stay alpha.
        public static readonly Color GlassFill = Color.FromArgb(26, 255, 255, 255);
        public static readonly Color GlassFillHover = Color.FromArgb(48, 255, 255, 255);
        public static readonly Color GlassFillDown = Color.FromArgb(70, 255, 255, 255);
        public static readonly Color GlassEdge = Color.FromArgb(40, 255, 255, 255);
        public static readonly Color GlassHairline = Color.FromArgb(34, 255, 255, 255);
        public static readonly Color GlassTrack = Color.FromArgb(64, 255, 255, 255);

        public static readonly Font Body = new Font("Segoe UI", 9f);
        public static readonly Font Small = new Font("Segoe UI", 8f);
        public static readonly Font Hint = new Font("Segoe UI", 7.5f);
        public static readonly Font Big = new Font("Segoe UI Semibold", 27f);
        public static readonly Font Unit = new Font("Segoe UI", 10f);
        public static readonly Font Preset = new Font("Segoe UI Semibold", 9.5f);
    }

    internal static class Draw
    {
        public static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            if (w <= 0f) w = 0.1f;
            if (h <= 0f) h = 0.1f;
            float d = Math.Min(r * 2f, Math.Min(w, h));
            path.AddArc(x, y, d, d, 180f, 90f);
            path.AddArc(x + w - d, y, d, d, 270f, 90f);
            path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            path.AddArc(x, y + h - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static string Dpi(int value)
        {
            return value.ToString("N0");
        }
    }

    internal sealed class AppIcon
    {
        private static Icon _icon;

        public static Icon Get()
        {
            if (_icon == null)
            {
                try
                {
                    _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                }
                catch (Exception)
                {
                    _icon = null;
                }
                if (_icon == null)
                    _icon = SystemIcons.Application;
            }
            return _icon;
        }
    }

    /// <summary>
    /// Builds the frosted-glass backdrop: a blurred, tinted snapshot of whatever
    /// is currently behind the window. DWM's own acrylic/mica backdrops do not
    /// render behind plain GDI content, so the blur is done here instead.
    /// </summary>
    internal static class Glass
    {
        private const int Pad = 44;

        /// <summary>Returns null when the screen cannot be sampled, or when the
        /// backdrop has not changed since the last call — the caller keeps its
        /// current background either way.</summary>
        public static Bitmap Build(Rectangle windowOnScreen, Rectangle clientOnScreen, Size clientSize, ref int signature)
        {
            try
            {
                Rectangle cap = Rectangle.Inflate(windowOnScreen, Pad, Pad);
                cap = Rectangle.Intersect(cap, SystemInformation.VirtualScreen);
                if (cap.Width < windowOnScreen.Width || cap.Height < windowOnScreen.Height)
                    return null; // window hangs off the desktop: nothing to sample

                Bitmap raw = new Bitmap(cap.Width, cap.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(raw))
                    g.CopyFromScreen(cap.Location, Point.Empty, raw.Size);

                // Nothing behind us moved, so there is no point blurring again.
                int sig = Sample(raw, cap, windowOnScreen);
                if (sig == signature)
                {
                    raw.Dispose();
                    return null;
                }
                signature = sig;

                Rectangle hole = new Rectangle(
                    windowOnScreen.X - cap.X, windowOnScreen.Y - cap.Y,
                    windowOnScreen.Width, windowOnScreen.Height);
                FillFromEdges(raw, hole);
                Blur(raw, 13, 2);
                Tint(raw, Color.FromArgb(190, 20, 22, 27));
                Sheen(raw);

                Rectangle crop = new Rectangle(
                    clientOnScreen.X - cap.X, clientOnScreen.Y - cap.Y,
                    clientSize.Width, clientSize.Height);

                Bitmap glass = new Bitmap(clientSize.Width, clientSize.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(glass))
                {
                    // 1:1 copy, so no interpolation is needed
                    g.DrawImage(raw, new Rectangle(0, 0, clientSize.Width, clientSize.Height),
                        crop, GraphicsUnit.Pixel);
                }
                raw.Dispose();
                return glass;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Reads a sparse ring of pixels around the window; two calls
        /// with the same value mean the backdrop did not change.</summary>
        private static int Sample(Bitmap bmp, Rectangle cap, Rectangle hole)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] px = new byte[stride * bmp.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                int hash = 17;
                for (int i = 0; i < 40; i++)
                {
                    // walk the ring just outside the window
                    double t = i / 40.0 * 4.0;
                    int side = (int)t;
                    double u = t - side;
                    int x, y;
                    if (side == 0) { x = cap.Left + (int)(u * cap.Width); y = hole.Top - 2; }
                    else if (side == 1) { x = hole.Right + 2; y = cap.Top + (int)(u * cap.Height); }
                    else if (side == 2) { x = cap.Left + (int)(u * cap.Width); y = hole.Bottom + 2; }
                    else { x = hole.Left - 2; y = cap.Top + (int)(u * cap.Height); }

                    int lx = x - cap.Left;
                    int ly = y - cap.Top;
                    if (lx < 0 || ly < 0 || lx >= bmp.Width || ly >= bmp.Height)
                        continue;
                    int p = ly * stride + lx * 4;
                    hash = hash * 31 + px[p];
                    hash = hash * 31 + px[p + 1];
                    hash = hash * 31 + px[p + 2];
                }
                return hash;
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        /// <summary>Average colour of a rectangle of a bitmap, used to keep the
        /// DPI text box looking like part of the glass.</summary>
        public static Color Average(Bitmap bmp, Rectangle area)
        {
            if (bmp == null)
                return Theme.Bg;
            area = Rectangle.Intersect(area, new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (area.Width <= 0 || area.Height <= 0)
                return Theme.Bg;

            long r = 0, g = 0, b = 0, n = 0;
            BitmapData data = bmp.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] px = new byte[stride * area.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);
                for (int y = 0; y < area.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < area.Width; x++)
                    {
                        int i = row + x * 4;
                        b += px[i];
                        g += px[i + 1];
                        r += px[i + 2];
                        n++;
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            if (n == 0)
                return Theme.Bg;
            return Color.FromArgb((int)(r / n), (int)(g / n), (int)(b / n));
        }

        /// <summary>Replaces the window's own rectangle with an edge-extended
        /// fill, so none of our own pixels end up in the blur.</summary>
        private static void FillFromEdges(Bitmap bmp, Rectangle hole)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] px = new byte[stride * bmp.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                int left = Math.Max(0, hole.Left - 1);
                int right = Math.Min(bmp.Width - 1, hole.Right);
                int top = Math.Max(0, hole.Top - 1);
                int bottom = Math.Min(bmp.Height - 1, hole.Bottom);

                int y0 = Math.Max(0, hole.Top);
                int y1 = Math.Min(bmp.Height, hole.Bottom);
                int x0 = Math.Max(0, hole.Left);
                int x1 = Math.Min(bmp.Width, hole.Right);

                for (int y = y0; y < y1; y++)
                {
                    int row = y * stride;
                    for (int x = x0; x < x1; x++)
                    {
                        int dl = x - hole.Left;
                        int dr = hole.Right - 1 - x;
                        int dt = y - hole.Top;
                        int db = hole.Bottom - 1 - y;

                        int sx = x, sy = y;
                        if (Math.Min(dl, dr) <= Math.Min(dt, db))
                            sx = dl <= dr ? left : right;
                        else
                            sy = dt <= db ? top : bottom;

                        int src = sy * stride + sx * 4;
                        int dst = row + x * 4;
                        px[dst] = px[src];
                        px[dst + 1] = px[src + 1];
                        px[dst + 2] = px[src + 2];
                        px[dst + 3] = px[src + 3];
                    }
                }
                Marshal.Copy(px, 0, data.Scan0, px.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        /// <summary>Two passes of a sliding-window box blur ≈ a Gaussian.</summary>
        private static void Blur(Bitmap bmp, int radius, int passes)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] a = new byte[stride * bmp.Height];
                byte[] b = new byte[a.Length];
                Marshal.Copy(data.Scan0, a, 0, a.Length);

                for (int p = 0; p < passes; p++)
                {
                    BlurH(a, b, bmp.Width, bmp.Height, stride, radius);
                    BlurV(b, a, bmp.Width, bmp.Height, stride, radius);
                }
                Marshal.Copy(a, 0, data.Scan0, a.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void BlurH(byte[] s, byte[] d, int w, int h, int stride, int r)
        {
            int n = r * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int i = -r; i <= r; i++)
                        sum += s[row + Clamp(i, 0, w - 1) * 4 + c];
                    for (int x = 0; x < w; x++)
                    {
                        d[row + x * 4 + c] = (byte)(sum / n);
                        sum -= s[row + Clamp(x - r, 0, w - 1) * 4 + c];
                        sum += s[row + Clamp(x + r + 1, 0, w - 1) * 4 + c];
                    }
                }
            }
        }

        private static void BlurV(byte[] s, byte[] d, int w, int h, int stride, int r)
        {
            int n = r * 2 + 1;
            for (int x = 0; x < w; x++)
            {
                int col = x * 4;
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int i = -r; i <= r; i++)
                        sum += s[Clamp(i, 0, h - 1) * stride + col + c];
                    for (int y = 0; y < h; y++)
                    {
                        d[y * stride + col + c] = (byte)(sum / n);
                        sum -= s[Clamp(y - r, 0, h - 1) * stride + col + c];
                        sum += s[Clamp(y + r + 1, 0, h - 1) * stride + col + c];
                    }
                }
            }
        }

        private static void Tint(Bitmap bmp, Color tint)
        {
            int a = tint.A;
            int keep = 255 - a;
            int tr = tint.R * a;
            int tg = tint.G * a;
            int tb = tint.B * a;

            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] px = new byte[stride * bmp.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);
                for (int y = 0; y < bmp.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int i = row + x * 4;
                        px[i] = (byte)((px[i] * keep + tb) / 255);
                        px[i + 1] = (byte)((px[i + 1] * keep + tg) / 255);
                        px[i + 2] = (byte)((px[i + 2] * keep + tr) / 255);
                    }
                }
                Marshal.Copy(px, 0, data.Scan0, px.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        /// <summary>Soft light coming from above, the way glass panels read.</summary>
        private static void Sheen(Bitmap bmp)
        {
            using (Graphics g = Graphics.FromImage(bmp))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new Point(0, 0), new Point(0, bmp.Height),
                Color.FromArgb(26, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
            {
                g.FillRectangle(b, 0, 0, bmp.Width, bmp.Height / 2);
            }
        }

        private static int Clamp(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }

    /// <summary>Paints the form's live glass backdrop into a child control so
    /// translucent fills blend against it instead of against black.</summary>
    internal static class Backdrop
    {
        public static void Paint(Control c, Graphics g)
        {
            Form f = c.FindForm();
            Image img = f == null ? null : f.BackgroundImage;
            if (img != null)
            {
                g.DrawImage(img, -c.Left, -c.Top, img.Width, img.Height);
                return;
            }
            Color back = c.BackColor;
            if (back.A == 0)
                back = f != null ? f.BackColor : Theme.Bg;
            g.Clear(back);
        }
    }

    /// <summary>Custom drawn slider with snapping and commit-on-release semantics.</summary>
    internal sealed class DpiSlider : Control
    {
        private int _min = 50;
        private int _max = 40000;
        private int _value = 800;
        private int _snap = 50;
        private bool _drag;

        public event EventHandler ValueChanged;
        public event EventHandler ValueCommitted;

        public DpiSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = true;
            Height = 32;
        }

        public int Min
        {
            get { return _min; }
            set
            {
                _min = value;
                if (_max <= _min) _max = _min + 1;
                ClampValue();
                Invalidate();
            }
        }

        public int Max
        {
            get { return _max; }
            set
            {
                _max = value;
                if (_max <= _min) _min = _max - 1;
                ClampValue();
                Invalidate();
            }
        }

        public int Snap
        {
            get { return _snap; }
            set
            {
                if (value < 1) value = 1;
                _snap = value;
                ClampValue();
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set { SetValue(value, false); }
        }

        public int SnapValue(int value)
        {
            if (value < _min) value = _min;
            if (value > _max) value = _max;
            int steps = (int)Math.Round((value - _min) / (double)_snap);
            int snapped = _min + steps * _snap;
            if (snapped > _max) snapped -= _snap;
            if (snapped < _min) snapped = _min;
            return snapped;
        }

        private void ClampValue()
        {
            int next = SnapValue(_value);
            if (next != _value)
            {
                _value = next;
                Invalidate();
            }
        }

        private void SetValue(int value, bool fire)
        {
            int next = SnapValue(value);
            if (next == _value)
                return;
            _value = next;
            Invalidate();
            if (fire && ValueChanged != null)
                ValueChanged(this, EventArgs.Empty);
        }

        private float KnobRadius { get { return Math.Max(6f, Height * 0.30f); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Paint(this, g);

            float cy = Height / 2f;
            float knob = KnobRadius;
            float x0 = knob + 2f;
            float x1 = Width - knob - 2f;
            if (x1 <= x0) return;

            float trackH = Math.Max(4f, Height * 0.18f);
            float t = (float)(_value - _min) / (_max - _min);
            float x = x0 + (x1 - x0) * t;

            using (GraphicsPath p = Draw.Round(x0, cy - trackH / 2f, x1 - x0, trackH, trackH / 2f))
            using (SolidBrush b = new SolidBrush(Enabled ? Theme.GlassTrack : Color.FromArgb(40, 255, 255, 255)))
                g.FillPath(b, p);

            float fillW = Math.Max(trackH, x - x0);
            using (GraphicsPath p = Draw.Round(x0, cy - trackH / 2f, fillW, trackH, trackH / 2f))
            using (SolidBrush b = new SolidBrush(Enabled ? Theme.Accent : Color.FromArgb(70, 80, 100)))
                g.FillPath(b, p);

            if (Enabled)
            {
                // soft halo so the handle reads as a lit glass bead
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                    g.FillEllipse(b, x - knob - 4f, cy - knob - 4f, (knob + 4f) * 2f, (knob + 4f) * 2f);
            }

            using (SolidBrush b = new SolidBrush(Enabled ? Color.White : Color.FromArgb(150, 155, 165)))
                g.FillEllipse(b, x - knob, cy - knob, knob * 2f, knob * 2f);
            using (Pen pen = new Pen(Enabled ? Theme.Accent : Color.FromArgb(90, 98, 115), 2f))
                g.DrawEllipse(pen, x - knob, cy - knob, knob * 2f, knob * 2f);
        }

        private void SetFromX(int px)
        {
            float knob = KnobRadius;
            float x0 = knob + 2f;
            float x1 = Width - knob - 2f;
            if (x1 <= x0) return;
            float t = (px - x0) / (x1 - x0);
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            SetValue(_min + (int)Math.Round(t * (_max - _min)), true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                _drag = true;
                Capture = true;
                SetFromX(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag)
                SetFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_drag && e.Button == MouseButtons.Left)
            {
                _drag = false;
                Capture = false;
                if (ValueCommitted != null)
                    ValueCommitted(this, EventArgs.Empty);
            }
            base.OnMouseUp(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int delta = 0;
            if (e.KeyCode == Keys.Left) delta = -_snap;
            else if (e.KeyCode == Keys.Right) delta = _snap;
            else if (e.KeyCode == Keys.PageDown) delta = -_snap * 10;
            else if (e.KeyCode == Keys.PageUp) delta = _snap * 10;
            else if (e.KeyCode == Keys.Home)
            {
                SetValue(_min, true);
                Commit();
                e.Handled = true;
                return;
            }
            else if (e.KeyCode == Keys.End)
            {
                SetValue(_max, true);
                Commit();
                e.Handled = true;
                return;
            }

            if (delta != 0)
            {
                SetValue(_value + delta, true);
                Commit();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        private void Commit()
        {
            if (ValueCommitted != null)
                ValueCommitted(this, EventArgs.Empty);
        }
    }

    internal sealed class RoundedButton : Control
    {
        private bool _hover;
        private bool _down;
        private bool _active;

        public RoundedButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        public bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _down = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _down = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Paint(this, g);

            float r = Math.Max(5f, Height * 0.28f);
            Color fill;
            Color text;
            if (!Enabled)
            {
                fill = Color.FromArgb(22, 255, 255, 255);
                text = Color.FromArgb(120, 126, 138);
            }
            else if (_active)
            {
                fill = Color.FromArgb(116, 91, 140, 255);
                text = Theme.Text;
            }
            else if (_down)
            {
                fill = Theme.GlassFillDown;
                text = Theme.Text;
            }
            else if (_hover)
            {
                fill = Theme.GlassFillHover;
                text = Theme.Text;
            }
            else
            {
                fill = Theme.GlassFill;
                text = Theme.TextDim;
            }

            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, r))
            using (SolidBrush b = new SolidBrush(fill))
                g.FillPath(b, p);

            using (Pen pen = new Pen(_active
                    ? Color.FromArgb(150, 150, 180, 255)
                    : Theme.GlassEdge, 1f))
            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, r))
                g.DrawPath(pen, p);

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    internal sealed class RefreshButton : Control
    {
        private bool _hover;

        public RefreshButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Paint(this, g);

            if (_hover)
            {
                using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, 7f))
                using (SolidBrush b = new SolidBrush(Theme.GlassFillHover))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.GlassEdge, 1f))
                using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, 7f))
                    g.DrawPath(pen, p);
            }

            Color color = Enabled ? (_hover ? Theme.Text : Theme.Muted) : Color.FromArgb(80, 85, 95);
            float cx = Width / 2f;
            float cy = Height / 2f;
            float r = Math.Min(Width, Height) * 0.22f;
            using (Pen pen = new Pen(color, 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 300f, 300f);
            }

            double a = 300d * Math.PI / 180d;
            float px = cx + (float)(Math.Cos(a) * r);
            float py = cy + (float)(Math.Sin(a) * r);
            float rx = (float)Math.Cos(a);
            float ry = (float)Math.Sin(a);
            float tx = -(float)Math.Sin(a);
            float ty = (float)Math.Cos(a);
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPolygon(b, new PointF[]
                {
                    new PointF(px + tx * 3.4f, py + ty * 3.4f),
                    new PointF(px + rx * 2.4f, py + ry * 2.4f),
                    new PointF(px - rx * 2.4f, py - ry * 2.4f)
                });
            }
        }
    }

    internal sealed class ToggleSwitch : Control
    {
        private bool _checked;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null)
                    CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left)
                Checked = !Checked;
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Paint(this, g);

            float h = Height;
            float w = Width;
            float knob = h - 6f;
            Color track = _checked ? Theme.Accent : Color.FromArgb(70, 255, 255, 255);
            if (!Enabled) track = Color.FromArgb(40, 255, 255, 255);

            using (GraphicsPath p = Draw.Round(0f, 0f, w, h, h / 2f))
            using (SolidBrush b = new SolidBrush(track))
                g.FillPath(b, p);
            if (!_checked)
            {
                using (Pen pen = new Pen(Theme.GlassEdge, 1f))
                using (GraphicsPath p = Draw.Round(0.5f, 0.5f, w - 1f, h - 1f, h / 2f))
                    g.DrawPath(pen, p);
            }

            float x = _checked ? w - knob - 3f : 3f;
            using (SolidBrush b = new SolidBrush(_checked ? Color.White : Color.FromArgb(200, 205, 214)))
                g.FillEllipse(b, x, 3f, knob, knob);
        }
    }

    internal sealed class DpiBox : TextBox
    {
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            // A plain click collapses the selection and parks the caret where the
            // text happens to be, so typing would insert instead of replace.
            // Keep drag selections, but treat a collapsed caret as "replace all".
            if (e.Button == MouseButtons.Left && SelectionLength == 0)
                SelectAll();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            SelectAll();
        }
    }

    /// <summary>Small pill showing the battery level with a drawn battery glyph.</summary>
    internal sealed class BatteryChip : Control
    {
        private int _percent = -1;
        private bool _charging;
        private bool _stale;

        public BatteryChip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(76, 20);
        }

        public int Percent
        {
            get { return _percent; }
        }

        public bool Charging
        {
            get { return _charging; }
        }

        public bool Stale
        {
            get { return _stale; }
        }

        public void SetBattery(int percent, bool charging, bool stale)
        {
            if (percent < -1) percent = -1;
            if (percent > 100) percent = 100;
            if (_percent == percent && _charging == charging && _stale == stale)
                return;
            _percent = percent;
            _charging = charging;
            _stale = stale;
            Invalidate();
        }

        private Color Level
        {
            get
            {
                if (_stale || _percent < 0)
                    return Color.FromArgb(120, 126, 138);
                if (_charging)
                    return Theme.Accent;
                if (_percent <= 15)
                    return Theme.Error;
                if (_percent <= 30)
                    return Color.FromArgb(232, 178, 84);
                return Theme.Battery;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Paint(this, g);

            float w = Width;
            float h = Height;

            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, w - 1f, h - 1f, h / 2f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                g.FillPath(b, p);
            using (Pen pen = new Pen(Theme.GlassEdge, 1f))
            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, w - 1f, h - 1f, h / 2f))
                g.DrawPath(pen, p);

            Color level = Level;
            float bx = 7f;
            float by = (h - 10f) / 2f;
            float bw = 15f;
            float bh = 10f;

            // battery body
            using (GraphicsPath p = Draw.Round(bx, by, bw, bh, 2.5f))
            using (Pen pen = new Pen(level, 1.2f))
                g.DrawPath(pen, p);

            // terminal
            using (SolidBrush b = new SolidBrush(level))
                g.FillRectangle(b, bx + bw + 1f, by + 3f, 2f, bh - 6f);

            // charge fill
            if (_percent > 0)
            {
                float inner = bw - 4f;
                float fill = Math.Max(1.5f, inner * _percent / 100f);
                using (GraphicsPath p = Draw.Round(bx + 2f, by + 2f, fill, bh - 4f, 1.5f))
                    using (SolidBrush b = new SolidBrush(level))
                        g.FillPath(b, p);
            }

            string text = _percent < 0 ? "\u2014" : _percent + "%";
            Color textColor = _stale || _percent < 0 ? Theme.Muted : Theme.TextDim;
            using (SolidBrush b = new SolidBrush(textColor))
            {
                StringFormat fmt = new StringFormat();
                fmt.Alignment = StringAlignment.Far;
                fmt.LineAlignment = StringAlignment.Center;
                fmt.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, Theme.Small, b,
                    new RectangleF(bx + bw + 7f, 0f, w - (bx + bw + 7f) - 7f, h), fmt);
                fmt.Dispose();
            }
        }
    }

    internal sealed class MainForm : Form
    {
        public readonly DpiSlider Slider;
        public readonly TextBox ValueBox;

        private readonly RefreshButton _refresh;
        private readonly RoundedButton[] _presets = new RoundedButton[5];
        private readonly ToggleSwitch _startup;
        private readonly Label _status;
        private readonly BatteryChip _battery;
        private readonly ToolTip _tip;
        private readonly Label _unit;
        private readonly Label _minLabel;
        private readonly Label _maxLabel;
        private readonly Label _startupLabel;
        private readonly Label _hint;
        private readonly Timer _errorTimer;
        private readonly Timer _glassTimer;

        private readonly int[] _presetValues = new int[] { 400, 800, 1600, 3200, 6400 };
        private MouseState _state;
        private Color _dot = Theme.Muted;
        private bool _suppress;
        private bool _allowClose;
        private bool _hintShown;
        private string _error;
        private DateTime _errorUntil = DateTime.MinValue;
        private Bitmap _glass;
        private int _glassSig = int.MinValue;
        private DateTime _glassAt = DateTime.MinValue;

        public event Action<int> DpiCommitted;
        public event Action RefreshRequested;
        public event Action<int> PresetRightClicked;
        public event Action<bool> StartupChanged;
        public event Action HiddenToTray;
        public event Action DeviceChanged;

        public MainForm()
        {
            Text = "Keychron DPI";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 300);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;
            Icon = AppIcon.Get();
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Dpi;

            _status = new Label();
            _status.AutoSize = false;
            _status.Bounds = new Rectangle(36, 14, 244, 20);
            _status.ForeColor = Theme.Muted;
            _status.Font = Theme.Body;
            _status.BackColor = Color.Transparent;
            _status.AutoEllipsis = true;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Text = "Looking for a Keychron mouse…";
            Controls.Add(_status);

            _battery = new BatteryChip();
            _battery.Bounds = new Rectangle(286, 14, 76, 20);
            Controls.Add(_battery);

            _tip = new ToolTip();
            _tip.ShowAlways = true;
            _tip.InitialDelay = 300;
            _tip.ReshowDelay = 100;
            _tip.SetToolTip(_battery, "Battery level unknown");

            _refresh = new RefreshButton();
            _refresh.Bounds = new Rectangle(376, 12, 26, 26);
            _refresh.Click += delegate
            {
                if (RefreshRequested != null)
                    RefreshRequested();
            };
            Controls.Add(_refresh);

            ValueBox = new DpiBox();
            ValueBox.AutoSize = false;
            ValueBox.BorderStyle = BorderStyle.None;
            ValueBox.BackColor = Theme.Bg;
            ValueBox.ForeColor = Theme.Text;
            ValueBox.Font = Theme.Big;
            ValueBox.TextAlign = HorizontalAlignment.Right;
            ValueBox.Bounds = new Rectangle(20, 38, 228, 54);
            ValueBox.Text = "800";
            ValueBox.KeyPress += OnValueKeyPress;
            ValueBox.KeyDown += OnValueKeyDown;
            ValueBox.Leave += delegate { CommitValue(); };
            Controls.Add(ValueBox);

            _unit = new Label();
            _unit.AutoSize = false;
            _unit.Bounds = new Rectangle(258, 56, 60, 28);
            _unit.Font = Theme.Unit;
            _unit.ForeColor = Theme.Muted;
            _unit.BackColor = Color.Transparent;
            _unit.Text = "DPI";
            _unit.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_unit);

            Slider = new DpiSlider();
            Slider.Bounds = new Rectangle(20, 110, 380, 32);
            Slider.Min = 50;
            Slider.Max = 40000;
            Slider.Snap = 50;
            Slider.Value = 800;
            Slider.ValueChanged += delegate
            {
                if (!_suppress)
                    ValueBox.Text = Slider.Value.ToString();
            };
            Slider.ValueCommitted += delegate
            {
                if (!_suppress)
                    CommitValue();
            };
            Controls.Add(Slider);

            _minLabel = new Label();
            _minLabel.AutoSize = false;
            _minLabel.Bounds = new Rectangle(20, 146, 90, 18);
            _minLabel.Font = Theme.Small;
            _minLabel.ForeColor = Theme.Muted;
            _minLabel.BackColor = Color.Transparent;
            _minLabel.Text = "50";
            Controls.Add(_minLabel);

            _maxLabel = new Label();
            _maxLabel.AutoSize = false;
            _maxLabel.Bounds = new Rectangle(300, 146, 100, 18);
            _maxLabel.Font = Theme.Small;
            _maxLabel.ForeColor = Theme.Muted;
            _maxLabel.BackColor = Color.Transparent;
            _maxLabel.TextAlign = ContentAlignment.TopRight;
            _maxLabel.Text = "40,000";
            Controls.Add(_maxLabel);

            for (int i = 0; i < 5; i++)
            {
                int index = i;
                RoundedButton button = new RoundedButton();
                button.Bounds = new Rectangle(20 + i * 78, 182, 68, 32);
                button.Font = Theme.Preset;
                button.Text = Draw.Dpi(_presetValues[i]);
                button.MouseUp += delegate(object sender, MouseEventArgs e)
                {
                    // Control.Click also fires for the right button, so dispatch
                    // explicitly instead of using Click.
                    if (e.Button == MouseButtons.Left)
                        OnPresetClick(index);
                    else if (e.Button == MouseButtons.Right && PresetRightClicked != null)
                        PresetRightClicked(index);
                };
                _presets[i] = button;
                Controls.Add(button);
            }

            _startup = new ToggleSwitch();
            _startup.Bounds = new Rectangle(20, 244, 36, 20);
            _startup.CheckedChanged += delegate
            {
                if (!_suppress && StartupChanged != null)
                    StartupChanged(_startup.Checked);
            };
            Controls.Add(_startup);

            _startupLabel = new Label();
            _startupLabel.AutoSize = false;
            _startupLabel.Bounds = new Rectangle(64, 240, 200, 24);
            _startupLabel.Font = Theme.Body;
            _startupLabel.ForeColor = Theme.TextDim;
            _startupLabel.BackColor = Color.Transparent;
            _startupLabel.Text = "Start with Windows";
            _startupLabel.TextAlign = ContentAlignment.MiddleLeft;
            _startupLabel.Cursor = Cursors.Hand;
            _startupLabel.Click += delegate { _startup.Checked = !_startup.Checked; };
            Controls.Add(_startupLabel);

            _hint = new Label();
            _hint.AutoSize = false;
            _hint.Bounds = new Rectangle(20, 272, 380, 18);
            _hint.Font = Theme.Hint;
            _hint.ForeColor = Color.FromArgb(105, 112, 124);
            _hint.BackColor = Color.Transparent;
            _hint.Text = "Closing hides to tray  \u00B7  Right-click a preset to save the current DPI";
            Controls.Add(_hint);

            _errorTimer = new Timer();
            _errorTimer.Interval = 1000;
            _errorTimer.Tick += delegate { ClearExpiredError(); };
            _errorTimer.Start();

            // Keeps the frosted backdrop in step with whatever moves behind the
            // window; it is a snapshot, so it only needs a few times a second.
            _glassTimer = new Timer();
            _glassTimer.Interval = 2000;
            _glassTimer.Tick += delegate
            {
                if (Visible && WindowState != FormWindowState.Minimized && !IsEditing)
                    RefreshGlass();
            };
            _glassTimer.Start();
        }

        // ------------------------------------------------------------- glass

        /// <summary>Re-samples, blurs and tints whatever is behind the window
        /// and installs it as the background everything else is drawn over.</summary>
        public void RefreshGlass()
        {
            RefreshGlass(false);
        }

        public void RefreshGlass(bool force)
        {
            if (WindowState == FormWindowState.Minimized)
                return;
            if (!force && (DateTime.UtcNow - _glassAt).TotalMilliseconds < 400)
                return;

            Point origin = PointToScreen(Point.Empty);
            Rectangle client = new Rectangle(origin, ClientSize);

            RECT frame;
            if (!GetWindowRect(Handle, out frame))
                return;
            Rectangle window = Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);

            Bitmap bmp = Glass.Build(window, client, ClientSize, ref _glassSig);
            if (bmp == null)
                return; // unchanged (or unsampleable): keep the current backdrop

            _glassAt = DateTime.UtcNow;
            if (_glass != null)
                _glass.Dispose();
            _glass = bmp;
            BackgroundImage = _glass;
            BackgroundImageLayout = ImageLayout.None;

            // The DPI box is a native edit control and cannot be transparent, so
            // tint it to the glass underneath instead of leaving a visible hole.
            ValueBox.BackColor = Darken(Glass.Average(_glass, ValueBox.Bounds), 0.88);

            Invalidate();
        }

        private static Color Darken(Color c, double amount)
        {
            return Color.FromArgb(
                (int)(c.R * amount),
                (int)(c.G * amount),
                (int)(c.B * amount));
        }

        public bool StartupChecked
        {
            get { return _startup.Checked; }
            set
            {
                _suppress = true;
                _startup.Checked = value;
                _suppress = false;
            }
        }

        public void SetPresets(int[] values)
        {
            for (int i = 0; i < 5 && i < values.Length; i++)
                _presetValues[i] = values[i];
            UpdatePresets();
        }

        public void SetPresetValue(int index, int value)
        {
            if (index < 0 || index > 4) return;
            _presetValues[index] = value;
            UpdatePresets();
        }

        public void ApplyState(MouseState state)
        {
            _state = state;
            _suppress = true;
            Slider.Min = state.Min;
            Slider.Max = state.Max;
            Slider.Snap = state.Step;
            Slider.Value = state.Dpi;
            ValueBox.Text = state.Dpi.ToString();
            _minLabel.Text = Draw.Dpi(state.Min);
            _maxLabel.Text = Draw.Dpi(state.Max);
            _suppress = false;

            string text = state.Name;
            if (!string.IsNullOrEmpty(state.Connection))
                text += "  \u00B7  " + state.Connection;
            if (state.StageCount > 1)
                text += "  \u00B7  stage " + (state.Stage + 1) + "/" + state.StageCount;

            _status.Text = text;
            _status.ForeColor = Theme.Muted;
            _dot = Theme.Accent;
            SetBattery(state.Battery, state.Charging, false);
            SetControlsEnabled(true);
            UpdatePresets();
            Invalidate();
        }

        private void SetBattery(int percent, bool charging, bool stale)
        {
            _battery.SetBattery(percent, charging, stale);

            if (percent < 0)
            {
                _tip.SetToolTip(_battery, "Battery level not reported by this mouse.");
                return;
            }

            string tip = "Battery " + percent + "%";
            if (charging)
                tip += " \u2014 charging";
            else if (percent <= 15)
                tip += " \u2014 low, charge the mouse soon";
            else if (percent <= 30)
                tip += " \u2014 getting low";
            tip += stale
                ? "\r\nLast known reading \u2014 the mouse is asleep or unplugged."
                : "\r\nRefreshed every few seconds while the app runs.";
            _tip.SetToolTip(_battery, tip);
        }

        public void ShowDisconnected(string message)
        {
            if (_state != null)
                _state.Connected = false;
            _dot = Theme.Muted;
            _status.Text = string.IsNullOrEmpty(message)
                ? "Mouse not found \u2014 plug it in or click it to wake it."
                : message;
            _status.ForeColor = Theme.Muted;
            if (_battery.Percent >= 0)
                SetBattery(_battery.Percent, _battery.Charging, true);
            SetControlsEnabled(false);
            Invalidate();
        }

        public void FlashError(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _error = message;
            _errorUntil = DateTime.UtcNow.AddSeconds(5);
            _dot = Theme.Error;
            _status.ForeColor = Theme.Error;
            _status.Text = message;
            Invalidate();
        }

        private void ClearExpiredError()
        {
            if (_error == null || DateTime.UtcNow < _errorUntil)
                return;
            _error = null;
            if (_state != null && _state.Connected)
                ApplyState(_state);
            else
                ShowDisconnected(null);
        }

        public void SetDpiValue(int dpi)
        {
            _suppress = true;
            Slider.Value = dpi;
            ValueBox.Text = Slider.Value.ToString();
            _suppress = false;
            UpdatePresets();
        }

        public bool IsEditing
        {
            get { return Slider.Capture || ValueBox.Focused; }
        }

        public void AllowClose()
        {
            _allowClose = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_tip != null)
                    _tip.Dispose();
                if (_glassTimer != null)
                    _glassTimer.Dispose();
                if (_glass != null)
                {
                    if (ReferenceEquals(BackgroundImage, _glass))
                        BackgroundImage = null;
                    _glass.Dispose();
                    _glass = null;
                }
            }
            base.Dispose(disposing);
        }

        public void RestorePosition()
        {
            Point saved;
            if (!Config.TryLoadWindowPosition(out saved))
                return;
            Rectangle bounds = new Rectangle(saved, Size);
            bool visible = false;
            foreach (Screen screen in Screen.AllScreens)
            {
                if (screen.WorkingArea.IntersectsWith(bounds))
                {
                    visible = true;
                    break;
                }
            }
            if (visible)
                Location = saved;
        }

        private void SetControlsEnabled(bool enabled)
        {
            Slider.Enabled = enabled;
            ValueBox.ReadOnly = !enabled;
            ValueBox.ForeColor = enabled ? Theme.Text : Theme.Muted;
            _refresh.Enabled = true;
            _startup.Enabled = true;
            UpdatePresets();
        }

        private void UpdatePresets()
        {
            bool connected = _state != null && _state.Connected;
            for (int i = 0; i < 5; i++)
            {
                _presets[i].Text = Draw.Dpi(_presetValues[i]);
                _presets[i].Active = connected && _state.Dpi == _presetValues[i];
                _presets[i].Enabled = connected
                    && _presetValues[i] >= _state.Min
                    && _presetValues[i] <= _state.Max;
            }
        }

        private void OnPresetClick(int index)
        {
            if (_state == null || !_state.Connected)
                return;
            int value = _presetValues[index];
            if (value < _state.Min) value = _state.Min;
            if (value > _state.Max) value = _state.Max;
            SetDpiValue(Slider.SnapValue(value));
            if (DpiCommitted != null)
                DpiCommitted(Slider.Value);
        }

        private void OnValueKeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        }

        private void OnValueKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitValue();
                Slider.Focus();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                if (_state != null)
                    ValueBox.Text = _state.Dpi.ToString();
                Slider.Focus();
            }
        }

        private void CommitValue()
        {
            if (_state == null || !_state.Connected || _suppress)
                return;

            int value;
            string text = ValueBox.Text.Replace(",", "").Trim();
            if (!int.TryParse(text, out value))
            {
                ValueBox.Text = Slider.Value.ToString();
                return;
            }

            value = Slider.SnapValue(value);
            SetDpiValue(value);
            if (DpiCommitted != null)
                DpiCommitted(value);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;

            using (SolidBrush b = new SolidBrush(_dot))
                g.FillEllipse(b, 20f * s, 20f * s, 8f * s, 8f * s);

            using (Pen pen = new Pen(Theme.GlassHairline, 1f))
            {
                g.DrawLine(pen, 20f * s, 100f * s, 400f * s, 100f * s);
                g.DrawLine(pen, 20f * s, 228f * s, 400f * s, 228f * s);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDarkFrame();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyDarkFrame();
            RefreshGlass(true);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            ApplyDarkFrame();
            RefreshGlass();
        }

        private void ApplyDarkFrame()
        {
            try
            {
                int enabled = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));
            }
            catch (Exception)
            {
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized)
                Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose
                && (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None))
            {
                e.Cancel = true;
                Hide();
                if (HiddenToTray != null)
                    HiddenToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0010 && !_allowClose)
            {
                // A WM_CLOSE posted by another process bypasses Form.Close(),
                // so treat it like the title bar button and hide instead.
                Hide();
                if (HiddenToTray != null)
                    HiddenToTray();
                return;
            }

            base.WndProc(ref m);
            if (m.Msg == 0x0219 && DeviceChanged != null)
                DeviceChanged();
            else if (m.Msg == 0x0232)      // WM_EXITSIZEMOVE: the window moved
                RefreshGlass();
            else if (m.Msg == 0x0086)      // WM_NCACTIVATE
                ApplyDarkFrame();
        }

        public void ShowHintOnce(NotifyIcon tray)
        {
            if (_hintShown || tray == null)
                return;
            _hintShown = true;
            try
            {
                tray.ShowBalloonTip(2500, "Keychron DPI",
                    "Still running in the tray. Click the icon to open it again.",
                    ToolTipIcon.Info);
            }
            catch (Exception)
            {
            }
        }
    }

    internal static class Diag
    {
        private static void DumpHex(string label, byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                Console.WriteLine("  " + label + ": (none)");
                return;
            }
            Console.WriteLine("  " + label + ": " + data.Length + " bytes");
            for (int i = 0; i < data.Length; i += 16)
            {
                StringBuilder line = new StringBuilder();
                line.Append("    ").Append(i.ToString("x2")).Append("  ");
                for (int j = 0; j < 16; j++)
                {
                    if (i + j < data.Length)
                        line.Append(data[i + j].ToString("x2")).Append(' ');
                    else
                        line.Append("   ");
                }
                line.Append(' ');
                for (int j = 0; j < 16 && i + j < data.Length; j++)
                {
                    byte b = data[i + j];
                    line.Append(b >= 32 && b < 127 ? (char)b : '.');
                }
                Console.WriteLine(line.ToString());
            }
        }

        public static int Run(string[] args)
        {
            Console.WriteLine("Keychron DPI diagnostics");
            bool verbose = Array.IndexOf(args, "--verbose") >= 0;

            List<HidInterface> list = HidEnum.Find(KeychronMouse.KeychronVendorId);
            if (list.Count == 0)
            {
                Console.WriteLine("No Keychron HID interface found (vendor 3434).");
                Console.WriteLine("Check that the mouse is on, or that its receiver is plugged in.");
                return 1;
            }

            if (verbose)
            {
                foreach (HidInterface it in list)
                    Console.WriteLine("  " + it);
            }

            KeychronMouse mouse = new KeychronMouse();
            int result = 0;
            try
            {
                mouse.Open();
                MouseState state = mouse.ReadState();
                Console.WriteLine(string.Format(
                    "{0} | {1} | {2} DPI | range {3}-{4} step {5} | stage {6}/{7}{8}",
                    state.Name, state.Connection, state.Dpi, state.Min, state.Max, state.Step,
                    state.Stage + 1, state.StageCount,
                    state.Battery >= 0
                        ? " | battery " + state.Battery + "%" + (state.Charging ? " charging" : "")
                        : ""));

                if (verbose)
                {
                    DumpHex("version 0xb5/0x02", mouse.DebugVersion);
                    DumpHex("pairing 0xb5/0x03", mouse.DebugPairing);
                    DumpHex("status  0xb3/0x06", mouse.DebugStatus);
                }

                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] != "--set" || i + 1 >= args.Length)
                        continue;

                    int dpi;
                    if (!int.TryParse(args[i + 1], out dpi))
                    {
                        Console.WriteLine("Usage: kbd-diag.exe [--set DPI] [--verbose]");
                        return 2;
                    }
                    i++;
                    MouseState after = mouse.SetDpi(dpi);
                    Console.WriteLine("Set " + after.Dpi + " DPI.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR: " + ex.Message);
                result = 1;
            }
            finally
            {
                mouse.Dispose();
            }
            return result;
        }
    }
}