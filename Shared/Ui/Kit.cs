// The window kit of the Nextra tools: colours, fonts and controls after nextra.design, for WinForms.
// Linked as source into every AxisVM add-on and into AxisBridge (Rhino), so each dll stays on its own.
// Keep it C# 5 and free of WinForms types that .NET (Rhino 8) no longer has.
//
// A window is a KitForm: a plain header, white cards with the choices, an optional drawing at the side, and a footer
// that says in one sentence what the button will do. Inputs stay ordinary TextBox / RadioButton / CheckBox / ComboBox
// objects, so the code behind a window and the checks can use them as usual.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nextra.Ui
{
    /// <summary>A control that knows how high it must be for a given width.</summary>
    internal interface IFit { int FitHeight(int width); }

    internal delegate void Drawing(Graphics g, RectangleF area);

    internal enum Tone { Info, Good, Warn, Bad }

    internal static class Kit
    {
        // nextra.design tokens (packages/ui/src/tokens.css)
        public static readonly Color Paper = Color.White;
        public static readonly Color Film = Color.FromArgb(0xE9, 0xEE, 0xF4);
        public static readonly Color Ink = Color.FromArgb(0x0E, 0x1A, 0x2B);
        public static readonly Color Ink2 = Color.FromArgb(0x3F, 0x4D, 0x61);
        public static readonly Color Faint = Color.FromArgb(0x54, 0x61, 0x6F);
        public static readonly Color Line = Color.FromArgb(0xC4, 0xCF, 0xDB);
        public static readonly Color Edge = Color.FromArgb(0x6B, 0x7A, 0x8E);
        public static readonly Color Action = Color.FromArgb(0x1D, 0x43, 0xC4);
        public static readonly Color ActionDark = Color.FromArgb(0x15, 0x32, 0x9A);
        public static readonly Color Soft = Color.FromArgb(0xE3, 0xED, 0xF8);
        public static readonly Color Ok = Color.FromArgb(0x1B, 0x70, 0x40);
        public static readonly Color Warn = Color.FromArgb(0x8F, 0x52, 0x00);
        public static readonly Color Bad = Color.FromArgb(0xB8, 0x26, 0x1E);
        // drawings
        public static readonly Color Blue = Color.FromArgb(0x1F, 0x55, 0xD6);
        public static readonly Color Orange = Color.FromArgb(0xA8, 0x4C, 0x00);
        public static readonly Color Green = Color.FromArgb(0x13, 0x6C, 0x33);
        public static readonly Color Red = Color.FromArgb(0xC0, 0x27, 0x1B);

        private static float scale;

        /// <summary>Screen scale: 1 at 96 dpi. Every size and font of the kit goes through it, so they always agree.</summary>
        public static float Scale
        {
            get
            {
                if (scale <= 0)
                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1f, g.DpiX / 96f);
                return scale;
            }
        }

        public static int S(double px) { return (int)Math.Round(px * Scale); }

        private static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        public static Font Text(float px, bool strong)
        {
            string key = px.ToString(CultureInfo.InvariantCulture) + strong;
            Font f;
            if (!fonts.TryGetValue(key, out f))
                fonts[key] = f = new Font(strong ? "Segoe UI Semibold" : "Segoe UI", px * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        public static Font Body { get { return Text(13f, false); } }
        public static Font Strong { get { return Text(13f, true); } }
        public static Font Small { get { return Text(12f, false); } }

        public static Color ToneColour(Tone t) { return t == Tone.Good ? Ok : t == Tone.Warn ? Warn : t == Tone.Bad ? Bad : Action; }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Box(Graphics g, Rectangle bounds, float radius, Color fill, Color edge, float edgeWidth)
        {
            SmoothingMode was = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = edgeWidth / 2f;
            using (GraphicsPath p = Round(new RectangleF(bounds.X + h, bounds.Y + h, bounds.Width - edgeWidth - 0.5f, bounds.Height - edgeWidth - 0.5f), radius))
            {
                using (Brush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (edgeWidth > 0) using (Pen pen = new Pen(edge, edgeWidth)) g.DrawPath(pen, p);
            }
            g.SmoothingMode = was;
        }

        public const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top;

        public static int TextHeight(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, new Size(Math.Max(10, width), int.MaxValue), Wrap).Height;
        }

        public static int TextWidth(string text, Font font) { return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix).Width; }

        /// <summary>A number typed with a decimal comma or point; no thousands separators, so 1.5 never becomes 15.</summary>
        public static bool TryNumber(string text, out double value)
        {
            string t = (text ?? "").Trim().Replace(',', '.');
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static string Count(int n, string one, string many) { return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many); }

        /// <summary>Asks the window around <paramref name="c"/> to lay itself out again after its content changed.</summary>
        public static void Changed(Control c)
        {
            // every stack above it first: one that sits beside a table is not laid out by the window itself
            for (Control p = c.Parent; p != null && !(p is Form); p = p.Parent) if (p is Stack || p is Columns) p.PerformLayout();
            KitForm f = c.FindForm() as KitForm;
            if (f != null) f.Arrange();
        }

        /// <summary>Asks before something that is hard to take back. Enter and Escape both mean no.</summary>
        public static bool Sure(IWin32Window owner, Image icon, string title, string question, string text, string yes)
        {
            using (SureForm f = new SureForm(icon, title, question, text, yes))
                return (owner == null ? f.ShowDialog() : f.ShowDialog(owner)) == DialogResult.Yes;
        }

        /// <summary>A short message in the same style, instead of a message box.</summary>
        public static void Say(IWin32Window owner, Image icon, string title, string headline, string text, Tone tone)
        {
            using (ResultForm f = new ResultForm(icon, title, headline, tone, null, string.IsNullOrEmpty(text) ? null : new[] { text }, null))
                if (owner == null) f.ShowDialog(); else f.ShowDialog(owner);
        }
    }

    // ------------------------------------------------------------------ layout

    /// <summary>Children below each other over the full width.</summary>
    internal class Stack : Panel, IFit
    {
        public int Gap = Kit.S(10);
        public Stack() { DoubleBuffered = true; BackColor = Color.Transparent; Font = Kit.Body; }

        public T Put<T>(T child) where T : Control { Controls.Add(child); return child; }

        /// <summary>Visible as the code set it (Control.Visible is false for every child of a window not shown yet).</summary>
        internal static bool Shown(Control c) { return !hidden.Contains(c); }
        private static readonly HashSet<Control> hidden = new HashSet<Control>();
        public static void Show(Control c, bool on)
        {
            if (on == Shown(c) && c.Visible == on) return;
            if (on) hidden.Remove(c);
            else if (hidden.Add(c)) c.Disposed += delegate { hidden.Remove(c); };
            c.Visible = on;
            Kit.Changed(c);
        }

        internal static int HeightOf(Control c, int width) { IFit f = c as IFit; return f != null ? f.FitHeight(width) : c.Height; }

        public virtual int FitHeight(int width)
        {
            int w = width - Padding.Horizontal, y = Padding.Top; bool any = false;
            foreach (Control c in Controls) if (Shown(c)) { y += (any ? Gap : 0) + HeightOf(c, w); any = true; }
            return y + Padding.Bottom;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int w = Math.Max(1, ClientSize.Width - Padding.Horizontal), y = Padding.Top; bool any = false;
            foreach (Control c in Controls)
            {
                if (!Shown(c)) continue;
                if (any) y += Gap;
                int h = HeightOf(c, w);
                c.SetBounds(Padding.Left, y, w, h);
                y += h; any = true;
            }
            // a stack beside a table or a picture is not laid out by the window; it is as high as what is in it
            if (Dock == DockStyle.Top && Height != y + Padding.Bottom) Height = y + Padding.Bottom;
        }
    }

    /// <summary>Children next to each other in equal columns; wraps into rows of the same height.</summary>
    internal class Columns : Panel, IFit
    {
        private readonly int columns;
        public int Gap = Kit.S(8);
        public Columns(int columns, params Control[] children) { this.columns = columns; DoubleBuffered = true; BackColor = Color.Transparent; Controls.AddRange(children); }

        private int Run(int width, bool place)
        {
            List<Control> shown = new List<Control>();
            foreach (Control c in Controls) if (Stack.Shown(c)) shown.Add(c);
            int cw = Math.Max(1, (width - Gap * (columns - 1)) / columns), y = 0;
            for (int i = 0; i < shown.Count; i += columns)
            {
                int h = 0;
                for (int k = i; k < Math.Min(i + columns, shown.Count); k++) h = Math.Max(h, Stack.HeightOf(shown[k], cw));
                if (place) for (int k = i; k < Math.Min(i + columns, shown.Count); k++) shown[k].SetBounds((k - i) * (cw + Gap), y, cw, h);
                y += h + (i + columns < shown.Count ? Gap : 0);
            }
            return y;
        }
        public int FitHeight(int width) { return Run(width, false); }
        protected override void OnLayout(LayoutEventArgs e) { Run(ClientSize.Width, true); }
    }

    /// <summary>A white card with a title: one step of the work.</summary>
    internal class Card : Stack
    {
        public Card(string title, string hint)
        {
            Padding = new Padding(Kit.S(16), Kit.S(14), Kit.S(16), Kit.S(16));
            BackColor = Kit.Film;
            if (!string.IsNullOrEmpty(title)) Put(new Words(title, Kit.Text(14f, true), Kit.Ink));
            if (!string.IsNullOrEmpty(hint)) Put(new Words(hint, Kit.Small, Kit.Faint));
        }
        protected override void OnPaint(PaintEventArgs e) { Kit.Box(e.Graphics, ClientRectangle, Kit.S(12), Kit.Paper, Kit.Line, 1f); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Whiten(e.Control); }
        // Transparent children of a painted parent flicker and cost time; the card is white where they lie.
        private static void Whiten(Control c) { if (c.BackColor == Color.Transparent || c.BackColor == Kit.Film) c.BackColor = Kit.Paper; foreach (Control k in c.Controls) Whiten(k); }
    }

    /// <summary>Wrapping text.</summary>
    internal class Words : Label, IFit
    {
        public Words(string text, Font font, Color colour)
        {
            AutoSize = false; UseMnemonic = false; DoubleBuffered = true;
            Font = font; ForeColor = colour; BackColor = Color.Transparent; Text = text;
        }
        public static Words Note(string text) { return new Words(text, Kit.Small, Kit.Faint); }
        public int FitHeight(int width) { return Kit.TextHeight(Text, Font, width); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Kit.Changed(this); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) { TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, Kit.Wrap); }
    }

    /// <summary>A message inside a window: a coloured bar at the left, plain text.</summary>
    internal class Notice : Control, IFit
    {
        private Tone tone;
        public Notice(string text, Tone tone)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Kit.Body; BackColor = Kit.Paper; this.tone = tone; Text = text;
        }
        public void Set(string text, Tone t) { tone = t; Text = text; Invalidate(); Kit.Changed(this); }
        public int FitHeight(int width) { return Kit.TextHeight(Text, Font, width - Kit.S(24)) + Kit.S(16); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color c = Kit.ToneColour(tone);
            Color fill = tone == Tone.Info ? Kit.Soft : Mix(c, 0.08f);
            using (Brush b = new SolidBrush(fill)) e.Graphics.FillRectangle(b, ClientRectangle);
            using (Brush b = new SolidBrush(c)) e.Graphics.FillRectangle(b, 0, 0, Kit.S(4), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(Kit.S(14), Kit.S(8), Width - Kit.S(24), Height - Kit.S(12)), Kit.Ink, Kit.Wrap);
        }
        private static Color Mix(Color c, float a) { return Color.FromArgb((int)(255 + (c.R - 255) * a), (int)(255 + (c.G - 255) * a), (int)(255 + (c.B - 255) * a)); }
    }

    // ------------------------------------------------------------------ choices

    /// <summary>A choice shown as a picture with a name: a radio button to code, keyboard and screen readers.</summary>
    internal class Tile : RadioButton, IFit
    {
        private readonly Drawing picture; private readonly string hint; private bool hover;
        public int PictureHeight = 62;

        public Tile(string text, string hint, Drawing picture)
        {
            Text = text; this.hint = hint; this.picture = picture;
            AutoSize = false; Font = Kit.Strong; BackColor = Color.Transparent; Cursor = Cursors.Hand;
            AccessibleDescription = hint;
        }
        private int Inner(int width) { return width - Kit.S(20); }
        public int FitHeight(int width)
        {
            return Kit.S(10) + (picture != null ? Kit.S(PictureHeight + 6) : 0) + Kit.TextHeight(Text, Font, Inner(width))
                + (string.IsNullOrEmpty(hint) ? 0 : Kit.S(2) + Kit.TextHeight(hint, Kit.Small, Inner(width))) + Kit.S(10);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor.A == 255 ? BackColor : Kit.Paper);
            Kit.Box(g, ClientRectangle, Kit.S(8), Checked ? Kit.Soft : Kit.Paper, Checked ? Kit.Action : hover ? Kit.Edge : Kit.Line, Checked ? Kit.S(2) : 1);
            int x = Kit.S(10), y = Kit.S(10), w = Inner(Width);
            if (picture != null)
            {
                GraphicsState was = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(x, y);
                g.ScaleTransform(Kit.Scale, Kit.Scale);
                picture(g, new RectangleF(0, 0, w / Kit.Scale, PictureHeight));
                g.Restore(was);
                y += Kit.S(PictureHeight + 6);
            }
            int h = Kit.TextHeight(Text, Font, w);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, y, w, h), Enabled ? Checked ? Kit.ActionDark : Kit.Ink : Kit.Edge, Kit.Wrap);
            if (!string.IsNullOrEmpty(hint)) TextRenderer.DrawText(g, hint, Kit.Small, new Rectangle(x, y + h + Kit.S(2), w, Height), Kit.Faint, Kit.Wrap);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -Kit.S(4), -Kit.S(4)));
        }
    }

    /// <summary>One part of a segmented control: a short choice without a picture.</summary>
    internal class Segment : RadioButton, IFit
    {
        public Segment(string text) { Text = text; AutoSize = false; Font = Kit.Body; BackColor = Color.Transparent; Cursor = Cursors.Hand; }
        public int FitHeight(int width) { return Kit.S(32); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor.A == 255 ? BackColor : Kit.Paper);
            Kit.Box(e.Graphics, ClientRectangle, Kit.S(16), Checked ? Kit.Action : Kit.Paper, Checked ? Kit.Action : Kit.Edge, 1);
            TextRenderer.DrawText(e.Graphics, Text, Checked ? Kit.Strong : Kit.Body, ClientRectangle, Checked ? Color.White : Enabled ? Kit.Ink : Kit.Edge,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -Kit.S(4), -Kit.S(4)));
        }
    }

    /// <summary>A tick box with a sentence that says what ticking it does.</summary>
    internal class Tick : CheckBox, IFit
    {
        private string hint;
        public Tick(string text, string hint) { Text = text; this.hint = hint; AutoSize = false; Font = Kit.Body; BackColor = Color.Transparent; Cursor = Cursors.Hand; AccessibleDescription = hint; }
        public string Hint { get { return hint; } set { if (hint == value) return; hint = value; AccessibleDescription = value; Invalidate(); Kit.Changed(this); } }
        private static int Indent { get { return Kit.S(28); } }
        public int FitHeight(int width)
        {
            int w = width - Indent;
            return Math.Max(Kit.S(20), Kit.TextHeight(Text, Font, w)) + (string.IsNullOrEmpty(hint) ? 0 : Kit.S(1) + Kit.TextHeight(hint, Kit.Small, w));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor.A == 255 ? BackColor : Kit.Paper);
            int s = Kit.S(18), w = Width - Indent;
            Rectangle box = new Rectangle(0, Kit.S(1), s, s);
            Kit.Box(g, box, Kit.S(4), Checked ? Enabled ? Kit.Action : Kit.Line : Kit.Paper, Checked ? Enabled ? Kit.Action : Kit.Line : Kit.Edge, 1.2f * Kit.Scale);
            if (Checked)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(Color.White, 2f * Kit.Scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new[] { new PointF(s * .24f, box.Y + s * .53f), new PointF(s * .43f, box.Y + s * .71f), new PointF(s * .77f, box.Y + s * .30f) });
            }
            int h = Math.Max(Kit.S(20), Kit.TextHeight(Text, Font, w));
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Indent, 0, w, h), Enabled ? Kit.Ink : Kit.Edge, Kit.Wrap);
            if (!string.IsNullOrEmpty(hint)) TextRenderer.DrawText(g, hint, Kit.Small, new Rectangle(Indent, h + Kit.S(1), w, Height), Kit.Faint, Kit.Wrap);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(Indent - 2, 0, w, h));
        }
    }

    // ------------------------------------------------------------------ fields

    /// <summary>A drop-down without the grey button.</summary>
    internal class Picker : ComboBox
    {
        public Picker()
        {
            DropDownStyle = ComboBoxStyle.DropDownList; FlatStyle = FlatStyle.Flat; Font = Kit.Body; BackColor = Kit.Paper; ForeColor = Kit.Ink;
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Kit.S(24); MaxDropDownItems = 14;
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool list = (e.State & DrawItemState.ComboBoxEdit) == 0, on = list && (e.State & DrawItemState.Selected) != 0;
            using (Brush b = new SolidBrush(on ? Kit.Soft : Kit.Paper)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, new Rectangle(e.Bounds.X + Kit.S(6), e.Bounds.Y, e.Bounds.Width - Kit.S(6), e.Bounds.Height),
                    Enabled ? on ? Kit.ActionDark : Kit.Ink : Kit.Edge, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F && m.Msg != 0x0318) return; // WM_PAINT, WM_PRINTCLIENT
            if (m.Msg == 0x0318) { using (Graphics g = Graphics.FromHdc(m.WParam)) Frame(g); }
            else using (Graphics g = CreateGraphics()) Frame(g);
        }
        private void Frame(Graphics g)
        {
            int a = Kit.S(26);
            using (Brush b = new SolidBrush(Kit.Paper)) g.FillRectangle(b, Width - a, 1, a - 1, Height - 2);
            using (Pen p = new Pen(Focused ? Kit.Action : Kit.Edge)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = Width - a / 2f, cy = Height / 2f, s = 4f * Kit.Scale;
            using (Pen p = new Pen(Enabled ? Kit.Ink2 : Kit.Line, 1.5f * Kit.Scale)) g.DrawLines(p, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) });
        }
    }

    /// <summary>
    /// Label, input and the message for that input. A TextBox gets a frame with its unit inside.
    /// Kit's TextBoxes are plain ones: read .Text as always.
    /// </summary>
    internal class Field : Panel, IFit
    {
        private readonly Label label; private readonly Control input; private readonly string unit; private readonly Words hint, error;
        private readonly int labelWidth, inputWidth; private readonly Frame frame; private readonly Control extra;

        /// <param name="inputWidth">0 = the rest of the row</param>
        /// <param name="extra">an optional control at the right of the input, for example Browse</param>
        public Field(string text, Control input, string unit, string hintText, int labelWidth = 150, int inputWidth = 120, Control extra = null)
        {
            DoubleBuffered = true; BackColor = Color.Transparent; this.input = input; this.unit = unit ?? ""; this.extra = extra;
            this.labelWidth = string.IsNullOrEmpty(text) ? 0 : Kit.S(labelWidth); this.inputWidth = Kit.S(inputWidth);
            label = new Label { Text = text ?? "", AutoSize = false, Font = Kit.Body, ForeColor = Kit.Ink, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            Controls.Add(label);
            input.AccessibleName = text;
            if (input is TextBox) { frame = new Frame((TextBox)input, this.unit); Controls.Add(frame); }
            else Controls.Add(input);
            if (extra != null) Controls.Add(extra);
            hint = Words.Note(hintText ?? "");
            error = new Words("", Kit.Small, Kit.Bad);
            Controls.Add(hint); Controls.Add(error);
            input.TextChanged += delegate { Error = ""; };
            input.EnabledChanged += delegate { label.ForeColor = input.Enabled ? Kit.Ink : Kit.Edge; };
        }

        public string Hint { get { return hint.Text; } set { if (hint.Text != value) hint.Text = value; } }
        public string Error
        {
            get { return error.Text; }
            set { value = value ?? ""; if (error.Text == value) return; error.Text = value; if (frame != null) { frame.Wrong = value.Length > 0; frame.Invalidate(); } }
        }
        public Control Input { get { return input; } }
        public string Unit { get { return unit; } }
        /// <summary>The label at the left; a window may change it with its choices.</summary>
        public override string Text { get { return label == null ? "" : label.Text; } set { if (label != null && label.Text != value) { label.Text = value ?? ""; input.AccessibleName = value; } } }

        private const int RowHeight = 32;
        private int Run(int width, bool place)
        {
            int row = Kit.S(RowHeight), x = labelWidth, gap = Kit.S(8);
            int ew = extra != null ? extra.Width + gap : 0;
            int w = inputWidth > 0 ? Math.Min(inputWidth, width - x - ew) : width - x - ew;
            int hx = x + w + ew + Kit.S(12), hw = width - hx;
            bool beside = inputWidth > 0 && hw >= Kit.S(130);
            int y = row;
            if (place)
            {
                label.SetBounds(0, 0, x, row);
                Control c = frame != null ? (Control)frame : input;
                c.SetBounds(x, frame != null ? 0 : Math.Max(0, (row - input.Height) / 2), w, frame != null ? row : input.Height);
                if (extra != null) extra.SetBounds(x + w + gap, 0, extra.Width, row);
            }
            int hh = hint.Text.Length == 0 ? 0 : Kit.TextHeight(hint.Text, hint.Font, beside ? hw : width - x);
            if (beside)
            {
                if (place) hint.SetBounds(hx, Math.Max(0, (row - hh) / 2), hw, hh);
                y = Math.Max(row, hh);
            }
            else if (hh > 0) { y += Kit.S(3); if (place) hint.SetBounds(x, y, width - x, hh); y += hh; }
            else if (place) hint.SetBounds(0, 0, 0, 0);
            int eh = error.Text.Length == 0 ? 0 : Kit.TextHeight(error.Text, error.Font, width - x);
            if (eh > 0) { y += Kit.S(3); if (place) error.SetBounds(x, y, width - x, eh); y += eh; }
            else if (place) error.SetBounds(0, 0, 0, 0);
            return y;
        }
        public int FitHeight(int width) { return Run(width, false); }
        protected override void OnLayout(LayoutEventArgs e) { if (error != null && Controls.Contains(error)) Run(ClientSize.Width, true); }

        private sealed class Frame : Panel
        {
            public bool Wrong; private readonly TextBox box; private readonly string unit;
            public Frame(TextBox box, string unit)
            {
                DoubleBuffered = true; BackColor = Color.Transparent; this.box = box; this.unit = unit; Cursor = Cursors.IBeam;
                box.BorderStyle = BorderStyle.None; box.Font = Kit.Body; box.ForeColor = Kit.Ink; box.BackColor = Kit.Paper;
                Controls.Add(box);
                box.GotFocus += delegate { Invalidate(); }; box.LostFocus += delegate { Invalidate(); };
                box.EnabledChanged += delegate { box.BackColor = box.Enabled ? Kit.Paper : Kit.Film; Invalidate(); };
                Click += delegate { box.Focus(); };
            }
            private int UnitWidth { get { return unit.Length == 0 ? 0 : Kit.TextWidth(unit, Kit.Small) + Kit.S(4); } }
            protected override void OnLayout(LayoutEventArgs e) { box.SetBounds(Kit.S(9), (Height - box.PreferredHeight) / 2, Math.Max(10, Width - Kit.S(16) - UnitWidth), box.PreferredHeight); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Kit.Box(e.Graphics, ClientRectangle, Kit.S(6), box.Enabled ? Kit.Paper : Kit.Film, Wrong ? Kit.Bad : box.Focused ? Kit.Action : box.Enabled ? Kit.Edge : Kit.Line, Wrong || box.Focused ? Kit.S(2) : 1);
                if (unit.Length > 0) TextRenderer.DrawText(e.Graphics, unit, Kit.Small, new Rectangle(Width - UnitWidth - Kit.S(6), 0, UnitWidth, Height), Kit.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            }
        }
    }

    internal enum Look { Primary, Quiet }

    internal class KitButton : Button, IFit
    {
        private readonly Look look; private bool hover;
        public KitButton(string text, Look look)
        {
            this.look = look; AutoSize = false; Font = look == Look.Primary ? Kit.Strong : Kit.Body; Cursor = Cursors.Hand; BackColor = Color.Transparent; UseMnemonic = false;
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Text = text; Height = Kit.S(32);
        }
        public int FitHeight(int width) { return Kit.S(32); }
        public void Fit() { Width = Math.Max(Kit.S(72), Kit.TextWidth(Text, Font) + Kit.S(28)); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); if (Parent != null) Parent.PerformLayout(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = Kit.Paper;
            for (Control p = Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) { back = p.BackColor; break; }
            e.Graphics.Clear(back);
            bool main = look == Look.Primary;
            Color fill = main ? !Enabled ? Kit.Line : hover ? Kit.ActionDark : Kit.Action : hover && Enabled ? Kit.Soft : Kit.Paper;
            Kit.Box(e.Graphics, ClientRectangle, Kit.S(8), fill, main ? fill : Enabled ? Kit.Edge : Kit.Line, 1f);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, main ? Color.White : Enabled ? Kit.Ink : Kit.Edge,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
                using (GraphicsPath p = Kit.Round(new RectangleF(Kit.S(3), Kit.S(3), Width - Kit.S(6) - 1, Height - Kit.S(6) - 1), Kit.S(5)))
                using (Pen pen = new Pen(main ? Color.White : Kit.Action)) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.DrawPath(pen, p); }
        }
    }

    /// <summary>Buttons in a row at their own width.</summary>
    internal class ButtonRow : FlowLayoutPanel, IFit
    {
        public ButtonRow(params Control[] buttons)
        {
            WrapContents = true; BackColor = Color.Transparent; Margin = Padding = Padding.Empty;
            foreach (Control b in buttons) { b.Margin = new Padding(0, 0, Kit.S(8), Kit.S(4)); Controls.Add(b); }
        }
        public int FitHeight(int width) { return GetPreferredSize(new Size(width, 0)).Height; }
    }

    /// <summary>"More options": closed until asked for.</summary>
    internal class More : Stack
    {
        private readonly KitButton toggle; private readonly Stack inner; private readonly string text;
        public More(string text)
        {
            this.text = text;
            toggle = new KitButton("", Look.Quiet); toggle.Click += delegate { Open = !Open; };
            ButtonRow row = new ButtonRow(toggle);
            Controls.Add(row);
            inner = new Stack { Gap = Kit.S(12) };
            Controls.Add(inner);
            Open = false;
        }
        public Stack Inner { get { return inner; } }
        public bool Open
        {
            get { return Shown(inner); }
            set { toggle.Text = (value ? "Hide " : "Show ") + text; Show(inner, value); }
        }
    }

    /// <summary>A drawing in its own coordinates (LogicalWidth x LogicalHeight), scaled to the width it gets.</summary>
    internal class Sketch : Control, IFit
    {
        private readonly float w, h; private readonly Drawing draw;
        public Sketch(float logicalWidth, float logicalHeight, Drawing draw)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            w = logicalWidth; h = logicalHeight; this.draw = draw; BackColor = Kit.Paper; TabStop = false;
        }
        public int FitHeight(int width) { return (int)Math.Ceiling(width * h / w); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Math.Min(Width / w, Height / h);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform((Width - w * s) / 2, (Height - h * s) / 2);
            g.ScaleTransform(s, s);
            draw(g, new RectangleF(0, 0, w, h));
        }
    }

    // ------------------------------------------------------------------ tables and tabs

    /// <summary>A TabControl drawn as a plain row of names with a line under the open one. Used like any TabControl.</summary>
    internal class KitTabs : TabControl
    {
        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
        public KitTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            Font = Kit.Body; Padding = new Point(Kit.S(12), Kit.S(7)); Dock = DockStyle.Fill;
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x1328 || m.WParam != IntPtr.Zero) return; // TCM_ADJUSTRECT: no frame around the pages
            Rect r = (Rect)Marshal.PtrToStructure(m.LParam, typeof(Rect));
            r.Left -= 4; r.Right += 4; r.Bottom += 4; r.Top -= 1;
            Marshal.StructureToPtr(r, m.LParam, true);
        }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); TabPage p = e.Control as TabPage; if (p != null) { p.UseVisualStyleBackColor = false; p.BackColor = Kit.Paper; } }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Kit.Paper);
            if (TabCount == 0) return;
            int under = GetTabRect(0).Bottom;
            for (int i = 0; i < TabCount; i++) under = Math.Max(under, GetTabRect(i).Bottom);
            using (Pen p = new Pen(Kit.Line)) g.DrawLine(p, 0, under, Width, under);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle r = GetTabRect(i); bool on = i == SelectedIndex;
                TextRenderer.DrawText(g, TabPages[i].Text, Font, r, on ? Kit.Action : Kit.Ink2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (on) using (Brush b = new SolidBrush(Kit.Action)) g.FillRectangle(b, r.X + Kit.S(6), r.Bottom - Kit.S(3), r.Width - Kit.S(12), Kit.S(3));
                if (on && Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(r, -2, -3));
            }
        }
    }

    internal static class KitGrid
    {
        /// <summary>White rows with thin lines between them, a quiet header, a soft blue selection.</summary>
        public static T Style<T>(T grid) where T : DataGridView
        {
            typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(grid, true, null);
            grid.BackgroundColor = Kit.Paper; grid.BorderStyle = BorderStyle.None; grid.GridColor = Color.FromArgb(0xDD, 0xE4, 0xEC); grid.Font = Kit.Body;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; grid.EnableHeadersVisualStyles = false; grid.RowHeadersVisible = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            DataGridViewCellStyle h = grid.ColumnHeadersDefaultCellStyle;
            h.BackColor = h.SelectionBackColor = Color.FromArgb(0xF3, 0xF6, 0xFA); h.ForeColor = h.SelectionForeColor = Kit.Ink2; h.Font = Kit.Text(12f, true); h.Padding = new Padding(Kit.S(2), Kit.S(4), Kit.S(2), Kit.S(4));
            DataGridViewCellStyle c = grid.DefaultCellStyle;
            c.BackColor = Kit.Paper; c.ForeColor = Kit.Ink; c.SelectionBackColor = Color.FromArgb(0xCF, 0xDF, 0xF8); c.SelectionForeColor = Kit.Ink; c.Padding = new Padding(Kit.S(2), 0, Kit.S(2), 0);
            grid.RowTemplate.Height = Kit.S(26);
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.ColumnHeadersHeight = Kit.S(30);
            return grid;
        }

        /// <summary>Scrolls a row into view; does nothing while the table has no room for rows (its tab was not open yet), where DataGridView throws.</summary>
        public static void Reveal(DataGridViewRow row)
        {
            if (row == null || row.DataGridView == null || row.Index < 0 || row.Displayed) return;
            try { row.DataGridView.FirstDisplayedScrollingRowIndex = row.Index; } catch (InvalidOperationException) { }
        }

        public static PropertyGrid Style(PropertyGrid p)
        {
            // room for four lines of explanation: PropertyGrid has no property for it
            foreach (Control c in p.Controls)
                if (c.GetType().Name == "DocComment")
                {
                    System.Reflection.FieldInfo own = c.GetType().BaseType.GetField("userSized", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (own != null) own.SetValue(c, true);
                    c.Height = Kit.S(92);
                }
            p.Font = Kit.Body; p.ToolbarVisible = false; p.PropertySort = PropertySort.Categorized;
            p.BackColor = p.ViewBackColor = p.HelpBackColor = Kit.Paper; p.ViewForeColor = p.HelpForeColor = p.CategoryForeColor = Kit.Ink;
            p.LineColor = Color.FromArgb(0xEE, 0xF2, 0xF7); p.CategorySplitterColor = p.LineColor; p.ViewBorderColor = p.HelpBorderColor = Kit.Line;
            p.SelectedItemWithFocusBackColor = Kit.Action; p.SelectedItemWithFocusForeColor = Color.White;
            return p;
        }
    }

    // ------------------------------------------------------------------ windows

    /// <summary>The terms of use: who is responsible for the results. Asked once per Windows user, and again when the text changes. The same text is in TERMS.md.</summary>
    internal static class Agreement
    {
        public const int Version = 1;
        public const string Text =
            "1. The toolbox is an aid for qualified structural engineers. It does not replace their knowledge or their judgement.\n" +
            "2. The engineer who uses it is responsible for the model, the input, the choice of standard and national values, the results and everything that is designed or built with them. Check every result independently before you use it.\n" +
            "3. The toolbox is provided as it is, without any warranty. It can contain mistakes, and it can be incomplete or not fit for your project.\n" +
            "4. As far as the law allows, the makers of the toolbox accept no responsibility and no liability for any damage, loss or cost that comes from using it, from its results, or from not being able to use it.\n" +
            "5. The tools can change the open model. Save a copy before you use them.\n" +
            "6. What an AI assistant does or writes with these tools falls under the same terms: the engineer checks it.\n" +
            "7. The toolbox is not a product of the makers of AxisVM, Rhino or the standards that it refers to, and they are not responsible for it either.\n" +
            "If you do not agree, do not use the toolbox.\n";
        /// <summary>One line for reports.</summary>
        public const string Short = "Made with a calculation aid that is provided without warranty. The engineer in charge has to check the input and the results and is responsible for them; the makers of the toolbox accept no liability, as far as the law allows.";

        private static bool accepted;
        private static string File { get { return System.IO.Path.Combine(Environment.GetEnvironmentVariable("NEXTRA_TOOLBOX_DATA") ?? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NextraAxisVM"), "terms-accepted.txt"); } }
        /// <summary>The question belongs to AxisVM and Rhino; test programs and pictures of the windows have nobody to answer it.</summary>
        private static bool Asks { get { try { string p = System.Diagnostics.Process.GetCurrentProcess().ProcessName; return p.StartsWith("AxisVM", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Rhino", StringComparison.OrdinalIgnoreCase); } catch { return true; } } }
        public static bool Accepted
        {
            get
            {
                if (accepted || !Asks) return true; try { int v; accepted = System.IO.File.Exists(File) && int.TryParse(System.IO.File.ReadAllText(File).Split(' ')[0], out v) && v >= Version; } catch { } return accepted;
            }
        }
        /// <summary>True when the user has accepted, now or before.</summary>
        public static bool Ask(IWin32Window owner)
        {
            if (Accepted) return true; using (AgreementForm f = new AgreementForm()) if (f.ShowDialog(owner) != DialogResult.OK) return false; accepted = true;
            try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File)); System.IO.File.WriteAllText(File, Version + " accepted " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)); } catch { }   // not saved: asked again next time
            return true;
        }
    }

    internal sealed class AgreementForm : KitForm
    {
        public AgreementForm() : base(null, "Terms of use", "Nextra Toolbox for AxisVM. Please read this before the first use.", 640, 0)
        {
            Card c = Step("You check the results and you are responsible for them", null); foreach (string line in Agreement.Text.Trim().Split('\n')) c.Put(new Words(line, Kit.Body, Kit.Ink));
            CheckBox yes = new CheckBox { Text = "I have read this and I agree. I check the results myself and take responsibility for them.", Font = Kit.Strong, AutoSize = false, Height = Kit.S(44) }; c.Put(yes);
            Ok.Text = "Accept"; Ok.Enabled = false; Ok.DialogResult = DialogResult.OK; Cancel.Text = "Do not accept"; yes.CheckedChanged += delegate { Ok.Enabled = yes.Checked; };
        }
        protected override bool NeedsAgreement { get { return false; } }
    }

    internal class KitForm : Form
    {
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly Header head; private readonly Panel body; private readonly Stack main, side; private readonly Footer foot;
        private readonly int mainWidth, sideWidth; private Control fill, beside; private bool ready;
        protected readonly KitButton Ok, Cancel;

        /// <param name="mainWidth">width of the cards at 96 dpi</param>
        /// <param name="sideWidth">width of the column at the right that keeps the drawing in view; 0 = none</param>
        public KitForm(Image icon, string title, string line, int mainWidth, int sideWidth)
        {
            this.mainWidth = Kit.S(mainWidth); this.sideWidth = Kit.S(sideWidth);
            AutoScaleMode = AutoScaleMode.None; Font = Kit.Body; BackColor = Kit.Film; ForeColor = Kit.Ink;
            Text = title; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent; DoubleBuffered = true; KeyPreview = true;

            head = new Header(icon, title, line);
            body = new Panel { BackColor = Kit.Film, AutoScroll = true };
            main = new Stack { Gap = Kit.S(12), Padding = new Padding(Kit.S(16)), BackColor = Kit.Film };
            side = new Stack { Gap = Kit.S(12), Padding = new Padding(0, Kit.S(16), Kit.S(16), Kit.S(16)), BackColor = Kit.Film };
            Ok = new KitButton("OK", Look.Primary); Cancel = new KitButton("Cancel", Look.Quiet) { DialogResult = DialogResult.Cancel };
            foot = new Footer(Ok, Cancel);
            body.Controls.Add(main);
            // tab order: the choices, the drawing column, then the buttons
            Controls.Add(body); Controls.Add(side); Controls.Add(foot); Controls.Add(head);
            side.Visible = sideWidth > 0;
            AcceptButton = Ok; CancelButton = Cancel;
        }

        protected Stack Main { get { return main; } }
        protected Stack Side { get { return side; } }
        protected Card Step(string title, string hint) { return main.Put(new Card(title, hint)); }

        /// <summary>What was selected, shown as a chip in the header.</summary>
        public string Chip { get { return head.Chip; } set { head.Chip = value; head.Invalidate(); } }
        /// <summary>The sentence next to the button: what pressing it does.</summary>
        public string Outcome { get { return foot.Say; } set { foot.Say = value ?? ""; foot.Tone = Tone.Info; if (ready) Arrange(); foot.Invalidate(); } }
        /// <summary>Uses the whole body for one control (a table) and lets the window be resized.</summary>
        protected void FillWith(Control c, Size clientSize)
        {
            fill = c; body.Controls.Remove(main); body.AutoScroll = false; c.Dock = DockStyle.Fill; body.Controls.Add(c);
            FormBorderStyle = FormBorderStyle.Sizable; MaximizeBox = true;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(Kit.S(clientSize.Width), area.Width - Kit.S(40)), Math.Min(Kit.S(clientSize.Height), area.Height - Kit.S(60)));
        }
        /// <summary>Puts a picture beside the cards that takes all the room left; the window can then be resized.</summary>
        protected void Beside(Control picture, Size clientSize)
        {
            beside = picture; Controls.Add(picture); picture.TabStop = false;
            FormBorderStyle = FormBorderStyle.Sizable; MaximizeBox = true;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(Kit.S(clientSize.Width), area.Width - Kit.S(40)), Math.Min(Kit.S(clientSize.Height), area.Height - Kit.S(60)));
            MinimumSize = new Size(mainWidth + Kit.S(320), Kit.S(420));
        }
        protected void AddFooterButton(KitButton b) { foot.Add(b); }
        /// <summary>A drawing of the window as a picture for a report, twice as sharp.</summary>
        internal static Bitmap Picture(int width, int height, Action<Graphics, RectangleF> draw) { Bitmap b = new Bitmap(2 * width, 2 * height); using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.White); g.ScaleTransform(2, 2); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; draw(g, new RectangleF(0, 0, width, height)); } return b; }

        /// <summary>Shows a message at the input it is about, opens and scrolls to it, and keeps the window open.</summary>
        protected void Fail(Control input, string message)
        {
            DialogResult = DialogResult.None;
            for (Control c = input; c != null; c = c.Parent)
            {
                More m = c.Parent as More; if (m != null && !m.Open) m.Open = true;
                Field f = c as Field; if (f != null) f.Error = message;
            }
            foot.Say = message; foot.Tone = Tone.Bad; Arrange(); foot.Invalidate();
            if (input != null) { body.ScrollControlIntoView(input); input.Focus(); TextBox t = input as TextBox; if (t != null) t.SelectAll(); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }
        protected virtual bool NeedsAgreement { get { return true; } }
        protected override void OnLoad(EventArgs e)
        {
            // without agreement no window opens
            if (NeedsAgreement && !Agreement.Ask(this)) { Opacity = 0; Enabled = false; base.OnLoad(e); BeginInvoke((Action)delegate { DialogResult = DialogResult.Cancel; Close(); }); return; }
            ready = true; Arrange(); base.OnLoad(e); CenterOnOwner();
        }

        // The window gets its size in OnLoad, after WinForms chose the place for the old size.
        private void CenterOnOwner()
        {
            if (StartPosition == FormStartPosition.Manual) return;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            Rectangle on = Owner != null && Owner.Visible ? Owner.Bounds : new Rectangle(Location, Size);
            int x = Owner != null ? on.X + (on.Width - Width) / 2 : area.X + (area.Width - Width) / 2;
            int y = Owner != null ? on.Y + (on.Height - Height) / 2 : area.Y + (area.Height - Height) / 2;
            Location = new Point(Math.Max(area.X, Math.Min(x, area.Right - Width)), Math.Max(area.Y, Math.Min(y, area.Bottom - Height)));
        }

        private bool arranging;
        /// <summary>Sizes the window to its content, at most to the screen; more than that scrolls.</summary>
        public void Arrange()
        {
            if (!ready || arranging || IsDisposed) return;
            arranging = true;
            try
            {
                int width = fill != null || beside != null ? ClientSize.Width : mainWidth + sideWidth;
                int hh = head.FitHeight(width), fh = foot.FitHeight(width);
                if (fill == null && beside == null)
                {
                    int want = Math.Max(main.FitHeight(mainWidth), sideWidth > 0 ? side.FitHeight(sideWidth) : 0);
                    Rectangle area = Screen.FromControl(this).WorkingArea;
                    int room = area.Height - Kit.S(60) - hh - fh;
                    int bar = want > room ? SystemInformation.VerticalScrollBarWidth : 0;
                    Size size = new Size(width + bar, hh + Math.Min(want, room) + fh);
                    if (ClientSize != size) ClientSize = size;
                    width += bar;
                }
                head.SetBounds(0, 0, ClientSize.Width, hh);
                foot.SetBounds(0, ClientSize.Height - fh, ClientSize.Width, fh);
                int bh = ClientSize.Height - hh - fh;
                if (beside != null)
                {
                    int bar = main.FitHeight(mainWidth) > bh ? SystemInformation.VerticalScrollBarWidth : 0;
                    body.SetBounds(0, hh, mainWidth + bar, bh);
                    beside.SetBounds(mainWidth + bar, hh, ClientSize.Width - mainWidth - bar, bh);
                }
                else body.SetBounds(0, hh, ClientSize.Width - sideWidth, bh);
                if (sideWidth > 0) side.SetBounds(ClientSize.Width - sideWidth, hh, sideWidth, bh);
                if (fill == null)
                {
                    int mh = main.FitHeight(mainWidth);
                    main.SetBounds(body.AutoScrollPosition.X, body.AutoScrollPosition.Y, mainWidth, mh);
                    PerformAll(main); PerformAll(side);
                }
            }
            finally { arranging = false; }
        }
        private static void PerformAll(Control c) { c.PerformLayout(); foreach (Control k in c.Controls) if (k is Panel) PerformAll(k); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (fill != null || beside != null) Arrange(); }

        private sealed class Header : Control
        {
            private readonly Image icon; private readonly string title, line; public string Chip = "";
            public Header(Image icon, string title, string line)
            {
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false); TabStop = false;
                this.icon = icon; this.title = title; this.line = line ?? ""; BackColor = Kit.Paper;
            }
            private int Left0 { get { return icon != null ? Kit.S(60) : Kit.S(18); } }
            private int ChipWidth { get { return string.IsNullOrEmpty(Chip) ? 0 : Kit.TextWidth(Chip, Kit.Strong) + Kit.S(24); } }
            private int Room(int width) { return width - Left0 - Kit.S(18) - (ChipWidth > 0 ? ChipWidth + Kit.S(12) : 0); }
            public int FitHeight(int width) { return Math.Max(Kit.S(60), Kit.S(12) + Kit.TextHeight(title, Kit.Text(17f, true), Room(width)) + Kit.TextHeight(line, Kit.Body, Room(width)) + Kit.S(12)); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics; g.Clear(Kit.Paper);
                if (icon != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(icon, new Rectangle(Kit.S(18), (Height - Kit.S(30)) / 2, Kit.S(30), Kit.S(30)));
                }
                int w = Room(Width), y = Kit.S(12), h = Kit.TextHeight(title, Kit.Text(17f, true), w);
                TextRenderer.DrawText(g, title, Kit.Text(17f, true), new Rectangle(Left0, y, w, h), Kit.Ink, Kit.Wrap);
                TextRenderer.DrawText(g, line, Kit.Body, new Rectangle(Left0, y + h, w, Height), Kit.Ink2, Kit.Wrap);
                if (ChipWidth > 0)
                {
                    Rectangle r = new Rectangle(Width - Kit.S(18) - ChipWidth, (Height - Kit.S(28)) / 2, ChipWidth, Kit.S(28));
                    Kit.Box(g, r, Kit.S(14), Kit.Soft, Kit.Soft, 0);
                    TextRenderer.DrawText(g, Chip, Kit.Strong, r, Kit.ActionDark, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                using (Pen p = new Pen(Kit.Line)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            }
        }

        private sealed class Footer : Control
        {
            private readonly List<KitButton> buttons = new List<KitButton>(); public string Say = ""; public Tone Tone;
            public Footer(KitButton ok, KitButton cancel)
            {
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false); BackColor = Kit.Paper;
                buttons.Add(ok); buttons.Add(cancel);
                Controls.Add(ok); Controls.Add(cancel);
            }
            public void Add(KitButton b) { buttons.Add(b); Controls.Add(b); PerformLayout(); }
            private int ButtonsWidth { get { int w = 0; foreach (KitButton b in buttons) if (Stack.Shown(b)) { b.Fit(); w += b.Width + Kit.S(8); } return w; } }
            private int Room(int width) { return width - Kit.S(18) * 2 - ButtonsWidth - Kit.S(8); }
            public int FitHeight(int width) { return Math.Max(Kit.S(56), Kit.TextHeight(Say, Kit.Body, Room(width)) + Kit.S(24)); }
            protected override void OnLayout(LayoutEventArgs e)
            {
                int x = Width - Kit.S(18);
                foreach (KitButton b in buttons) { if (!Stack.Shown(b)) continue; b.Fit(); x -= b.Width; b.SetBounds(x, (Height - Kit.S(32)) / 2, b.Width, Kit.S(32)); x -= Kit.S(8); }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Kit.Paper);
                using (Pen p = new Pen(Kit.Line)) e.Graphics.DrawLine(p, 0, 0, Width, 0);
                int w = Room(Width), h = Kit.TextHeight(Say, Kit.Body, w);
                TextRenderer.DrawText(e.Graphics, Say, Kit.Body, new Rectangle(Kit.S(18), (Height - h) / 2, w, h), Tone == Tone.Info ? Kit.Ink2 : Kit.ToneColour(Tone), Kit.Wrap);
            }
        }
    }

    /// <summary>What a run did: a headline, a few figures and the notes that need attention.</summary>
    internal sealed class ResultForm : KitForm
    {
        private const int Shown = 30;

        /// <param name="facts">pairs of value and name, for example "4", "panels created"</param>
        /// <param name="report">the full text for "Copy report"; without it, Copy gives the headline, facts and notes</param>
        /// <param name="scene">the changed part of the model; the window then opens wide, with the 3D view beside the text</param>
        public ResultForm(Image icon, string title, string headline, Tone tone, IList<KeyValuePair<string, string>> facts, IList<string> notes, Scene3 scene = null, string report = null)
            : base(icon, title, tone == Tone.Good ? "Done" : tone == Tone.Info ? "" : tone == Tone.Warn ? "Please check the notes" : "Not done", scene == null ? 560 : 400, 0)
        {
            Card card = Step(null, null);
            card.Put(new Notice(headline, tone));
            if (facts != null && facts.Count > 0)
            {
                Control[] cells = new Control[facts.Count];
                for (int i = 0; i < cells.Length; i++) cells[i] = new Fact(facts[i].Key, facts[i].Value);
                card.Put(new Columns(scene != null ? 2 : Math.Min(4, cells.Length), cells));
            }
            if (report != null && notes == null) notes = new string[0];
            if (notes != null && (notes.Count > 0 || report != null))
            {
                if (notes.Count == 0) { }
                else if (notes.Count == 1 && facts == null) card.Put(new Words(notes[0], Kit.Body, Kit.Ink2));
                else
                {
                    Card list = Step(Kit.Count(notes.Count, "note", "notes"), null);
                    for (int i = 0; i < Math.Min(notes.Count, Shown); i++) list.Put(new Notice(notes[i], NoteTone(notes[i])));
                    if (notes.Count > Shown) list.Put(Words.Note("The first " + Shown + " are shown. Copy gives all of them."));
                }
                KitButton copy = new KitButton(report == null ? "Copy" : "Copy report", Look.Quiet);
                List<string> all = new List<string> { headline };
                if (facts != null) foreach (KeyValuePair<string, string> f in facts) all.Add(f.Key + " " + f.Value);
                all.AddRange(notes);
                copy.Click += delegate { try { Clipboard.SetText(report ?? string.Join("\r\n", all.ToArray())); copy.Text = "Copied"; } catch (ExternalException) { copy.Text = "Try again"; } };
                AddFooterButton(copy);
            }
            Ok.Text = "Close"; Ok.DialogResult = DialogResult.OK; CancelButton = Ok;
            Stack.Show(Cancel, false);
            if (scene != null && !scene.Empty)
            {
                View3D view = new View3D(420);
                Beside(view, new Size(1040, 600));
                view.Show(scene, false);
            }
        }

        private static Tone NoteTone(string note)
        {
            string n = note.ToUpperInvariant();
            if (n.Contains("FAILED") || n.Contains("LOST")) return Tone.Bad;
            return n.Contains("WARNING") || n.Contains("SKIPPED") || n.Contains("NOT ") || n.Contains("COULD NOT") ? Tone.Warn : Tone.Info;
        }

        private sealed class Fact : Control, IFit
        {
            private readonly string value, name;
            public Fact(string value, string name) { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); BackColor = Kit.Paper; this.value = value; this.name = name; AccessibleName = value + " " + name; }
            public int FitHeight(int width) { return Kit.TextHeight(value, Kit.Text(22f, true), width) + Kit.TextHeight(name, Kit.Small, width); }
            protected override void OnPaint(PaintEventArgs e)
            {
                int h = Kit.TextHeight(value, Kit.Text(22f, true), Width);
                TextRenderer.DrawText(e.Graphics, value, Kit.Text(22f, true), new Rectangle(0, 0, Width, h), Kit.Ink, Kit.Wrap);
                TextRenderer.DrawText(e.Graphics, name, Kit.Small, new Rectangle(0, h, Width, Height), Kit.Faint, Kit.Wrap);
            }
        }
    }

    /// <summary>Long text to read or copy.</summary>
    internal sealed class TextForm : KitForm
    {
        public TextForm(Image icon, string title, string line, string text) : base(icon, title, line, 0, 0)
        {
            Panel p = new Panel { BackColor = Kit.Paper, Padding = new Padding(Kit.S(16), Kit.S(12), 0, 0) };
            p.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, BorderStyle = BorderStyle.None, BackColor = Kit.Paper, ForeColor = Kit.Ink, Font = new Font("Consolas", Kit.S(12), GraphicsUnit.Pixel), Text = text });
            FillWith(p, new Size(820, 560));
            KitButton copy = new KitButton("Copy", Look.Quiet);
            copy.Click += delegate { try { Clipboard.SetText(text); copy.Text = "Copied"; } catch (ExternalException) { copy.Text = "Try again"; } };
            AddFooterButton(copy);
            Ok.Text = "Close"; CancelButton = Ok; Ok.Click += delegate { Close(); };
            Stack.Show(Cancel, false);
        }
    }

    internal sealed class SureForm : KitForm
    {
        public SureForm(Image icon, string title, string question, string text, string yes) : base(icon, title, "", 460, 0)
        {
            Card c = Step(question, null);
            c.Put(new Words(text, Kit.Body, Kit.Ink));
            Ok.Text = yes; Ok.DialogResult = DialogResult.Yes;
            AcceptButton = Cancel;
            Shown += delegate { Cancel.Focus(); };
        }
    }

    /// <summary>One question with one field; null when cancelled.</summary>
    internal sealed class AskForm : KitForm
    {
        private readonly TextBox input;
        private AskForm(string title, string label, string current) : base(null, title, "", 380, 0)
        {
            input = new TextBox { Text = current };
            Step(null, null).Put(new Field(label, input, "", "", 150, 0));
            Ok.Text = "Set"; Ok.DialogResult = DialogResult.OK;
            Shown += delegate { input.Focus(); input.SelectAll(); };
        }
        public static string Show(IWin32Window owner, string title, string label, string current)
        {
            using (AskForm f = new AskForm(title, label, current)) return f.ShowDialog(owner) == DialogResult.OK ? f.input.Text : null;
        }
    }
}
