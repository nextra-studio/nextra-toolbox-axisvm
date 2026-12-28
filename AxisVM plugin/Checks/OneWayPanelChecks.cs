using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Functions;

// Tests production geometry against a small in-memory API double. No AxisVM model is opened.
// The double deliberately deletes split UIDs and renumbers indices, as documented by AxisVM.
internal static class OneWayPanelChecks
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
        checks++;
    }

    private static IAxisVMModel Rectangle(bool subdivided)
    {
        var m = new IAxisVMModel();
        int a = m.Nodes.Add(0, 0, 0), b = m.Nodes.Add(4, 0, 0);
        int c = m.Nodes.Add(4, 8, 0), d = m.Nodes.Add(0, 8, 0);
        m.Lines.AddLine(a, b);
        if (subdivided)
        {
            int e = m.Nodes.Add(4, 0.3, 0), f = m.Nodes.Add(4, 4, 0);
            m.Lines.AddLine(e, b); // reversed segment, inset exactly on an existing node
            m.Lines.AddLine(e, f);
            m.Lines.AddLine(c, f);
        }
        else m.Lines.AddLine(b, c);
        m.Lines.AddLine(c, d);
        m.Lines.AddLine(a, d);
        return m;
    }

    private static List<ResolvedLine> Boundary(IAxisVMModel m)
    {
        return Enumerable.Range(1, m.Lines.Count).Select(i => OneWayPanelBuilder.ResolveLine(m, i)).ToList();
    }

    private static List<int> Generate(IAxisVMModel m, bool single, List<string> notes)
    {
        return OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions
        { NoSpacing = single, EdgeSpacingMm = 300, AngleToleranceDeg = 15 }, 1, notes);
    }

    private static int Main()
    {
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("nl-NL");
            double number;
            Check(OneWayPanelOptions.TryParseNumber("15.0", out number) && number == 15, "Dutch culture: decimal point stays 15");
            Check(OneWayPanelOptions.TryParseNumber("15,5", out number) && number == 15.5, "Dutch decimal comma accepted");
            Check(!OneWayPanelOptions.TryParseNumber("NaN", out number), "NaN rejected");
            Check(!OneWayPanelOptions.TryParseNumber("Infinity", out number), "infinity rejected");
            Check(new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 45 }.Validate() != null, "ambiguous tolerance rejected");
            Check(new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 15, UseSpanAngle = true, SpanAngleDeg = double.PositiveInfinity }.Validate() != null,
                "infinite explicit span rejected");

            var m = Rectangle(false);
            Check(Generate(m, true, new List<string>()).Count == 1, "single panel generated");
            Check(m.LoadPanels.Item[1].Receiving.Count == 2 && m.LoadPanels.Item[1].Selected.Values.Count(v => v) == 2,
                "single panel selects only the two supports");
            Check(m.Lines.Count == 4, "single panel does not split beams");
            m = Rectangle(false);
            m.LoadPanels.ArrayLowerBound = 0;
            Check(Generate(m, false, new List<string>()).Count == 3, "three spaced panels with zero-based contour array");
            Check(m.LoadPanels.Item[1].Receiving.Count == 1 && m.LoadPanels.Item[2].Receiving.Count == 1 && m.LoadPanels.Item[3].Receiving.Count == 2,
                "edge strips feed edge beams; centre feeds supports");
            Check(m.Lines.Count == 10, "four support splits and two inset lines");
            m = Rectangle(true);
            Check(Generate(m, false, new List<string>()).Count == 3, "subdivided reversed segments and existing inset node supported");

            for (int failedSplit = 1; failedSplit <= 4; failedSplit++)
            {
                m = Rectangle(false);
                m.Lines.FailSplitAt = failedSplit;
                var notes = new List<string>();
                Check(Generate(m, false, notes).Count == 1, "split failure " + failedSplit + " falls back to closed full boundary");
                Check(m.Lines.Count == 4 + failedSplit - 1 && m.Nodes.Count == 4 + failedSplit - 1,
                    "split failure " + failedSplit + " retains valid splits and removes unused node");
            }
            for (int rejectedPanel = 1; rejectedPanel <= 3; rejectedPanel++)
            {
                m = Rectangle(false);
                m.LoadPanels.RejectAddAt = rejectedPanel;
                var notes = new List<string>();
                Check(Generate(m, false, notes).Count == 1 && m.LoadPanels.Count == 1,
                    "panel rejection " + rejectedPanel + " cleans partial panels and restores full boundary");
                Check(m.Lines.Count == 8 && m.LoadPanels.Item[1].Contour.Length == 8,
                    "panel rejection " + rejectedPanel + " removes insets and retains all split boundary pieces");
            }

            m = Rectangle(false);
            m.LoadPanels.FailSetLinesAt = 2;
            bool threw = false;
            var survivingBoundaryUids = Enumerable.Range(1, m.Lines.Count).Select(m.Lines.get_UID).ToList();
            try
            {
                OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions
                { EdgeSpacingMm = 300, AngleToleranceDeg = 15 }, 1, new List<string>(), survivingBoundaryUids);
            }
            catch (InvalidOperationException) { threw = true; }
            Check(threw && m.LoadPanels.Count == 0 && m.Lines.Count == 8, "configuration error is surfaced and partial panels/insets cleaned");
            Check(survivingBoundaryUids.Count == 8 && survivingBoundaryUids.All(uid => m.Lines.get_IndexOfUID(uid) > 0),
                "conversion restoration receives surviving child UIDs even when configuration throws");
            Array restore = survivingBoundaryUids.Select(uid => m.Lines.get_IndexOfUID(uid)).ToArray();
            Check(m.LoadPanels.AddFromLineIDs(ref restore) > 0, "conversion can restore a closed plain panel after configuration failure");

            m = Rectangle(false);
            var noSupports = OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions
            { NoSpacing = true, AngleToleranceDeg = 15, UseSpanAngle = true, SpanAngleDeg = 45 }, 1, new List<string>());
            Check(noSupports.Count == 0 && m.LoadPanels.Count == 0, "unsupported explicit angle cannot produce a panel with no receiving lines");
            m = Rectangle(false);
            Check(OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions
            { NoSpacing = true, SpanningDirection = 2, AngleToleranceDeg = 15 }, 1, new List<string>()).Count == 1 &&
                m.LoadPanels.Item[1].Receiving.SetEquals(new int[] { 1, 3 }), "Dir 2 overrides short-span support selection");

            m = Rectangle(false);
            m.Lines.AddLine(1, 3);
            Check(Generate(m, false, new List<string>()).Count == 0 && m.Lines.SplitCalls == 0, "branched/shared-bay selection rejected before splitting");
            m = Rectangle(false);
            m.Lines.Delete(4);
            Check(Generate(m, false, new List<string>()).Count == 0 && m.Lines.SplitCalls == 0, "open boundary rejected before splitting");
            m = Rectangle(false);
            m.Nodes.Data[2] = new RNode { x = 4, y = 0, z = 1 };
            Check(Generate(m, false, new List<string>()).Count == 0, "non-flat boundary rejected");

            // Sloped roofs. Corners are given in plan (u, v); the roof rises along `up`.
            Func<double, double, double, IAxisVMModel> roof = (width, slopeLength, turnDeg) =>
            {
                var r = new IAxisVMModel();
                double t = turnDeg * Math.PI / 180, pitch = 70 * Math.PI / 180;
                Func<double, double, int> node = (a, s) =>
                {
                    double y = s * Math.Cos(pitch);
                    return r.Nodes.Add(a * Math.Cos(t) - y * Math.Sin(t), a * Math.Sin(t) + y * Math.Cos(t), 3 + s * Math.Sin(pitch));
                };
                int q1 = node(0, 0), q2 = node(width, 0), q3 = node(width, slopeLength), q4 = node(0, slopeLength);
                r.Lines.AddLine(q1, q2); r.Lines.AddLine(q2, q3); r.Lines.AddLine(q3, q4); r.Lines.AddLine(q4, q1);
                return r; // lines 1,3: eaves / ridge; lines 2,4: rafters
            };
            Func<IAxisVMModel, OneWayPanelOptions, int[]> receivers = (r, o) =>
            {
                Check(OneWayPanelBuilder.GeneratePanels(r, Boundary(r), o, 1, new List<string>()).Count == 1, "sloped panel generated");
                return r.LoadPanels.Item[1].Receiving.OrderBy(i => i).ToArray();
            };
            var shortest = new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5 };
            foreach (double turn in new double[] { 0, 30 })
            {
                // 4 m wide, 8 m up the slope = 2.7 m in plan: the short span is still the 4 m width.
                Check(receivers(roof(4, 8, turn), shortest).SequenceEqual(new[] { 2, 4 }), "roof turned " + turn + ": shorter span measured on the slope");
                Check(receivers(roof(4, 8, turn), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, SpanningDirection = 3 })
                    .SequenceEqual(new[] { 1, 3 }), "roof turned " + turn + ": longer span runs up the slope");
                Check(receivers(roof(4, 8, turn), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleDeg = turn })
                    .SequenceEqual(new[] { 2, 4 }), "roof turned " + turn + ": plan angle along the eaves loads the rafters");
                Check(receivers(roof(4, 8, turn), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleDeg = turn + 90 })
                    .SequenceEqual(new[] { 1, 3 }), "roof turned " + turn + ": plan angle up the slope loads eaves and ridge");
            }
            var sl = roof(4, 8, 30);
            int roofSides = sl.Lines.Count;
            Func<int, int, double, int> onSide = (from, to, f) =>
            {
                RNode p = sl.Nodes.Data[from], q = sl.Nodes.Data[to];
                return sl.Nodes.Add(p.x + (q.x - p.x) * f, p.y + (q.y - p.y) * f, p.z + (q.z - p.z) * f);
            };
            int purlin = sl.Lines.AddLine(onSide(1, 4, 0.5), onSide(2, 3, 0.5));
            int below = sl.Lines.AddLine(sl.Nodes.Add(0, 0, 0), sl.Nodes.Add(3, 0, 0));
            var roofBoundary = Enumerable.Range(1, roofSides).Select(i => OneWayPanelBuilder.ResolveLine(sl, i)).ToList();
            OneWayPanelBuilder.GeneratePanels(sl, roofBoundary, new OneWayPanelOptions
            { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleDeg = 120 }, 1, new List<string>());
            var roofReceivers = sl.LoadPanels.Item[1].Receiving;
            Check(roofReceivers.Contains(purlin) && !roofReceivers.Contains(below), "purlin in the roof plane receives, a beam below does not");

            sl = roof(4, 8, 30);
            Check(OneWayPanelBuilder.GeneratePanels(sl, Boundary(sl), new OneWayPanelOptions
            { EdgeSpacingMm = 300, AngleToleranceDeg = 5 }, 1, new List<string>()).Count == 3 && sl.Lines.Count == 10,
                "edge strips on a sloped roof");

            // Walls: 8 m long, 3 m high; lines 1,3 horizontal, 2,4 vertical. Along X, along Y, skewed.
            var up = new double[] { 0, 0, 1 };
            foreach (double turn in new double[] { 0, 90, 37, 180 })
            {
                Func<OneWayPanelOptions> single = () => new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5 };
                OneWayPanelOptions a = single(), b = single();
                a.SpanVector = up;
                b.UseSpanAngle = true; b.SpanAngleDeg = turn + 90;
                Check(receivers(roof(4, 8, turn), a).SequenceEqual(receivers(roof(4, 8, turn), b)), "roof turned " + turn + ": up slope follows the roof");
                if (turn == 37) continue;
                foreach (double local in new double[] { 0, 90 })
                {
                    OneWayPanelOptions c = single(), d = single();
                    c.UseSpanAngle = true; c.SpanAngleIsLocal = true; c.SpanAngleDeg = local;
                    d.UseSpanAngle = true; d.SpanAngleDeg = local;
                    Check(receivers(roof(4, 8, turn), c).SequenceEqual(receivers(roof(4, 8, turn), d)), "roof turned " + turn + ": local " + local + " keeps to global axes in plan");
                }
            }
            foreach (double turn in new double[] { 0, 90, 37, 180 })
            {
                Func<IAxisVMModel> wall = () =>
                {
                    var r = new IAxisVMModel();
                    double x = 8 * Math.Cos(turn * Math.PI / 180), y = 8 * Math.Sin(turn * Math.PI / 180);
                    int q1 = r.Nodes.Add(0, 0, 0), q2 = r.Nodes.Add(x, y, 0), q3 = r.Nodes.Add(x, y, 3), q4 = r.Nodes.Add(0, 0, 3);
                    r.Lines.AddLine(q1, q2); r.Lines.AddLine(q2, q3); r.Lines.AddLine(q3, q4); r.Lines.AddLine(q4, q1);
                    return r;
                };
                Check(receivers(wall(), shortest).SequenceEqual(new[] { 1, 3 }), "wall at " + turn + ": shorter span runs up");
                Check(receivers(wall(), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleDeg = turn })
                    .SequenceEqual(new[] { 2, 4 }), "wall at " + turn + ": plan angle along it spans horizontally");
                Check(receivers(wall(), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleDeg = turn + 90 })
                    .SequenceEqual(new[] { 1, 3 }), "wall at " + turn + ": plan angle into it spans up");
                Check(receivers(wall(), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, SpanVector = up })
                    .SequenceEqual(new[] { 1, 3 }), "wall at " + turn + ": global Z spans up");
                foreach (double local in new double[] { 0, 90 })
                    Check(receivers(wall(), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleIsLocal = true, SpanAngleDeg = local })
                        .SequenceEqual(local == 0 ? new[] { 2, 4 } : new[] { 1, 3 }), "wall at " + turn + ": local angle " + local);
                Check(OneWayPanelBuilder.GeneratePanels(wall(), Boundary(wall()), new OneWayPanelOptions
                { EdgeSpacingMm = 300, AngleToleranceDeg = 5, SpanVector = up }, 1, new List<string>()).Count == 3,
                    "wall at " + turn + ": edge strips");
            }
            Check(receivers(roof(4, 8, 30), new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, SpanVector = up })
                .SequenceEqual(new[] { 1, 3 }), "global Z spans up a sloped roof");
            m = Rectangle(false); // 0.5 deg pitch still has an "up"
            double rise = 8 * Math.Tan(0.5 * Math.PI / 180);
            m.Nodes.Data[3] = new RNode { x = 4, y = 8, z = rise };
            m.Nodes.Data[4] = new RNode { x = 0, y = 8, z = rise };
            Check(receivers(m, new OneWayPanelOptions { NoSpacing = true, AngleToleranceDeg = 5, SpanVector = up })
                .SequenceEqual(new[] { 1, 3 }), "global Z on a very shallow roof");
            m = Rectangle(false);
            Check(OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions
            { NoSpacing = true, AngleToleranceDeg = 5, SpanVector = up }, 1, new List<string>()).Count == 0 && m.LoadPanels.Count == 0,
                "global Z on a horizontal panel is rejected");
            // Auto follows the panel's own edges: shorter span vs. the same turned 90 deg.
            m = Rectangle(false); // 4 wide (X) x 8 long (Y): lines 1,3 along X, 2,4 along Y
            OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions { NoSpacing = true, SpanningDirection = 0, AngleToleranceDeg = 15 }, 1, new List<string>());
            Check(m.LoadPanels.Item[1].Receiving.SetEquals(new int[] { 2, 4 }), "Auto shorter: spans the 4 m way onto the long sides");
            m = Rectangle(false);
            OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions { NoSpacing = true, SpanningDirection = 3, AngleToleranceDeg = 15 }, 1, new List<string>());
            Check(m.LoadPanels.Item[1].Receiving.SetEquals(new int[] { 1, 3 }), "Auto longer: spans the 8 m way onto the short sides");
            m = new IAxisVMModel(); // the same bay rotated 30 deg: Auto must still pick the bay's short span
            double c30 = Math.Cos(Math.PI / 6), s30 = Math.Sin(Math.PI / 6);
            Func<double, double, int> rn = (u, v) => m.Nodes.Add(u * c30 - v * s30, u * s30 + v * c30, 0);
            int r1 = rn(0, 0), r2 = rn(4, 0), r3 = rn(4, 8), r4 = rn(0, 8);
            m.Lines.AddLine(r1, r2); m.Lines.AddLine(r2, r3); m.Lines.AddLine(r3, r4); m.Lines.AddLine(r4, r1);
            OneWayPanelBuilder.GeneratePanels(m, Boundary(m), new OneWayPanelOptions { NoSpacing = true, SpanningDirection = 0, AngleToleranceDeg = 15 }, 1, new List<string>());
            Check(m.LoadPanels.Item[1].Receiving.SetEquals(new int[] { 2, 4 }), "Auto shorter on a rotated bay uses the bay's own edges");
            Check(new OneWayPanelOptions { NoSpacing = true, SpanningDirection = 4, AngleToleranceDeg = 15 }.Validate() != null, "unknown span option rejected");

            // Intermediate members inside the bay (4 wide in X, 8 long in Y; short span = X).
            m = Rectangle(false);
            int boundaryCount = m.Lines.Count;
            int ia = m.Nodes.Add(1, 0, 0), ib = m.Nodes.Add(1, 8, 0);   // along Y = across the X span
            int across = m.Lines.AddLine(ia, ib);
            int pa = m.Nodes.Add(0, 4, 0), pb = m.Nodes.Add(4, 4, 0);   // along X = parallel to the span
            int along = m.Lines.AddLine(pa, pb);
            int ta = m.Nodes.Add(3, 0, 0), tb = m.Nodes.Add(3.5, 8, 0); // ~3.6 deg off "across"
            int tilted = m.Lines.AddLine(ta, tb);
            int plainA = m.Nodes.Add(2, 0, 0), plainB = m.Nodes.Add(2, 8, 0);
            int plain = m.Lines.AddLine(plainA, plainB, ELineType.ltSimpleLine);
            var boundaryOnly = Enumerable.Range(1, boundaryCount).Select(i => OneWayPanelBuilder.ResolveLine(m, i)).ToList();
            var interiorNotes = new List<string>();
            Check(OneWayPanelBuilder.GeneratePanels(m, boundaryOnly, new OneWayPanelOptions
            { NoSpacing = true, AngleToleranceDeg = 5, UseSpanAngle = true, SpanAngleDeg = 0 }, 1, interiorNotes).Count == 1,
                "single panel with interior members generated");
            var recv = m.LoadPanels.Item[1].Receiving;
            Check(recv.Contains(across) && recv.Contains(tilted), "interior members across the span (within tolerance) receive load");
            Check(!recv.Contains(along) && !recv.Contains(plain), "members along the span and plain lines receive nothing");
            Check(m.LoadPanels.Item[1].Selected.Values.Count(v => v) == 2, "edge flags still mark only the two boundary supports");
            Check(interiorNotes.Any(n => n.Contains("2 intermediate member")), "interior receivers are reported");

            m = Rectangle(false);
            boundaryCount = m.Lines.Count;
            ia = m.Nodes.Add(1, 0, 0); ib = m.Nodes.Add(1, 8, 0);
            across = m.Lines.AddLine(ia, ib);
            ta = m.Nodes.Add(3, 0, 0); tb = m.Nodes.Add(3.5, 8, 0);
            tilted = m.Lines.AddLine(ta, tb);
            boundaryOnly = Enumerable.Range(1, boundaryCount).Select(i => OneWayPanelBuilder.ResolveLine(m, i)).ToList();
            OneWayPanelBuilder.GeneratePanels(m, boundaryOnly, new OneWayPanelOptions
            { NoSpacing = true, AngleToleranceDeg = 2, UseSpanAngle = true, SpanAngleDeg = 0 }, 1, new List<string>());
            recv = m.LoadPanels.Item[1].Receiving;
            Check(recv.Contains(across) && !recv.Contains(tilted), "a member outside the tolerance receives nothing");

            m = Rectangle(false);
            boundaryCount = m.Lines.Count;
            pa = m.Nodes.Add(0, 4, 0); pb = m.Nodes.Add(4, 4, 0);       // across the Y span, through the centre and both strips
            int mid = m.Lines.AddLine(pa, pb);
            boundaryOnly = Enumerable.Range(1, boundaryCount).Select(i => OneWayPanelBuilder.ResolveLine(m, i)).ToList();
            Check(OneWayPanelBuilder.GeneratePanels(m, boundaryOnly, new OneWayPanelOptions
            { EdgeSpacingMm = 300, AngleToleranceDeg = 10, UseSpanAngle = true, SpanAngleDeg = 90 }, 1, new List<string>()).Count == 3,
                "edge strips generated with an intermediate beam");
            int midNow = m.Lines.get_IndexOfUID(m.Lines.get_UID(mid));
            Check(m.LoadPanels.Item[3].Receiving.Contains(midNow) &&
                  !m.LoadPanels.Item[1].Receiving.Contains(midNow) && !m.LoadPanels.Item[2].Receiving.Contains(midNow),
                "intermediate beam loads from the centre panel only, not from the edge strips");

            Console.WriteLine(checks + " checks passed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}

namespace AxisVM
{
    public enum ELongBoolean { False = 0, True = 1 }
    public enum ELineGeomType { lgtStraightLine }
    public enum ELineType { ltTruss = 0, ltBeam = 1, ltRib = 2, ltSimpleLine = 7 }
    public struct RLineGeomData { }
    public struct RNode { public double x, y, z; }
    public sealed class IAxisVMModel
    {
        public readonly Nodes Nodes = new Nodes();
        public readonly Lines Lines;
        public readonly Panels LoadPanels;
        public IAxisVMModel() { Lines = new Lines(); LoadPanels = new Panels(this); }
    }
    public sealed class Nodes
    {
        internal readonly Dictionary<int, RNode> Data = new Dictionary<int, RNode>();
        private int next;
        public int Count { get { return Data.Count; } }
        public int Add(double x, double y, double z) { Data[++next] = new RNode { x = x, y = y, z = z }; return next; }
        public int GetNode(int id, ref RNode node) { node = Data[id]; return id; }
        public int Delete(int id) { return Data.Remove(id) ? 1 : -1; }
    }
    public sealed class Line
    {
        internal Lines Owner;
        internal int Uid;
        public int StartNode, EndNode;
        public ELineType LineType = ELineType.ltBeam;
        public ELineGeomType GeomType { get { return ELineGeomType.lgtStraightLine; } }
        public int SplitByNode(int node, out int first, out int second)
        {
            first = second = 0;
            if (++Owner.SplitCalls == Owner.FailSplitAt) return -1;
            Owner.Delete(Owner.get_IndexOfUID(Uid));
            first = Owner.AddLine(StartNode, node, LineType);
            second = Owner.AddLine(node, EndNode, LineType);
            return 1;
        }
    }
    public sealed class Lines
    {
        private readonly List<Line> data = new List<Line>();
        private int nextUid;
        public int SplitCalls, FailSplitAt;
        public int Count { get { return data.Count; } }
        public Lines Item { get { return this; } }
        [System.Runtime.CompilerServices.IndexerName("Entry")]
        public Line this[int id] { get { return data[id - 1]; } }
        public int AddLine(int a, int b, ELineType type = ELineType.ltBeam) { data.Add(new Line { Owner = this, Uid = ++nextUid, StartNode = a, EndNode = b, LineType = type }); return Count; }
        // IAxisVMLines.Add makes a plain line without an element, as in AxisVM.
        public int Add(int a, int b, ELineGeomType type, ref RLineGeomData geom) { return AddLine(a, b, ELineType.ltSimpleLine); }
        public int get_UID(int id) { return this[id].Uid; }
        public int get_IndexOfUID(int uid) { return data.FindIndex(l => l.Uid == uid) + 1; }
        public int Delete(int id) { data.RemoveAt(id - 1); return 1; }
    }
    public sealed class Panel
    {
        internal int Uid;
        internal Panels Owner;
        public int[] Contour;
        public ELongBoolean Auto;
        public readonly HashSet<int> Receiving = new HashSet<int>();
        public readonly Dictionary<int, bool> Selected = new Dictionary<int, bool>();
        public int SetLines(ref Array ids)
        {
            if (++Owner.SetCalls == Owner.FailSetLinesAt) return -1;
            foreach (int id in ids) Receiving.Add(id);
            return ids.Length;
        }
        public int GetContourLineIDs(ref Array ids)
        {
            ids = Array.CreateInstance(typeof(int), new int[] { Contour.Length }, new int[] { Owner.ArrayLowerBound });
            for (int i = 0; i < Contour.Length; i++) ids.SetValue(Contour[i], i + Owner.ArrayLowerBound);
            return Contour.Length;
        }
        public void set_SelectedEdge(int id, ELongBoolean selected)
        {
            if (id < 1 || id > Contour.Length) throw new Exception("Invalid edge index");
            Selected[id] = selected == ELongBoolean.True;
        }
    }
    public sealed class Panels
    {
        private readonly IAxisVMModel model;
        private readonly List<Panel> data = new List<Panel>();
        private int nextUid, addCalls;
        public int RejectAddAt, FailSetLinesAt, SetCalls, ArrayLowerBound = 1;
        public Panels(IAxisVMModel model) { this.model = model; }
        public int Count { get { return data.Count; } }
        public Panels Item { get { return this; } }
        [System.Runtime.CompilerServices.IndexerName("Entry")]
        public Panel this[int id] { get { return data[id - 1]; } }
        public int get_UID(int id) { return this[id].Uid; }
        public int get_IndexOfUID(int uid) { return data.FindIndex(p => p.Uid == uid) + 1; }
        public int Delete(int id) { data.RemoveAt(id - 1); return 1; }
        public int AddFromLineIDs(ref Array ids)
        {
            if (++addCalls == RejectAddAt) return -1;
            var boundary = new List<ResolvedLine>();
            foreach (int id in ids) boundary.Add(OneWayPanelBuilder.ResolveLine(model, id));
            if (OneWayPanelBuilder.ValidateBoundary(model, boundary) != null) return -2;
            data.Add(new Panel { Uid = ++nextUid, Owner = this, Contour = ids.Cast<int>().ToArray() });
            return Count;
        }
    }
}

namespace AxisVM_plugin.Core
{
    /// <summary>The bulk reading of the add-on, on the stand-in model.</summary>
    internal sealed class ModelTable
    {
        public readonly int Lines; public readonly int[] A, B; public readonly double[] X, Y, Z; public readonly bool[] Straight; private readonly bool[] built;
        public ModelTable(IAxisVMModel m)
        {
            Lines = m.Lines.Count; int nodes = m.Nodes.Count; A = new int[Lines + 1]; B = new int[Lines + 1]; Straight = new bool[Lines + 1]; built = new bool[Lines + 1]; X = new double[nodes + 1]; Y = new double[nodes + 1]; Z = new double[nodes + 1];
            for (int i = 1; i <= Lines; i++) { A[i] = m.Lines.Item[i].StartNode; B[i] = m.Lines.Item[i].EndNode; Straight[i] = m.Lines.Item[i].GeomType == ELineGeomType.lgtStraightLine; built[i] = m.Lines.Item[i].LineType != ELineType.ltSimpleLine; }
            for (int i = 1; i <= nodes; i++) { RNode n = new RNode(); m.Nodes.GetNode(i, ref n); X[i] = n.x; Y[i] = n.y; Z[i] = n.z; }
        }
        public bool IsBuilt(int line) { return built[line]; }
    }
}
