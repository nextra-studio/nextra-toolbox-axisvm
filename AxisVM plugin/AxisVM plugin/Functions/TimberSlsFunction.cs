using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Ui;

/*
 * =====================================================================================
 * TIMBER SLS CHECK - AxisVM side
 * =====================================================================================
 *
 * 1. MEMBERS   Floor and Roof hold AxisVM line ids (beams / ribs). Selected lines that meet end to end in a
 *              straight line form one chain; each chain is split into spans at
 *              nodal supports and, optionally, at columns or connecting beams (doc §5.1). A span end that is not
 *              supported and has no other line attached is free: that span is a cantilever.
 * 2. LOADS     Load cases and AxisVM load groups (type, ψ0/ψ1/ψ2, exclusive), overridable per case; or existing
 *              AxisVM combinations (factors per case). The add-on never writes combinations (doc §6).
 * 3. RESULTS   IAxisVMDisplacements.GetLineDisplacementsByLoadCaseId per line and load case, global system,
 *              projected on the checked direction, relative to the span chord (or the cantilever root), in mm.
 * 4. CHECK     TimberSlsMath per span: every limit row for every combination, then vibration for Floor spans.
 * 5. VISUAL    A temporary drawing layer colours every span segment by its local utilisation.
 * =====================================================================================
 */

namespace AxisVM_plugin.Functions
{
    /// <summary>One straight span of a chain of lines.</summary>
    public class SpanInfo
    {
        public int Index;
        public string Group;                   // "Floor" / "Roof"
        public string Label;
        public int ChainId;
        public int SpansInChain;
        public List<int> Lines = new List<int>();
        public double Length;                  // m
        public bool Cantilever;                // set by the check: the reference that governed
        public bool FreeStart, FreeEnd;        // nothing holds that end
        public bool RootAtEnd;                 // cantilever with its root at End: result x runs from End
        public Vec Start, End;                 // geometric ends; x of geometry runs from Start
        public double E;                       // N/m²
        public double Iy, Iz;                  // m⁴
        public double Area, Width, Depth, Rho; // m², m, m, kg/m³
        public double KdefModel;               // 0 = not a timber line
        public int ServiceClass;               // 0 = unknown
        public string Material = "", Section = "";
        public ETimberType TimberType = ETimberType.ttOther;
        public bool IsTimber;
        public bool Rib;                       // on a surface that carries as well
        public bool Upright, OnWall;           // a post; lies on a wall over its length
        public int Carries;                    // beams that end on it between its ends
        public int StartNode, EndNode;
        /// <summary>The floor that belongs to it: joist or beam, width, spacing.</summary>
        public FloorField Field = new FloorField();
        /// <summary>One end is free: no span for a floor.</summary>
        public bool Free { get { return FreeStart || FreeEnd; } }

        public Vec PointAt(double x) { return Length > 0 ? Start + (x / Length) * (End - Start) : Start; }

        /// <summary>Geometric x (from Start) of a result position (from the root for a cantilever rooted at End).</summary>
        public double GeoX(double x) { return RootAtEnd ? Length - x : x; }
    }

    /// <summary>Small 3D vector for geometry.</summary>
    public struct Vec
    {
        public double X, Y, Z;
        public Vec(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static Vec operator -(Vec a, Vec b) { return new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static Vec operator *(double s, Vec a) { return new Vec(s * a.X, s * a.Y, s * a.Z); }
        public double Dot(Vec b) { return X * b.X + Y * b.Y + Z * b.Z; }
        public Vec Cross(Vec b) { return new Vec(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X); }
        public double Length { get { return Math.Sqrt(Dot(this)); } }
        public Vec Unit { get { double l = Length; return l > 0 ? (1 / l) * this : this; } }
    }

    /// <summary>Everything about one checked span.</summary>
    public class SpanResult
    {
        public SpanInfo Span;
        public SpanDeflections Defl;
        public GroupSettings Settings;
        public double Kdef;
        public string KdefNote;
        public DeckResult Deck;                // boards that work with the joist; null when they do not count
        public string DeckNote = "";
        public double LRep;
        public List<RowResult> Rows = new List<RowResult>();
        public RowResult Governing;
        public double DeflUc;
        public TimberSlsMath.Ec5VibResult Vib04;
        public TimberSlsMath.En2025Result Vib25;
        public double VibUc = double.NaN;
        public string VibNote = "";
        public string Error;
        public string VibField = "";           // the floor field used for vibration
        public string MassFrom = "";
        public readonly List<KeyValuePair<SlsLoadCase, double>> MassLoads = new List<KeyValuePair<SlsLoadCase, double>>();   // load case and kN on this span
        public TimberSlsMath.Ec5VibInput Vib04In;
        public TimberSlsMath.En2025Input Vib25In;
        public DeckJoist DeckJoist;
        public SpanType Type;
        public string Reference = "";          // which reference governed
        public double EiDeck;                  // extra (EI)_L of the floor, Nm²/m
        /// <summary>Beam without joists: the checks of a whole floor do not count, 9.3.2.2(6).</summary>
        public bool SingleBeam;
        public string Support1 = "", Support2 = "";   // the beams that carry the joists
        public List<string> Candidates = new List<string>();
        public double Uc { get { return Error != null ? double.NaN : Math.Max(DeflUc, double.IsNaN(VibUc) ? 0 : VibUc); } }

        public string Status
        {
            get
            {
                if (Error != null) return "Error";
                if (Vib04 != null && !Vib04.F1Above8 && DeflUc <= 1 && Vib04.Uc <= 1) return "f1 ≤ 8 Hz";
                return Uc <= 1.0 ? "OK" : "Fails";
            }
        }
    }

    public class SlsRun
    {
        public List<SpanResult> Spans = new List<SpanResult>();
        public List<SlsCombination> Combinations = new List<SlsCombination>();
        public Dictionary<int, SlsLoadCase> Cases = new Dictionary<int, SlsLoadCase>();
        public List<string> Notes = new List<string>();
        public TimberSlsSettings Settings;
    }

    /// <summary>A load case as read from AxisVM, before overrides.</summary>
    public class ModelLoadCase
    {
        public int Id;
        public string Name;
        public string Type;
        public SlsLoadCase Default;
    }

    public class ModelCombination
    {
        public int Id;
        public string Name;
        public ECombinationType Type;
        public string TypeName
        {
            get
            {
                switch (Type)
                {
                    case ECombinationType.ctSLSChar: return "SLS characteristic";
                    case ECombinationType.ctSLSFreq: return "SLS frequent";
                    case ECombinationType.ctSLSQuasi: return "SLS quasi-permanent";
                    case ECombinationType.ctOther: return "other";
                    default: return Type.ToString().Substring(2);
                }
            }
        }
        public bool IsSls { get { return TypeName.StartsWith("SLS"); } }
    }

    public static class TimberSlsFunction
    {
        public const string Title = "Timber SLS";
        public const string LayerName = "Timber SLS check (temporary)";
        private static TimberSlsForm openForm;

        private class HandleOwner : IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public HandleOwner(int handle) { Handle = new IntPtr(handle); }
        }

        /// <summary>Opens the window modeless, so members can be selected in AxisVM while it is open.</summary>
        public static int Execute(IAxisVMApplication app, int ownerHandle = 0)
        {
            try
            {
                IAxisVMModel model = app.Models.Item[1];
                if (model == null) return -1;
                if (openForm != null && !openForm.IsDisposed)
                {
                    openForm.Activate();
                    return 1;
                }
                TimberSlsBackend backend = new TimberSlsBackend(app, model);
                openForm = new TimberSlsForm(backend);
                if (ownerHandle != 0) openForm.Show(new HandleOwner(ownerHandle)); else openForm.Show();
                return 1;
            }
            catch (Exception ex)
            {
                Kit.Say(null, ModelScene.Icon("TimberSls"), Title, "Timber SLS stopped", ex.Message, Tone.Bad);
                return -1;
            }
        }
    }

    /// <summary>All COM access of the tool; the form only talks to this class.</summary>
    public class TimberSlsBackend
    {
        private readonly IAxisVMApplication app;
        private readonly IAxisVMModel model;
        private ModelTable table;
        /// <summary>The model in bulk; read once, and again with Renew.</summary>
        internal ModelTable Table { get { return table ?? (table = new ModelTable(model)); } }
        /// <summary>Forgets what was read: the model or its results may have changed.</summary>
        public void Renew() { table = null; turns.Clear(); }
        /// <summary>Tells what a long run is doing.</summary>
        public Action<string> Progress;
        public const string NoResults = "The model has no results. Run the linear static analysis in AxisVM, then the check again.";
        private void Tell(string what) { if (Progress != null) Progress(what); }

        public TimberSlsBackend(IAxisVMApplication app, IAxisVMModel model) { this.app = app; this.model = model; }

        public virtual string ModelPath { get { try { return model.FileName; } catch { return ""; } } }

        /// <summary>The settings of this model on this computer; the window previews replace both.</summary>
        public virtual TimberSlsSettings LoadSettings() { return TimberSlsSettings.Load(ModelPath); }
        public virtual string SaveSettings(TimberSlsSettings st) { return st.Save(ModelPath); }

        /// <summary>A line with its section for the 3D view; null when it is not in the model any more.</summary>
        internal virtual Bar3 Bar(int lineId)
        {
            ModelTable t = Table; if (!t.Has(lineId)) return null; SectionRow c = t.SectionOf(t.Section[lineId]); int a = t.A[lineId], b = t.B[lineId];
            Bar3 bar = new Bar3(lineId, new System.Windows.Media.Media3D.Point3D(t.X[a], t.Y[a], t.Z[a]), new System.Windows.Media.Media3D.Point3D(t.X[b], t.Y[b], t.Z[b])); bar.Width = c.Width > 0 ? c.Width : 0.02; bar.Depth = c.Depth > 0 ? c.Depth : 0.02;
            bar.Tip = (t.Type[lineId] == ELineType.ltRib ? "Rib " : "Beam ") + lineId + "\n" + (c.Name.Length > 0 ? c.Name + "\n" : "") + t.Length(lineId).ToString("0.00") + " m"; return bar;
        }

        // ------------------------------------------------------------------
        // Selection
        // ------------------------------------------------------------------

        /// <summary>Selected timber beam / rib lines, including every line of every selected member.</summary>
        public virtual List<int> SelectedLines(out int skipped, bool renew = true)
        {
            skipped = 0; if (renew) Renew();
            List<int> ids = new List<int>();
            HashSet<int> seen = new HashSet<int>();
            try
            {
                Array arr;
                if (model.Lines.SelCount > 0 && model.Lines.GetSelectedItemIds(out arr) > 0 && arr != null)
                    foreach (object o in arr) { int id = Convert.ToInt32(o); if (seen.Add(id)) ids.Add(id); }
            }
            catch { }
            try
            {
                Array arr;
                if (model.Members.SelCount > 0 && model.Members.GetSelectedItemIds(out arr) > 0 && arr != null)
                    foreach (object o in arr)
                    {
                        Array lines;
                        model.Members.Item[Convert.ToInt32(o)].GetLines(out lines);
                        if (lines != null) foreach (object l in lines) { int id = Convert.ToInt32(l); if (seen.Add(id)) ids.Add(id); }
                    }
            }
            catch { }
            List<int> beams = new List<int>();
            foreach (int id in ids)
            {
                if (Table.IsMember(id) && IsTimber(id)) beams.Add(id); else skipped++;
            }
            return beams;
        }

        private bool IsTimber(int line) { return Table.MaterialOf(Table.Material[line]).Timber; }
        /// <summary>The lines of a group that are of timber; steel and concrete are left out. Lines that are gone stay in, for the note about them.</summary>
        private List<int> TimberOf(List<int> lines, List<string> notes)
        {
            List<int> timber = lines.Where(l => !Table.Has(l) || IsTimber(l)).ToList(); int other = lines.Count - timber.Count;
            if (other > 0) notes.Add(Kit.Count(other, "line is", "lines are") + " not of timber and left out."); return timber;
        }

        /// <summary>A short description of a line for the member lists.</summary>
        public virtual string Describe(int lineId)
        {
            try
            {
                SpanInfo tmp = new SpanInfo();
                if (!Table.Has(lineId)) return "Line " + lineId + " (not found)";
                ReadSection(lineId, tmp);
                return "Line " + lineId + "   L = " + TimberSlsMath.Num(Table.Length(lineId), 3) + " m   " + tmp.Material + "  " + tmp.Section;
            }
            catch { return "Line " + lineId + " (not found)"; }
        }

        /// <summary>Length, material, section, kdef and service class of a line for the member table.</summary>
        public virtual string[] LineCells(int lineId)
        {
            try
            {
                SpanInfo tmp = new SpanInfo();
                if (!Table.Has(lineId)) return new[] { "-", "(not found)", "", "", "" };
                ReadSection(lineId, tmp);
                return new[] { TimberSlsMath.Num(Table.Length(lineId), 3), tmp.Material, tmp.Section, tmp.KdefModel > 0 ? TimberSlsMath.Num(tmp.KdefModel, 2) : "-",
                    tmp.ServiceClass > 0 ? tmp.ServiceClass.ToString() : "-" };
            }
            catch { return new[] { "-", "(not found)", "", "", "" }; }
        }

        public virtual void Select(IEnumerable<int> lineIds)
        {
            try
            {
                model.Nodes.SelectAll(ELongBoolean.lbFalse);
                model.Lines.SelectAll(ELongBoolean.lbFalse);
                model.Members.SelectAll(ELongBoolean.lbFalse);
                // a member is one call where its lines are twenty
                HashSet<int> members = new HashSet<int>(); List<int> all = lineIds.Distinct().ToList(); foreach (int l in all) { int m = Table.Has(l) ? Table.Member[l] : 0; if (m > 0) members.Add(m); else model.Lines.set_Selected(l, ELongBoolean.lbTrue); }
                foreach (int m in members) model.Members.set_Selected(m, ELongBoolean.lbTrue);
                model.Refresh();
            }
            catch (Exception ex)
            {
                Kit.Say(null, ModelScene.Icon("TimberSls"), TimberSlsFunction.Title, "The selection could not be changed", ex.Message, Tone.Warn);
            }
        }

        // ------------------------------------------------------------------
        // Loads
        // ------------------------------------------------------------------

        /// <summary>Load cases with defaults from their AxisVM load groups (doc §6). Vibration and special cases are left out.</summary>
        public virtual List<ModelLoadCase> ReadLoadCases()
        {
            List<ModelLoadCase> list = new List<ModelLoadCase>();
            IAxisVMLoadCases cases = model.LoadCases;
            for (int i = 1; i <= cases.Count; i++)
            {
                ELoadCaseType type;
                string name;
                try { type = cases.get_LoadCaseType(i); name = cases.get_Name(i); } catch { continue; }
                if (type == ELoadCaseType.lctVibration || type == ELoadCaseType.lctInfluenceLine || type == ELoadCaseType.lctDynamic ||
                    type == ELoadCaseType.lctPushOver || type == ELoadCaseType.lctCFD) continue;

                SlsLoadCase d = new SlsLoadCase { Id = i, Name = name, Role = LoadRole.Variable, Group = name, Psi0 = 1, Psi1 = 1, Psi2 = 1 };
                int gid = 0;
                try { gid = cases.get_GroupID(i); } catch { }
                if (gid > 0)
                {
                    try
                    {
                        IAxisVMLoadGroup g = model.LoadGroups.Item[gid];
                        d.Group = g.Name;
                        d.Exclusive = g.CombinationType == EGroupCombinationType.gctExclusive;
                        d.Psi0 = g.Psi0; d.Psi1 = g.Psi1; d.Psi2 = g.Psi2;
                        switch (g.LoadGroupType)
                        {
                            case ELoadGroupType.lgtPermanent: d.Role = LoadRole.Permanent; d.Psi0 = d.Psi1 = d.Psi2 = 1; break;
                            case ELoadGroupType.lgtIncidental: d.Role = LoadRole.Variable; d.Imposed = true; break;
                            case ELoadGroupType.lgtSnow: case ELoadGroupType.lgtWind: d.Role = LoadRole.Variable; break;
                            default: d.Role = LoadRole.Ignore; break;
                        }
                    }
                    catch { }
                }
                else if (type == ELoadCaseType.lctSelfWeight)
                {
                    d.Role = LoadRole.Permanent; d.Group = "Self-weight";
                }
                else d.Role = LoadRole.Ignore;   // no group: the user decides
                if (type == ELoadCaseType.lctSeismic || type == ELoadCaseType.lctManualSeismic || type == ELoadCaseType.lctFire ||
                    type == ELoadCaseType.lctImperfection || type == ELoadCaseType.lctLocalImperfection) d.Role = LoadRole.Ignore;
                d.Mass = MassShare.Of(d);
                list.Add(new ModelLoadCase { Id = i, Name = name, Type = type.ToString().Substring(3), Default = d });
            }
            return list;
        }

        public virtual List<ModelCombination> ReadCombinations()
        {
            List<ModelCombination> list = new List<ModelCombination>();
            try
            {
                IAxisVMLoadCombinations combos = model.LoadCombinations;
                for (int i = 1; i <= combos.Count; i++)
                {
                    ModelCombination c = new ModelCombination { Id = i };
                    try { c.Name = combos.get_Name(i); } catch { c.Name = "Combination " + i; }
                    try { c.Type = combos.get_CombinationType(i); } catch { c.Type = ECombinationType.ctOther; }
                    list.Add(c);
                }
            }
            catch { }
            return list;
        }

        /// <summary>Factors of an AxisVM combination per load case.</summary>
        public bool ReadCombinationFactors(int id, out List<int> caseIds, out List<double> factors)
        {
            caseIds = new List<int>();
            factors = new List<double>();
            try
            {
                Array f, c;
                if (model.LoadCombinations.GetCombination(id, out f, out c) <= 0 || f == null || c == null) return false;
                int fo = f.GetLowerBound(0), co = c.GetLowerBound(0);
                for (int i = 0; i < Math.Min(f.Length, c.Length); i++)
                {
                    caseIds.Add(Convert.ToInt32(c.GetValue(co + i)));
                    factors.Add(Convert.ToDouble(f.GetValue(fo + i)));
                }
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // Geometry: chains and spans (doc §5.1)
        // ------------------------------------------------------------------

        private Vec Node(int id) { ModelTable t = Table; return id >= 1 && id <= t.Nodes ? new Vec(t.X[id], t.Y[id], t.Z[id]) : new Vec(); }
        private int[] Ends(int lineId) { ModelTable t = Table; if (!t.Has(lineId)) throw new InvalidOperationException("Line " + lineId + " is not in the model any more."); return new[] { t.A[lineId], t.B[lineId] }; }
        private List<int> NodeLines(int nodeId) { return Table.LinesAt(nodeId).ToList(); }

        internal string SectionOf(int lineId) { SpanInfo s = new SpanInfo(); ReadSection(lineId, s); return s.Section; }

        /// <summary>Adds the beams and ribs that go straight on from the given lines; returns how many.</summary>
        internal int AddContinuing(List<int> lines)
        {
            HashSet<int> have = new HashSet<int>(lines); int was = lines.Count;
            for (int i = 0; i < lines.Count; i++)
                foreach (int n in Ends(lines[i]))
                {
                    Vec d = (Node(Other(lines[i], n)) - Node(n)).Unit;
                    foreach (int o in NodeLines(n).Where(o => !have.Contains(o)).ToList())
                    {
                        if (Table.IsMember(o) && (Node(Other(o, n)) - Node(n)).Unit.Dot(d) < -0.9995) { have.Add(o); lines.Add(o); }
                    }
                }
            return lines.Count - was;
        }

        /// <summary>Material, section, E, I and timber data of a line.</summary>
        private void ReadSection(int lineId, SpanInfo s)
        {
            ModelTable t = Table; if (!t.Has(lineId)) return; MaterialRow m = t.MaterialOf(t.Material[lineId]); SectionRow c = t.SectionOf(t.Section[lineId]);
            s.KdefModel = t.Kdef[lineId]; s.ServiceClass = t.ServiceClass[lineId];
            s.Material = m.Name; s.Rho = m.Rho; s.E = m.E; s.IsTimber = m.Timber; s.TimberType = m.Kind;
            s.Section = c.Name; s.Iy = c.Iy; s.Iz = c.Iz; s.Area = c.A; s.Width = c.Width; s.Depth = c.Depth;
        }

        /// <summary>Chains of the given lines, split into spans (doc §5.1).</summary>
        public List<SpanInfo> BuildSpans(IList<int> lineIds, string group, GeneralSettings gs, List<string> notes)
        {
            List<SpanInfo> spans = new List<SpanInfo>();
            HashSet<int> set = new HashSet<int>(lineIds.Where(Table.Has));
            HashSet<int> supported = Table.Supported;
            Dictionary<int, List<int>> atNode = new Dictionary<int, List<int>>();   // node -> selected lines
            foreach (int l in set)
                foreach (int n in Ends(l))
                {
                    List<int> list;
                    if (!atNode.TryGetValue(n, out list)) atNode[n] = list = new List<int>();
                    list.Add(l);
                }

            // A line goes on in the line straight ahead, whatever else ends at that node: a main beam is not cut by its joists
            // (AxisVM gives every line its own design member, so members do not decide this)
            Func<int, int, HashSet<int>, int> ahead = (a, node, taken) =>
            {
                if (gs.SpanMode == SpanMode.EachLine) return 0; Vec da = (Node(Other(a, node)) - Node(node)).Unit;
                foreach (int b in atNode[node]) if (b != a && !taken.Contains(b) && da.Dot((Node(Other(b, node)) - Node(node)).Unit) < -0.9995) return b; return 0;
            };

            HashSet<int> used = new HashSet<int>();
            int chainId = 0, posts = 0, gone = 0, loose = 0; string looseNames = "";
            foreach (int start in lineIds)
            {
                if (!Table.Has(start)) { gone++; continue; }
                if (used.Contains(start)) continue;
                // Walk back to one end of the chain
                int first = start, firstNode = Ends(start)[0];
                HashSet<int> guard = new HashSet<int> { start };
                while (true)
                {
                    int nxt = ahead(first, firstNode, guard); if (nxt == 0 || used.Contains(nxt)) break;
                    guard.Add(nxt);
                    firstNode = Other(nxt, firstNode);
                    first = nxt;
                }
                // Walk forward collecting lines and nodes
                List<int> chainLines = new List<int>();
                List<int> chainNodes = new List<int> { firstNode };
                int cur = first, node = firstNode;
                while (true)
                {
                    chainLines.Add(cur);
                    used.Add(cur);
                    node = Other(cur, node);
                    chainNodes.Add(node);
                    int nxt = ahead(cur, node, used); if (nxt == 0) break;
                    cur = nxt;
                }
                chainId++;

                Vec dir = (Node(chainNodes[chainNodes.Count - 1]) - Node(chainNodes[0])).Unit; bool upright = Math.Abs(dir.Z) > 0.985; HashSet<int> own = new HashSet<int>(chainLines);
                if (upright && gs.SkipUpright) { posts++; chainId--; continue; }
                int last = chainNodes.Count - 1; bool[] cut = new bool[last + 1], wall = new bool[last + 1]; int[] holds = new int[last + 1]; SectionRow mine = Table.SectionOf(Table.Section[chainLines[0]]); double stiff = mine.Iy * Table.MaterialOf(Table.Material[chainLines[0]]).E;
                for (int i = 0; i <= last; i++)
                {
                    int n = chainNodes[i]; if (supported.Contains(n)) { cut[i] = true; continue; }
                    foreach (int o in Table.LinesAt(n))
                    {
                        if (own.Contains(o)) continue; ELineType t = Table.Type[o]; Vec od = (Node(Other(o, n)) - Node(n)).Unit; bool bar = t == ELineType.ltBeam || t == ELineType.ltRib || t == ELineType.ltTruss;
                        if (upright) { if (bar && Math.Abs(od.Z) < 0.985 && gs.SplitAtBeams) cut[i] = true; continue; }
                        // only what stands below a beam holds it; what stands on it is a load
                        if (od.Z < -0.2 && bar) { if (gs.SplitAtColumns) cut[i] = true; continue; }
                        if (od.Z < -0.985 && t != ELineType.ltSpring) { wall[i] = true; continue; }
                        if (!bar || t == ELineType.ltTruss || od.Z > 0.2) continue;
                        SectionRow c = Table.SectionOf(Table.Section[o]); double their = c.Iy * Table.MaterialOf(Table.Material[o]).E; bool through = Table.LinesAt(n).Any(x => x != o && !own.Contains(x) && Table.IsMember(x) && (Node(Other(x, n)) - Node(n)).Unit.Dot(od) < -0.9995);
                        // two beams cross: the stiffer one carries. A beam that ends here is held by this one.
                        if (through && their > 1.2 * stiff) { if (gs.SplitAtBeams) cut[i] = true; } else if (!through || stiff > 1.2 * their) { if (RunLength(o, n) > JoistField.MostSpacing + 0.05) holds[i]++; }
                    }
                }
                // a wall below one place is a support there; a wall below many places in a row is a wall under the beam
                bool[] along = new bool[last + 1];
                if (gs.SplitAtColumns) for (int i = 0; i <= last; i++)
                    {
                        if (!wall[i]) continue; int e = i; while (e < last && wall[e + 1]) e++;
                        if (e - i >= 2) { cut[i] = cut[e] = true; for (int k = i; k < e; k++) along[k] = true; } else for (int k = i; k <= e; k++) cut[k] = true; i = e;
                    }
                Func<int, bool> isFree = n => !supported.Contains(n) && Table.LinesAt(n).All(x => own.Contains(x));

                List<int> cuts = new List<int> { 0 };
                for (int i = 1; i < last; i++) if (cut[i]) cuts.Add(i);
                cuts.Add(last);
                int nSpans = cuts.Count - 1;
                bool freeStart = isFree(chainNodes[0]), freeEnd = isFree(chainNodes[chainNodes.Count - 1]);
                if (nSpans == 1 && freeStart && freeEnd)
                {
                    if (loose++ < 5) looseNames += (looseNames.Length > 0 ? "; " : "") + string.Join(", ", chainLines);
                    continue;
                }

                for (int k = 0; k < nSpans; k++)
                {
                    SpanInfo s = new SpanInfo { Group = group, ChainId = chainId, SpansInChain = nSpans, FreeStart = k == 0 && freeStart, FreeEnd = k == nSpans - 1 && freeEnd, Upright = upright, OnWall = along[cuts[k]], StartNode = chainNodes[cuts[k]], EndNode = chainNodes[cuts[k + 1]] };
                    for (int i = cuts[k] + 1; i < cuts[k + 1]; i++) s.Carries += holds[i];
                    for (int i = cuts[k]; i < cuts[k + 1]; i++) s.Lines.Add(chainLines[i]);
                    Vec a = Node(chainNodes[cuts[k]]), b = Node(chainNodes[cuts[k + 1]]);
                    s.Start = a;
                    s.End = b;
                    s.Length = (b - a).Length;
                    ReadSection(s.Lines[0], s);
                    s.Rib = s.Lines.Any(l => Table.Type[l] == ELineType.ltRib);
                    s.Label = (s.Lines.Count == 1 ? "L" + s.Lines[0] : "L" + s.Lines[0] + "–L" + s.Lines[s.Lines.Count - 1]) +
                              (nSpans > 1 ? " (span " + (k + 1) + "/" + nSpans + ")" : "");
                    spans.Add(s);
                }
            }
            if (loose > 0) notes.Add(group + ": line(s) " + looseNames + (loose > 5 ? " and " + (loose - 5) + " more" : "") + " have no support or connection at either end and were skipped.");
            if (posts > 0) notes.Add(group + ": " + Kit.Count(posts, "upright member was", "upright members were") + " left out (1 Members, Upright members).");
            if (gone > 0) notes.Add(group + ": " + Kit.Count(gone, "line is", "lines are") + " not in the model any more. Add the members again.");
            return spans;
        }

        /// <summary>Length of a beam from this node away, over all its pieces in one line.</summary>
        private double RunLength(int line, int node)
        {
            double l = 0; Vec d = (Node(Other(line, node)) - Node(node)).Unit;
            for (int guard = 0; guard < 500; guard++) { l += Table.Length(line); node = Other(line, node); int next = Table.LinesAt(node).FirstOrDefault(x => x != line && Table.IsMember(x) && (Node(Other(x, node)) - Node(node)).Unit.Dot(d) > 0.9995); if (next == 0) break; line = next; }
            return l;
        }

        /// <summary>Joist or beam, floor width and spacing of every span, from the beams beside it.</summary>
        public virtual void FindFields(List<SpanInfo> spans, TimberSlsSettings st)
        {
            ModelTable t = Table; VibrationSettings v = st.Vibration.InUse(); bool typed = v.FieldFrom == FieldSource.Typed; List<FieldLine> beside = new List<FieldLine>(); Func<int, int[]> slabs = l => new[] { t.Domain1[l], t.Domain2[l] }.Where(d => d > 0).ToArray();
            for (int l = 1; l <= t.Lines; l++) if (t.IsMember(l)) { Vec a = Node(t.A[l]), b = Node(t.B[l]); if (Math.Abs((b - a).Unit.Z) < 0.985) beside.Add(new FieldLine { A = new[] { a.X, a.Y, a.Z }, B = new[] { b.X, b.Y, b.Z }, Slabs = slabs(l) }); }
            foreach (int d in spans.SelectMany(s => s.Lines.SelectMany(slabs)).Distinct()) t.SlabOf(d);
            System.Threading.Tasks.Parallel.ForEach(spans, s =>
            {
                int[] on = s.Lines.SelectMany(slabs).Distinct().ToArray(); FloorField f = s.Field = JoistField.Look(new[] { s.Start.X, s.Start.Y, s.Start.Z }, new[] { s.End.X, s.End.Y, s.End.Z }, on, beside); VibOverride ov = st.VibFor(s.Lines);
                Action<string> no = why => { f.Role = FloorRole.None; f.Why = why; };
                if (s.Upright) no("upright"); else if (Math.Abs((s.End - s.Start).Unit.Z) > 0.1) no("slopes"); else if (s.OnWall || on.Length > 0 && on.All(d => !t.SlabOf(d).Level)) no("part of a wall"); else JoistField.Decide(f, s.Length, s.Carries);
                if (typed && f.Role != FloorRole.None) f.Role = FloorRole.Joist; double w = ov == null ? double.NaN : ov.Width, e = ov == null ? double.NaN : ov.Spacing; if (typed) { w = VibOverride.Or(w, v.Width); e = VibOverride.Or(e, v.Spacing); }
                JoistField.Take(f, ov == null ? FloorRole.Auto : ov.Role, w, e, v.Spacing);
                // across the beams: the board that the model has as a domain
                foreach (int d in on) { SlabRow b = t.SlabOf(d); if (!b.Level || !(b.T > 0) || b.Material.Kind == ETimberType.ttCLT) continue; double ei = Math.Min(b.Material.Ex, b.Material.Ey > 0 ? b.Material.Ey : b.Material.Ex) * b.T * b.T * b.T / 12; if (ei > 0 && !(ei >= f.Across)) { f.Across = ei; f.AcrossFrom = "the board in the model, " + (1000 * b.T).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mm " + b.Material.Name; } }
                double given = ov == null ? double.NaN : ov.EiT; if (typed && double.IsNaN(given)) given = v.EiTransverse; if (!double.IsNaN(given)) { f.Across = given; f.AcrossFrom = "typed"; } else if (double.IsNaN(f.Across)) { f.Across = v.EiTransverse; f.AcrossFrom = "usual value, no board in the model"; }
            });
        }

        /// <summary>What a load case puts on the floor of a rib, kN/m² downwards; NaN: nothing that can be read per m².</summary>
        private double OnSlab(SpanInfo s, int caseId, out bool part)
        {
            SlabLoads q = Table.LoadsOnSlabs(caseId); part = false; double sum = 0; int n = 0; bool any = false;
            foreach (int d in s.Lines.SelectMany(l => new[] { Table.Domain1[l], Table.Domain2[l] }).Where(d => d > 0 && Table.SlabOf(d).Level).Distinct())
            {
                n++; double down; if (q.Down.TryGetValue(d, out down)) { sum += down; any = true; } SlabRow b = Table.SlabOf(d); if (q.Own.Contains(d)) { sum += b.T * b.Material.Rho * 9.81 / 1000; any = true; } if (q.Left.Contains(d)) part = true;
            }
            double all = n > 0 ? sum / n : 0; if (s.Lines.Any(l => q.RibOwn.Contains(l) || q.RibOwn.Contains(Table.Member[l]))) { all += s.Area * s.Rho * 9.81 / 1000 / s.Field.Each; any = true; }
            return any ? all : double.NaN;
        }

        private int Other(int lineId, int node) { int[] e = Ends(lineId); return e[0] == node ? e[1] : e[0]; }

        // ------------------------------------------------------------------
        // Results (doc §5.1)
        // ------------------------------------------------------------------

        /// <summary>Global displacement records of a line for one load case; null when there are none.</summary>
        private Tuple<double[], RDisplacementValues[]> LineDisp(int lineId, int caseId)
        {
            LineValues<RDisplacementValues> all = Table.Moves(caseId); double[] x; RDisplacementValues[] v; return all != null && all.Of(lineId, out x, out v) ? Tuple.Create(x, v) : null;
        }

        /// <summary>Unit vector of the checked component for a span (doc settings: Direction).</summary>
        private static Vec Direction(SpanInfo s, DeflectionDirection mode)
        {
            Vec t = (s.End - s.Start).Unit;
            Vec z = new Vec(0, 0, 1);
            if (mode == DeflectionDirection.GlobalZ) return z;
            Vec n = z - z.Dot(t) * t;                  // normal in the vertical plane
            if (n.Length < 1e-6) n = new Vec(1, 0, 0) - t.X * t;   // vertical member: any horizontal normal
            n = n.Unit;
            return mode == DeflectionDirection.Lateral ? t.Cross(n).Unit : n;
        }

        /// <summary>Absolute deflection lines of a span (x from Start), with the end slopes for the tangent reference.</summary>
        public class AbsoluteDeflections
        {
            public double[] X = new double[0];
            public Dictionary<int, double[]> W = new Dictionary<int, double[]>();
            public Dictionary<int, double> Slope0 = new Dictionary<int, double>(), SlopeL = new Dictionary<int, double>();

            public void Scale(double f)
            {
                foreach (int k in W.Keys.ToList()) W[k] = W[k].Select(v => v * f).ToArray();
                foreach (int k in Slope0.Keys.ToList()) Slope0[k] *= f;
                foreach (int k in SlopeL.Keys.ToList()) SlopeL[k] *= f;
            }
        }

        /// <summary>
        /// Deflection of a span per load case in mm, positive along −direction (downward for floors), absolute (not
        /// yet relative). Cases without results are listed in <paramref name="missing"/>.
        /// </summary>
        public AbsoluteDeflections ReadAbsolute(SpanInfo s, IEnumerable<int> caseIds, GeneralSettings gs, out List<int> missing)
        {
            missing = new List<int>();
            AbsoluteDeflections ad = new AbsoluteDeflections();
            Vec dir = Direction(s, gs.Direction);
            Vec t = (s.End - s.Start).Unit;
            List<double> xs = null;
            foreach (int c in caseIds)
            {
                List<KeyValuePair<double, RDisplacementValues>> pts = new List<KeyValuePair<double, RDisplacementValues>>();
                bool ok = true;
                foreach (int lineId in s.Lines)
                {
                    Tuple<double[], RDisplacementValues[]> d = LineDisp(lineId, c);
                    if (d == null) { ok = false; break; }
                    int[] e = Ends(lineId);
                    Vec p0 = Node(e[0]), p1 = Node(e[1]);
                    double len = (p1 - p0).Length;
                    for (int i = 0; i < d.Item1.Length; i++)
                    {
                        Vec p = len > 0 ? p0 + (d.Item1[i] / len) * (p1 - p0) : p0;
                        pts.Add(new KeyValuePair<double, RDisplacementValues>((p - s.Start).Dot(t), d.Item2[i]));
                    }
                }
                if (!ok || pts.Count < 2) { missing.Add(c); continue; }
                pts.Sort((a, b) => a.Key.CompareTo(b.Key));
                // Drop duplicates at shared nodes and points outside the span
                List<KeyValuePair<double, RDisplacementValues>> clean = new List<KeyValuePair<double, RDisplacementValues>>();
                foreach (var p in pts)
                {
                    if (p.Key < -1e-6 || p.Key > s.Length + 1e-6) continue;
                    if (clean.Count > 0 && Math.Abs(clean[clean.Count - 1].Key - p.Key) < 1e-6) continue;
                    clean.Add(p);
                }
                if (clean.Count < 2) { missing.Add(c); continue; }
                if (xs == null) xs = FineGrid(clean.Select(p => Math.Max(0, Math.Min(s.Length, p.Key))).ToList(), s.Length);
                ad.W[c] = Resample(clean, xs, dir, t);
                // dw/dx (mm/m) from the end rotations: u = phi x (x t), w = -u.dir
                RDisplacementValues r0 = clean[0].Value, rL = clean[clean.Count - 1].Value;
                ad.Slope0[c] = -new Vec(r0.Fx, r0.Fy, r0.Fz).Cross(t).Dot(dir) * 1000.0;
                ad.SlopeL[c] = -new Vec(rL.Fx, rL.Fy, rL.Fz).Cross(t).Dot(dir) * 1000.0;
            }
            ad.X = xs == null ? new double[0] : xs.ToArray();
            return ad;
        }

        public enum Reference { Span, RootStart, RootEnd }

        /// <summary>
        /// AxisVM analyses timber with E_mean/(1+kdef); its displacements times 1/(1+kdef of the line) are the
        /// instantaneous ones at E_mean (setting AxisStiffness).
        /// </summary>
        public static double AxisFactor(SpanInfo s, GeneralSettings gs)
        {
            if (gs.AxisStiffness == AxisStiffness.Off || !s.IsTimber || s.KdefModel <= 0) return 1.0;
            return 1.0 / (1.0 + s.KdefModel);
        }

        /// <summary>
        /// The relative deflection lines for one reference (doc §5.1): Span = minus the chord between both ends
        /// (middle relative); RootStart / RootEnd = cantilever relative to that end (x then runs from the root).
        /// </summary>
        public static SpanDeflections Relative(SpanInfo s, AbsoluteDeflections ad, Reference reference, CantileverReference cref)
        {
            SpanDeflections sd = new SpanDeflections { Length = s.Length, Cantilever = reference != Reference.Span };
            sd.X = reference == Reference.RootEnd ? ad.X.Select(x => s.Length - x).Reverse().ToArray() : (double[])ad.X.Clone();
            foreach (var kv in ad.W)
            {
                double[] w = kv.Value;
                if (reference == Reference.Span) { sd.W[kv.Key] = TimberSlsMath.RelativeToChord(ad.X, w); continue; }
                double[] wr = reference == Reference.RootEnd ? w.Reverse().ToArray() : w;
                double slope = 0;
                if (cref == CantileverReference.RootTangent)
                    slope = reference == Reference.RootEnd ? -ad.SlopeL[kv.Key] : ad.Slope0[kv.Key];
                sd.W[kv.Key] = TimberSlsMath.RelativeToRoot(sd.X, wr, slope);
            }
            return sd;
        }

        /// <summary>Root of a cantilever from the deflection: the end that moves least (sum over the load cases).</summary>
        public static Reference CantileverRoot(AbsoluteDeflections ad)
        {
            double a = 0, b = 0;
            foreach (double[] w in ad.W.Values) { if (w.Length == 0) continue; a += Math.Abs(w[0]); b += Math.Abs(w[w.Length - 1]); }
            return a <= b ? Reference.RootStart : Reference.RootEnd;
        }

        /// <summary>The result sections plus 40 equal divisions, so a peak between sections is not missed.</summary>
        private static List<double> FineGrid(List<double> sections, double length)
        {
            List<double> all = new List<double>(sections);
            for (int i = 0; i <= 40; i++) all.Add(length * i / 40.0);
            all.Sort();
            List<double> r = new List<double>();
            foreach (double x in all) if (r.Count == 0 || x - r[r.Count - 1] > 1e-6) r.Add(x);
            return r;
        }

        /// <summary>
        /// w = −(u·dir)·1000 at the target positions. Between result sections the deflection is interpolated with
        /// cubic Hermite polynomials from the displacement and the slope (from the section rotation, dw/dx =
        /// −(φ × t)·dir), which recovers the peak of a continuous span to well below 1 %.
        /// </summary>
        private static double[] Resample(List<KeyValuePair<double, RDisplacementValues>> pts, List<double> xs, Vec dir, Vec t)
        {
            double[] px = pts.Select(p => p.Key).ToArray();
            double[] pw = pts.Select(p => -(p.Value.ex * dir.X + p.Value.ey * dir.Y + p.Value.ez * dir.Z) * 1000.0).ToArray();
            double[] ps = pts.Select(p => -new Vec(p.Value.Fx, p.Value.Fy, p.Value.Fz).Cross(t).Dot(dir) * 1000.0).ToArray();
            double[] r = new double[xs.Count];
            for (int i = 0; i < xs.Count; i++)
            {
                double x = xs[i];
                int k = Array.BinarySearch(px, x);
                if (k >= 0) { r[i] = pw[k]; continue; }
                k = ~k;
                if (k <= 0) { r[i] = pw[0]; continue; }
                if (k >= px.Length) { r[i] = pw[px.Length - 1]; continue; }
                double h = px[k] - px[k - 1], u = (x - px[k - 1]) / h;
                double h00 = 2 * u * u * u - 3 * u * u + 1, h10 = u * u * u - 2 * u * u + u, h01 = -2 * u * u * u + 3 * u * u, h11 = u * u * u - u * u;
                r[i] = h00 * pw[k - 1] + h10 * h * ps[k - 1] + h01 * pw[k] + h11 * h * ps[k];
            }
            return r;
        }

        private readonly Dictionary<int, RMatrix3x3?> turns = new Dictionary<int, RMatrix3x3?>();
        /// <summary>The local axes of a member; false when AxisVM does not give them.</summary>
        private bool Turn(int member, out RMatrix3x3 m)
        {
            RMatrix3x3? r; if (!turns.TryGetValue(member, out r)) { RMatrix3x3 x = new RMatrix3x3(); try { r = model.Members.Item[member].GetTrMatrix(ref x) < 0 ? (RMatrix3x3?)null : x; } catch { r = null; } turns[member] = r; }
            m = r ?? new RMatrix3x3(); return r.HasValue;
        }

        /// <summary>
        /// What a load case puts on a span, in kN downwards: the vertical forces that the span gives to both its ends, from the linear results. So every kind of load counts, also one that arrives from other
        /// beams between the ends. NaN: no results. The sign of the forces is that of ConnectionLoadMath: start +, end −.
        /// </summary>
        public virtual double LoadOn(SpanInfo s, int caseId)
        {
            double sum = 0; Vec t = (s.End - s.Start).Unit;
            for (int side = 0; side < 2; side++)
            {
                int line = side == 0 ? s.Lines[0] : s.Lines[s.Lines.Count - 1]; int[] e = Ends(line); Vec x = (Node(e[1]) - Node(e[0])).Unit; bool start = x.Dot(t) > 0 == (side == 0); RLineForceValues[] f; double[] at; RMatrix3x3 m;
                LineValues<RLineForceValues> all = Table.Forces(caseId); if (all == null || !all.Of(line, out at, out f) || !Turn(Table.Member[line], out m)) return double.NaN;
                int pick = 0; for (int i = 1; i < at.Length; i++) if (start ? at[i] < at[pick] : at[i] > at[pick]) pick = i;
                RLineForceValues v = f[pick]; bool rows = Math.Abs(new Vec(m.e11, m.e12, m.e13).Dot(x)) > 0.999; Vec ex = rows ? new Vec(m.e11, m.e12, m.e13) : new Vec(m.e11, m.e21, m.e31); double turn = ex.Dot(x) < 0 ? -1 : 1;
                double up = v.lfvNx * turn * ex.Z + v.lfvVy * turn * (rows ? m.e23 : m.e32) + v.lfvVz * m.e33; sum += start ? up : -up;
            }
            return -sum;
        }

        /// <summary>Largest absolute deflection along a span for one load case (w_sys of 9.15), mm.</summary>
        public double MaxAbsolute(SpanInfo s, int caseId, GeneralSettings gs)
        {
            Vec dir = Direction(s, gs.Direction);
            double best = double.NaN;
            foreach (int l in s.Lines)
            {
                Tuple<double[], RDisplacementValues[]> d = LineDisp(l, caseId);
                if (d == null) continue;
                foreach (RDisplacementValues v in d.Item2)
                {
                    double w = Math.Abs(v.ex * dir.X + v.ey * dir.Y + v.ez * dir.Z) * 1000.0;
                    if (double.IsNaN(best) || w > best) best = w;
                }
            }
            return best;
        }

        /// <summary>Frequency of mode 1 of an AxisVM vibration result case; NaN when missing.</summary>
        public double Frequency(int resultCase)
        {
            try
            {
                if (model.Results.get_ResultCaseCount(EAnalysisType.atLinearVibration) < resultCase) return double.NaN;
                double f = model.Results.get_Frequency(EAnalysisType.atLinearVibration, resultCase, 1);
                return f > 0 ? f : double.NaN;
            }
            catch { return double.NaN; }
        }

        // ------------------------------------------------------------------
        // The check (doc §4 - §8)
        // ------------------------------------------------------------------

        /// <summary>Builds the case list after the user's overrides.</summary>
        public static Dictionary<int, SlsLoadCase> EffectiveCases(List<ModelLoadCase> modelCases, TimberSlsSettings st)
        {
            Dictionary<int, SlsLoadCase> r = new Dictionary<int, SlsLoadCase>();
            foreach (ModelLoadCase mc in modelCases)
            {
                SlsLoadCase c = mc.Default.Copy();   // the model's own stays as read
                CaseOverride o = st.Cases.FirstOrDefault(x => x.Name == mc.Name);
                if (o != null && o.MassOnly) c.Mass = o.Mass;
                else if (o != null)
                    c = new SlsLoadCase { Id = mc.Id, Name = mc.Name, Role = o.Role, Group = o.Group, Exclusive = o.Exclusive, Psi0 = o.Psi0, Psi1 = o.Psi1, Psi2 = o.Psi2, Imposed = o.Imposed, Mass = o.Mass };
                if (double.IsNaN(c.Mass)) c.Mass = MassShare.Of(c);
                r[mc.Id] = c;
            }
            return r;
        }

        /// <summary>The combinations to check, by source (doc §6).</summary>
        public List<SlsCombination> Combinations(TimberSlsSettings st, Dictionary<int, SlsLoadCase> cases, List<string> notes)
        {
            List<SlsCombination> combos = new List<SlsCombination>();
            if (st.LoadSource == LoadSource.AxisVMCombinations)
            {
                foreach (ModelCombination mc in ReadCombinations())
                {
                    if (!st.SelectedCombinations.Contains(mc.Name)) continue;
                    List<int> ids; List<double> f;
                    if (!ReadCombinationFactors(mc.Id, out ids, out f)) { notes.Add("Could not read combination " + mc.Name + "."); continue; }
                    combos.Add(TimberSlsMath.FromFactors(mc.Name, ids, f, cases));
                }
                if (combos.Count == 0) notes.Add("No AxisVM combination ticked in the Loads tab.");
            }
            else
            {
                string note;
                combos = TimberSlsMath.Generate(cases.Values.Where(c => c.Role != LoadRole.Ignore).ToList(), st.General.CombinationCap, out note);
                if (note != null) notes.Add(note);
            }
            return combos;
        }

        /// <summary>kdef of a span by the group's source (doc §3).</summary>
        private static double Kdef(SpanInfo s, GroupSettings g, out string note)
        {
            int sc = s.ServiceClass > 0 ? s.ServiceClass : Math.Max(1, Math.Min(3, g.ServiceClass));
            if (g.KdefSource == KdefSource.Custom) { note = "custom"; return g.KdefCustom; }
            if (g.KdefSource == KdefSource.FromAxisVM && s.KdefModel > 0) { note = "AxisVM line"; return s.KdefModel; }
            bool clt = s.TimberType == ETimberType.ttCLT; double k = clt ? TimberSlsMath.KdefClt(sc) : TimberSlsMath.KdefSolid(sc);
            note = "Table 5.5, " + (clt ? "CLT, " : "") + "SC" + sc + (double.IsNaN(k) ? " (no value for CLT in this class: that of solid timber)" : "") + (g.KdefSource == KdefSource.FromAxisVM ? " (no kdef on the line)" : "");
            return double.IsNaN(k) ? TimberSlsMath.KdefSolid(sc) : k;
        }

        /// <summary>Reads results and checks every span of both groups.</summary>
        public virtual SlsRun Run(TimberSlsSettings st, List<ModelLoadCase> modelCases)
        {
            Renew(); Tell("Reading the model"); ModelTable whole = Table;
            SlsRun run = new SlsRun { Settings = st };
            run.Cases = EffectiveCases(modelCases, st);
            run.Combinations = Combinations(st, run.Cases, run.Notes);
            List<int> caseIds = run.Combinations.SelectMany(c => c.Terms.Select(t => t.CaseId)).Distinct().ToList();
            string[] left = run.Cases.Values.Where(c => c.Role == LoadRole.Ignore).Select(c => c.Name).ToArray();
            if (left.Length > 0) run.Notes.Add("Not counted, because their role is Ignore (a load case without a load group starts so): " + string.Join(", ", left) + ".");

            List<SpanInfo> spans = new List<SpanInfo>();
            spans.AddRange(BuildSpans(TimberOf(st.FloorLines, run.Notes), "Floor", st.General, run.Notes));
            spans.AddRange(BuildSpans(TimberOf(st.RoofLines, run.Notes), "Roof", st.General, run.Notes));
            for (int i = 0; i < spans.Count; i++) spans[i].Index = i;
            Tell("Looking for joists and floor widths"); FindFields(spans, st);
            if (spans.Count == 0) { run.Notes.Add("No timber members in Floor or Roof."); return run; }
            if (caseIds.Count == 0) { run.Notes.Add("No load combination to check."); return run; }

            if (!whole.Analysed) { run.Notes.Clear(); run.Notes.Add(NoResults); return run; }
            // everything is read from AxisVM here; the spans after that are plain arithmetic and run side by side
            for (int i = 0; i < caseIds.Count; i++) { Tell("Reading the results, load case " + (i + 1) + " of " + caseIds.Count); whole.Moves(caseIds[i]); }
            Tell("Checking " + spans.Count + (spans.Count == 1 ? " span" : " spans"));
            HashSet<int> missingAll = new HashSet<int>(); SpanResult[] done = new SpanResult[spans.Count]; List<string>[] said = new List<string>[spans.Count]; List<int>[] gone = new List<int>[spans.Count];
            System.Threading.Tasks.Parallel.For(0, spans.Count, index =>
            {
                SpanInfo s = spans[index]; List<string> notes = said[index] = new List<string>();
                GroupSettings g = st.Group(s.Group);
                SpanResult r = new SpanResult { Span = s, Settings = g, Type = st.TypeOf(s.Lines) };
                List<int> missing;
                AbsoluteDeflections ad = ReadAbsolute(s, caseIds, st.General, out missing);
                double axisFactor = AxisFactor(s, st.General); r.Kdef = Kdef(s, g, out r.KdefNote); BoardsOn(r, st, notes); if (r.Deck != null) axisFactor /= st.Deck.AfterCreep ? r.Deck.RatioAfterCreep : r.Deck.Ratio;
                if (axisFactor != 1.0) ad.Scale(axisFactor);
                gone[index] = missing;
                if (ad.X.Length < 2 || ad.W.Count == 0) r.Error = "No displacement results (run a linear static analysis).";
                
                r.LRep = s.Length;
                if (r.Error == null)
                {
                    List<SlsCombination> combos = run.Combinations.Select(c =>
                        TimberSlsMath.ApplyCreepModel(c, g.CreepModel, g.CreepShareG, g.CreepShareQ, run.Cases)).ToList();
                    // References to try (doc §5.1): Auto = middle, left and right relative; the critical one governs
                    List<Reference> refs = new List<Reference>();
                    if (r.Type == SpanType.Span) refs.Add(Reference.Span);
                    else if (r.Type == SpanType.Cantilever) refs.Add(CantileverRoot(ad));
                    else if (st.General.CantileverRef == CantileverReference.RootTangent)
                        refs.AddRange(new[] { Reference.Span, CantileverRoot(ad) });   // the tip's tangent is no root
                    else
                    {
                        // Both directions; the root found from the deflection first, so a tie (same |w|) keeps the real root
                        Reference root = CantileverRoot(ad);
                        refs.AddRange(new[] { Reference.Span, root, root == Reference.RootStart ? Reference.RootEnd : Reference.RootStart });
                    }
                    double bestUc = -1;
                    foreach (Reference rf in refs)
                    {
                        SpanDeflections sd = Relative(s, ad, rf, st.General.CantileverRef);
                        double lRep = rf == Reference.Span ? s.Length : g.CantileverFactor * s.Length;
                        List<RowResult> rows = new List<RowResult>();
                        RowResult gov = null;
                        foreach (LimitRow row in g.Rows.Where(x => x.Enabled))
                        {
                            RowResult rr = TimberSlsMath.CheckRow(sd, combos, row, r.Kdef, g.PrecamberMm, lRep);
                            if (rr == null) continue;
                            rows.Add(rr);
                            if (gov == null || rr.Uc > gov.Uc) gov = rr;
                        }
                        double uc = gov == null ? 0 : gov.Uc;
                        string name = RefName(rf, s);
                        r.Candidates.Add(name + ": UC " + TimberSlsMath.Num(uc, 3) + (gov == null ? "" : " (" + TimberSlsMath.QuantityName(gov.Row.Quantity) + ")"));
                        if (uc > bestUc + 1e-12)
                        {
                            bestUc = uc;
                            r.Defl = sd; r.Rows = rows; r.Governing = gov; r.LRep = lRep; r.Reference = name;
                            s.Cantilever = rf != Reference.Span;
                            s.RootAtEnd = rf == Reference.RootEnd;
                        }
                    }
                    r.DeflUc = r.Governing == null ? 0 : r.Governing.Uc;
                }
                done[index] = r;
            });
            run.Spans.AddRange(done); foreach (List<string> n in said) run.Notes.AddRange(n); foreach (List<int> g in gone) missingAll.UnionWith(g);
            if (missingAll.Count > 0)
                run.Notes.Add("No results for load case(s): " + string.Join(", ", missingAll.Select(i => run.Cases.ContainsKey(i) ? run.Cases[i].Name : i.ToString())) +
                    ". Treated as zero where other cases had results; run the linear static analysis.");

            if (st.Vibration.Method != VibrationMethod.Off) Tell("Checking the vibration");
            Vibration(run, st);
            return run;
        }

        private static string RefName(Reference rf, SpanInfo s)
        {
            switch (rf)
            {
                case Reference.RootStart: return "cantilever, root at the start of L" + s.Lines[0];
                case Reference.RootEnd: return "cantilever, root at the end of L" + s.Lines[s.Lines.Count - 1];
                default: return "span, relative to both ends";
            }
        }

        /// <summary>The joist of a span as the boards see it.</summary>
        public static DeckJoist JoistOf(SpanInfo s, TimberSlsSettings st)
        {
            GroupSettings g = st.Group(s.Group); string note; bool free = st.TypeOf(s.Lines) == SpanType.Cantilever || s.FreeStart || s.FreeEnd;
            return new DeckJoist { Name = s.Group + " " + s.Label + "  " + s.Section + ", " + s.Length.ToString("0.00") + " m", E = s.E / 1e6, A = s.Area * 1e6, I = s.Iy * 1e12, B = s.Width * 1e3, H = s.Depth * 1e3, Rho = s.Rho, Kdef = Kdef(s, g, out note), Length = s.Length, Spacing = s.Field.Role == FloorRole.Joist && s.Field.Spacing > 0 ? s.Field.Spacing : s.Field.Strip > 0 ? s.Field.Strip : st.Vibration.InUse().Spacing, ServiceClass = s.ServiceClass > 0 ? s.ServiceClass : Math.Max(1, Math.Min(3, g.ServiceClass)), Continuous = s.SpansInChain > 1, Cantilever = free };
        }

        /// <summary>The stiffness of the boards for this span, where the user asked for them.</summary>
        protected static void BoardsOn(SpanResult r, TimberSlsSettings st, List<string> notes)
        {
            if (!st.Deck.For(r.Span.Group)) return;
            try { r.DeckJoist = JoistOf(r.Span, st); r.Deck = PanelDeck.Of(st.Deck, r.DeckJoist); r.DeckNote = "EI with boards x " + r.Deck.Ratio.ToString("0.00") + (st.Deck.AfterCreep ? ", deflection with x " + r.Deck.RatioAfterCreep.ToString("0.00") + " after creep" : ""); }
            catch (ArgumentException ex) { notes.Add(r.Span.Group + " " + r.Span.Label + ", boards not counted: " + ex.Message); }
        }

        /// <summary>The beams of both groups with their floor, before any check: what the tables and the 3D views show.</summary>
        public virtual List<SpanInfo> Preview(TimberSlsSettings st, List<string> notes)
        {
            List<SpanInfo> all = BuildSpans(TimberOf(st.FloorLines, notes), "Floor", st.General, notes).Concat(BuildSpans(TimberOf(st.RoofLines, notes), "Roof", st.General, notes)).ToList(); for (int i = 0; i < all.Count; i++) all[i].Index = i; FindFields(all, st); return all;
        }

        /// <summary>The members of both groups as joists for the window with the boards.</summary>
        public virtual List<DeckJoist> Joists(TimberSlsSettings st)
        {
            List<string> notes = new List<string>(); List<SpanInfo> all = BuildSpans(TimberOf(st.FloorLines, notes), "Floor", st.General, notes).Concat(BuildSpans(TimberOf(st.RoofLines, notes), "Roof", st.General, notes)).ToList(); FindFields(all, st); return all.Where(s => s.Area > 0 && s.Depth > 0 && s.E > 0).Select(s => JoistOf(s, st)).ToList();
        }
        public virtual List<TimberMaterial> Materials() { return TimberMaterials.Load(app, model); }

        /// <summary>Vibration of the Floor spans (doc §7, §8): beams first, because the joists on them move with them.</summary>
        private void Vibration(SlsRun run, TimberSlsSettings st)
        {
            VibrationSettings v = st.Vibration.InUse();
            if (v.Method == VibrationMethod.Off) return;
            Func<SpanResult, bool> spans = r => r.Span.Group == "Floor" && r.Type != SpanType.Cantilever && !r.Span.Free && r.Error == null;
            foreach (SpanResult r in run.Spans) if (r.Span.Group == "Floor" && !spans(r)) r.VibNote = r.Error != null ? "" : "cantilever"; else if (r.Span.Group == "Floor" && r.Span.Field.Role == FloorRole.None) r.VibNote = "not a floor: " + r.Span.Field.Why;
            Func<SpanInfo, bool> onSlab = x => x.Rib && x.Lines.Any(l => Table.Domain1[l] > 0 && Table.SlabOf(Table.Domain1[l]).Level || Table.Domain2[l] > 0 && Table.SlabOf(Table.Domain2[l]).Level);
            List<SpanResult> floor = run.Spans.Where(r => spans(r) && r.Span.Field.Role != FloorRole.None).OrderBy(r => r.Span.Field.Role == FloorRole.Beam ? 0 : 1).ToList();
            if (floor.Count == 0) { if (run.Spans.Any(r => r.Span.Group == "Floor")) run.Notes.Add("Vibration: none of the members is a floor joist or a floor beam. Choose it under 4 Vibration if one is."); return; }
            Dictionary<string, int> silent = new Dictionary<string, int>(); Action<string> count = why => { int k; silent.TryGetValue(why, out k); silent[why] = k + 1; };
            Dictionary<int, SpanResult> beamAt = new Dictionary<int, SpanResult>(); foreach (SpanResult r in floor.Where(r => r.Span.Field.Role == FloorRole.Beam)) foreach (int l in r.Span.Lines) foreach (int n in Ends(l)) if (n != r.Span.StartNode && n != r.Span.EndNode) beamAt[n] = r;
            run.Notes.Insert(0, "Vibration. " + v.Limits()); double largest = floor.Max(r => r.Span.Length);
            bool is2025 = v.Method == VibrationMethod.En1995_2025;
            double f1Axis = v.F1Source == F1Source.AxisVMVibration ? Frequency(v.VibrationCase) : double.NaN;
            if (v.F1Source == F1Source.AxisVMVibration && double.IsNaN(f1Axis))
                run.Notes.Add("No AxisVM vibration result case " + v.VibrationCase + ": f1 from the formula instead.");
            int wsysCase = 0;
            if (v.F1Source == F1Source.WsysLoadCase)
            {
                foreach (SlsLoadCase c in run.Cases.Values) if (string.Equals(c.Name, v.WsysLoadCase, StringComparison.OrdinalIgnoreCase)) wsysCase = c.Id;
                if (wsysCase == 0) run.Notes.Add("w_sys load case '" + v.WsysLoadCase + "' not found: f1 from the formula instead.");
            }

            Dictionary<int, List<SpanResult>> chains = run.Spans.Where(x => spans(x) && x.Span.Field.Role != FloorRole.None).GroupBy(x => x.Span.ChainId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (SpanResult r in floor)
            {
                SpanInfo s = r.Span;
                double gain = r.Deck == null ? 1 : r.Deck.Ratio, ei = s.E * s.Iy * gain;   // Nm²; the boards count at once, without creep
                if (ei <= 0) { r.VibNote = "No E·I for this section."; continue; }
                FloorField field = s.Field; VibOverride ov = st.VibFor(s.Lines); r.SingleBeam = field.Role == FloorRole.Beam;
                double width = field.Width, spacing = field.Each, eiT = field.Across, eiDeck = r.EiDeck = ov == null || double.IsNaN(ov.EiDeckL) ? v.EiDeckLongitudinal : ov.EiDeckL;
                if (!(width > 0) || !(spacing > 0)) { r.VibNote = "floor width?"; count("no parallel beam beside it, so its floor width is not known: type it in 4 Vibration"); continue; }
                double gPerm = ov == null ? v.PermanentLoad : VibOverride.Or(ov.PermanentLoad, v.PermanentLoad);
                double qImp = ov == null ? v.ImposedLoad : VibOverride.Or(ov.ImposedLoad, v.ImposedLoad);
                double massGiven = ov != null && !double.IsNaN(ov.Mass) ? ov.Mass : v.MassOverride;
                double mass; string from; bool slab = onSlab(s);
                if (massGiven > 0) { mass = massGiven; from = "typed"; }
                else if (v.MassFrom == MassSource.LoadCases && (ov == null || double.IsNaN(ov.PermanentLoad) && double.IsNaN(ov.ImposedLoad)))
                {
                    // a beam: what it hands over to its ends; a rib shares that with its slab, so there the loads on the slab count
                    double kN = 0; List<string> none = new List<string>(); bool part = false;
                    foreach (SlsLoadCase c in run.Cases.Values.Where(c => c.Mass != 0))
                    {
                        double on; if (slab) { bool p; on = OnSlab(s, c.Id, out p) * s.Length * spacing; part |= p; if (double.IsNaN(on)) continue; } else { on = LoadOn(s, c.Id); if (double.IsNaN(on)) { none.Add(c.Name); continue; } }
                        r.MassLoads.Add(new KeyValuePair<SlsLoadCase, double>(c, on)); kN += c.Mass / 100 * on;
                    }
                    if (none.Count > 0) { r.VibNote = "no mass"; count("no linear results for " + string.Join(", ", none) + ", so the mass is not known: run the linear analysis, or take the tick away under Mass in 2 Loads"); continue; }
                    if (part) count("part of the load on the slab is a line, a point or a part of the area and is not in the mass");
                    mass = kN * 1000 / 9.81 / (s.Length * spacing); from = (slab ? "from the loads on the slab: " : "from ") + MassShare.Tell(r.MassLoads.Select(x => x.Key));
                    if (!(mass > 0.5)) { r.VibNote = "no mass"; count(slab ? "no load on its slab in the ticked load cases, so it has no mass: tick the loads under Mass in 2 Loads, or type kg/m²" : "the load cases give it no mass: tick the loads under Mass in 2 Loads, or type kg/m²"); continue; }
                    if (!r.MassLoads.Any(x => x.Key.Role == LoadRole.Permanent && x.Value > 0)) count("the mass has no dead load. Is the weight of the floor in a ticked load case?");
                }
                else { mass = (gPerm + (is2025 ? 0.1 * qImp : 0)) * 1000.0 / 9.81; from = "typed " + TimberSlsMath.Num(gPerm, 2) + (is2025 ? " + 10 % of " + TimberSlsMath.Num(qImp, 2) : "") + " kN/m²"; }
                r.MassFrom = from;
                r.VibField = (r.SingleBeam ? "beam without joists, carries b " + TimberSlsMath.Num(width, 2) + " m (" + field.WidthFrom + ")" : "joists each s " + TimberSlsMath.Num(spacing, 2) + " m (" + field.SpacingFrom + "), b " + TimberSlsMath.Num(width, 2) + " m (" + field.WidthFrom + "), (EI)_T " + TimberSlsMath.Sig(eiT) + " Nm²/m (" + field.AcrossFrom + ")") + ", m " + TimberSlsMath.Num(mass, 1) + " kg/m² " + from + (r.Deck == null ? "" : ", " + r.DeckNote);
                // Span: own span; a two-span chain is a double span floor; more spans: largest span (9.3.2.1(3))
                List<SpanResult> chain = chains[s.ChainId];
                double l = s.Length, l2 = 0;
                if (v.SpanChoice == SpanChoice.LargestInGroup) l = largest;
                else if (chain.Count == 2) { l = chain.Max(x => x.Span.Length); l2 = chain.Min(x => x.Span.Length); }
                else if (chain.Count > 2) l = chain.Max(x => x.Span.Length);

                double f1Given = double.NaN;
                if (v.F1Source == F1Source.Custom && v.F1Custom > 0) f1Given = v.F1Custom;
                else if (!double.IsNaN(f1Axis)) f1Given = PanelDeck.Frequency(f1Axis, Math.PI / 2 / (l * l) * Math.Sqrt(ei / gain / spacing / mass), gain);   // the model has the joists alone

                if (!is2025)
                {
                    TimberSlsMath.Ec5VibInput i = new TimberSlsMath.Ec5VibInput
                    {
                        Single = r.SingleBeam,
                        Length = l, Width = width, Spacing = spacing, EiJoist = ei, EiDeckL = eiDeck, EiB = eiT,
                        Mass = mass, Zeta = v.Damping, Boundary = v.Boundary, KDistCustom = v.KDistCustom > 0 ? v.KDistCustom : double.NaN,
                        KAmp = v.KAmp, ALimCustom = v.ALimMode == ALimMode.Custom ? v.ALimCustom : double.NaN,
                        BMode = (int)v.BMode, BCustom = v.BCustom, F1Given = f1Given
                    };
                    r.Vib04In = i; r.Vib04 = TimberSlsMath.Ec5Vibration(i);
                    r.VibUc = r.Vib04.Uc;
                    r.VibNote = r.Vib04.F1Above8 ? "" : "f1 ≤ 8 Hz: special investigation (7.3.3(1))";
                }
                else
                {
                    double[] fb = { v.F1Beam1, v.F1Beam2 }, wb = { v.WBeam1, v.WBeam2 };
                    if (v.Supports == SupportSource.Model && !r.SingleBeam) for (int e = 0; e < 2; e++)
                        {
                            SpanResult on; if (!beamAt.TryGetValue(e == 0 ? s.StartNode : s.EndNode, out on) || on.Vib25 == null || on.Span.ChainId == s.ChainId && on == r) continue; fb[e] = on.Vib25.F1; wb[e] = 0.5 * on.Vib25.W1kN;   // 0.5 kN on the beam
                            if (e == 0) r.Support1 = on.Span.Label; else r.Support2 = on.Span.Label;
                        }
                    TimberSlsMath.En2025Input i = new TimberSlsMath.En2025Input
                    {
                        Single = r.SingleBeam,
                        Span = l, SecondSpan = l2, Width = width, EiL = ei / Math.Max(1e-6, spacing) + eiDeck, EiT = eiT,
                        Mass = mass, Zeta = v.Damping, Fw = v.WalkingFrequency, MultiFamily = v.MultiFamily,
                        Joisted = v.FloorType == FloorType.Joisted || v.FloorType == FloorType.JoistedFloating,
                        FourEdges = v.TwoWay, F1Given = f1Given,
                        WSysMm = wsysCase > 0 ? MaxAbsolute(s, wsysCase, st.General) * AxisFactor(s, st.General) / gain : double.NaN,
                        F1Beam1 = fb[0], F1Beam2 = fb[1], EiStiffener = v.EiStiffener, WBeam1 = wb[0], WBeam2 = wb[1],
                        KRed = v.KRed, MuRes = v.MuRes, FDyn = v.FDyn, ModalMassDivisor = v.ModalMass == ModalMassEdges.Two ? 2 : 4,
                        TargetLevel = (int)v.TargetLevel, Table = v.BuildTable()
                    };
                    r.Vib25In = i; r.Vib25 = TimberSlsMath.En2025Vibration(i);
                    r.VibUc = r.Vib25.Uc;
                    r.VibNote = (r.SingleBeam ? "beam, " : "") + "level " + (r.Vib25.AchievedLevel < 0 ? "none" : TimberSlsMath.Levels[r.Vib25.AchievedLevel]);
                }
            }
            foreach (KeyValuePair<string, int> k in silent) run.Notes.Add("Vibration, " + Kit.Count(k.Value, "span", "spans") + ": " + k.Key + ".");
        }

        // ------------------------------------------------------------------
        // Overlay on the model (doc §9)
        // ------------------------------------------------------------------

        /// <summary>Colour scale used by the window, the overlay and the report (set from the display settings).</summary>
        public static ColourScale Scale = ColourScale.Gradient;

        private static readonly double[] StopUc = { 0.0, 0.5, 0.8, 1.0 };
        private static readonly int[] StopRgb = { 0x1E9E4A, 0x8CC63E, 0xF2C80F, 0xF07B16 };
        /// <summary>Everything over 1.0: not on the scale but a colour of its own, so that a fail is seen at once.</summary>
        public const int OverRgb = 0xB3001E;

        /// <summary>Colour of a utilisation, RGB: from green through yellow (0.8) to orange (1.0), or steps; over 1.0 dark red.</summary>
        public static int UcRgb(double uc)
        {
            if (double.IsNaN(uc)) return 0x8C96A0; if (uc > 1 + 1e-9) return OverRgb;
            if (Scale == ColourScale.Steps) return uc <= 0.5 ? 0x1E9E4A : uc <= 0.8 ? 0x8CC63E : 0xF2B705;
            for (int i = 1; i < StopUc.Length; i++) if (uc <= StopUc[i]) return Mix(StopRgb[i - 1], StopRgb[i], Math.Max(0, (uc - StopUc[i - 1]) / (StopUc[i] - StopUc[i - 1])));
            return StopRgb[StopRgb.Length - 1];
        }

        private static int Mix(int a, int b, double t)
        {
            Func<int, int, int> ch = (x, s) => (x >> s) & 0xFF;
            int r = (int)Math.Round(ch(a, 16) + (ch(b, 16) - ch(a, 16)) * t), g = (int)Math.Round(ch(a, 8) + (ch(b, 8) - ch(a, 8)) * t),
                bl = (int)Math.Round(ch(a, 0) + (ch(b, 0) - ch(a, 0)) * t);
            return (r << 16) | (g << 8) | bl;
        }

        /// <summary>One coloured piece of a span: from x0 to x1 (m), with its utilisation.</summary>
        public class Piece { public SpanInfo Span; public double X0, X1, Uc; }

        /// <summary>Neighbours of nearly the same colour as one piece: AxisVM needs milliseconds for every shape. steps: colours up to 1.0.</summary>
        public static List<Piece> Merge(IEnumerable<Piece> pieces, int steps)
        {
            Func<double, int> bin = uc => double.IsNaN(uc) ? -1 : uc > 1 + 1e-9 ? steps : Math.Min(steps - 1, (int)(Math.Max(0, uc) * steps)); List<Piece> r = new List<Piece>(); Piece last = null;
            foreach (Piece p in pieces)
            {
                if (last != null && last.Span == p.Span && bin(last.Uc) == bin(p.Uc) && Math.Min(Math.Abs(last.X1 - p.X0), Math.Abs(last.X0 - p.X1)) < 1e-6) { double a = Math.Min(last.X0, p.X0), b = Math.Max(last.X1, p.X1); if (!double.IsNaN(p.Uc)) last.Uc = Math.Max(last.Uc, p.Uc); last.X0 = a; last.X1 = b; }
                else r.Add(last = new Piece { Span = p.Span, X0 = p.X0, X1 = p.X1, Uc = p.Uc });
            }
            return r;
        }

        /// <summary>More values than this cover each other and take long to write.</summary>
        public const int MostLabels = 200;

        /// <summary>Shows or hides the coloured layer in every AxisVM window without drawing it again. False: there is no layer, or AxisVM refused.</summary>
        public virtual bool OverlayVisible(bool on)
        {
            try
            {
                int id = 0; for (int i = model.Layers.Count; i >= 1 && id == 0; i--) try { if (model.Layers.get_Name(i) == TimberSlsFunction.LayerName) id = i; } catch { }
                if (id == 0) return false; bool done = false;
                for (int w = 1; w <= model.Windows.Count; w++)
                {
                    Array now; if (model.Windows.GetVisibleLayerIDs(w, out now) < 0) continue; List<int> ids = now == null ? new List<int>() : now.Cast<object>().Select(Convert.ToInt32).ToList(); if (on == ids.Contains(id)) { done = true; continue; }
                    if (on) ids.Add(id); else ids.Remove(id); Array next = ids.ToArray(); if (model.Windows.SetVisibleLayerIDs(w, ref next) >= 0) done = true;
                }
                if (done) Redraw(); return done;
            }
            catch { return false; }
        }

        /// <summary>Replaces the overlay layer. Returns null when it worked, otherwise a message.</summary>
        public virtual string ShowOverlay(IList<Piece> pieces, IList<KeyValuePair<SpanInfo, string>> labels, DisplaySettings display)
        {
            Scale = display.Scale;
            try
            {
                HideOverlay(false);
                IAxisVMLayers layers = model.Layers;
                int layer = layers.AddLayer(TimberSlsFunction.LayerName, Colour(0x1E9E4A), ELayerPenStyle.lpsSolid, 1.5);
                if (layer <= 0) return "AxisVM refused to add the drawing layer (error " + layer + ").";
                int failed = 0, spans = pieces.Select(p => p.Span).Distinct().Count(), at0 = 0; AxisVMLines3d poly = NewLines(); List<Piece> drawn = Merge(pieces, spans > 300 ? 5 : 10);
                foreach (Piece p in drawn)
                {
                    if (at0++ % 100 == 0) Tell("Colouring AxisVM, " + at0 + " of " + drawn.Count);
                    RLayerShapeAttributes attr = new RLayerShapeAttributes { LayerIndex = layer, Colour = Colour(UcRgb(p.Uc)), PenStyle = ELayerPenStyle.lpsSolid, PenWidth = Math.Max(0.5, display.LineWidth / 2.0) };
                    poly.Clear();   // one list for all: a new one takes AxisVM five times as long
                    RLine3d seg = new RLine3d { LineType = ELine3dType.ltStraightLine3d, P1 = P(p.Span.PointAt(p.X0)), P2 = P(p.Span.PointAt(p.X1)) };
                    poly.Add(ref seg);
                    if (layers.AddShape(ELayerShapeType.lst3DLine, poly, ref attr) <= 0) failed++;
                }
                foreach (var kv in display.Labels && labels.Count <= MostLabels ? labels : new List<KeyValuePair<SpanInfo, string>>())
                {
                    SpanInfo s = kv.Key;
                    Vec t = (s.End - s.Start).Unit;
                    Vec up = Math.Abs(t.Z) > 0.9 ? new Vec(1, 0, 0) : new Vec(0, 0, 1);
                    Vec side = t.Cross(up).Unit;
                    double h = Math.Max(0.08, Math.Min(0.3, s.Length / 25)) * display.LabelSize / 9.0;
                    Vec at = s.PointAt(s.Length / 2) + (0.5 * h) * up;
                    RLayerTextParams tp = new RLayerTextParams
                    {
                        LayerIndex = layer, Colour = Colour(0x24354A), PenStyle = ELayerPenStyle.lpsSolid, PenWidth = 0.5,
                        FontSize = h, Angle = 0, AlignmentPoint1 = P(at), AlignmentPoint2 = P(at + h * t),
                        NormalVector = P(Math.Abs(t.Z) > 0.9 ? side : new Vec(0, 0, 1)),
                        HorizontalAlignment = ETextHorizontalAlignment.thaCenter, VerticalAlignment = ETextVerticalAlignment.tvaBottom
                    };
                    if (layers.AddText(kv.Value, "Arial", ref tp) <= 0) failed++;
                }
                // Keep the utilisation legend in the checker window, outside the model overlay.
                Redraw();
                return failed == 0 ? null : failed + " overlay part(s) could not be drawn.";
            }
            catch (Exception ex) { return "Could not draw the overlay: " + ex.Message; }
        }

        public virtual void HideOverlay(bool redraw = true)
        {
            try
            {
                IAxisVMLayers layers = model.Layers;
                bool any = false;
                for (int i = layers.Count; i >= 1; i--)
                {
                    string name;
                    try { name = layers.get_Name(i); } catch { continue; }
                    if (name != TimberSlsFunction.LayerName) continue;
                    layers.DeleteLayer(i);
                    any = true;
                }
                if (any && redraw) Redraw();
            }
            catch { }
        }

        private AxisVMLines3d NewLines()
        {
            try { AxisVMLines3d l = app.ObjectCreator.NewLines3d(); if (l != null) return l; } catch { }
            return new AxisVMLines3d();
        }

        private void Redraw()
        {
            try { model.Windows.ReDraw(); } catch { }
            try { model.Refresh(); } catch { }
        }

        private static RPoint3d P(Vec v) { return new RPoint3d { x = v.X, y = v.Y, z = v.Z }; }
        private static int Colour(int rgb) { return ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF); }
    }
}
