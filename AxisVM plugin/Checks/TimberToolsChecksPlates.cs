using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;

internal static partial class TimberToolsChecks
{
    private static JointInput Plated(PlateSet set, params JointLayer[] members) { return new JointInput { Kind = JointKind.Plates, Plates = set, Steel = 8, Gap = 10, First = new Fastener { Id = set == PlateSet.Outside ? "Bolt 12" : "Dowel 12", Type = set == PlateSet.Outside ? "Bolt" : "Dowel", D = 12, Fu = 360, DHead = 36 }, Rows = 2, Columns = 3, A1 = 60, A2 = 60, Layers = members.ToList() }; }
    private static JointLayer Leg(string name, double b, double h, double angle, double end = 85) { JointMember m = Wood(b, h, false); m.Name = name; return new JointLayer { M = m, Angle = angle, End = end }; }
    private static JointForce On(params double[][] each) { return new JointForce { Layers = each.ToList(), Duration = LoadDuration.MediumTerm }; }

    /// <summary>Steel plates at any angle: the same numbers as a splice where it is one, and a moment joint by hand.</summary>
    private static void PlateChecks()
    {
        foreach (Edition by in new[] { Edition.Ec2004, Edition.Ec2025 }) foreach (PlateSet set in new[] { PlateSet.Middle, PlateSet.Outside })
        {
            JointInput p = Plated(set, Leg("Left", 120, 240, 180), Leg("Right", 120, 240, 0)), q = new JointInput { Kind = set == PlateSet.Middle ? JointKind.Splice : JointKind.SplicePlates, A = Wood(120, 240, false), First = p.First, Rows = 2, Columns = 3, A1 = 60, A2 = 60, A3 = 85, Steel = 8 };
            JointResult a = Joint(p, On(new[] { -30.0, 0, 0 }, new[] { 30.0, 0, 0 }), by), b = Joint(q, new JointForce { N = 30, Duration = LoadDuration.MediumTerm }, by); int same = 0;
            foreach (JointRow x in b.Rows.Where(x => x.Row.Name.StartsWith("First member: ") && !x.Row.Name.EndsWith("net section"))) foreach (string who in new[] { "Left", "Right" }) { CheckRow y = RowOf(a, x.Row.Name.Replace("First member", who)); Near(y.Rd, x.Row.Rd, 1e-9, by + " " + set + ", as a splice: " + y.Name); Near(y.Ed, x.Row.Ed, 1e-9, by + " " + set + ", as a splice, effect: " + y.Name); same++; }
            Check(same >= 12, by + " " + set + ": " + same + " checks of a splice are the same");
        }

        // beam 160 x 400 on a post 160 x 300 that runs through: 15 kN down and 20 kNm at the joint point, dowels 4 x 3, 60 mm apart, first one 160 + 85 mm from the point
        JointInput t = Plated(PlateSet.Middle, Leg("Post", 160, 300, 90), Leg("Beam", 160, 400, 0)); t.Layers[0].Through = true; t.Rows = 4; t.Steel = 10; JointForce f = On(new[] { 0.0, 15, 20 }, new[] { 0.0, -15, -20 });
        foreach (Edition by in new[] { Edition.Ec2004, Edition.Ec2025 })
        {
            JointResult r = Joint(t, f, by); Near(RowOf(r, "Beam: most loaded dowel").Ed, Math.Sqrt(Math.Pow(15.425e6 * 90 / 82800, 2) + Math.Pow(15.425e6 * 60 / 82800 + 1250, 2)) / 1000, 1e-9, "beam: moment 20 - 15 x 0.305 = 15.425 kNm at the dowels, sum of r² 82800 mm² [kN]");
            Near(RowOf(r, "Beam: row along the grain").Ed, 3 * 15.425e6 * 90 / 82800 / 1000, 1e-9, "beam: its outer row [kN]"); double col = 4 * 15.425e6 * 60 / 82800 / 1000; if (by == Edition.Ec2004) Near(RowOf(r, "Beam: splitting").Ed, col + 10, 1e-9, "beam: two neighbouring columns pull across the grain, more than the shear force [kN]"); else Check(r.Rows.All(x => x.Row.Name != "Beam: splitting"), "11.6.1(3): no splitting check, the dowels reach 290 of 400 mm"); Near(RowOf(r, "Beam: shear inside the group").Ed, col - 5, 1e-9, "beam: shear between its columns [kN]");
            double hole = 12, inertia = 150 * (Math.Pow(400, 3) / 12 - 4 * Math.Pow(hole, 3) / 12 - hole * 2 * (900 + 8100)); Near(RowOf(r, "Beam: section at the holes").Ed, 14.525e6 / (inertia / 200) / (24 * 0.8 / 1.3), 1e-9, "beam: 14.525 kNm behind its last dowels, on what the holes and the slot leave");
            double back = 20e6 * 90 / 82800 + 15000 / 12.0, up = 20e6 * 60 / 82800; Near(RowOf(r, "Post: most loaded dowel").Ed, Math.Sqrt(back * back + up * up) / 1000, 1e-9, "post: takes 15 kN and 20 kNm at the joint point [kN]"); if (by == Edition.Ec2025) Near(RowOf(r, "Beam: row shear").Ed, 4 * 3 * 15.425e6 * 90 / 82800 / 1000, 1e-9, "the outer row four times against row shear [kN]"); Check(r.Rows.All(x => x.Row.Name != "Post: row shear"), "a member that runs through has no end to tear out");
            Near(RowOf(r, "Plate: worst straight cut").Clause.Length, 20, 1, "the plate is checked"); double turn = r.Turn, eta = r.Eta;

            // turned by 37° and seen from behind: nothing changes
            double c = Math.Cos(37 * Math.PI / 180), s = Math.Sin(37 * Math.PI / 180); JointInput u = t.Copy(); u.Layers = t.Layers.Select(l => { JointLayer x = l.Copy(); x.Angle += 37; return x; }).ToList(); JointResult w = Joint(u, On(f.Layers.Select(v => new[] { v[0] * c - v[1] * s, v[0] * s + v[1] * c, v[2] }).ToArray()), by); Compare(r, w, by + ", the joint turned by 37°");
            u.Layers = t.Layers.Select(l => { JointLayer x = l.Copy(); x.Angle = 180 - x.Angle; return x; }).ToList(); w = Joint(u, On(f.Layers.Select(v => new[] { -v[0], v[1], -v[2] }).ToArray()), by); Compare(r, w, by + ", the joint from behind");
            f.Back = new[] { 0.0, 40, 0 }; w = Joint(t, f, by); Check(RowOf(w, "Post: section at the holes").Done, "with the forces beside the joint the post has its section check"); f.Back = null;
        }
        foreach (Edition by in new[] { Edition.Ec2004, Edition.Ec2025 })
        {
            // the post ends 120 mm behind its dowels: the same forces on it, now with an end that can tear out
            JointInput end = t.Copy(); end.Layers = t.Layers.Select(l => l.Copy()).ToList(); end.Layers[0].Through = false; end.Layers[0].Here = true; end.Layers[0].End = 120; JointResult a = Joint(end, f, by), b = Joint(t, f, by); Near(RowOf(a, "Post: most loaded dowel").Ed, RowOf(b, "Post: most loaded dowel").Ed, 1e-9, by + ", post that ends behind the joint: its dowels as in one that runs through [kN]"); Near(RowOf(a, "Post: to the end, a3").Rd, 120, 1e-9, "its end distance"); Near(RowOf(a, "Post: block shear").Ed, 4 * (3 * 20e6 * 90 / 82800 + 3 * 15000 / 12.0) / 1000, 1e-9, "its hardest row towards the end, four times [kN]");
            double inertia = 150 * (Math.Pow(300, 3) / 12 - 4 * Math.Pow(12, 3) / 12 - 12 * 2 * (900 + 8100)), area = 150 * (300 - 4 * 12); Near(RowOf(a, "Post: section at the holes").Ed, (15000 / area / 14.5 + 20e6 / (inertia / 150) / 24) * 1.3 / 0.8, 1e-9, "its section above the dowels: 15 kN pull and 20 kNm"); Near(a.Layout.Places[1].C, b.Layout.Places[1].C, 1e-9, "the beam stays where it was");
            // three ties at 120° with 20 kN each: in balance without a member that goes past
            JointResult y = Joint(Plated(PlateSet.Middle, Leg("A", 120, 160, 90), Leg("B", 120, 160, 210), Leg("C", 120, 160, 330)), On(new[] { 0.0, 20, 0 }, new[] { -20 * Math.Sqrt(3) / 2, -10, 0 }, new[] { 20 * Math.Sqrt(3) / 2, -10, 0 }), by); Check(y.Rows.All(x => x.Row.Done), by + ", star of three ties: nothing open"); foreach (string who in new[] { "A", "B", "C" }) Near(RowOf(y, who + ": most loaded dowel").Ed, 20 / 6.0, 1e-6, by + ", star of three ties: " + who + ", six dowels [kN]");
        }
        JointResult open = Joint(Plated(PlateSet.Middle, Leg("A", 120, 200, 0), Leg("B", 120, 200, 120)), On(new[] { 10.0, 0, 0 }, new[] { 0.0, 0, 0 })); Check(!RowOf(open, "Balance of the forces").Done, "forces that do not add up leave a gusset open"); Refuses(delegate { Joint(Plated(PlateSet.Outside, Leg("A", 120, 200, 0), Leg("B", 100, 200, 120)), On(new[] { 1.0, 0, 0 }, new[] { -1.0, 0, 0 })); }, "outside plates on members of two widths");

        JointInput lone = Plated(PlateSet.Middle, Leg("Post", 160, 300, 90), Leg("Beam", 160, 400, 0)); lone.Layers[0].Through = true; lone.Layers[1].Rows = lone.Layers[1].Columns = 1; Check(RowOf(Joint(lone, On(new[] { 0.0, 1, 1 }, new[] { 0.0, -1, -1 })), "Beam: moment on one fastener").Eta > 1, "one dowel takes no moment");
        List<TimberMaterial> wood = new List<TimberMaterial> { new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420, RhoK = 350, Fm = 24, Ft = 14.5, Fc = 21, Fc90 = 2.5, Fv = 4 } }; using (AxisVM_plugin.UI.ConnectionCheckForm w = new AxisVM_plugin.UI.ConnectionCheckForm(new ConnectionModel(), wood, Fasteners.Load()))
        {
            w.Members(PlateSet.Middle, new object[] { "A", 160, 200, 0, 0, 10, 0, 0 }, new object[] { "B", 160, 200, 120, 0, 5, 0, 0 }); Check(w.Result != null && w.Result.Any(x => x.Key.Row.Name == "Balance of the forces" && !x.Key.Row.Done), "window: own forces that are not in balance stay as entered and open: " + w.Outcome);
            w.Members(PlateSet.Outside, new object[] { "Post", 160, 320, 90, 2, 0, 0, 0 }, new object[] { "Beam", 160, 400, 180, 0, -4, 8, 10 }); JointForce f2 = w.Result[0].Value; Near(f2.Layers[1][0], 4, 1e-9, "window: a beam on the left in compression pushes to the right [kN]"); Near(f2.Layers[1][1], -8, 1e-9, "window: its V above 0 presses down [kN]"); Near(f2.Layers[0][1], 8, 1e-9, "window: the post takes the rest [kN]"); Near(f2.Layers[0][2], -10, 1e-9, "window: and the moment [kNm]");
            List<string> unused = w.Fill(JointKind.Plates, 0, 0, false, false, new Dictionary<string, string> { { "plates", "outside" }, { "fastener", "Bolt M12 8.8" }, { "rows", "2" }, { "columns", "4" }, { "steel_mm", "12" }, { "gap_mm", "7" }, { "plate_steel", "S355" }, { "plate_e1_mm", "41" } }); JointInput took = w.Checked; Check(unused.Count == 0 && took.Plates == PlateSet.Outside && took.First.Id == "Bolt M12 8.8" && took.Rows == 2 && took.Columns == 4 && took.Steel == 12 && took.Gap == 7 && took.SteelGrade == "S355" && took.E1 == 41, "assistant: what is given for steel plates is what is checked: " + took.First.Id + ", " + took.Rows + " x " + took.Columns);
            foreach (AxisVM_plugin.UI.ConnectionCheckForm.Example x0 in AxisVM_plugin.UI.ConnectionCheckForm.Examples) { w.Start(x0.Name); Check(w.Result != null && w.Checked.Kind == x0.Kind && w.Checked.Layers.Count == x0.All.Length && w.Result.All(x => x.Key.Row.Done && !(x.Key.Row.Eta > 1.0000001)), "window: the example \"" + x0.Name + "\" holds: " + w.Outcome + (w.Result == null ? "" : string.Concat(w.Result.Where(x => !(x.Key.Row.Eta <= 1.0000001)).Select(x => " | " + x.Key.Row.Name + " " + x.Key.Row.Eta.ToString("0.00") + " " + x.Key.Row.Note)))); }
            foreach (JointKind k2 in new[] { JointKind.Bolts, JointKind.Hanger, JointKind.Plates, JointKind.Splice, JointKind.Plates }) { w.Choose(k2); Check(w.Result != null && (k2 != JointKind.Plates || w.Result.All(x => !x.Key.Distance || x.Key.Row.Eta < 1.0000001)), "window: switched to " + k2 + ": " + w.Outcome); }
        }

        // two plates in slots, 160 mm: 34 + 8 + 76 + 8 + 34; by hand with f_h 25.256, M_y 0.3 x 360 x 12^2.6: outer pieces as with one plate, the middle one as between two
        JointInput two = Plated(PlateSet.TwoMiddle, Leg("Left", 160, 240, 180), Leg("Right", 160, 240, 0)); two.Outer = 34; JointResult d = Joint(two, On(new[] { -30.0, 0, 0 }, new[] { 30.0, 0, 0 })); double fh = 0.082 * 0.88 * 350, my = 0.3 * 360 * Math.Pow(12, 2.6), thin = fh * 34 * 12, one = thin * (Math.Sqrt(2 + 4 * my / (fh * 12 * 34 * 34)) - 1), both = 2.3 * Math.Sqrt(my * fh * 12), lean = Math.Min(0.5 * fh * 76 * 12, 1.15 * Math.Sqrt(2 * my * fh * 12)), stiff = Math.Min(0.5 * fh * 76 * 12, both), mid = lean + (stiff - lean) * (8 - 6) / 6; Near(RowOf(d, "Left: most loaded dowel").Rd, (2 * Math.Min(thin, Math.Min(one, both)) + 2 * mid) * 0.8 / 1.3 / 1000, 1e-6, "two plates, four shear planes [kN]");
    }

    private static void Compare(JointResult a, JointResult b, string what) { Check(a.Rows.Count == b.Rows.Count, what + ": the same checks"); foreach (JointRow x in a.Rows) { CheckRow y = b.Rows.Where(z => z.Row.Name == x.Row.Name || x.Row.Name.Contains("edge, a4") && z.Row.Name.Contains("edge, a4") && z.Row.Name.StartsWith(x.Row.Name.Split(':')[0])).OrderBy(z => Math.Abs(z.Row.Ed - x.Row.Ed)).First().Row; if (Math.Abs(y.Eta - x.Row.Eta) > 0.02 * Math.Abs(x.Row.Eta) && x.Row.Name.StartsWith("Plate: ") || !x.Row.Name.StartsWith("Plate: ") && Math.Abs(y.Eta - x.Row.Eta) > 1e-6) Check(false, what + ": " + x.Row.Name + " " + x.Row.Eta + " and " + y.Eta); } }

    /// <summary>A post that runs on with an arm of 1.5 m to the right and a strut of 2 m that hangs free at 60°, both loaded at their tips; and a knee: a beam rigid on the top of a post.</summary>
    private static int[] Arms(int c24, int post, int beam, int g, int q)
    {
        RPoint3d e0 = new RPoint3d(); int joint = m.Nodes.Add(0, 40, 0), foot = m.Nodes.Add(0, 40, -3), head = m.Nodes.Add(0, 40, 3), arm = m.Nodes.Add(1.5, 40, 0), skew = m.Nodes.Add(-1, 40, Math.Sqrt(3)); foreach (int[] k in new[] { new[] { foot, joint }, new[] { joint, head }, new[] { joint, arm }, new[] { skew, joint } }) m.Lines.Item[Line(k[0], k[1])].DefineAsTimberBeam(c24, 1, 0.6, k[0] == foot || k[1] == head ? post : beam, k[0] == foot || k[1] == head ? post : beam, ref e0, ref e0); Support(foot, 1, 1, 1, 1, 1, 1);
        int knee = m.Nodes.Add(0, 50, 0), base2 = m.Nodes.Add(0, 50, -3), tip = m.Nodes.Add(2, 50, 0.5); foreach (int[] k in new[] { new[] { base2, knee }, new[] { knee, tip } }) m.Lines.Item[Line(k[0], k[1])].DefineAsTimberBeam(c24, 1, 0.6, k[0] == base2 ? post : beam, k[0] == base2 ? post : beam, ref e0, ref e0); Support(base2, 1, 1, 1, 1, 1, 1);
        foreach (RLoadNodalForce p in new[] { new RLoadNodalForce { LoadCaseId = q, NodeId = arm, Fz = -2, Fx = 1 }, new RLoadNodalForce { LoadCaseId = q, NodeId = skew, Fx = 1.2, Fz = -0.4 }, new RLoadNodalForce { LoadCaseId = q, NodeId = head, Fx = 0.5 }, new RLoadNodalForce { LoadCaseId = q, NodeId = tip, Fz = -1.5 } }) { RLoadNodalForce w = p; m.Loads.AddNodalForce(ref w); } return new[] { joint, knee };
    }

    /// <summary>What the tool reads at these joints against statics, and the window on them.</summary>
    private static void PlatesLive(int[] nodes)
    {
        ConnectionModel c = ConnectionCheckFunction.Read(m_app, m, new List<int>(), new HashSet<int> { nodes[0] }); NodeLayers n = NodeLayers.Of(c.Joints[0].Value, new List<string>(), true); Check(n.Layers.Count == 3 && n.Layers.Count(l => l.Through) == 1 && n.Layers[0].Through, "plates: the post runs through, arm and strut end: " + string.Join(", ", n.Layers.Select(l => l.Name + " " + l.Angle + "°")));
        JointForce f = n.Forces(c, new List<string>()).OrderByDescending(x => x.Layers.Max(v => Math.Abs(v[2]))).First(); double way = Vec3.Dot(n.X, new Vec3(1, 0, 0)); Near(Math.Abs(way), 1, 1e-9, "plates: X lies along the model's");
        for (int i = 0; i < 3; i++)
        {
            double a = n.Layers[i].Angle; bool arm = Math.Abs(Math.Sin(a * Math.PI / 180)) < 0.1; if (n.Layers[i].Through) continue; double fx = 1.5 * (arm ? 1 : 1.2), fz = 1.5 * (arm ? -2 : -0.4), x = arm ? 1.5 : -1, z = arm ? 0 : Math.Sqrt(3); double[] v = f.Layers[i]; Near(v[0], way * fx, 1e-3, n.Layers[i].Name + ": force to the right [kN]"); Near(v[1], fz, 1e-3, n.Layers[i].Name + ": force up [kN]"); Near(v[2], way * (x * fz - z * fx), 1e-3, n.Layers[i].Name + ": moment at the joint by statics [kNm]");
        }
        for (int k = 0; k < 3; k++) Check(Math.Abs(f.Layers.Sum(v => v[k])) < 0.01, "plates: the joint is in balance, part " + k); Check(f.Back != null, "plates: the piece of the post behind the joint has its forces"); int runs = n.Ends.FindIndex(e => e.Count == 2); bool below = Vec3.Dot(n.Ends[runs][1].End.Inward, new Vec3(0, 0, 1)) < 0;
        double[] top = { way * 0.75, 0, -way * 3 * 0.75 }, back = below ? f.Layers[runs].Select((v, k) => v - top[k]).ToArray() : top; for (int k = 0; k < 3; k++) Check(Math.Abs(f.Back[k] - back[k]) < 0.01, "plates: the piece behind, part " + k + ": " + f.Back[k].ToString("0.000") + ", by statics " + back[k].ToString("0.000"));
        foreach (int node in nodes) using (AxisVM_plugin.UI.ConnectionCheckForm w = new AxisVM_plugin.UI.ConnectionCheckForm(ConnectionCheckFunction.Read(m_app, m, new List<int>(), new HashSet<int> { node }), TimberMaterials.Load(m_app, m), Fasteners.Load())) { w.Choose(JointKind.Plates); Check(w.Result != null && w.Result.Any(x => x.Key.Row.Name.StartsWith("Plate: ")) && w.Result.All(x => x.Key.Row.Done), "window, steel plates at node " + node + ": " + w.Outcome + " " + w.Said + " " + string.Join(" ", w.Told())); if (w.Result != null) Paper(w.Paper(true), "joint-plates-" + node, true); }
        // the knee as a butt joint: the pressure and the force along its cut by statics of the arm
        using (AxisVM_plugin.UI.ConnectionCheckForm w = new AxisVM_plugin.UI.ConnectionCheckForm(ConnectionCheckFunction.Read(m_app, m, new List<int>(), new HashSet<int> { nodes[1] }), TimberMaterials.Load(m_app, m), Fasteners.Load()))
        {
            w.Choose(JointKind.Butt); Check(w.Result != null && w.Checked.Layers.Count == 2, "window, butt joint at the knee: " + w.Outcome); JointForce worst = w.Result.First(x => x.Key.Row.Name.StartsWith("Screws across")).Value; ButtLayout cut = ButtLayout.Cut(w.Checked); Near(Math.Abs(cut.Beta[0] - cut.Beta[1]), 0, 1e-6, "the cut halves the angle"); Near(cut.Beta[0], 45 - Math.Atan2(0.5, 2) * 90 / Math.PI, 0.1, "knee: angle of the cut to the grain"); double down = 1.5 * 1.5, along = Math.Abs(down * cut.B[1]); Near(Math.Abs(cut.Along(worst.Layers[0])), along, 0.02, "knee: force along the cut by statics [kN]"); Check(w.Result.Any(x => x.Key.Row.Name == "Moment in the joint" && !x.Key.Row.Done), "knee with a moment of the arm: open, steel plates are named"); Paper(w.Paper(true), "joint-butt", true);
        }
    }
}
