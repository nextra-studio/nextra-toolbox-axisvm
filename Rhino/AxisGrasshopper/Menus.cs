using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using AxisBridge.Library;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AxisGrasshopper
{
    /// <summary>One line of a drop-down: where it stands ("I shapes", "HEA"), what is read, and what the input gets.</summary>
    public sealed class Option
    {
        public string[] Group; public string Text, Value;
        /// <summary>"Steel|S 355", or "Steel|S 355\tvalue" when the input gets something else than what is read.</summary>
        public static Option Of(string s)
        {
            string[] v = s.Split('\t'), g = v[0].Split('|'); return new Option { Group = g.Take(g.Length - 1).ToArray(), Text = g[g.Length - 1], Value = v.Length > 1 ? v[1] : g[g.Length - 1] };
        }
    }

    /// <summary>A drop-down on the component itself. It fills an input that has no wire; a wire always wins.</summary>
    public sealed class Pick
    {
        public string Label, Ask, Before = "", None = "-"; public int Input = -1;
        /// <summary>Inside: beside its input under the bar "Options", not in the open.</summary>
        public bool Hidden, Optional, Inside;
        public Func<IEnumerable<string>> From; public Func<string> Now; public Action<string> Set; public Action Click;
        public List<Option> Options { get { return From == null ? new List<Option>() : From().Select(Option.Of).ToList(); } }
    }

    /// <summary>What there is to choose from. The names are those of AxisVM; with the lists exported from AxisVM (N. Rhino Import, To Rhino) it is AxisVM's own catalogue.</summary>
    public static class Lists
    {
        private static AxCatalog catalog; private static DateTime read; private static bool looked;
        private static AxCatalog Catalog
        {
            get
            {
                if (!looked) Refresh(); return catalog;
            }
        }
        /// <summary>The catalogue is read once and kept; opening a menu reads it again only when AxisVM has written a new one.</summary>
        public static void Refresh()
        {
            string f = Path.Combine(AxCatalog.DefaultFolder(), AxCatalog.SectionsFile); DateTime t = File.Exists(f) ? File.GetLastWriteTimeUtc(f) : DateTime.MinValue; if (looked && t == read) return;
            looked = true; read = t; materials = sections = null; knownM = knownS = null; Reads++; try { catalog = AxCatalog.FindDefault(); } catch (IOException) { catalog = null; }
        }
        /// <summary>How often the file was read, for the checks.</summary>
        public static int Reads; private static List<string> materials, sections; private static HashSet<string> knownM, knownS;
        private static readonly string[] Steel = { "S 235", "S 275", "S 355", "S 420", "S 460" }, Concrete = { "C20/25", "C25/30", "C30/37", "C35/45", "C40/50", "C45/55", "C50/60" }, Softwood = { "C18", "C24", "C30" }, Glulam = { "GL 24h", "GL 28h", "GL 32h" };
        private static readonly int[] H = { 100, 120, 140, 160, 180, 200, 220, 240, 260, 280, 300, 320, 340, 360, 400, 450, 500, 550, 600 }, I = { 80, 100, 120, 140, 160, 180, 200, 220, 240, 270, 300, 330, 360, 400, 450, 500, 550, 600 }, U = { 80, 100, 120, 140, 160, 180, 200, 220, 240, 270, 300, 330, 360, 400 };
        private static IEnumerable<string> In(string group, IEnumerable<string> names) { return names.Select(n => group + "|" + n); }

        public static IEnumerable<string> Materials() { AxCatalog c = Catalog; return materials ?? (materials = MakeMaterials().ToList()); }
        public static IEnumerable<string> Sections() { AxCatalog c = Catalog; return sections ?? (sections = MakeSections().ToList()); }
        private static IEnumerable<string> MakeMaterials()
        {
            AxCatalog c = Catalog; string code = c == null ? null : c.Materials.Select(m => m.Code).FirstOrDefault(x => x == "Eurocode") ?? c.Materials.Select(m => m.Code).FirstOrDefault();
            if (code != null) return c.Materials.Where(m => m.Code == code).Select(m => (m.Kind.Length > 0 ? m.Kind : m.Type) + "|" + m.Name.Trim());
            return In("Steel", Steel).Concat(In("Concrete", Concrete)).Concat(In("Softwood", Softwood)).Concat(In("Glulam", Glulam));
        }
        private static IEnumerable<string> MakeSections()
        {
            IEnumerable<string> all = In("IPE", I.Select(x => "IPE " + x)).Concat(In("HEA", H.Select(x => "HEA " + x))).Concat(In("HEB", H.Select(x => "HEB " + x))).Concat(In("HEM", H.Select(x => "HEM " + x))).Concat(In("UPE", U.Select(x => "UPE " + x)))
                .Concat(In("Rectangle b x h [mm]", new[] { "200x200", "300x300", "400x400", "200x400", "250x500", "300x500", "300x600", "400x800", "80x240", "100x300", "120x360", "160x480" }));
            AxCatalog c = Catalog; if (c == null) return all;
            return all.Concat(c.Sections.Where(s => s.Region == "EU" && s.Table.Contains("(EN ") && !s.Table.Contains("Iyz=0")).Select(s => "All of AxisVM (EN)|" + s.Shape + "|" + s.Table.Replace("|", "/") + "|" + s.Name.Trim()));
        }
        /// <summary>true when there is a list of AxisVM and the name is not in it.</summary>
        public static bool Unknown(string name, bool material)
        {
            AxCatalog c = Catalog; double b, h; if (c == null || name.Length == 0 || (!material && AxLibrary.TryParseRect(name, out b, out h))) return false; string n = Tight(name);
            if (knownM == null) { knownM = new HashSet<string>(c.Materials.Select(m => Tight(m.Name))); knownS = new HashSet<string>(c.Sections.Select(s => Tight(s.Name))); }
            return !(material ? knownM : knownS).Contains(n);
        }
        private static string Tight(string s) { return new string(s.Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToUpperInvariant(); }

        private const string R = "1E10";
        public static readonly string[] Supports = { "Fixed\tfixed", "Pinned\tpinned", "Roller, only Z held\troller-z", "Slides along X\t0," + R + "," + R + ",0,0,0", "Slides along Y\t" + R + ",0," + R + ",0,0,0" };
        private static readonly string Pin = R + "," + R + "," + R + "," + R + ",0,0", Rigid = string.Join(",", Enumerable.Repeat(R, 6));
        public static readonly string[] Ends = { "Rigid\tfix", "Pinned at both ends\tpin", "Pinned at the start\tstart=" + Pin + "; end=" + Rigid, "Pinned at the end\tstart=" + Rigid + "; end=" + Pin, "Nearly pinned (1 kNm/rad)\tsemi-pin" };
        public static readonly string[] End = { "Rigid\tfix", "Pinned\tpin", "Nearly pinned (1 kNm/rad)\tsemi-pin" };
        public static readonly string[] Stiffness = { "Fixed\tfix", "Free\tfree" };
        public static readonly string[] Spans = { "The shorter way\tauto", "The longer way\tautolong", "Along X\tx", "Along Y\ty", "Along Z (walls)\tz" };
        public static readonly string[] Cases = { "Dead", "Live", "Snow", "Wind" };
    }

    /// <summary>
    /// The look of Nextra.fem: a narrow component, the inputs of every day beside the name, the others behind the bar "Options", and white drop-downs.
    /// Only the layout is ours; Grasshopper draws the component itself, with its grips, names, colours and selection.
    /// </summary>
    public sealed class AxAttributes : GH_ComponentAttributes
    {
        private const float Row = 20, Bar = 13, Box = 17, NameWide = 24, Least = 92, Most = 170; private const string BarText = "Options";
        private sealed class Spot { public Pick Pick; public RectangleF At; }
        private readonly List<Spot> spots = new List<Spot>(); private RectangleF bar;
        private static readonly System.Reflection.FieldInfo Tags = typeof(GH_LinkedParamAttributes).GetField("m_renderTags", BindingFlags.Instance | BindingFlags.NonPublic);
        private AxComponent Own { get { return (AxComponent)Owner; } }
        public AxAttributes(AxComponent c) : base(c) { }
        /// <summary>Where the drop-down of this label is, for the checks and the films. Empty when it is not shown.</summary>
        public RectangleF Where(string label) { return spots.Where(r => r.Pick.Label == label).Select(r => r.At).FirstOrDefault(); }
        /// <summary>The bar "Options"; empty when the component has none.</summary>
        public RectangleF OptionsBar { get { return bar; } }

        private static float scale; private static Font list, head;
        private static void Fonts() { if (list != null) return; scale = (float)GH_FontServer.StandardAdjusted.Height / GH_FontServer.Standard.Height; list = new Font("Arial", Math.Max(1, (float)Math.Round(8.5f * scale, 1)), FontStyle.Italic); head = new Font("Arial", Math.Max(1, (float)Math.Round(7 * scale, 1)), FontStyle.Bold); }
        private static float Width(string s, Font f) { return TextRenderer.MeasureText(s, f).Width; }
        private float NameWidth(IGH_Param p) { return GH_FontServer.StringWidth(p.NickName, GH_FontServer.StandardAdjusted) + 6 + 20 * p.StateTags.Count; }
        private static string Read(string now, Pick p) { return now.Length > 0 ? p.Before + now : "choose " + p.Label.ToLowerInvariant(); }

        protected override void Layout()
        {
            Fonts(); Pivot = GH_Convert.ToPoint(Pivot); spots.Clear(); bar = RectangleF.Empty;
            List<IGH_Param> all = Owner.Params.Input, outs = Owner.Params.Output, front = all.Where((p, i) => !Own.Folded(i)).ToList(), extra = all.Where((p, i) => Own.Folded(i)).ToList();
            List<Pick> picks = Own.Rows().ToList(), below = picks.Where(p => !p.Inside && !Own.Wired(p)).ToList(), inside = Own.Open ? picks.Where(p => p.Inside && !Own.Wired(p)).ToList() : new List<Pick>();

            float left = front.Count == 0 ? 6 : front.Max(p => NameWidth(p)) + 8, right = outs.Count == 0 ? 6 : outs.Max(p => NameWidth(p)) + 8, wide = Math.Max(Least, left + NameWide + right);
            foreach (Pick p in below) wide = Math.Max(wide, Math.Min(Most, Width(p.Click != null ? p.Label : Read(Own.Shown(p), p), list) + 26));
            float names = extra.Count == 0 ? 0 : extra.Max(p => NameWidth(p)) + 8; if (Own.Open && extra.Count > 0) wide = Math.Max(wide, names + (inside.Count == 0 ? 0 : Math.Min(90, inside.Max(p => Width(Own.Shown(p), list) + 24)) + 6));
            wide = (float)Math.Ceiling(wide); float rest = wide - left - NameWide - right; left += rest / 2; right += rest - rest / 2;

            // the name stands in its narrow box and must fit: this decides the least height
            float tall = Math.Max(Math.Max(front.Count, outs.Count) * Row, IsIconMode(Owner.IconDisplayMode) ? 28 : Math.Min(130, GH_FontServer.StringWidth(Owner.NickName, GH_FontServer.LargeAdjusted) + 14));
            float x = Pivot.X - (float)Math.Floor(left + NameWide / 2), y = Pivot.Y - (float)Math.Floor(tall / 2) - 2, top = y;
            m_innerBounds = GH_Convert.ToRectangle(new RectangleF(x + left, y + 2, NameWide, tall));
            Column(front, x + 2, left - 4, y + 2, tall); Column(outs, x + left + NameWide + 2, right - 4, y + 2, tall); y += tall + 4;

            foreach (Pick p in below) { spots.Add(new Spot { Pick = p, At = new RectangleF(x + 4, y, wide - 8, Box) }); y += Box + 3; }
            if (extra.Count > 0)
            {
                bar = new RectangleF(x + 1, y, wide - 2, Bar);
                if (!Own.Open) foreach (IGH_Param p in extra) Put(p, new RectangleF(x, y + Bar / 2, 0, 0)); y += Bar + 1;
                if (Own.Open) foreach (IGH_Param p in extra)
                {
                    Put(p, new RectangleF(x + 2, y, NameWidth(p) + 4, Row)); Pick at = inside.FirstOrDefault(k => k.Input == all.IndexOf(p));
                    if (at != null) spots.Add(new Spot { Pick = at, At = new RectangleF(x + names, y + 1.5f, wide - names - 4, Box) }); y += Row;
                }
            }
            Bounds = GH_Convert.ToRectangle(new RectangleF(x, top, wide, y - top + 1));
        }
        private void Column(List<IGH_Param> of, float x, float wide, float y, float tall) { for (int i = 0; i < of.Count; i++) Put(of[i], new RectangleF(x, y + tall * i / of.Count, wide, tall / of.Count)); }
        private void Put(IGH_Param p, RectangleF at)
        {
            if (p.Attributes == null) p.Attributes = new GH_LinkedParamAttributes(p, this);
            GH_StateTagList tags = at.Width < 1 ? null : p.StateTags; if (tags != null && tags.Count == 0) tags = null;
            if (tags != null)
            {
                Rectangle r = GH_Convert.ToRectangle(at); bool input = p.Kind == GH_ParamKind.input; tags.Layout(r, input ? GH_StateTagLayoutDirection.Left : GH_StateTagLayoutDirection.Right);
                Rectangle t = tags.BoundingBox; if (!t.IsEmpty) { float over = input ? r.Left - t.Left : t.Right - r.Right; if (over > 0) { over += 2; at = input ? new RectangleF(at.X + over, at.Y, at.Width - over, at.Height) : new RectangleF(at.X, at.Y, at.Width - over, at.Height); tags = p.StateTags; tags.Layout(GH_Convert.ToRectangle(at), input ? GH_StateTagLayoutDirection.Left : GH_StateTagLayoutDirection.Right); } }
            }
            p.Attributes.Pivot = new PointF(at.X + at.Width / 2, at.Y + at.Height / 2); p.Attributes.Bounds = at; if (Tags != null && p.Attributes is GH_LinkedParamAttributes) Tags.SetValue(p.Attributes, tags);
        }

        protected override void Render(GH_Canvas canvas, Graphics g, GH_CanvasChannel channel)
        {
            base.Render(canvas, g, channel); if (channel != GH_CanvasChannel.Objects) return; int a = GH_Canvas.ZoomFadeLow;
            if (!bar.IsEmpty)
            {
                Rectangle r = GH_Convert.ToRectangle(bar); r.Inflate(-1, -1); using (GH_Capsule c = GH_Capsule.CreateCapsule(r, GH_Palette.Black, 2, 5)) c.Render(g, false, Owner.Locked, false);
                if (a >= 5) using (SolidBrush white = new SolidBrush(Color.FromArgb(a, Color.White))) using (StringFormat mid = Middle()) { canvas.SetSmartTextRenderingHint(); g.DrawString(BarText, head, white, new RectangleF(bar.X, bar.Y + .5f, bar.Width, bar.Height), mid); }
            }
            if (a < 5 || spots.Count == 0) return; canvas.SetSmartTextRenderingHint();
            using (SolidBrush paper = new SolidBrush(Color.FromArgb(a, Color.White)), ink = new SolidBrush(Color.FromArgb(a, Color.Black)), grey = new SolidBrush(Color.FromArgb(a, 110, 110, 110))) using (Pen edge = new Pen(Color.FromArgb(a, 60, 60, 60), 1)) using (StringFormat mid = Middle())
                foreach (Spot s in spots)
                {
                    Rectangle b = GH_Convert.ToRectangle(s.At); g.FillRectangle(paper, b); g.DrawRectangle(edge, b); string now = s.Pick.Click != null ? s.Pick.Label : Own.Shown(s.Pick);
                    if (s.Pick.Click != null) { g.DrawString(now, list, ink, b, mid); continue; }
                    g.DrawString(s.Pick.Inside ? (now.Length > 0 ? now : s.Pick.None) : Read(now, s.Pick), list, now.Length > 0 ? ink : grey, new RectangleF(b.X + 1, b.Y + 1, b.Width - 13, b.Height), mid);
                    Rectangle k = new Rectangle(b.Right - 12, b.Y, 12, b.Height); g.DrawRectangle(edge, k); float cx = k.X + k.Width / 2f, cy = k.Y + k.Height / 2f; g.FillPolygon(grey, new[] { new PointF(cx - 3, cy - 1.5f), new PointF(cx + 3, cy - 1.5f), new PointF(cx, cy + 2.5f) });
                }
        }
        private static StringFormat Middle() { return new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter }; }

        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == MouseButtons.Left && bar.Contains(e.CanvasLocation)) { Own.RecordUndoEvent("Options"); Own.Open = !Own.Open; ExpireLayout(); sender.Refresh(); return GH_ObjectResponse.Handled; }
            Spot s = e.Button == MouseButtons.Left && GH_Canvas.ZoomFadeLow > 5 ? spots.FirstOrDefault(x => x.At.Contains(e.CanvasLocation)) : null; if (s == null) return base.RespondToMouseDown(sender, e);
            if (s.Pick.Click != null) { s.Pick.Click(); return GH_ObjectResponse.Handled; }
            OpenList(sender, s.Pick.Label); return GH_ObjectResponse.Handled;
        }
        /// <summary>Opens the list under its box, as wide as the box, at the zoom of the canvas.</summary>
        public ToolStripDropDownMenu OpenList(GH_Canvas sender, string label)
        {
            Spot s = spots.First(x => x.Pick.Label == label);
            float zoom = sender.Viewport.Zoom; PointF at = sender.Viewport.ProjectPoint(new PointF(s.At.X, s.At.Bottom)); ToolStripDropDownMenu m = Own.Menu(s.Pick); ListLook.On(m, (int)(s.At.Width * zoom), Math.Max(.9f, Math.Min(1.6f, zoom)));
            m.Show(sender, GH_Convert.ToPoint(at)); return m;
        }
    }

    /// <summary>The open list as in Nextra.fem: white with a thin dark edge, the choice of now light blue, the one under the mouse blue.</summary>
    internal sealed class ListLook : ToolStripRenderer
    {
        private static readonly ListLook One = new ListLook();
        public static void On(ToolStripDropDownMenu m, int wide, float zoom) { m.MinimumSize = new Size(wide, 0); Font f = new Font("Arial", 9 * zoom, FontStyle.Regular); m.Disposed += (s, e) => f.Dispose(); m.Closed += (s, e) => m.BeginInvoke(new Action(m.Dispose)); On(m, f); }
        internal static void On(ToolStripDropDown m, Font f) { m.Renderer = One; m.BackColor = Color.White; m.Font = f; m.Padding = new Padding(1); ToolStripDropDownMenu d = m as ToolStripDropDownMenu; if (d != null) { d.ShowCheckMargin = d.ShowImageMargin = false; } }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Color.White); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using (Pen p = new Pen(Color.FromArgb(60, 60, 60))) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripMenuItem i = e.Item as ToolStripMenuItem; Color c = e.Item.Selected ? Color.FromArgb(0, 90, 200) : i != null && i.Checked ? Color.LightBlue : Color.White; using (SolidBrush b = new SolidBrush(c)) e.Graphics.FillRectangle(b, new Rectangle(1, 0, e.Item.Width - 2, e.Item.Height));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Selected ? Color.White : Equals(e.Item.Tag, "own") ? Color.FromArgb(90, 90, 90) : Color.Black; base.OnRenderItemText(e); }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = e.Item.Selected ? Color.White : Color.FromArgb(90, 90, 90); base.OnRenderArrow(e); }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using (Pen p = new Pen(Color.FromArgb(200, 200, 200))) e.Graphics.DrawLine(p, 4, e.Item.Height / 2, e.Item.Width - 4, e.Item.Height / 2); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
    }

    public abstract partial class AxComponent
    {
        private bool compact;
        /// <summary>The inputs that few people need: they stand under the bar "Options", which is closed at first. A wire to one of them ends at the bar.</summary>
        protected virtual int[] Extra => new int[0];
        public bool Folded(int input) { return Array.IndexOf(Extra, input) >= 0; }
        /// <summary>Whether the bar "Options" is open; saved with the file.</summary>
        public bool Open;
        public override void CreateAttributes() { m_attributes = new AxAttributes(this); }
        public override bool Write(GH_IO.Serialization.GH_IWriter w) { if (compact) w.SetBoolean("Compact", true); w.SetBoolean("Open", Open); return base.Write(w); }
        public override bool Read(GH_IO.Serialization.GH_IReader r) { compact = false; r.TryGetBoolean("Compact", ref compact); r.TryGetBoolean("Open", ref Open); return base.Read(r); }

        /// <summary>The drop-downs of the component. By default one for each input in <see cref="Choices"/>.</summary>
        protected virtual IEnumerable<Pick> Picks { get { return Choices.Select(c => On(c.Key, Params.Input[c.Key].Name, () => c.Value)); } }
        protected Pick On(int input, string label, Func<IEnumerable<string>> from, bool hidden = false, bool inside = false, string before = "", string none = "-") { return new Pick { Input = input, Label = label, From = from, Hidden = hidden, Inside = inside, Before = before, None = none, Optional = Params.Input[input].Optional }; }
        public IEnumerable<Pick> Rows() { return compact ? new Pick[0] : Picks.Where(p => !p.Hidden); }
        public bool Wired(Pick p) { return p.Input >= 0 && Params.Input[p.Input].SourceCount > 0; }

        /// <summary>What stands in an input itself, without a wire.</summary>
        public string Own(int input)
        {
            GH_PersistentParam<GH_String> s = Params.Input[input] as GH_PersistentParam<GH_String>; if (s != null) { GH_String v = s.PersistentData.IsEmpty ? null : s.PersistentData.AllData(true).FirstOrDefault() as GH_String; return v == null || v.Value == null ? "" : v.Value; }
            GH_PersistentParam<IGH_Goo> g = Params.Input[input] as GH_PersistentParam<IGH_Goo>; IGH_Goo o = g == null || g.PersistentData.IsEmpty ? null : g.PersistentData.AllData(true).FirstOrDefault(); return o == null ? "" : o.ToString();
        }
        /// <summary>What reaches an input, from a wire or from the component itself.</summary>
        protected string Reaches(int input) { IGH_Goo o = Params.Input[input].SourceCount == 0 ? null : Params.Input[input].VolatileData.AllData(true).FirstOrDefault(); return Params.Input[input].SourceCount == 0 ? Own(input) : o == null ? "" : o.ToString(); }
        protected void Fill(int input, string value)
        {
            GH_PersistentParam<GH_String> s = Params.Input[input] as GH_PersistentParam<GH_String>; GH_PersistentParam<IGH_Goo> g = Params.Input[input] as GH_PersistentParam<IGH_Goo>;
            if (s != null) { s.PersistentData.Clear(); if (value.Length > 0) s.PersistentData.Append(new GH_String(value)); } else if (g != null) { g.PersistentData.Clear(); if (value.Length > 0) g.PersistentData.Append(new GH_String(value)); }
            Params.Input[input].ExpireSolution(false);
        }
        public string Shown(Pick p) { string v = p.Now != null ? p.Now() : Own(p.Input); if (p.From == Lists.Materials || p.From == Lists.Sections) return v; Option o = p.Options.FirstOrDefault(x => string.Equals(x.Value, v, StringComparison.OrdinalIgnoreCase)); return o == null ? v : o.Text; }
        public void Choose(Pick p, string value)
        {
            RecordUndoEvent("Choose " + p.Label); if (p.Set != null) p.Set(value); else Fill(p.Input, value); if (Attributes != null) Attributes.ExpireLayout(); ExpireSolution(true);
        }
        /// <summary>For the checks and for scripts: chooses by the label of the drop-down and the text in it, or gives an own value.</summary>
        public bool Choose(string label, string text) { Pick p = Picks.FirstOrDefault(x => x.Label == label); Option o = p == null ? null : p.Options.FirstOrDefault(x => x.Text == text); if (p == null || (o == null && p.Input < 0)) return false; Choose(p, o == null ? text : o.Value); return true; }

        public ToolStripDropDownMenu Menu(Pick p)
        {
            Lists.Refresh();
            ToolStripDropDownMenu m = new ToolStripDropDownMenu { ShowCheckMargin = false, ShowImageMargin = false }; string now = p.Now != null ? p.Now() : Own(p.Input); Branch(m.Items, p, p.Options, 0, now);
            if (p.Optional && now.Length > 0) { m.Items.Add(new ToolStripSeparator()); m.Items.Add(new ToolStripMenuItem("Leave empty", null, (s, e) => Choose(p, "")) { Tag = "own" }); }
            if (p.Input >= 0)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(new ToolStripMenuItem("Type a value...", null, (s, e) => { string t; if (Rhino.UI.Dialogs.ShowEditBox(Name, p.Ask ?? Params.Input[p.Input].Description, now, false, out t) && t != null) Choose(p, t.Trim()); }) { Tag = "own" });
                m.Items.Add(new ToolStripMenuItem("Put this list on the canvas", null, (s, e) => PutLists(new[] { p })) { Tag = "own" });
            }
            return m;
        }
        private void Branch(ToolStripItemCollection to, Pick p, IEnumerable<Option> options, int depth, string now)
        {
            foreach (Option o in options.Where(o => o.Group.Length == depth)) { string v = o.Value; to.Add(new ToolStripMenuItem(o.Text, null, (s, e) => Choose(p, v)) { Checked = string.Equals(v, now, StringComparison.OrdinalIgnoreCase) }); }
            foreach (IGrouping<string, Option> g in options.Where(o => o.Group.Length > depth).GroupBy(o => o.Group[depth]))
            {   // filled when it opens: AxisVM's catalogue is long
                List<Option> inside = g.ToList(); ToolStripMenuItem sub = new ToolStripMenuItem(g.Key); ToolStripMenuItem wait = new ToolStripMenuItem("..."); sub.DropDownItems.Add(wait);
                sub.DropDownOpening += (s, e) => { ListLook.On(sub.DropDown, sub.Font); if (!sub.DropDownItems.Contains(wait)) return; sub.DropDownItems.Clear(); Branch(sub.DropDownItems, p, inside, depth + 1, now); }; to.Add(sub);
            }
        }

        /// <summary>A Grasshopper value list with the same choices, wired to the input. Long lists: only the group of what is chosen now.</summary>
        private bool AddList(Pick p)
        {
            GH_Document d = OnPingDocument(); if (d == null || p.Input < 0 || Params.Input[p.Input].SourceCount > 0) return false; List<Option> all = p.Options; string now = Own(p.Input);
            if (all.Count > 100) { Option at = all.FirstOrDefault(o => string.Equals(o.Value, now, StringComparison.OrdinalIgnoreCase)) ?? all[0]; all = all.Where(o => o.Group.SequenceEqual(at.Group)).ToList(); }
            // a value list always has something chosen: what is there now comes first when it is not one of the choices, also when it is nothing
            if (all.Count > 0 && !all.Any(o => string.Equals(o.Value, now, StringComparison.OrdinalIgnoreCase))) all.Insert(0, new Option { Group = new string[0], Text = now.Length > 0 ? now : "(empty)", Value = now });
            if (all.Count == 0) return false;
            GH_ValueListOf(p, all, now, d); return true;
        }
        private void GH_ValueListOf(Pick p, List<Option> all, string now, GH_Document d)
        {
            IGH_Param to = Params.Input[p.Input]; Grasshopper.Kernel.Special.GH_ValueList l = new Grasshopper.Kernel.Special.GH_ValueList(); l.CreateAttributes(); l.ListItems.Clear();
            foreach (Option o in all) l.ListItems.Add(new Grasshopper.Kernel.Special.GH_ValueListItem(o.Text, "\"" + o.Value.Replace("\"", "\"\"") + "\""));
            l.NickName = p.Label; l.ListMode = Grasshopper.Kernel.Special.GH_ValueListMode.DropDown; int i = all.FindIndex(o => string.Equals(o.Value, now, StringComparison.OrdinalIgnoreCase)); if (i >= 0) l.SelectItem(i);
            l.Attributes.Pivot = new PointF(Attributes.Bounds.Left - 260, to.Attributes.Pivot.Y - 11); d.AddObject(l, false); made.Add(new Grasshopper.Kernel.Undo.Actions.GH_WireAction(to)); made.Add(new Grasshopper.Kernel.Undo.Actions.GH_AddObjectAction(l)); to.AddSource(l);
        }
        public int AddLists() { return PutLists(Picks.Where(p => p.Input >= 0).ToList()); }
        private readonly List<Grasshopper.Kernel.Undo.IGH_UndoAction> made = new List<Grasshopper.Kernel.Undo.IGH_UndoAction>();
        private int PutLists(IEnumerable<Pick> of)
        {   // one step for Ctrl+Z, however many lists
            made.Clear(); int n = of.Count(AddList); if (n == 0) return 0; Grasshopper.Kernel.Undo.GH_UndoRecord r = new Grasshopper.Kernel.Undo.GH_UndoRecord("Value lists"); for (int i = made.Count - 1; i >= 0; i--) r.AddAction(made[i]); made.Clear();
            OnPingDocument().UndoUtil.RecordEvent(r); ExpireSolution(true); return n;
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu); if (!Picks.Any()) return;
            Menu_AppendItem(menu, "Show the drop-downs", (s, e) => { RecordUndoEvent("Drop-downs"); compact = !compact; Attributes.ExpireLayout(); Grasshopper.Instances.RedrawCanvas(); }, true, !compact);
            if (Picks.Any(p => p.Input >= 0)) Menu_AppendItem(menu, "Put value lists on the empty inputs", (s, e) => AddLists());
        }

        /// <summary>A vector, or just a number: so much downwards.</summary>
        protected bool Force(IGH_DataAccess da, int input, out Vector3d v)
        {
            v = Vector3d.Zero; IGH_Goo g = null; if (!da.GetData(input, ref g) || g == null) return false; double d; GH_String s = g as GH_String;
            if (g is GH_Number || g is GH_Integer || s != null && double.TryParse(s.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) { if (!GH_Convert.ToDouble(g, out d, GH_Conversion.Both)) return false; v = new Vector3d(0, 0, -Math.Abs(d)); return true; }
            if (GH_Convert.ToVector3d(g, ref v, GH_Conversion.Both)) return true;
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, Params.Input[input].Name + ": give a number (downwards) or a vector x,y,z."); return false;
        }

        protected IEnumerable<string> CasesInUse()
        {
            GH_Document d = OnPingDocument(); IEnumerable<string> used = d == null ? new string[0] : d.Objects.OfType<AxComponent>().Where(c => c is PointLoadComponent || c is DistributedLoadComponent || c is LoadCaseComponent).Select(c => c.Reaches(0)).Where(s => s.Length > 0);
            return Lists.Cases.Concat(used).Distinct(StringComparer.OrdinalIgnoreCase).Select(s => s.Replace('|', '/').Replace('\t', ' ') + "\t" + s);
        }
    }

    // ---- choices to wire to many components at once ------------------------------------------------------------------------

    public class MaterialComponent : AxComponent
    {
        public MaterialComponent() : base("Material", "Material", "Choose a material once and wire it to many members and surfaces.", "2 Attributes") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c30");
        protected override IEnumerable<Pick> Picks => new[] { On(0, "Material", Lists.Materials) };
        protected override void RegisterInputParams(GH_InputParamManager p) { p.AddTextParameter("Name", "Name", "Name in AxisVM, for example S 355, C30/37 or GL 24h. Or choose it on the component.", GH_ParamAccess.item, "S 355"); }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("Material", "Mat", "For Member and Surface.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da) { string n = Text(da, 0); if (Lists.Unknown(n, true)) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, n + " is not in the list exported from AxisVM. Check the name."); da.SetData(0, n); }
    }

    public class ProfileComponent : AxComponent
    {
        public ProfileComponent() : base("Profile", "Profile", "Choose a profile of the AxisVM catalogue once and wire it to many members. For your own dimensions use Section.", "2 Attributes") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c31");
        protected override IEnumerable<Pick> Picks => new[] { On(0, "Profile", Lists.Sections) };
        protected override void RegisterInputParams(GH_InputParamManager p) { p.AddTextParameter("Name", "Name", "Name in AxisVM (IPE 300), or a rectangle in mm (300x500). Or choose it on the component.", GH_ParamAccess.item, "IPE 300"); }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddGenericParameter("Section", "Sec", "For Member.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da) { string n = Text(da, 0); if (n.Length == 0) return; if (Lists.Unknown(n, false)) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, n + " is not in the list exported from AxisVM. Check the name."); da.SetData(0, new AxSectionGoo(AxSectionGoo.Parse(n))); }
    }

    public class LoadCaseComponent : AxComponent
    {
        public LoadCaseComponent() : base("Load Case", "Case", "The name of a load case, to wire to many loads at once.", "3 Loads") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c32");
        protected override IEnumerable<Pick> Picks => new[] { On(0, "Load case", CasesInUse) };
        protected override void RegisterInputParams(GH_InputParamManager p) { p.AddTextParameter("Name", "Name", "Any name. AxisVM makes the case when it does not exist.", GH_ParamAccess.item, "Live"); }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("Case", "Case", "For Point Load, Distributed Load and Combination.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da) { string n = Text(da, 0); if (n.Length > 0) da.SetData(0, n); }
    }

    public class SpringComponent : AxComponent
    {
        private static readonly string[] Names = { "X", "Y", "Z", "XX", "YY", "ZZ" };
        public SpringComponent() : base("Spring Stiffness", "Spring", "The stiffness of a member of the type Spring, in each direction.", "2 Attributes") { Open = true; }
        protected override int[] Extra => new[] { 0, 1, 2, 3, 4, 5 };
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c33");
        protected override IEnumerable<Pick> Picks => Names.Select((n, i) => On(i, n + (i < 3 ? " [kN/m]" : " [kNm/rad]"), () => new[] { "Rigid\tfix", "None\tfree", "100", "1000", "10000", "100000" }, false, true));
        protected override void RegisterInputParams(GH_InputParamManager p) { for (int i = 0; i < 6; i++) p.AddTextParameter(Names[i], Names[i], (i < 3 ? "Along " + Names[i] + " in kN/m" : "About " + Names[i].Substring(1) + " in kNm/rad") + ": a number, fix or free.", GH_ParamAccess.item, i < 3 ? "1000" : "free"); }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("Stiffness", "K", "For the input More of a Member of the type Spring.", GH_ParamAccess.item); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            string[] v = Enumerable.Range(0, 6).Select(i => SupportComponent.Stiffness(Text(da, i))).ToArray(); int bad = Array.IndexOf(v, null); if (bad >= 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, Names[bad] + " must be a number of 0 or more, fix or free."); return; }
            da.SetData(0, AxisBridge.Attributes.AxKeys.Stiffness + "=" + string.Join(",", v));
        }
    }

    public class ExampleComponent : AxComponent
    {
        public ExampleComponent() : base("Start Here", "Example", "Puts a complete example on the canvas: a floor on four columns, from the geometry to the results of AxisVM.", "0 Start") { }
        public override Guid ComponentGuid => new Guid("5c0c4a57-6a4e-4d0f-9b5b-2f7e6d1a9c34");
        protected override IEnumerable<Pick> Picks => new[] { new Pick { Label = "Place the example", Click = () => Place() } };
        protected override void RegisterInputParams(GH_InputParamManager p) { }
        protected override void RegisterOutputParams(GH_OutputParamManager p) { p.AddTextParameter("Help", "Help", "What to do next.", GH_ParamAccess.list); }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            da.SetDataList(0, new[] { "1. Member for lines, Surface for slabs and load panels, Node for supports. Choose on the component, or wire a value.", "2. Point Load and Distributed Load go into the input L. A number is a load downwards.", "3. All elements go into Model. Read its report.", "4. Send writes a file. In AxisVM open N. Rhino Import and load it.", "5. After the analysis: N. Results, Send to Rhino. The component Results reads them." });
        }
        public int Place()
        {
            GH_Document d = OnPingDocument(); if (d == null) return 0; GH_DocumentIO io = null; string temp = Path.Combine(Path.GetTempPath(), "nextra-example-" + Guid.NewGuid().ToString("N") + ".gh");
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Toolbox-example.gh")) using (FileStream f = File.Create(temp)) s.CopyTo(f);
                io = new GH_DocumentIO(); if (!io.Open(temp) || io.Document == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The example could not be read."); return 0; }
                GH_Document x = io.Document; x.Enabled = false; x.MutateAllIds(); List<IGH_DocumentObject> all = x.Objects.ToList(); RectangleF b = x.BoundingBox(false), me = Attributes.Bounds; SizeF by = new SizeF(me.Right + 60 - b.Left, me.Top - b.Top);
                foreach (IGH_DocumentObject o in all) if (o.Attributes != null && o.Attributes.IsTopLevel) { o.Attributes.Pivot = new PointF(o.Attributes.Pivot.X + by.Width, o.Attributes.Pivot.Y + by.Height); o.Attributes.ExpireLayout(); }
                x.DeselectAll(); d.MergeDocument(x, true, true); d.UndoUtil.RecordAddObjectEvent("Example", all); d.NewSolution(false); Grasshopper.Instances.RedrawCanvas(); return all.Count;
            }
            finally { if (io != null && io.Document != null) io.Document.Dispose(); try { File.Delete(temp); } catch (IOException) { } }
        }
    }
}
