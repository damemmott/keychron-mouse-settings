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
    /// Paints the area behind a child control: its own colour when it has an
    /// opaque one, otherwise the form's background, so a transparent control
    /// never punches a hole in the panel.
    /// </summary>
    internal static class Backdrop
    {
        public static void Paint(Control c, Graphics g)
        {
            Color back = c.BackColor;
            if (back.A == 0)
            {
                Form f = c.FindForm();
                back = f != null ? f.BackColor : Theme.Bg;
            }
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
            using (SolidBrush b = new SolidBrush(Enabled ? Theme.Track : Color.FromArgb(40, 255, 255, 255)))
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
                fill = Color.FromArgb(62, 68, 80);
                text = Theme.Text;
            }
            else if (_hover)
            {
                fill = Theme.CardHover;
                text = Theme.Text;
            }
            else
            {
                fill = Theme.Card;
                text = Theme.TextDim;
            }

            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, r))
            using (SolidBrush b = new SolidBrush(fill))
                g.FillPath(b, p);

            using (Pen pen = new Pen(_active
                    ? Color.FromArgb(150, 150, 180, 255)
                    : Theme.Line, 1f))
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
                using (SolidBrush b = new SolidBrush(Theme.CardHover))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Line, 1f))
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
                using (Pen pen = new Pen(Theme.Line, 1f))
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
            using (Pen pen = new Pen(Theme.Line, 1f))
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

    /// <summary>
    /// Pill that opens a dark context menu instead of a native ComboBox: the
    /// stock combo draws its arrow button in light system colours, which does
    /// not survive a look at the glass panel.
    /// </summary>
    internal sealed class DropDownButton : Control
    {
        private string[] _items;
        private int _selected = -1;
        private bool _hover;
        private ContextMenuStrip _menu;

        public event Action<int> Selected;

        public DropDownButton(string[] items)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Height = 22;
            _items = items ?? new string[0];
        }

        protected override void Dispose(bool disposing)
        {
            // The menu is built once and reused: disposing a ContextMenuStrip
            // from its own Closed event leaves ToolStripManager holding a
            // disposed strip, and the next Show() crashes on it.
            if (disposing && _menu != null)
            {
                _menu.Dispose();
                _menu = null;
            }
            base.Dispose(disposing);
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                if (value == _selected)
                    return;
                _selected = value;
                SyncText();
                Invalidate();
            }
        }

        public string SelectedText
        {
            get
            {
                if (_selected < 0 || _selected >= _items.Length)
                    return "";
                return _items[_selected];
            }
        }

        /// <summary>Mirrors the value into Text so UI Automation (and screen
        /// readers) see what is picked instead of an empty name.</summary>
        private void SyncText()
        {
            Text = SelectedText;
        }

        public void SetItems(string[] items, int selected)
        {
            _items = items ?? new string[0];
            _selected = selected;
            SyncText();
            Invalidate();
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

            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, 6f))
            using (SolidBrush b = new SolidBrush(_hover ? Theme.CardHover : Theme.Card))
                g.FillPath(b, p);
            using (Pen pen = new Pen(Theme.Line, 1f))
            using (GraphicsPath p = Draw.Round(0.5f, 0.5f, Width - 1f, Height - 1f, 6f))
                g.DrawPath(pen, p);

            string text = SelectedText;
            Color color = text.Length == 0 ? Theme.Muted : Theme.Text;
            RectangleF textArea = new RectangleF(9f, 0f, Width - 30f, Height);
            StringFormat format = new StringFormat();
            format.Alignment = StringAlignment.Near;
            format.LineAlignment = StringAlignment.Center;
            g.DrawString(text, Theme.Small, new SolidBrush(color), textArea, format);
            format.Dispose();

            // chevron
            float cx = Width - 13f;
            float cy = Height / 2f;
            using (SolidBrush b = new SolidBrush(Theme.Muted))
            {
                PointF[] arrow = new PointF[3];
                arrow[0] = new PointF(cx - 4f, cy - 2f);
                arrow[1] = new PointF(cx + 4f, cy - 2f);
                arrow[2] = new PointF(cx, cy + 3f);
                g.FillPolygon(b, arrow);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || _items.Length == 0)
                return;

            if (_menu == null)
            {
                _menu = new ContextMenuStrip();
                _menu.Renderer = new DarkRenderer();
                _menu.ShowImageMargin = false;
                _menu.ForeColor = Theme.Text;
                _menu.BackColor = Theme.Card;
            }

            _menu.Items.Clear();
            for (int i = 0; i < _items.Length; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(_items[i]);
                item.Checked = index == _selected;
                item.Click += delegate
                {
                    _selected = index;
                    SyncText();
                    Invalidate();
                    if (Selected != null)
                        Selected(index);
                };
                _menu.Items.Add(item);
            }
            _menu.Show(this, new Point(0, Height));
        }
    }

    /// <summary>Bottom tab strip in the style of an iOS tab bar: labels with an
    /// accent pill under the selected one, drawn straight onto the glass.</summary>
    internal sealed class TabBar : Control
    {
        private readonly string[] _tabs;
        private int _selected;

        public event Action<int> TabChanged;

        public TabBar(string[] tabs)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            _tabs = tabs;
            Height = 38;
            TabStop = true;
        }

        public int Selected
        {
            get { return _selected; }
            set
            {
                if (value < 0 || value >= _tabs.Length || value == _selected)
                    return;
                _selected = value;
                Invalidate();
                if (TabChanged != null)
                    TabChanged(value);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Paint(this, g);

            using (Pen pen = new Pen(Theme.Line, 1f))
                g.DrawLine(pen, 0f, 0.5f, Width, 0.5f);

            StringFormat format = new StringFormat();
            format.Alignment = StringAlignment.Center;
            format.LineAlignment = StringAlignment.Center;

            float slot = Width / (float)_tabs.Length;
            for (int i = 0; i < _tabs.Length; i++)
            {
                bool active = i == _selected;
                RectangleF area = new RectangleF(slot * i, 0f, slot, Height - 6f);

                using (SolidBrush b = new SolidBrush(active ? Theme.Text : Theme.Muted))
                    g.DrawString(_tabs[i], Theme.Preset, b, area, format);

                if (active)
                {
                    float pillW = 34f;
                    float pillH = 3f;
                    float cx = slot * i + slot / 2f;
                    using (GraphicsPath p = Draw.Round(cx - pillW / 2f, Height - pillH - 5f, pillW, pillH, pillH / 2f))
                    using (SolidBrush b = new SolidBrush(Theme.Accent))
                        g.FillPath(b, p);
                }
            }
            format.Dispose();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && _selected > 0)
            {
                Selected = _selected - 1;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right && _selected < _tabs.Length - 1)
            {
                Selected = _selected + 1;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
                return;
            Focus();
            int slot = (int)(e.X / (Width / (float)_tabs.Length));
            if (slot >= 0 && slot < _tabs.Length)
                Selected = slot;
        }
    }

    /// <summary>Windows 11 dark caption for any window we own.</summary>
    internal static class DarkFrame
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void Apply(IntPtr handle)
        {
            try
            {
                int enabled = 1;
                if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>Modal one-line input, used for naming profiles.</summary>
    internal sealed class PromptDialog : Form
    {
        private readonly TextBox _box;
        private string _result;

        private PromptDialog(string title, string initial)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(300, 104);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;

            Label caption = new Label();
            caption.AutoSize = false;
            caption.Bounds = new Rectangle(16, 12, 268, 18);
            caption.ForeColor = Theme.TextDim;
            caption.BackColor = Color.Transparent;
            caption.Text = "Name";
            Controls.Add(caption);

            _box = new TextBox();
            _box.BorderStyle = BorderStyle.FixedSingle;
            _box.Bounds = new Rectangle(16, 34, 268, 22);
            _box.BackColor = Theme.Card;
            _box.ForeColor = Theme.Text;
            _box.Font = Theme.Body;
            _box.Text = initial;
            _box.KeyPress += delegate(object sender, KeyPressEventArgs e)
            {
                if (e.KeyChar == (char)13) { e.Handled = true; Accept(); }
            };
            _box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Accept(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            Controls.Add(_box);

            RoundedButton ok = new RoundedButton();
            ok.Bounds = new Rectangle(16, 68, 74, 24);
            ok.Font = Theme.Small;
            ok.Text = "OK";
            ok.Active = true;
            ok.Click += delegate { Accept(); };
            Controls.Add(ok);

            RoundedButton cancel = new RoundedButton();
            cancel.Bounds = new Rectangle(98, 68, 74, 24);
            cancel.Font = Theme.Small;
            cancel.Text = "Cancel";
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            AcceptButton = null;   // RoundedButton is not an IButtonControl
            CancelButton = null;
        }

        private void Accept()
        {
            string name = _box.Text.Trim();
            if (name.Length == 0)
                return;
            _result = name;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkFrame.Apply(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DarkFrame.Apply(Handle);
            _box.Focus();
            _box.SelectAll();
        }

        /// <summary>Returns the typed name, or null when cancelled.</summary>
        public static string Ask(IWin32Window owner, string title, string initial)
        {
            using (PromptDialog dialog = new PromptDialog(title, initial))
            {
                if (dialog.ShowDialog(owner) == DialogResult.OK)
                    return dialog._result;
                return null;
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

        // macro / profile page (assigned by BuildMacroPage, called from the ctor)
        private readonly Profiles _profiles;
        private readonly TabBar _tabBar;
        private readonly Control[] _dpiPage;
        private readonly Control[] _macroPage;
        private DropDownButton _cboProfile;
        private DropDownButton _cboAssign;
        private ListBox _lstMacros;
        private ListBox _lstSteps;
        private TextBox _txtName;
        private RoundedButton _btnProfileNew;
        private RoundedButton _btnProfileRen;
        private RoundedButton _btnProfileDel;
        private RoundedButton _btnMacroNew;
        private RoundedButton _btnMacroDel;
        private RoundedButton _btnRecord;
        private RoundedButton _btnStop;
        private RoundedButton _btnDelay;
        private RoundedButton _btnClickL;
        private RoundedButton _btnClickR;
        private RoundedButton _btnClickM;
        private RoundedButton _btnAssign;
        private Label _lblProfile;
        private Label _lblMacros;
        private Label _lblName;
        private Label _lblAssign;
        private Label _hintMacro;

        private int _page;
        private int _selectedMacro = -1;
        private bool _recording;
        private Macro _recordTarget;
        private bool _suppressProfile;
        private bool _suppressMacro;

        private readonly int[] _presetValues = new int[] { 400, 800, 1600, 3200, 6400 };
        private MouseState _state;
        private Color _dot = Theme.Muted;
        private bool _suppress;
        private bool _allowClose;
        private bool _hintShown;
        private string _error;
        private DateTime _errorUntil = DateTime.MinValue;

        public event Action<int> DpiCommitted;
        public event Action RefreshRequested;
        public event Action<int> PresetRightClicked;
        public event Action<bool> StartupChanged;
        public event Action HiddenToTray;
        public event Action DeviceChanged;
        public event Action<int> ActiveProfileChanged;

        public MainForm(Profiles profiles)
        {
            _profiles = profiles;
            Text = "Keychron DPI";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 344);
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

            _macroPage = BuildMacroPage();

            _errorTimer = new Timer();
            _errorTimer.Interval = 1000;
            _errorTimer.Tick += delegate { ClearExpiredError(); };
            _errorTimer.Start();

            // Page membership decides what a tab switch shows; the status row,
            // battery pill and refresh button belong to neither page.
            List<Control> dpi = new List<Control>();
            dpi.Add(ValueBox);
            dpi.Add(_unit);
            dpi.Add(Slider);
            dpi.Add(_minLabel);
            dpi.Add(_maxLabel);
            for (int i = 0; i < _presets.Length; i++)
                dpi.Add(_presets[i]);
            dpi.Add(_startup);
            dpi.Add(_startupLabel);
            dpi.Add(_hint);
            _dpiPage = dpi.ToArray();

            _tabBar = new TabBar(new string[] { "DPI", "Macros" });
            _tabBar.Bounds = new Rectangle(0, 306, 420, 38);
            _tabBar.TabChanged += delegate(int index) { ShowPage(index); };
            Controls.Add(_tabBar);

            ShowPage(0);
            RefreshProfileUi();
            RefreshMacroUi();
        }

        // ------------------------------------------------------- macro page

        private Label MakeLabel(string text, int x, int y, int w, Font font, Color color)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.Bounds = new Rectangle(x, y, w, 18);
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.Text = text;
            label.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(label);
            return label;
        }

        private RoundedButton MakeButton(string text, int x, int y, int w)
        {
            RoundedButton button = new RoundedButton();
            button.Bounds = new Rectangle(x, y, w, 22);
            button.Font = Theme.Small;
            button.Text = text;
            Controls.Add(button);
            return button;
        }

        private ListBox MakeList(int x, int y, int w, int h)
        {
            ListBox list = new ListBox();
            list.BorderStyle = BorderStyle.FixedSingle;
            list.IntegralHeight = false;
            list.Bounds = new Rectangle(x, y, w, h);
            list.BackColor = Theme.Bg;
            list.ForeColor = Theme.Text;
            list.Font = Theme.Small;
            Controls.Add(list);
            return list;
        }

        private Control[] BuildMacroPage()
        {
            _lblProfile = MakeLabel("Profile", 20, 47, 44, Theme.Body, Theme.TextDim);
            _cboProfile = new DropDownButton(null);
            _cboProfile.Bounds = new Rectangle(68, 44, 132, 22);
            Controls.Add(_cboProfile);
            _btnProfileNew = MakeButton("New", 206, 44, 52);
            _btnProfileRen = MakeButton("Rename", 262, 44, 64);
            _btnProfileDel = MakeButton("Delete", 330, 44, 58);

            _lblMacros = MakeLabel("Macros", 20, 76, 132, Theme.Body, Theme.TextDim);
            _lstMacros = MakeList(20, 96, 132, 116);
            _btnMacroNew = MakeButton("New", 20, 218, 62);
            _btnMacroDel = MakeButton("Delete", 88, 218, 64);

            _lblName = MakeLabel("Name", 164, 78, 40, Theme.Body, Theme.TextDim);
            _txtName = new TextBox();
            _txtName.BorderStyle = BorderStyle.FixedSingle;
            _txtName.Bounds = new Rectangle(206, 76, 194, 22);
            _txtName.BackColor = Theme.Bg;
            _txtName.ForeColor = Theme.Text;
            _txtName.Font = Theme.Small;
            Controls.Add(_txtName);

            _lstSteps = MakeList(164, 104, 236, 104);
            _btnRecord = MakeButton("\u25CF Record", 164, 214, 74);
            _btnStop = MakeButton("Stop", 244, 214, 56);
            _btnDelay = MakeButton("+ 100 ms", 306, 214, 94);
            _btnClickL = MakeButton("Left click", 164, 240, 84);
            _btnClickR = MakeButton("Right click", 254, 240, 84);
            _btnClickM = MakeButton("Middle", 344, 240, 56);

            _lblAssign = MakeLabel("Assign to", 164, 266, 54, Theme.Body, Theme.TextDim);
            _cboAssign = new DropDownButton(new string[] { "Middle button", "Back button", "Forward button" });
            _cboAssign.Bounds = new Rectangle(222, 264, 96, 22);
            Controls.Add(_cboAssign);
            _btnAssign = MakeButton("Assign", 324, 264, 76);

            _hintMacro = MakeLabel(
                "Del removes a step  \u00B7  Esc stops recording  \u00B7  macros play while the app runs",
                20, 288, 380, Theme.Hint, Color.FromArgb(105, 112, 124));

            // ---------------------------------------------------------- wiring
            _cboProfile.Selected += delegate(int index)
            {
                if (_suppressProfile)
                    return;
                if (index < 0 || index == _profiles.File.Active)
                    return;
                _profiles.SwitchTo(index);
                _selectedMacro = -1;
                RefreshMacroUi();
                if (ActiveProfileChanged != null)
                    ActiveProfileChanged(index);
            };

            _btnProfileNew.Click += delegate
            {
                string name = PromptDialog.Ask(this, "New profile", "Profile " + (_profiles.Count + 1));
                if (name == null)
                    return;
                _profiles.AddProfile(name);
                RefreshProfileUi();
                _cboProfile.SelectedIndex = _profiles.File.Active;
                if (ActiveProfileChanged != null)
                    ActiveProfileChanged(_profiles.File.Active);
            };

            _btnProfileRen.Click += delegate
            {
                Profile profile = _profiles.Active;
                string name = PromptDialog.Ask(this, "Rename profile", profile.Name);
                if (name == null)
                    return;
                _profiles.RenameProfile(_profiles.File.Active, name);
                RefreshProfileUi();
                _cboProfile.SelectedIndex = _profiles.File.Active;
                RefreshMacroUi();
            };

            _btnProfileDel.Click += delegate
            {
                if (_profiles.Count <= 1)
                {
                    FlashError("There has to be at least one profile.");
                    return;
                }
                if (!_profiles.DeleteProfile(_profiles.File.Active))
                    return;
                _selectedMacro = -1;
                RefreshProfileUi();
                _cboProfile.SelectedIndex = _profiles.File.Active;
                RefreshMacroUi();
                if (ActiveProfileChanged != null)
                    ActiveProfileChanged(_profiles.File.Active);
            };

            _btnMacroNew.Click += delegate
            {
                Macro macro = new Macro("Macro " + (_profiles.Active.Macros.Count + 1));
                _profiles.Active.Macros.Add(macro);
                _profiles.Save();
                RefreshMacroUi();
                SelectMacro(_profiles.Active.Macros.Count - 1);
            };

            _btnMacroDel.Click += delegate
            {
                if (_selectedMacro < 0)
                    return;
                _profiles.Active.RemoveMacro(_selectedMacro);
                _profiles.Save();
                _selectedMacro = Math.Min(_selectedMacro, _profiles.Active.Macros.Count - 1);
                RefreshMacroUi();
            };

            _lstMacros.SelectedIndexChanged += delegate
            {
                if (_suppressMacro)
                    return;
                _selectedMacro = _lstMacros.SelectedIndex;
                RefreshStepList();
                RefreshNameBox();
                RefreshAssignCombo();
            };

            _txtName.Leave += delegate
            {
                if (_selectedMacro < 0)
                    return;
                Macro macro = _profiles.Active.Macros[_selectedMacro];
                string name = _txtName.Text.Trim();
                if (name.Length == 0 || name == macro.Name)
                {
                    _txtName.Text = macro.Name;
                    return;
                }
                macro.Name = name;
                _profiles.Save();
                RefreshMacroList();
            };

            _lstSteps.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Delete && e.KeyCode != Keys.Back)
                    return;
                e.SuppressKeyPress = true;
                int step = _lstSteps.SelectedIndex;
                if (_selectedMacro < 0 || step < 0)
                    return;
                _profiles.Active.Macros[_selectedMacro].Steps.RemoveAt(step);
                _profiles.Save();
                RefreshStepList();
            };

            _btnRecord.Click += delegate
            {
                if (_recording)
                {
                    MacroEngine.StopRecording();
                    return;
                }
                Macro target = EnsureMacro();
                if (target == null)
                    return;
                _recordTarget = target;

                bool started = MacroEngine.StartRecording(
                    delegate(MacroStep step)
                    {
                        _recordTarget.Steps.Add(step);
                        BeginInvoke(new MethodInvoker(delegate
                        {
                            RefreshStepList();
                            ScrollStepsToEnd();
                        }));
                    },
                    delegate
                    {
                        _recording = false;
                        _profiles.Save();
                        BeginInvoke(new MethodInvoker(delegate
                        {
                            RefreshRecordButtons();
                            RefreshMacroList();
                            RefreshStepList();
                        }));
                    });

                if (!started)
                {
                    FlashError("Could not start recording.");
                    return;
                }
                _recording = true;
                RefreshRecordButtons();
            };

            _btnStop.Click += delegate { MacroEngine.StopRecording(); };

            _btnDelay.Click += delegate { AppendStep(new MacroStep(MacroStepType.Delay, 0, 100)); };
            _btnClickL.Click += delegate { AppendClick(MacroEngine.ButtonLeft); };
            _btnClickR.Click += delegate { AppendClick(MacroEngine.ButtonRight); };
            _btnClickM.Click += delegate { AppendClick(MacroEngine.ButtonMiddle); };

            _btnAssign.Click += delegate
            {
                if (_selectedMacro < 0 || _cboAssign.SelectedIndex < 0)
                {
                    FlashError("Pick a macro and a button first.");
                    return;
                }
                _profiles.Active.Assign(ButtonFromCombo(_cboAssign.SelectedIndex), _selectedMacro);
                _profiles.Save();
                RefreshMacroList();
                RefreshAssignCombo();
            };

            return new Control[]
            {
                _lblProfile, _cboProfile, _btnProfileNew, _btnProfileRen, _btnProfileDel,
                _lblMacros, _lstMacros, _btnMacroNew, _btnMacroDel,
                _lblName, _txtName, _lstSteps,
                _btnRecord, _btnStop, _btnDelay, _btnClickL, _btnClickR, _btnClickM,
                _lblAssign, _cboAssign, _btnAssign, _hintMacro
            };
        }

        private static int ButtonFromCombo(int index)
        {
            if (index == 0) return MacroEngine.ButtonMiddle;
            if (index == 1) return MacroEngine.ButtonBack;
            return MacroEngine.ButtonForward;
        }

        private static int ComboFromButton(int button)
        {
            if (button == MacroEngine.ButtonMiddle) return 0;
            if (button == MacroEngine.ButtonBack) return 1;
            return 2;
        }

        /// <summary>Selected macro, creating an empty one when there is none -
        /// recording into nothing is the easiest way to lose a take.</summary>
        private Macro EnsureMacro()
        {
            Profile profile = _profiles.Active;
            if (_selectedMacro >= 0 && _selectedMacro < profile.Macros.Count)
                return profile.Macros[_selectedMacro];
            if (profile.Macros.Count == 0)
            {
                Macro created = new Macro("Macro 1");
                profile.Macros.Add(created);
                _profiles.Save();
                RefreshMacroUi();
                SelectMacro(0);
                return created;
            }
            SelectMacro(0);
            return profile.Macros[0];
        }

        private void SelectMacro(int index)
        {
            _suppressMacro = true;
            _lstMacros.SelectedIndex = index;
            _suppressMacro = false;
            _selectedMacro = index;
            // Re-run the list refresh: it owns the enabled states, and without
            // it the name box stays disabled after "New" (the very first thing
            // a user does with a fresh macro is name it).
            RefreshMacroList();
            RefreshStepList();
            RefreshNameBox();
            RefreshAssignCombo();
        }

        private void AppendStep(MacroStep step)
        {
            Macro macro = EnsureMacro();
            if (macro == null)
                return;
            macro.Steps.Add(step);
            _profiles.Save();
            RefreshStepList();
            ScrollStepsToEnd();
        }

        private void AppendClick(int button)
        {
            AppendStep(new MacroStep(MacroStepType.MouseDown, button, 0));
            AppendStep(new MacroStep(MacroStepType.MouseUp, button, 0));
        }

        private void ScrollStepsToEnd()
        {
            if (_lstSteps.Items.Count > 0)
                _lstSteps.TopIndex = _lstSteps.Items.Count - 1;
        }

        private void RefreshRecordButtons()
        {
            _btnRecord.Text = _recording ? "\u25CF Recording\u2026" : "\u25CF Record";
            _btnRecord.Active = _recording;
            _btnStop.Enabled = _recording;
            _btnDelay.Enabled = !_recording;
            _btnMacroNew.Enabled = !_recording;
            _btnMacroDel.Enabled = !_recording;
        }

        public void RefreshProfileUi()
        {
            string[] names = _profiles.Names();
            _suppressProfile = true;
            _cboProfile.SetItems(names, _profiles.File.Active);
            _suppressProfile = false;
            _btnProfileDel.Enabled = names.Length > 1;
        }

        private void RefreshMacroList()
        {
            Profile profile = _profiles.Active;
            _suppressMacro = true;
            _lstMacros.BeginUpdate();
            _lstMacros.Items.Clear();
            for (int i = 0; i < profile.Macros.Count; i++)
            {
                string suffix = "";
                int button = profile.ButtonFor(i);
                if (button >= 0)
                    suffix = "  \u2192 " + ShortButtonName(button);
                _lstMacros.Items.Add(profile.Macros[i].Name + suffix);
            }
            if (_selectedMacro >= _lstMacros.Items.Count)
                _selectedMacro = _lstMacros.Items.Count - 1;
            _lstMacros.SelectedIndex = _selectedMacro;
            _lstMacros.EndUpdate();
            _suppressMacro = false;

            // Repaint now: Invalidate/Update alone can leave the list showing
            // its previous contents until something else pokes it.

            _btnMacroDel.Enabled = _selectedMacro >= 0;
            _btnRecord.Enabled = true;
            _btnAssign.Enabled = _selectedMacro >= 0;
            _txtName.Enabled = _selectedMacro >= 0;
            _lstSteps.Enabled = _selectedMacro >= 0;
        }

        private static string ShortButtonName(int button)
        {
            if (button == MacroEngine.ButtonMiddle) return "Middle";
            if (button == MacroEngine.ButtonBack) return "Back";
            if (button == MacroEngine.ButtonForward) return "Forward";
            return "Button " + button;
        }

        private void RefreshStepList()
        {
            _lstSteps.BeginUpdate();
            _lstSteps.Items.Clear();
            if (_selectedMacro >= 0 && _selectedMacro < _profiles.Active.Macros.Count)
            {
                List<MacroStep> steps = _profiles.Active.Macros[_selectedMacro].Steps;
                for (int i = 0; i < steps.Count; i++)
                    _lstSteps.Items.Add(DescribeStep(steps[i]));
            }
            _lstSteps.EndUpdate();
        }

        private static string DescribeStep(MacroStep step)
        {
            switch (step.Type)
            {
                case MacroStepType.KeyDown:
                    return KeyName(step.Code) + "  down";
                case MacroStepType.KeyUp:
                    return KeyName(step.Code) + "  up";
                case MacroStepType.Delay:
                    return "wait " + step.Delay + " ms";
                case MacroStepType.MouseDown:
                    return MouseName(step.Code) + "  down";
                case MacroStepType.MouseUp:
                    return MouseName(step.Code) + "  up";
            }
            return "?";
        }

        private static string MouseName(int button)
        {
            if (button == MacroEngine.ButtonLeft) return "Left click";
            if (button == MacroEngine.ButtonRight) return "Right click";
            if (button == MacroEngine.ButtonMiddle) return "Middle click";
            return "Mouse " + button;
        }

        /// <summary>USB HID usage names for the keys people actually record;
        /// anything else falls back to its virtual-key code.</summary>
        private static string KeyName(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x6F);

            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "Print Screen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x5B: return "Left Win";
                case 0x5C: return "Right Win";
                case 0xA0: return "Left Shift";
                case 0xA1: return "Right Shift";
                case 0xA2: return "Left Ctrl";
                case 0xA3: return "Right Ctrl";
                case 0xA4: return "Left Alt";
                case 0xA5: return "Right Alt";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            return "VK 0x" + vk.ToString("X2");
        }

        private void RefreshNameBox()
        {
            _suppressMacro = true;
            if (_selectedMacro >= 0 && _selectedMacro < _profiles.Active.Macros.Count)
                _txtName.Text = _profiles.Active.Macros[_selectedMacro].Name;
            else
                _txtName.Text = "";
            _suppressMacro = false;
        }

        private void RefreshAssignCombo()
        {
            _suppressMacro = true;
            _cboAssign.SelectedIndex = -1;
            if (_selectedMacro >= 0)
            {
                int button = _profiles.Active.ButtonFor(_selectedMacro);
                if (button >= 0)
                    _cboAssign.SelectedIndex = ComboFromButton(button);
            }
            _suppressMacro = false;
        }

        public void RefreshMacroUi()
        {
            RefreshProfileUi();
            RefreshMacroList();
            RefreshStepList();
            RefreshNameBox();
            RefreshAssignCombo();
            RefreshRecordButtons();
        }

        public void ShowPage(int index)
        {
            if (index < 0 || index > 1)
                return;
            _page = index;
            for (int i = 0; i < _dpiPage.Length; i++)
                _dpiPage[i].Visible = index == 0;
            for (int i = 0; i < _macroPage.Length; i++)
                _macroPage[i].Visible = index == 1;
            if (_tabBar.Selected != index)
                _tabBar.Selected = index;
            Invalidate();
        }

        // ---------------------------------------------------------- pages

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

            if (_page == 0)
            {
                using (Pen pen = new Pen(Theme.Line, 1f))
                {
                    g.DrawLine(pen, 20f * s, 100f * s, 400f * s, 100f * s);
                    g.DrawLine(pen, 20f * s, 228f * s, 400f * s, 228f * s);
                }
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
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            ApplyDarkFrame();
        }

        private void ApplyDarkFrame()
        {
            DarkFrame.Apply(Handle);
        }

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