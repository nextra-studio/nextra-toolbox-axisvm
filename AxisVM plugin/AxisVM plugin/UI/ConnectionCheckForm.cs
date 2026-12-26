using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Report;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>The kind of joint, its two members, forces and fasteners; beside it the joint in 3D, every check with its use, and the distances needed and present.</summary>
    internal sealed class ConnectionCheckForm : KitForm
    {
        private const string OwnBeam = "A beam, own sizes", OwnPost = "A post, own sizes", OwnScrew = "Own screw", NoScrew = "No screws";
        private sealed class Sort { public JointKind Kind; public string Name, About; public override string ToString() { return Name; } }
        private static Sort Of(JointKind k, string name, string about) { return new Sort { Kind = k, Name = name, About = about }; }
        private static readonly Sort[] Kinds = {
            Of(JointKind.InclinedScrews, "Screws at an angle", "Fully threaded screws hang the end of a beam, joist or rafter on another beam or a post."),
            Of(JointKind.EndGrain, "Screws straight into the end", "Nails or screws through one member into the end grain of the other."),
            Of(JointKind.Hanger, "Joist hanger, steel bracket", "A steel shoe holds the joist, nailed or screwed to both members."),
            Of(JointKind.Angles, "Steel angles on both sides", "Two angles with bolts, screws or nails."),
            Of(JointKind.PlateInside, "Steel plate in a slot", "A plate in a slot, with bolts or dowels through the beam, and a back plate on the other member."),
            Of(JointKind.OnTop, "Resting on it", "A beam, rafter or post on a beam or a post: bearing of both, a notch at the support, screws against uplift."),
            Of(JointKind.Tenon, "Mortise and tenon", "A tenon at the end of the beam in a mortise of the other member, by the second generation of Eurocode 5."),
            Of(JointKind.Step, "Strut in a notch", "A step joint: the strut presses into one or two notches of the other member."),
            Of(JointKind.SideBySide, "Crossing side by side", "One member beside the other, or between two, square to each other, with bolts, screws or nails."),
            Of(JointKind.Bolts, "Several members on bolts", "Two, three, four or more members side by side at any angle, with bolts or dowels through all."),
            Of(JointKind.Along, "Two members along each other", "Screws straight, at an angle or crossed, between two members that work together."),
            Of(JointKind.Splice, "Splice, plate inside", "Two pieces of one member in line, a steel plate in a slot through both."),
            Of(JointKind.SplicePlates, "Splice, plates outside", "Two pieces of one member in line, steel plates on both sides."),
            Of(JointKind.SpliceBoards, "Splice, timber on both sides", "Two pieces of one member in line, a timber piece on each side."),
            Of(JointKind.HoldDown, "Hold-down of a stud", "A steel strap on a stud, and the bracket and anchor by their approval.") };
        private readonly ConnectionModel model; private readonly List<TimberMaterial> wood; private readonly List<Fastener> fasteners; private bool filling = true; private JointKind last; private string shown = ""; private bool viewSet;
        private readonly Picker kind = new Picker(), joint = new Picker(), first = new Picker(), second = new Picker(), woodA = new Picker(), woodB = new Picker(), source = new Picker(), duration = new Picker(), service = new Picker(), pin = new Picker(), pin2 = new Picker(), edition = new Picker();
        private readonly TextBox bA = Num("100"), hA = Num("240"), bB = Num("140"), hB = Num("280"), v = Num("10"), n = Num("0"), sideways = Num("0"), declaredSide = Num(""), endB = Num(""), nextAt = Num(""), alike = Num("2"), gamma = Num("1.3"), rows = Num("2"), cols = Num("2"), a1 = Num("80"), a2 = Num("60"), a3 = Num("100"), angle = Num("45"), press = Num(""), endFactor = Num("10"), steel = Num("8"), gap = Num("10"), rows2 = Num("4"), cols2 = Num("2"), up2 = Num("60"), side2 = Num("80"), rest = Num("100"), behind = Num("0"), notch = Num("0"), notchTo = Num("60"), declared = Num(""),
            tenonB = Num("60"), tenonH = Num("80"), tenonL = Num("40"), below = Num("60"),
            sD = Num("8"), sL = Num("240"), sThread = Num("240"), sCore = Num("5"), sHead = Num("15"), sFax = Num(""), sFhead = Num(""), sFtens = Num(""), sMy = Num("");
        private readonly Tick crossed, both, drilled, drilled2, upright; private readonly Words about; private readonly Card forces, holes, secondCard, restCard, tenonCard; private readonly View3D view; private readonly DataGridView checks, distances; private readonly Words near; private readonly Notice notice; private readonly KitButton tight;
        private readonly Picker step = new Picker(), layout = new Picker(); private readonly TextBox slope = Num("0"), skew = Num("0"), slope2 = Num("0"), gammaS = Num("45"), depth1 = Num("25"), front1 = Num("200"), depth2 = Num("35"), front2 = Num("350"), reach = Num("1500"); private readonly Tick beside; private readonly Card stepCard, membersCard, manyCard; private readonly DataGridView many; private NodeLayers node; private string dv = "10", dn = "0";
        private readonly Dictionary<Control, Field> field = new Dictionary<Control, Field>(); private readonly List<Field> ownScrew = new List<Field>();
        private static TextBox Num(string t) { return new TextBox { Text = t }; }
        private Field F(Card c, string name, Control box, string unit, string hint = null) { Field f = c.Put(new Field(name, box, unit, hint, 140, box is ComboBox ? 220 : 110)); field[box] = f; return f; }

        public ConnectionCheckForm(ConnectionModel model, List<TimberMaterial> materials, List<Fastener> fasteners)
            : base(ModelScene.Icon("ConnectionCheck"), "Connection check", "Screws, bolts, nails, steel plates, joist hangers, hold-downs, tenons, notches and bearing, by Eurocode 5.", 400, 660)
        {
            this.model = model; this.fasteners = fasteners; wood = materials.Where(m => !m.Board).ToList();
            Card a = Step("Joint", null); kind.Items.AddRange(Kinds); kind.SelectedIndex = 0; F(a, "Kind", kind, null); about = a.Put(Words.Note("")); foreach (KeyValuePair<int, List<JointEnd>> j in model.Joints) joint.Items.Add("Node " + j.Key); F(a, "Where", joint, null); Stack.Show(field[joint], joint.Items.Count > 1); edition.Items.AddRange(new object[] { "2025, second generation", "2004 with A1 and A2" }); edition.SelectedIndex = 0; F(a, "Eurocode 5", edition, null); F(a, "Slope", slope, "°", "Above 0: it rises away from the joint."); F(a, "Turned in plan", skew, "°", "0: square. Above 0: towards the rising end of the other one."); F(a, "Slope of the other", slope2, "°", "A valley or hip rafter.");

            Card b = membersCard = Step("Members", null); F(b, "Brings the load", first, null); F(b, "Width", bA, "mm"); F(b, "Depth", hA, "mm"); F(b, "Material", woodA, null); F(b, "Receives it", second, null); F(b, "Thickness", bB, "mm", "Along the axis of the first member."); F(b, "Depth or width", hB, "mm", "Depth of a beam, width of a post."); F(b, "Material", woodB, null); foreach (Picker p in new[] { woodA, woodB }) { foreach (TimberMaterial m in wood) p.Items.Add(m); p.SelectedItem = TimberMaterials.Find(wood, "C24"); if (p.SelectedIndex < 0 && p.Items.Count > 0) p.SelectedIndex = 0; }

            F(b, "To its end", endB, "mm", "Of the receiving member. Empty: far away."); F(b, "To the next joint", nextAt, "mm", "The same joint again. Empty: more than 8 depths away."); F(b, "Joints in the row", alike, null);
            forces = Step("Design forces", null); source.Items.AddRange(new object[] { "From the model, all combinations", "Own values" }); source.SelectedIndex = model.HasForces ? 0 : 1; F(forces, "Forces", source, null); F(forces, "Shear V", v, "kN", "Above 0: the first member presses down on the other."); F(forces, "Axial force N", n, "kN", "Above 0: tension."); F(forces, "Sideways", sideways, "kN", "Out of the upright plane through the first member, either way."); duration.Items.AddRange(DesignCombinations.Names); duration.SelectedIndex = 2; F(forces, "Load duration", duration, null, "The shortest load in it."); service.Items.AddRange(new object[] { "1", "2", "3", "4" }); service.SelectedIndex = 0; F(forces, "Service class", service, null); F(forces, "γ_M of connections", gamma, null);

            stepCard = Step("Notch", null); step.Items.AddRange(new object[] { "Front notch", "Heel notch", "Both" }); step.SelectedIndex = 0; F(stepCard, "Where", step, null); F(stepCard, "Strut to member", gammaS, "°"); F(stepCard, "Depth", depth1, "mm"); F(stepCard, "In front of it", front1, "mm", "Along the member to its end."); F(stepCard, "Depth at the heel", depth2, "mm"); F(stepCard, "In front of the heel", front2, "mm");

            holes = Step("Fasteners", null); layout.Items.AddRange(new object[] { "Straight across", "At an angle", "Crossed pairs" }); layout.SelectedIndex = 1; F(holes, "They stand", layout, null); F(holes, "Fastener", pin, null); foreach (object[] x in new[] { new object[] { "Diameter d", sD, "mm" }, new object[] { "Length", sL, "mm" }, new object[] { "Thread length", sThread, "mm" }, new object[] { "Core diameter", sCore, "mm" }, new object[] { "Head diameter", sHead, "mm" }, new object[] { "Withdrawal f_ax,k", sFax, "N/mm²" }, new object[] { "Head f_head,k", sFhead, "N/mm²" }, new object[] { "Tension f_tens,k", sFtens, "kN" }, new object[] { "Bending M_y,Rk", sMy, "Nm" } }) ownScrew.Add(F(holes, (string)x[0], (Control)x[1], (string)x[2]));
            F(holes, "Angle to the beam", angle, "°", "30 to 60."); crossed = holes.Put(new Tick("Crossed pairs", "A second screw takes compression, and uplift.")); F(holes, "Compression, one", press, "kN", "F_Rk of one screw from its approval. Empty: calculated in 2025, not counted in 2004."); F(holes, "Length of the joint", reach, "mm", "The screws over this length count as one group."); beside = holes.Put(new Tick("Members side by side", "Not ticked: one on top of the other.")); F(holes, "Rows", rows, null); F(holes, "Columns", cols, null); F(holes, "Along the grain", a1, "mm"); F(holes, "Across", a2, "mm"); F(holes, "To the end", a3, "mm"); F(holes, "End distance", endFactor, "x d", "Eurocode 5: 10. Approvals often allow less."); drilled = holes.Put(new Tick("Pre-drilled", null)); both = holes.Put(new Tick("The other member on both sides", null)); F(holes, "Steel thickness", steel, "mm"); F(holes, "Gap", gap, "mm"); F(holes, "Bracket and anchor", declared, "kN", "Design load by its approval."); F(holes, "Steel, sideways", declaredSide, "kN", "Design load sideways by its approval."); upright = holes.Put(new Tick("Square to the lower member", "Not ticked: square to the strut."));
            tight = holes.Put(new KitButton("Smallest allowed distances", Look.Quiet)); tight.Click += delegate { Tighten(); };

            secondCard = Step("Fasteners in the receiving member", null); F(secondCard, "Fastener", pin2, null); F(secondCard, "Rows", rows2, null); F(secondCard, "Columns", cols2, null); F(secondCard, "Rows apart", up2, "mm"); F(secondCard, "Columns apart", side2, "mm"); drilled2 = secondCard.Put(new Tick("Pre-drilled", null));
            restCard = Step("Support and notch", null); F(restCard, "Rests on", rest, "mm"); F(restCard, "Goes on behind it", behind, "mm"); F(restCard, "Notch depth", notch, "mm", "At the lower side, 0: none."); F(restCard, "Reaction to corner", notchTo, "mm");

            tenonCard = Step("Tenon", null); F(tenonCard, "Width", tenonB, "mm"); F(tenonCard, "Height", tenonH, "mm"); F(tenonCard, "Length", tenonL, "mm", "15 to 60 mm."); F(tenonCard, "Cut away below", below, "mm", "At most a third of the depth.");

            manyCard = Side.Put(new Card("Members on the bolts", "The first one lies in the middle. Two pieces go on both sides of it.")); many = manyCard.Put(KitGrid.Style(new DataGridView { AllowUserToDeleteRows = true, AllowUserToAddRows = true, AllowUserToResizeRows = false, EditMode = DataGridViewEditMode.EditOnEnter, Height = Kit.S(176), Width = Kit.S(620) }))
            ; string[] names = { "Member", "Material", "Pieces", "Thick", "Depth", "Angle, °", "Runs on", "To end", "N, kN", "V, kN" }; int[] widths = { 0, 74, 56, 50, 52, 62, 66, 56, 52, 52 };
            for (int i = 0; i < names.Length; i++) { DataGridViewColumn col = i == 1 ? new DataGridViewComboBoxColumn { FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing } : i == 2 ? new DataGridViewComboBoxColumn { FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing } : i == 6 ? (DataGridViewColumn)new DataGridViewCheckBoxColumn() : new DataGridViewTextBoxColumn(); col.HeaderText = names[i]; col.SortMode = DataGridViewColumnSortMode.NotSortable; if (i == 0) col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; else col.Width = Kit.S(widths[i]); if (i == 1) foreach (TimberMaterial m in wood) ((DataGridViewComboBoxColumn)col).Items.Add(m.Name); if (i == 2) ((DataGridViewComboBoxColumn)col).Items.AddRange("1", "2"); many.Columns.Add(col); }
            many.Columns[8].ToolTipText = "Along the member, above 0: it pulls on the bolts. The last member takes the rest."; many.Columns[9].ToolTipText = "Across the member, above 0: it presses down on the bolts. The last member takes the rest."; many.DataError += delegate { }; many.DefaultValuesNeeded += delegate(object s, DataGridViewRowEventArgs e) { object[] v = Row("Member " + (many.Rows.Count), Name0(), 2, 60, 200, 0, false, 100); for (int i = 0; i < v.Length; i++) e.Row.Cells[i].Value = v[i]; };
            many.CellValueChanged += delegate { if (!filling) Changed(); }; many.UserDeletedRow += delegate { if (!filling) Changed(); }; many.CurrentCellDirtyStateChanged += delegate { if (many.IsCurrentCellDirty && !(many.CurrentCell is DataGridViewTextBoxCell)) many.CommitEdit(DataGridViewDataErrorContexts.Commit); };

            KitButton paper = new KitButton("Report...", Look.Quiet); paper.Click += delegate { if (Result == null) { Outcome = "There is nothing to report yet."; return; } using (ReportForm w = new ReportForm(ModelScene.Icon("ConnectionCheck"), ReportForm.NameFor(model.Path, "connection-check"), null, x => Paper(true))) w.ShowDialog(this); }; AddFooterButton(paper);
            Card d = Side.Put(new Card("The joint", null)); view = d.Put(new View3D(330)); checks = d.Put(Table(new[] { "Check", "Rule", "Effect, kN", "Resists, kN", "Use" }, new[] { 224, 150, 74, 82 }, 236)); near = d.Put(Words.Note("Distances in mm: needed and present")); distances = d.Put(Table(new[] { "Distance", "Rule", "Needs", "Has", "" }, new[] { 224, 150, 74, 82 }, 176)); notice = d.Put(new Notice("", Tone.Info));

            joint.SelectedIndexChanged += delegate { if (!filling) { FillEnds(); Changed(); } }; first.SelectedIndexChanged += delegate { if (!filling) { FillSecond(); Changed(); } }; second.SelectedIndexChanged += delegate { if (!filling) { SizesB(); Changed(); } }; kind.SelectedIndexChanged += delegate { if (!filling) { Preset(); Changed(); } };
            foreach (ComboBox p in new[] { woodA, woodB, source, duration, service, pin, pin2, step, layout }) p.SelectedIndexChanged += delegate { if (!filling) Changed(); }; foreach (Control t in field.Keys) if (t is TextBox) t.TextChanged += delegate { if (!filling) Changed(); }; foreach (Tick t in new[] { crossed, both, drilled, drilled2, beside, upright }) t.CheckedChanged += delegate { if (!filling) Changed(); };
            edition.SelectedIndexChanged += delegate { if (!filling) { Switch(); Changed(); } };
            Ok.Text = "Close"; CancelButton = Ok; Stack.Show(Cancel, false); Ok.Click += delegate { DialogResult = DialogResult.OK; }; if (joint.Items.Count > 0) joint.SelectedIndex = 0; FillEnds(); if (Second != null && !(first.SelectedItem is string) && Second.Upright && ((JointEnd)first.SelectedItem).Upright) kind.SelectedItem = Kinds.First(x => x.Kind == JointKind.Splice); Preset(); filling = false; Changed();
        }

        private string Name0() { TimberMaterial t = TimberMaterials.Find(wood, "C24") ?? wood.FirstOrDefault(); return t == null ? "" : t.Name; }
        private static object[] Row(string name, string material, int pieces, double each, double depth, double angle, bool on, double end) { return new object[] { name, material, pieces.ToString(), each.ToString("0.#"), depth.ToString("0.#"), angle.ToString("0.#"), on, end.ToString("0.#"), "0", "0" }; }

        /// <summary>The members of the chosen joint of the model for through bolts, or a post with a pair of struts and a tie as an example.</summary>
        private void FillMany()
        {
            bool was = filling; filling = true; many.Rows.Clear(); node = Ends.Count > 1 ? NodeLayers.Of(Ends, new List<string>()) : null; if (node != null && node.Layers.Count > 1) foreach (JointLayer l in node.Layers) { TimberMaterial t = TimberMaterials.Find(wood, l.M.Material); many.Rows.Add(Row(l.Name, t == null ? Name0() : t.Name, l.Pieces, l.M.B, l.M.H, l.Angle, l.Through, l.End)); }
            else { node = null; many.Rows.Add(Row("Post", Name0(), 1, 120, 200, -90, false, 120)); many.Rows.Add(Row("Rafter", Name0(), 2, 60, 200, 145, false, 120)); many.Rows.Add(Row("Tie", Name0(), 2, 40, 180, 180, false, 120)); many.Rows[0].Cells[8].Value = "-6"; many.Rows[1].Cells[8].Value = "-10"; } filling = was;
        }

        private double Cell(DataGridViewRow r, int i, string what) { double x; if (!Kit.TryNumber(Convert.ToString(r.Cells[i].Value).Trim(), out x)) throw new ArgumentException(Convert.ToString(r.Cells[0].Value) + ": " + what + " is not a number."); return x; }
        private List<JointLayer> Layers()
        {
            List<JointLayer> all = new List<JointLayer>(); HashSet<string> names = new HashSet<string>(); foreach (DataGridViewRow r in many.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow))
            {
                string name = Convert.ToString(r.Cells[0].Value).Trim(); if (name.Length == 0) name = "Member " + (r.Index + 1); while (!names.Add(name)) name += "'"; double b = Cell(r, 3, "the thickness"), h = Cell(r, 4, "the depth"), end = Cell(r, 7, "the distance to the end"); if (b <= 0 || h <= 0 || end < 0) throw new ArgumentException(name + ": sizes have to be above 0.");
                all.Add(new JointLayer { M = ConnectionCheckFunction.Member(name, b, h, false, TimberMaterials.Find(wood, Convert.ToString(r.Cells[1].Value)), double.NaN), Pieces = Convert.ToString(r.Cells[2].Value) == "2" ? 2 : 1, Angle = Cell(r, 5, "the angle"), Through = r.Cells[6].Value is bool && (bool)r.Cells[6].Value, End = end });
            }
            return all;
        }

        private List<JointForce> OnBolts(List<string> notes)
        {
            if (source.SelectedIndex == 0 && node != null && model.HasForces) { if (node.Layers.Count != many.Rows.Cast<DataGridViewRow>().Count(r => !r.IsNewRow)) throw new ArgumentException("With forces of the model the members have to stay as they were read. Choose own values to add or remove one."); List<JointForce> all = node.Forces(model, notes); if (all.Count == 0) throw new ArgumentException("The model has no combination with loads. Enter own values."); return all; }
            List<JointLayer> l = Layers(); List<double[]> v = new List<double[]>(); double x = 0, z = 0; for (int i = 0; i < l.Count; i++)
            {
                double t = l[i].Angle * Math.PI / 180, c = Math.Cos(t), s = Math.Sin(t), w = c < -1e-9 ? -1 : 1; if (i < l.Count - 1) { double axial = Cell(many.Rows[i], 8, "N"), across = Cell(many.Rows[i], 9, "V"); double[] g = { axial * c + across * w * s, axial * s - across * w * c }; v.Add(g); x += g[0]; z += g[1]; }
                else { v.Add(new[] { -x, -z }); bool was = filling; filling = true; many.Rows[i].Cells[8].Value = (-x * c - z * s).ToString("0.##"); many.Rows[i].Cells[9].Value = (-x * w * s + z * w * c).ToString("0.##"); filling = was; }
            }
            return new List<JointForce> { new JointForce { Name = "own values", Layers = v, Duration = (LoadDuration)duration.SelectedIndex } };
        }

        private static DataGridView Table(string[] names, int[] widths, int height)
        {
            DataGridView g = KitGrid.Style(new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, Height = Kit.S(height), Width = Kit.S(620) });
            for (int i = 0; i < names.Length; i++) { g.Columns.Add("c" + i, names[i]); g.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable; if (i < widths.Length) g.Columns[i].Width = Kit.S(widths[i]); else g.Columns[i].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; } return g;
        }

        // ------------------------------------------------------------------ what the model has

        private JointKind Kind { get { return ((Sort)kind.SelectedItem).Kind; } }
        private List<JointEnd> Ends { get { return model.Joints.Count == 0 ? new List<JointEnd>() : model.Joints[Math.Max(0, joint.SelectedIndex)].Value; } }
        private JointEnd First { get { return first.SelectedItem as JointEnd; } } private JointEnd Second { get { return second.SelectedItem as JointEnd; } }
        private bool UprightA { get { return First != null ? First.Upright : (string)first.SelectedItem == OwnPost; } } private bool UprightB { get { return Second != null ? Second.Upright : (string)second.SelectedItem == OwnPost; } }

        private void FillEnds()
        {
            bool was = filling; filling = true; first.Items.Clear(); foreach (JointEnd e in Ends) first.Items.Add(e); first.Items.Add(OwnBeam); first.Items.Add(OwnPost); first.SelectedItem = (object)Ends.FirstOrDefault(e => !e.Through && !e.Upright) ?? (object)Ends.FirstOrDefault(e => !e.Through) ?? (Ends.Count > 0 ? (object)Ends[0] : OwnBeam); if (Ends.Count > 0 && Ends[0].ServiceClass > 0) service.SelectedIndex = ModelClass() - 1; FillSecond(); FillMany(); filling = was;
        }
        private void FillSecond()
        {
            bool was = filling; filling = true; JointEnd a = First; if (a != null) { bA.Text = a.Width.ToString("0.#"); hA.Text = a.Depth.ToString("0.#"); Pick(woodA, a.Material); } second.Items.Clear(); foreach (JointEnd e in Ends.Where(e => e != a)) second.Items.Add(e); second.Items.Add(OwnBeam); second.Items.Add(OwnPost);
            second.SelectedItem = (object)Ends.Where(e => e != a).OrderByDescending(e => e.Through).ThenByDescending(e => e.Upright).FirstOrDefault() ?? OwnBeam; SizesB(); filling = was;
        }
        private void SizesB() { JointEnd b = Second; if (b == null) return; bool was = filling; filling = true; double[] s = First == null ? new[] { b.Width, b.Depth } : b.Against(First); bB.Text = s[0].ToString("0.#"); hB.Text = s[1].ToString("0.#"); if (First != null) { double[] g = First.Angles(b); slope.Text = g[0].ToString("0.#"); skew.Text = g[1].ToString("0.#"); slope2.Text = g[2].ToString("0.#"); gammaS.Text = g[3].ToString("0.#"); } Pick(woodB, b.Material); filling = was; }
        private void Pick(Picker p, string material) { TimberMaterial t = TimberMaterials.Find(wood, material); if (t != null) p.SelectedItem = t; else p.SelectedIndex = -1; }

        // ------------------------------------------------------------------ the kinds of joint

        private bool splits;   // the distances to the end and to the next joint are shown and count
        private bool New { get { return edition.SelectedIndex == 0; } }
        /// <summary>Service class 3 of 2004 is the wettest one; in 2025 that is class 4.</summary>
        private int ModelClass() { int c = Math.Min(3, Ends.Max(e => e.ServiceClass)); return New && c == 3 ? 4 : c; }
        /// <summary>The new edition has rules for the core and the steel of any screw; along its axis the length of the thread has to be known.</summary>
        private bool Ready(Fastener f, bool pulled) { return !f.Screw || (New ? !pulled || !double.IsNaN(f.LThread) : !double.IsNaN(f.DInner) && (!double.IsNaN(f.My) || !double.IsNaN(f.Fu))); }
        /// <summary>Another edition: other screws can be calculated; what was chosen stays if it can.</summary>
        private void Switch()
        {
            bool was = filling; filling = true; if (Ends.Count > 0 && Ends.Max(e => e.ServiceClass) == 3) service.SelectedIndex = ModelClass() - 1; else if (!New && service.SelectedIndex == 3) service.SelectedIndex = 2; object one = pin.SelectedItem, two = pin2.SelectedItem; Lists(Kind); bool kept = one != null && pin.Items.Contains(one) && two != null && pin2.Items.Contains(two); if (kept) { pin.SelectedItem = one; pin2.SelectedItem = two; } filling = was; if (!kept) Preset();
        }
        private static bool Line(JointKind k) { return k == JointKind.Splice || k == JointKind.SplicePlates || k == JointKind.SpliceBoards; }
        private void Lists(JointKind k)
        {
            bool pulled = k == JointKind.InclinedScrews || k == JointKind.Along; Func<Fastener, bool> fits = f => Ready(f, pulled) && (pulled || k == JointKind.OnTop ? f.Screw : k == JointKind.Step ? f.Screw || f.Type == "Bolt" : k == JointKind.EndGrain ? f.Screw || f.Nail && f.Shank != "smooth" : k == JointKind.SplicePlates ? f.Type == "Bolt" : k == JointKind.PlateInside || k == JointKind.Splice || k == JointKind.SpliceBoards || k == JointKind.Bolts ? f.Type == "Dowel" || f.Type == "Bolt" : k == JointKind.SideBySide || f.Type != "Dowel" && (k != JointKind.Hanger || f.Type != "Bolt"));
            pin.Items.Clear(); if (k == JointKind.OnTop || k == JointKind.Step) pin.Items.Add(NoScrew); foreach (Fastener f in fasteners.Where(fits)) pin.Items.Add(f); if (k != JointKind.PlateInside && !Line(k) && k != JointKind.Bolts) pin.Items.Add(OwnScrew); pin2.Items.Clear(); foreach (Fastener f in fasteners.Where(f => f.Type != "Dowel" && Ready(f, false))) pin2.Items.Add(f);
        }

        /// <summary>Fasteners and numbers that suit the kind of joint and the sizes, then the smallest allowed distances.</summary>
        private string[] given2;   // sizes of the receiving member that Fill was given: start values must not replace them
        private void Preset()
        {
            bool was = filling; filling = true; JointKind k = Kind; double wA, wB, dA; Kit.TryNumber(bA.Text, out wA); Kit.TryNumber(hA.Text, out dA); Kit.TryNumber(bB.Text, out wB); bool line = Line(k); string nv = k == JointKind.HoldDown || k == JointKind.Step || k == JointKind.Along || line ? "0" : "10", nn = k == JointKind.HoldDown || k == JointKind.Along ? "10" : k == JointKind.Step ? "-20" : line ? "20" : "0"; if (v.Text == dv && n.Text == dn) { v.Text = nv; n.Text = nn; } dv = nv; dn = nn;
            if (k == JointKind.HoldDown && First == null) first.SelectedItem = OwnPost; if (Second == null && (k != last || given2 != null)) { if (k == JointKind.SpliceBoards) { bB.Text = Math.Max(40, Math.Round(wA / 2)).ToString("0"); hB.Text = hA.Text; } else if (k == JointKind.Along) { bB.Text = bA.Text; hB.Text = hA.Text; } else if (k == JointKind.EndGrain) { bB.Text = "45"; hB.Text = "240"; } else if (k == JointKind.Step) { bB.Text = "180"; hB.Text = bA.Text; } else if (last == JointKind.Step || last == JointKind.SpliceBoards || last == JointKind.Along || last == JointKind.EndGrain) { bB.Text = "140"; hB.Text = "280"; } if (given2 != null) { bB.Text = given2[0] ?? bB.Text; hB.Text = given2[1] ?? hB.Text; } Kit.TryNumber(bB.Text, out wB); } last = k;
            Lists(k);
            Action<Picker, Func<Fastener, bool>> choose = (p, want) => { p.SelectedItem = p.Items.OfType<Fastener>().FirstOrDefault(want) ?? p.Items.Cast<object>().First(); };
            if (k == JointKind.Along) { double thick = beside.Checked ? wA : dA, need = layout.SelectedIndex == 0 ? thick : thick * Math.Sqrt(2); pin.SelectedItem = pin.Items.OfType<Fastener>().Where(f => f.D >= 6 && f.L >= need + 60).OrderBy(f => f.L).FirstOrDefault() ?? (object)OwnScrew; if (pin.SelectedItem is string) { sL.Text = (Math.Ceiling((need + 100) / 20) * 20).ToString("0"); sThread.Text = sL.Text; } angle.Text = "45"; rows.Text = "1"; a1.Text = "150"; }
            else if (k == JointKind.EndGrain) { choose(pin, f => (f.Nail || f.D <= 6) && f.L >= wB + 10 * f.D); rows.Text = "3"; cols.Text = "1"; }
            else if (k == JointKind.Bolts) { choose(pin, f => f.Type == "Bolt" && (f.D == 16 || f.D == 12)); rows.Text = New ? "2" : "1"; cols.Text = "1"; }
            else if (k == JointKind.Step) { double g; if (!Kit.TryNumber(gammaS.Text, out g) || g <= 0 || g > 80) g = 45; double room = wB / Math.Cos(g * Math.PI / 180); pin.SelectedItem = pin.Items.OfType<Fastener>().Where(f => f.Screw && f.D >= 6 && f.L >= dA + 8 * f.D && f.L <= dA + room - 10).OrderBy(f => f.L).FirstOrDefault() ?? (object)NoScrew; double d = Size(); rows.Text = wA >= 13 * d ? "2" : "1"; cols.Text = "1"; a1.Text = (10 * d).ToString("0.#"); a2.Text = (5 * d).ToString("0.#"); }
            else if (k == JointKind.InclinedScrews) { double rise; Kit.TryNumber(slope.Text, out rise); angle.Text = Math.Min(60, Math.Max(45, 30 + Math.Abs(rise))).ToString("0"); double most = Math.Min((dA > 0 ? dA : 240) / Math.Sin(Math.PI / 4), 400) - 40; pin.SelectedItem = pin.Items.OfType<Fastener>().Where(f => f.L <= most && f.D >= 6).OrderByDescending(f => f.L).FirstOrDefault() ?? (object)OwnScrew; cols.Text = wA >= 13 * Size() ? "2" : "1"; } else if (k == JointKind.OnTop) pin.SelectedItem = NoScrew; else choose(pin, k == JointKind.PlateInside || k == JointKind.Splice || k == JointKind.SpliceBoards ? (Func<Fastener, bool>)(f => f.Type == "Dowel" && f.D == 12) : k == JointKind.SideBySide ? (f => f.Type == "Bolt" && (f.D == 16 || f.D == 12)) : k == JointKind.Hanger ? (f => f.Nail && f.D == 4 && f.L <= 60 && 2 * f.L <= wA) : k == JointKind.HoldDown ? (f => f.Nail && f.D == 4 && f.L == 60) : (Func<Fastener, bool>)(f => f.Type == "Bolt" && f.D == 12));
            choose(pin2, f => f.Nail && f.D == 4 && f.L == 60); if (k == JointKind.HoldDown) { rows.Text = "2"; cols.Text = "5"; steel.Text = "3"; } else if (k == JointKind.Along || k == JointKind.EndGrain || k == JointKind.Bolts) { }
            else if (k == JointKind.Step) { double deep = Math.Floor(wB / 5 / 5) * 5; depth1.Text = Math.Max(10, deep).ToString("0"); depth2.Text = Math.Max(15, deep + 5).ToString("0"); }
            else if (k == JointKind.Hanger) { rows.Text = dA >= 200 ? "4" : "3"; cols.Text = "1"; steel.Text = "2"; gap.Text = "3"; a2.Text = up2.Text = "20"; cols2.Text = "2"; rows2.Text = dA >= 200 ? "8" : "6"; }
            else if (k == JointKind.Tenon) { tenonB.Text = wA.ToString("0"); tenonH.Text = (Math.Round(dA / 3 / 5) * 5).ToString("0"); below.Text = (Math.Floor(dA / 4 / 5) * 5).ToString("0"); tenonL.Text = Math.Min(50, Math.Max(15, Math.Floor(wB / 2 / 5) * 5)).ToString("0"); }
            else if (k != JointKind.InclinedScrews) { gap.Text = "10"; rows.Text = k == JointKind.OnTop ? "1" : dA >= 300 ? "3" : "2"; cols.Text = k == JointKind.OnTop || k == JointKind.SideBySide ? "1" : "2"; steel.Text = k == JointKind.Angles ? "4" : "8"; cols2.Text = "2"; rows2.Text = dA >= 300 ? "6" : "4"; }
            if (k == JointKind.OnTop && wB > 0) rest.Text = wB.ToString("0.#"); filling = was; if (k != JointKind.OnTop && k != JointKind.Tenon && k != JointKind.Step && k != JointKind.Along) Tighten();
        }

        private double Size() { Fastener f = pin.SelectedItem as Fastener; double d; return f != null ? f.D : Kit.TryNumber(sD.Text, out d) ? d : 8; }

        private void Tighten()
        {
            try { List<string> no = new List<string>(); JointInput t = JointDesign.Tight(Input(), Now(no)); bool was = filling; filling = true; if (t.Kind == JointKind.Bolts) for (int i = 0; i < t.Layers.Count; i++) many.Rows[i].Cells[7].Value = t.Layers[i].End.ToString("0.#"); a1.Text = t.A1.ToString("0.#"); a2.Text = t.A2.ToString("0.#"); a3.Text = t.A3.ToString("0.#"); up2.Text = t.Up2.ToString("0.#"); side2.Text = t.Side2.ToString("0.#"); filling = was; if (!filling) Changed(); }
            catch (ArgumentException) { }
        }

        private void ShowFields()
        {
            JointKind k = Kind; bool on = k == JointKind.OnTop, inclined = k == JointKind.InclinedScrews, bolts = k == JointKind.Bolts, along = k == JointKind.Along, single = k == JointKind.HoldDown || k == JointKind.Splice || k == JointKind.SplicePlates, boards = k == JointKind.SpliceBoards, stepped = k == JointKind.Step, plates = k == JointKind.PlateInside || k == JointKind.Angles || k == JointKind.Hanger, tenon = k == JointKind.Tenon, group = !inclined && !tenon && (!on && !stepped || (pin.SelectedItem as string) != NoScrew), own = (pin.SelectedItem as string) == OwnScrew, values = source.SelectedIndex == 1 || along; Fastener f = pin.SelectedItem as Fastener;
            Action<Control, bool> show = (c, yes) => Stack.Show(field[c], yes); foreach (Control c in new Control[] { second, bB, hB, woodB }) show(c, !single); show(second, !single && !boards); foreach (Control c in new Control[] { bB, hB }) show(c, !single); field[bB].Hint = stepped || along || boards ? "" : "Along the axis of the first member."; field[hB].Hint = stepped || along || boards ? "" : "Depth of a beam, width of a post."; field[bB].Text = boards ? "Side piece, thickness" : along ? "Width" : stepped ? "Depth" : "Thickness"; field[hB].Text = boards || along ? "Depth" : stepped ? "Width" : "Depth or width"; bool turns = inclined || plates || k == JointKind.OnTop && !UprightA || k == JointKind.EndGrain; show(slope, turns); show(skew, turns); show(slope2, turns && !UprightB); Stack.Show(stepCard, stepped); show(depth2, step.SelectedIndex == 2); show(front2, step.SelectedIndex == 2); field[depth1].Text = step.SelectedIndex == 1 ? "Depth at the heel" : "Depth"; Stack.Show(membersCard, !bolts); Stack.Show(manyCard, bolts); show(layout, along); show(reach, along); Stack.Show(beside, along); foreach (Field x in ownScrew) Stack.Show(x, own); show(angle, inclined || along && layout.SelectedIndex > 0); field[angle].Text = along ? "Angle to members" : "Angle to level"; show(endFactor, inclined); Stack.Show(crossed, inclined); show(press, inclined && crossed.Checked || along && layout.SelectedIndex == 2); show(rows, group); show(cols, group && !along || inclined); field[cols].Text = inclined ? "Side by side" : "Columns"; show(a1, group); show(a2, group || inclined); show(a3, group && !on && !stepped && !along && !bolts && k != JointKind.EndGrain); field[a1].Text = k == JointKind.EndGrain ? "Above each other" : along ? "Apart, along" : stepped ? "Along the strut" : "Along the grain"; field[a2].Text = k == JointKind.EndGrain ? "Beside each other" : along ? "Rows apart" : "Across"; field[v].Text = along ? "Pull apart, per m" : "Shear V"; field[n].Text = along ? "Shear along, per m" : "Axial force N"; Stack.Show(drilled, f != null && !(f.Type == "Bolt" || f.Type == "Dowel") || own); Stack.Show(both, k == JointKind.SideBySide); show(steel, single || plates); show(gap, plates || single && k != JointKind.HoldDown || boards); show(declared, k == JointKind.HoldDown || k == JointKind.Hanger || k == JointKind.EndGrain); field[declared].Text = k == JointKind.EndGrain ? "Value of approval" : k == JointKind.Hanger ? "Hanger itself" : "Bracket and anchor"; Stack.Show(holes, !tenon); show(declaredSide, plates || k == JointKind.HoldDown); Stack.Show(upright, stepped && group); Stack.Show(tenonCard, tenon); Stack.Show(tight, (inclined || group) && !along && !stepped);
            Stack.Show(secondCard, plates); Stack.Show(restCard, on && !UprightA); splits = New && !UprightB && (plates || tenon || inclined || on || k == JointKind.EndGrain || k == JointKind.SideBySide); show(endB, splits); show(nextAt, splits); show(alike, splits && nextAt.Text.Trim().Length > 0); foreach (Control c in new Control[] { v, n, sideways, duration }) show(c, values); field[sideways].Text = along ? "Sideways, per m" : "Sideways"; if (bolts) { show(v, false); show(n, false); show(sideways, false); many.Columns[8].ReadOnly = many.Columns[9].ReadOnly = source.SelectedIndex == 0 && node != null; } if (stepped) field[v].Text = "Across the strut V"; show(source, model.HasForces && !along && (bolts ? node != null : First != null)); if (k == JointKind.HoldDown) show(v, false); about.Text = ((Sort)kind.SelectedItem).About;
        }

        // ------------------------------------------------------------------ calculation

        private static double Get(TextBox t, string what) { return FastenerChoice.Number(t, what); }
        private static double Any(TextBox t, string what) { double x; if (!Kit.TryNumber(t.Text.Trim(), out x)) throw new ArgumentException(what + " is not a number."); return x; }
        private static double Maybe(TextBox t, string what) { return t.Text.Trim().Length == 0 ? double.NaN : Get(t, what); }
        private static int Whole(TextBox t, string what) { double x = Get(t, what); if (x != Math.Round(x) || x > 60) throw new ArgumentException(what + " must be a whole number up to 60."); return (int)x; }

        private JointInput Input()
        {
            JointKind k = Kind; bool single = k == JointKind.HoldDown || k == JointKind.Splice || k == JointKind.SplicePlates, own = (pin.SelectedItem as string) == OwnScrew; if (!New && service.SelectedIndex == 3) throw new ArgumentException("Service class 4 came with the edition of 2025."); JointInput q = new JointInput { Edition = New ? Edition.Ec2025 : Edition.Ec2004, Kind = k, ServiceClass = service.SelectedIndex + 1, GammaM = Get(gamma, "γ_M"), Predrilled1 = drilled.Checked, Predrilled2 = drilled2.Checked, Crossed = crossed.Checked, Both = both.Checked };
            if (k == JointKind.Bolts) { q.Layers = Layers(); q.First = pin.SelectedItem as Fastener; if (q.First == null) throw new ArgumentException("Choose a bolt."); q.Rows = Whole(rows, "The number of rows"); q.Columns = Whole(cols, "The number of columns"); q.A1 = Get(a1, "The distance along the grain"); q.A2 = Get(a2, "The distance across"); return q; }
            if (k == JointKind.InclinedScrews || k == JointKind.PlateInside || k == JointKind.Angles || k == JointKind.Hanger || k == JointKind.OnTop || k == JointKind.EndGrain || First != null && (k == JointKind.SideBySide || k == JointKind.Tenon)) { q.Slope = Any(slope, "The slope"); q.Skew = Any(skew, "The turn in plan"); q.Slope2 = Any(slope2, "The slope of the other member"); if (Math.Abs(q.Slope) > 75 || Math.Abs(q.Skew) > 75 || Math.Abs(q.Slope2) > 75) throw new ArgumentException("Slopes and turns go up to 75°."); if (UprightA) q.Slope = q.Skew = q.Slope2 = 0; }
            q.A = ConnectionCheckFunction.Member("the first member", Get(bA, "The width of the first member"), Get(hA, "The depth of the first member"), UprightA && (k == JointKind.OnTop || k == JointKind.Tenon), woodA.SelectedItem as TimberMaterial, First == null ? double.NaN : First.End.LineLength * 1000); if (!single) q.B = ConnectionCheckFunction.Member("the receiving member", Get(bB, "The thickness of the receiving member"), Get(hB, "The size of the receiving member"), UprightB, woodB.SelectedItem as TimberMaterial, double.NaN);
            if (splits) { q.EndB = Maybe(endB, "The distance to the end of the receiving member"); q.NextAt = Maybe(nextAt, "The distance to the next joint"); if (!double.IsNaN(q.NextAt)) q.Alike = Whole(alike, "The number of joints in the row"); }
            if (own) q.First = new Fastener { Id = OwnScrew, Type = "Screw", Shank = "thread", D = Get(sD, "The diameter"), L = Get(sL, "The length"), LThread = Get(sThread, "The thread length"), DInner = Get(sCore, "The core diameter"), DHead = Maybe(sHead, "The head diameter"), Fax = Maybe(sFax, "f_ax,k"), Fhead = Maybe(sFhead, "f_head,k"), Ftens = Maybe(sFtens, "f_tens,k") * 1000, My = Maybe(sMy, "M_y,Rk") * 1000, RhoA = 350 }; else q.First = pin.SelectedItem as Fastener; if (k == JointKind.Step) { q.Step = (StepKind)step.SelectedIndex; q.Gamma = Get(gammaS, "The angle"); q.Depth1 = Get(depth1, "The depth of the notch"); q.Front1 = Get(front1, "The length in front"); if (q.Step == StepKind.Double) { q.Depth2 = Get(depth2, "The depth at the heel"); q.Front2 = Get(front2, "The length in front of the heel"); } if (q.First != null) { q.Rows = Whole(rows, "The number of rows"); q.Columns = Whole(cols, "The number of columns"); q.A1 = Get(a1, "The distance along the strut"); q.A2 = Get(a2, "The distance across"); q.HoldUpright = upright.Checked; } return q; } if (k == JointKind.Tenon) { q.TenonB = Get(tenonB, "The width of the tenon"); q.TenonH = Get(tenonH, "The height of the tenon"); q.TenonL = Get(tenonL, "The length of the tenon"); q.Below = Any(below, "The cut below"); if (q.Below < 0) throw new ArgumentException("The cut below cannot be below 0."); q.First = null; return q; } if (q.First == null && k != JointKind.OnTop) throw new ArgumentException("Choose a fastener.");
            q.Columns = Whole(cols, "The number of columns"); q.A2 = Get(a2, "The distance across"); if (k == JointKind.Along) { q.Layout = (ScrewLayout)layout.SelectedIndex; q.Side = beside.Checked; q.Rows = Whole(rows, "The number of rows"); q.A1 = Get(a1, "The distance along"); q.Reach = Get(reach, "The length of the joint"); q.Angle = Get(angle, "The angle"); double c = Maybe(press, "The compression value"); q.Compression = double.IsNaN(c) ? 0 : c * 1000; return q; }
            if (k == JointKind.InclinedScrews) { q.Angle = Get(angle, "The angle"); double c = Maybe(press, "The compression value"); q.Compression = double.IsNaN(c) ? 0 : c * 1000; q.EndFactor = Get(endFactor, "The end distance"); return q; }
            q.Rows = Whole(rows, "The number of rows"); q.A1 = Get(a1, "The distance along the grain"); q.A3 = Get(a3, "The distance to the end"); q.Steel = Get(steel, "The steel thickness"); q.Gap = Any(gap, "The gap"); if (q.Gap < 0) throw new ArgumentException("The gap cannot be below 0."); q.Declared = Maybe(declared, "The design tension of bracket and anchor"); q.DeclaredSide = Maybe(declaredSide, "The design load sideways");
            if (k == JointKind.PlateInside || k == JointKind.Angles || k == JointKind.Hanger) { q.Second = pin2.SelectedItem as Fastener; q.Rows2 = Whole(rows2, "The number of rows in the receiving member"); q.Columns2 = Whole(cols2, "The number of columns in the receiving member"); q.Up2 = Get(up2, "The distance of the rows"); q.Side2 = Get(side2, "The distance of the columns"); }
            if (k == JointKind.OnTop) { q.Rest = Get(rest, "The length it rests on"); q.Behind = Any(behind, "The length behind the support"); q.Notch = Any(notch, "The notch depth"); q.NotchTo = Any(notchTo, "The distance from the reaction to the corner"); if (q.Behind < 0 || q.Notch < 0 || q.NotchTo < 0) throw new ArgumentException("Lengths at the support cannot be below 0."); }
            return q;
        }

        private List<JointForce> Now(List<string> notes)
        {
            if (Kind == JointKind.Bolts) return OnBolts(notes); if (source.SelectedIndex == 0 && First != null && model.HasForces && Kind != JointKind.Along) { List<JointForce> all = ConnectionCheckFunction.Forces(model, First, notes); if (all.Count == 0) throw new ArgumentException("The model has no combination with loads. Enter own values."); return all; }
            return new List<JointForce> { new JointForce { Name = "own values", V = Kind == JointKind.HoldDown ? 0 : Any(v, "The shear force"), N = Any(n, "The axial force"), Side = Any(sideways, "The force sideways"), Duration = (LoadDuration)duration.SelectedIndex } };
        }

        private void Changed()
        {
            ShowFields(); checks.Rows.Clear(); distances.Rows.Clear(); List<string> notes = new List<string>(model.Notes); string wrong = ""; double most = double.NaN; int open = 0, tooNear = 0; forces.Text = "";
            JointInput q = null; try
            {
                q = Input(); List<JointForce> all = Now(notes); JointResult picture; List<KeyValuePair<JointRow, JointForce>> worst = JointDesign.Worst(q, all, notes, out picture); Result = worst; checkedJoint = q; said = notes; JointForce main = worst.Where(x => x.Key.Row.Done && !x.Key.Distance).OrderByDescending(x => x.Key.Row.Eta).Select(x => x.Value).FirstOrDefault() ?? all[0];
                foreach (KeyValuePair<JointRow, JointForce> w in worst)
                {
                    CheckRow r = w.Key.Row; DataGridView g = w.Key.Distance ? distances : checks; string form = w.Key.Distance ? "0.#" : r.Ed < 10 ? "0.00" : "0.0"; int i = g.Rows.Add(r.Name, r.Done ? r.Clause : r.Note, r.Ed.ToString(form), r.Done ? r.Rd.ToString(w.Key.Distance ? "0.#" : r.Rd < 10 ? "0.00" : "0.0") : "", w.Key.Distance ? r.Eta <= 1.0000001 ? "ok" : "short" : r.Done ? (r.Eta >= 9.99 ? "over" : (r.Eta * 100).ToString("0") + " %") : "open"); g.Rows[i].Cells[4].Style.ForeColor = r.Done ? r.Eta > 1.0000001 ? Kit.Bad : r.Eta > 0.9 && !w.Key.Distance ? Kit.Warn : Kit.Ok : Kit.Edge;
                    string tip = w.Value.Name + ", " + DesignCombinations.Names[(int)w.Value.Duration].ToLowerInvariant() + (r.Note.Length > 0 ? ". " + r.Note : ""); foreach (DataGridViewCell c in g.Rows[i].Cells) c.ToolTipText = tip; if (!r.Done) open++; else if (w.Key.Distance) { if (r.Eta > 1.0000001) tooNear++; } else most = double.IsNaN(most) ? r.Eta : Math.Max(most, r.Eta);
                }
                checks.ClearSelection(); distances.ClearSelection(); notes.Insert(0, "Largest from " + main.Name + (Kind == JointKind.Bolts ? "." : Kind == JointKind.Along ? ": " + Math.Abs(main.N).ToString("0.0") + " kN/m along the joint." : ": V " + main.V.ToString("0.0") + " kN, N " + main.N.ToString("0.0") + " kN" + (Math.Abs(main.Side) < 0.05 ? "" : ", sideways " + Math.Abs(main.Side).ToString("0.0") + " kN") + ".")); Warn(q, notes); if (!double.IsNaN(picture.Kser)) notes.Add("Slip modulus of the " + (Kind == JointKind.Splice || Kind == JointKind.HoldDown || Kind == JointKind.SideBySide ? "fasteners" : "fasteners in the first member") + " together, K_ser: " + (picture.Kser / 1000).ToString("0") + " kN/mm.");
                string key = kind.SelectedIndex + "|" + UprightA + UprightB + slope.Text + skew.Text + gammaS.Text + many.Rows.Count; view.Show(JointScene.Of(q, picture, main), viewSet && key == shown && view.Moved); shown = key; viewSet = true;
            }
            catch (ArgumentException ex) { wrong = ex.Message; Result = null; if (q != null) view.Show(JointScene.Of(q, new JointResult(), new JointForce()), false); viewSet = false; }
            Stack.Show(near, distances.Rows.Count > 0); Stack.Show(distances, distances.Rows.Count > 0); Outcome = wrong.Length > 0 ? wrong : (double.IsNaN(most) ? "Nothing could be calculated. " : most > 1 ? "Too weak: " + (most * 100).ToString("0") + " % used. " : "Strong enough: " + (most * 100).ToString("0") + " % used. ") + (tooNear > 0 ? Kit.Count(tooNear, "distance is", "distances are") + " too small. " : "") + (open > 0 ? Kit.Count(open, "check is", "checks are") + " open." : ""); Said = string.Join(" ", notes); notice.Set(Said, Tone.Info); Stack.Show(notice, wrong.Length == 0);
        }

        private JointInput checkedJoint; private List<string> said = new List<string>();
        /// <summary>The report of what the window shows. shot: with the picture, turned as it is in the window.</summary>
        internal ReportPaper Paper(bool shot)
        {
            List<KeyValuePair<string, string>> told = new List<KeyValuePair<string, string>>(); if (joint.Items.Count > 0) told.Add(new KeyValuePair<string, string>("Place in the model", joint.Text)); foreach (KeyValuePair<Control, string> t in Taken()) told.Add(new KeyValuePair<string, string>(t.Value, Shown(t.Key) + (field[t.Key].Unit.Length > 0 ? " " + field[t.Key].Unit : "")));
            foreach (Tick t in new[] { crossed, both, drilled, drilled2, beside, upright }) if (Used(t) && t.Checked) told.Add(new KeyValuePair<string, string>(t.Text, "yes")); if (Kind == JointKind.Bolts) foreach (DataGridViewRow r in many.Rows) if (!r.IsNewRow) told.Add(new KeyValuePair<string, string>(Convert.ToString(r.Cells[0].Value), string.Join(", ", r.Cells.Cast<DataGridViewCell>().Skip(1).Take(7).Select((c, i) => many.Columns[i + 1].HeaderText + " " + c.Value))));
            return ConnectionReport.Build(kind.Text, checkedJoint, Result, told, said, shot ? ReportPaper.Shot(view) : null, model.Path);
        }
        private static string Shown(Control c) { Picker p = c as Picker; return p == null ? c.Text : Convert.ToString(p.SelectedItem); }
        private IEnumerable<KeyValuePair<Control, string>> Taken() { foreach (KeyValuePair<Control, Field> f in field) if (f.Key != kind && f.Key != joint && Used(f.Key) && Shown(f.Key).Trim().Length > 0) yield return new KeyValuePair<Control, string>(f.Key, f.Value.Text.ToLowerInvariant() == "material" ? f.Key == woodA ? "Material, first member" : "Material, receiving member" : f.Key == bA ? "Width, first member" : f.Key == hA ? "Depth, first member" : f.Value.Text); }

        /// <summary>The worst row of every check, for tests.</summary>
        internal List<KeyValuePair<JointRow, JointForce>> Result { get; private set; }
        internal void Choose(JointKind k) { kind.SelectedItem = Kinds.First(x => x.Kind == k); }
        internal void Own(string fax, string head, string tension, string compression) { pin.SelectedItem = OwnScrew; sFax.Text = fax; sFhead.Text = head; sFtens.Text = tension; if (compression != null) { crossed.Checked = true; press.Text = compression; } Tighten(); }
        internal void Notch(string depth) { notch.Text = depth; }
        internal void Sideways(string kN) { sideways.Text = kN; }
        internal void Sample(string depth, string shear, string end) { hA.Text = depth; v.Text = shear; endFactor.Text = end; }

        /// <summary>What the notes under the picture say, for the assistant.</summary>
        internal string Said { get; private set; }

        /// <summary>Sets the window up without showing it, for the assistant: start values of the window, then what was given. Returns the names this kind of joint has no use for.</summary>
        internal List<string> Fill(JointKind k, int line1, int line2, bool post1, bool post2, IDictionary<string, string> given)
        {
            Func<int, string, JointEnd> end = (l, what) => { JointEnd e = Ends.FirstOrDefault(x => x.End.LineId == l); if (e == null) throw new ArgumentException(what + ": line " + l + " does not end at this joint with a rectangular section."); return e; };
            if (line1 > 0) first.SelectedItem = end(line1, "line1"); else if (Ends.Count == 0) first.SelectedItem = post1 ? OwnPost : OwnBeam; if (line2 > 0) second.SelectedItem = end(line2, "line2"); else if (Ends.Count == 0) second.SelectedItem = post2 ? OwnPost : OwnBeam; if (line2 > 0 && line2 == line1) throw new ArgumentException("line1 and line2 are the same."); Choose(k);
            Dictionary<string, Control> box = new Dictionary<string, Control> { { "edition", edition }, { "V_kN", v }, { "N_kN", n }, { "side_kN", sideways }, { "declared_side_kN", declaredSide }, { "square_to_lower", upright }, { "end2_mm", endB }, { "next_joint_mm", nextAt }, { "joints_in_row", alike }, { "duration", duration }, { "width1_mm", bA }, { "depth1_mm", hA }, { "material1", woodA }, { "width2_mm", k == JointKind.Step ? hB : bB }, { "depth2_mm", k == JointKind.Step ? bB : hB }, { "material2", woodB }, { "slope_deg", slope }, { "skew_deg", skew }, { "slope2_deg", slope2 }, { "service_class", service }, { "gamma_M", gamma }, { "layout", layout }, { "side_by_side", beside }, { "screw_d_mm", sD }, { "screw_length_mm", sL }, { "screw_thread_mm", sThread }, { "screw_core_mm", sCore }, { "screw_head_mm", sHead }, { "screw_fax_N_mm2", sFax }, { "screw_fhead_N_mm2", sFhead }, { "screw_ftens_kN", sFtens }, { "screw_My_Nm", sMy }, { "fastener", pin }, { "fastener2", pin2 }, { "rows", rows }, { "columns", cols }, { "angle_deg", angle }, { "crossed", crossed }, { "compression_kN", press }, { "reach_mm", reach }, { "predrilled", drilled }, { "predrilled2", drilled2 }, { "both_sides", both }, { "steel_mm", steel }, { "gap_mm", gap }, { "declared_kN", declared }, { "rows2", rows2 }, { "columns2", cols2 }, { "bearing_mm", rest }, { "behind_mm", behind }, { "notch_mm", notch }, { "notch_to_mm", notchTo }, { "tenon_width_mm", tenonB }, { "tenon_height_mm", tenonH }, { "tenon_length_mm", tenonL }, { "below_mm", below }, { "step_at", step }, { "step_angle_deg", gammaS }, { "step_depth_mm", depth1 }, { "step_front_mm", front1 }, { "heel_depth_mm", depth2 }, { "heel_front_mm", front2 }, { "a1_mm", a1 }, { "a2_mm", a2 }, { "a3_mm", a3 }, { "up2_mm", up2 }, { "side2_mm", side2 } };
            if (given.ContainsKey("V_kN") || given.ContainsKey("N_kN") || given.ContainsKey("side_kN")) { source.SelectedIndex = 1; if (!given.ContainsKey("V_kN")) v.Text = "0"; if (!given.ContainsKey("N_kN")) n.Text = "0"; } string[] sizes = { "width1_mm", "depth1_mm", "material1", "width2_mm", "depth2_mm", "material2", "slope_deg", "layout", "side_by_side" }, near = { "a1_mm", "a2_mm", "a3_mm", "up2_mm", "side2_mm" }; bool own = given.Keys.Any(x => x.StartsWith("screw_")), before = false;
            string wide2, deep2, slant; given.TryGetValue("width2_mm", out wide2); given.TryGetValue("depth2_mm", out deep2); given2 = k == JointKind.Step ? new[] { deep2, wide2 } : new[] { wide2, deep2 }; if (given.TryGetValue("step_angle_deg", out slant)) gammaS.Text = slant;
            foreach (KeyValuePair<string, Control> b in box)
            {
                if (!before && !sizes.Contains(b.Key) && b.Key.StartsWith("screw_")) { Preset(); if (own) { if (given.ContainsKey("fastener")) throw new ArgumentException("Give fastener, or the values of an own screw, not both."); if (!pin.Items.Contains(OwnScrew)) throw new ArgumentException("This kind of joint takes no own screw."); pin.SelectedItem = OwnScrew; } before = true; }
                if (b.Key == "a1_mm" && k != JointKind.OnTop && k != JointKind.Tenon && k != JointKind.Step && k != JointKind.Along) Tighten(); string x; if (!given.TryGetValue(b.Key, out x)) continue; Tick t = b.Value as Tick; Picker p = b.Value as Picker; if (t != null) { t.Checked = x == "true"; continue; } if (p == null) { b.Value.Text = x; continue; }
                if (p == edition) p.SelectedIndex = x == "2004" ? 1 : 0; else if (p == duration) p.SelectedIndex = Array.IndexOf(new[] { "permanent", "long_term", "medium_term", "short_term", "instantaneous" }, x); else if (p == layout) p.SelectedIndex = Array.IndexOf(new[] { "straight", "inclined", "crossed" }, x); else if (p == step) p.SelectedIndex = Array.IndexOf(new[] { "front", "heel", "both" }, x); else if (p == service) p.SelectedIndex = int.Parse(x) - 1;
                else if (p == woodA || p == woodB) { TimberMaterial m = TimberMaterials.Find(wood, x); if (m == null) throw new ArgumentException(b.Key + ": no timber \"" + x + "\". Known: " + string.Join(", ", wood.Take(40).Select(w => w.Name)) + "."); p.SelectedItem = m; }
                else { Fastener f = Core.Fasteners.Find(p.Items.OfType<Fastener>(), x); if (f == null) throw new ArgumentException(b.Key + ": \"" + x + "\" is not a fastener for this kind of joint. Choose: " + string.Join(", ", p.Items.OfType<Fastener>().Select(i => i.Id)) + "."); p.SelectedItem = f; }
            }
            given2 = null; string lost = given.Keys.FirstOrDefault(g => box[g] is TextBox && box[g].Text != given[g]); if (lost != null) throw new InvalidOperationException(lost + " was replaced by " + box[lost].Text + ". Please report this.");
            Changed(); return given.Keys.Where(g => !Used(box[g])).ToList();
        }
        private static bool Used(Control c) { for (; c != null; c = c.Parent) if (!Stack.Shown(c)) return false; return true; }

        /// <summary>The joint in words: every field that counts, with its value.</summary>
        internal IEnumerable<string> Told()
        {
            yield return "Joint: " + kind.Text + (joint.Items.Count > 0 ? ", " + joint.Text : "") + "."; Func<Control, string> value = c => { Picker p = c as Picker; return p == null ? c.Text : Convert.ToString(p.SelectedItem); };
            List<string> all = new List<string>(); foreach (KeyValuePair<Control, Field> f in field) if (f.Key != kind && f.Key != joint && Used(f.Key) && value(f.Key).Trim().Length > 0) all.Add(f.Value.Text.ToLowerInvariant() == "material" ? (f.Key == woodA ? "first member of " : "receiving member of ") + value(f.Key) : f.Value.Text + " " + value(f.Key)); foreach (Tick t in new[] { crossed, both, drilled, drilled2, beside, upright }) if (Used(t) && t.Checked) all.Add(t.Text);
            yield return "Taken: " + string.Join("; ", all) + "."; if (Kind == JointKind.Bolts) foreach (DataGridViewRow r in many.Rows) if (!r.IsNewRow) yield return "Member: " + string.Join(", ", r.Cells.Cast<DataGridViewCell>().Take(8).Select((c, i) => i == 0 ? Convert.ToString(c.Value) : many.Columns[i].HeaderText + " " + c.Value)) + ".";
        }

        private void Warn(JointInput q, List<string> notes)
        {
            if (New && q.ServiceClass == 4 && Ends.Count > 0 && Ends.Max(e => e.ServiceClass) == 3) notes.Add("Service class 3 of the model is taken as class 4 of the 2025 edition, which has the values of the old class 3.");
            if (Kind == JointKind.Bolts) { foreach (TimberMaterial t in q.Layers.Select(l => TimberMaterials.Find(wood, l.M.Material)).Where(t => t != null && t.RhoGuessed).Distinct()) notes.Add("ρ_k of " + t.Name + " is taken as ρ_mean / 1.2 = " + t.RhoK.ToString("0") + " kg/m³."); if (node != null) NodeLayers.Of(Ends, notes); return; }
            if (First != null && Second != null && Kind != JointKind.Splice && Kind != JointKind.SplicePlates && Kind != JointKind.SpliceBoards && Kind != JointKind.HoldDown && Kind != JointKind.Along) { int more = Ends.Count(e => e != First && e != Second && !e.Through); if (more > 0) notes.Add(Kit.Count(more, "other member ends", "other members end") + " here. What they bring to the receiving member is not added."); }
            foreach (Fastener f in new[] { q.First, Kind == JointKind.PlateInside || Kind == JointKind.Angles || Kind == JointKind.Hanger ? q.Second : null }.Where(f => f != null && f.Unverified).Distinct()) notes.Add("The list marks " + f.Id + " as not checked yet: compare it with its approval."); foreach (TimberMaterial t in new[] { woodA.SelectedItem, q.B == null ? null : woodB.SelectedItem }.OfType<TimberMaterial>().Distinct()) { if (t.RhoGuessed) notes.Add("ρ_k of " + t.Name + " is taken as ρ_mean / 1.2 = " + t.RhoK.ToString("0") + " kg/m³."); if (t.Unverified) notes.Add("The list marks " + t.Name + " as not checked yet."); }
        }
    }
}
