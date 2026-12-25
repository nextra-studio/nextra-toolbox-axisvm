using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Media.Media3D;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Results;
using Nextra.Ui;

// The windows with made-up data. A new window = one more line in All().
internal static class UiPreviewWindows
{
    private static Point3D P(double x, double y, double z) { return new Point3D(x, y, z); }

    /// <summary>A small hall: two bays, columns, main beams, ribs between them.</summary>
    internal static Scene3 Hall(bool ribs)
    {
        Scene3 s = new Scene3(); int id = 1;
        for (int i = 0; i <= 2; i++)
            for (int j = 0; j <= 1; j++) s.Bars.Add(new Bar3(id++, P(i * 6, j * 5, 0), P(i * 6, j * 5, 3.5)) { Context = true });
        for (int j = 0; j <= 1; j++) for (int i = 0; i < 2; i++) s.Bars.Add(new Bar3(id++, P(i * 6, j * 5, 3.5), P(i * 6 + 6, j * 5, 3.5)) { Width = .15, Depth = .3, Tip = "Beam\nIPE 300\n6.00 m" });
        if (ribs) for (int i = 0; i <= 6; i++) s.Bars.Add(new Bar3(id++, P(i * 2, 0, 3.5), P(i * 2, 5, 3.5)) { Width = .1, Depth = .2, Tip = "Beam\n100 x 200\n5.00 m" });
        return s;
    }

    public static void All()
    {
        UiPreview.Render("EndPins", delegate
        {
            Scene3 s = Hall(true);
            for (int i = 0; i <= 6; i++) for (int j = 0; j <= 1; j++) s.Marks.Add(new Mark3 { At = P(i * 2, j * 5, 3.5), Sign = Sign3.Hinge });
            return new EndPinAssignForm(s, null) { Chip = "7 lines" };
        }, UiPreview.Then("options", delegate(Form f) { UiPreview.Get<RadioButton>(f, "radHinge").Checked = true; UiPreview.Get<CheckBox>(f, "chkReleaseTorsion").FindForm(); foreach (Control c in Deep(f)) { More m = c as More; if (m != null) m.Open = true; } }));
        UiPreview.Render("EndPinsResult", delegate
        {
            Scene3 s = Hall(true);
            for (int i = 0; i <= 6; i++) for (int j = 0; j <= 1; j++) s.Marks.Add(new Mark3 { At = P(i * 2, j * 5, 3.5), Sign = Sign3.Spring });
            foreach (Bar3 b in s.Bars) if (!b.Context) b.Colour = Scene3.Dark;
            return new ResultForm(ModelScene.Icon("EndPinAssign"), "End pins", "Assigned the release to 14 ends of 7 chains.", Tone.Warn,
                new[] { F("14", "ends released"), F("7", "chains"), F("2", "old releases removed"), F("0", "lines turned") }, new[] { "Line 12 is not a beam or rib and was left out." }, s);
        });
        UiPreview.Render("OneWay", delegate { return new OneWayLoadPanelForm(false, 2, Bays); },
            UiPreview.Then("strips", delegate(Form f) { UiPreview.Get<RadioButton>(f, "radAutoLong").Checked = true; UiPreview.Get<CheckBox>(f, "chkStrips").Checked = true; }));
        UiPreview.Render("PanelTools", delegate { Scene3 s = Bays(new OneWayPanelOptions()).Scene; s.Arrows.Clear(); s.Key.Clear(); return new LoadPanelToolsForm("a shell of 200 mm in C25/30", 2, 0, 1, s); });
        UiPreview.Render("SectionSize", delegate
        {
            List<SectionNow> now = new List<SectionNow>();
            for (int i = 11; i <= 17; i++) now.Add(new SectionNow { LineId = i, Name = "100x200", Width = 100, Depth = 200 });
            now.Add(new SectionNow { LineId = 7, Problem = "\"IPE 300\" is not a rectangular section" });
            return new SectionModifierForm(now, Hall(true));
        }, UiPreview.Then("changed", delegate(Form f) { UiPreview.Get<TextBox>(f, "txtDepth").Text = "280"; }));
        UiPreview.Render("Reactions", delegate
        {
            return new ReactionTransferForm(@"C:\Models\Hall.axs", 6, delegate(ReactionTransferSettings o)
            {
                ReactionTransferLogic.Preview p = new ReactionTransferLogic.Preview { Scene = Hall(true), Count = 12 };
                foreach (Bar3 b in p.Scene.Bars) { if (b.Context) { b.Context = false; b.Width = b.Depth = .15; } }
                foreach (string lc in new[] { "Permanent", "Wind x" })
                {
                    p.Cases.Add(lc); var list = new List<ReactionTransferLogic.MemReaction>(); p.PerCase.Add(list);
                    for (int i = 0; i < 6; i++) list.Add(new ReactionTransferLogic.MemReaction { X = i / 2 * 6, Y = i % 2 * 5, Forces = new AxisVM.RNodalSupportForceValues { Rz = -(i / 2 == 1 ? 84.2 : 41.6), Rx = lc == "Wind x" ? 12 : 0 } });
                }
                for (int i = 0; i < 6; i++) p.Scene.Marks.Add(new Mark3 { At = P(i / 2 * 6, i % 2 * 5, 0), Sign = Sign3.Support, Colour = Scene3.Green });
                return p;
            });
        }, UiPreview.Then("existing", delegate(Form f) { UiPreview.Get<RadioButton>(f, "rbExistingFile").Checked = true; UiPreview.Get<RadioButton>(f, "rbEnvelope").Checked = true; foreach (Control c in Deep(f)) { More m = c as More; if (m != null) m.Open = true; } }));
        UiPreview.Render("Connection", delegate { return new ConnectionLoadExtractorForm("4 member ends · 1 node", new[] { "ULS 01 permanent + imposed", "ULS 02 wind x", "SLS characteristic" }, Loads().Ends, null, null); },
            UiPreview.Then("turned", delegate(Form f) { AxesPicker a = UiPreview.Get<AxesPicker>(f, "axes"); ((RadioButton)a.Controls[0].Controls[2]).Checked = true; ((Field)a.Controls[1].Controls[0]).Input.Text = "30"; }));
        UiPreview.Render("ConnectionResult", delegate { return new ConnectionLoadResultForm(Loads(), delegate { }); },
            UiPreview.Then("moments", delegate(Form f) { UiPreview.Get<Segment>(f, "radMoments").Checked = true; UiPreview.Get<KitTabs>(f, "tabs").SelectedIndex = 7; }));
        UiPreview.Render("Timber", delegate { return new TimberSlsForm(new FloorBackend()); },
            UiPreview.Then("2loads", delegate(Form f) { UiPreview.Get<KitTabs>(f, "tabs").SelectedIndex = 1; }),
            UiPreview.Then("3deflection", delegate(Form f) { UiPreview.Get<KitTabs>(f, "tabs").SelectedIndex = 2; }),
            UiPreview.Then("4vibration", delegate(Form f) { UiPreview.Get<KitTabs>(f, "tabs").SelectedIndex = 3; }),
            UiPreview.Then("5results", delegate(Form f) { typeof(TimberSlsForm).GetMethod("RunCheck", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, null); }),
            UiPreview.Then("6guide", delegate(Form f) { UiPreview.Get<KitTabs>(f, "tabs").SelectedIndex = 5; }));

        UiPreview.Render("Assistant", delegate { return new AxisVM_plugin.Addons.AssistantForm(true, "", true); });
        // the results file written by scripts\Check-Results.ps1; without it these windows are left out
        string results = Environment.GetEnvironmentVariable("NEXTRA_RESULTS_FILE") ?? "";
        if (System.IO.File.Exists(results))
        {
            UiPreview.Render("Results", delegate { return new ResultsForm(ModelScene.Icon("Results"), ResultFile.Read(results), new ResultHost { Program = "AxisVM", Select = delegate { }, Selected = delegate(List<ResultElement> e) { return new HashSet<ResultElement>(e); }, MoreText = "Send to Rhino", More = delegate { return ""; } }); },
                UiPreview.Then("stress", delegate(Form f) { ((ResultsForm)f).Show("surface_forces", "Q", "mx"); }),
                UiPreview.Then("reactions", delegate(Form f) { ((ResultsForm)f).Show("nodal_reactions", "Q", "Rz"); }),
                UiPreview.Then("moved", delegate(Form f) { ((ResultsForm)f).Show("line_displacements", "Q", "eZ"); }));
        }

        // the file of the demo building; without it these windows are left out
        string file = @"C:\Temp\Toolbox demo\Building.axlink.json";
        if (!System.IO.File.Exists(file)) return;
        UiPreview.Render("RhinoImportNew", delegate { return new RhinoImportForm(file, null, false); },
            UiPreview.Then("options", delegate(Form f) { UiPreview.Get<More>(f, "more").Open = true; }),
            UiPreview.Then("send", delegate(Form f) { UiPreview.Get<Tile>(f, "radTo").Checked = true; }));
        UiPreview.Render("RhinoImportUpdate", delegate
        {
            return new RhinoImportForm(file, new RhinoImportHost
            {
                FindLinked = delegate { return new LinkedItems { Nodes = 24, Lines = 40, Domains = 3 }; },
                Plan = delegate { return SomeChanges(file); }
            }, false);
        });
        UiPreview.Render("RhinoImportReport", delegate
        {
            RhinoModel m = RhinoModel.FromJson(LinkFile.Read(file), new List<string>());
            return new ResultForm(ModelScene.Icon("RhinoImport"), "Rhino import", "The model now has what changed in Rhino.", Tone.Good,
                new[] { new KeyValuePair<string, string>("4", "lines"), new KeyValuePair<string, string>("1", "domain") }, new[] { SomeChanges(file).Summary() + ".", "One Ctrl+Z in AxisVM undoes all of this." }, RhinoScene.Of(m, 1, SomeChanges(file)), "report");
        });
    }

    /// <summary>Six joists over two girders and two rafters, without AxisVM. Saves nothing.</summary>
    private sealed class FloorBackend : TimberSlsBackend
    {
        public FloorBackend() : base(null, null) { }
        public override string ModelPath { get { return ""; } }
        public override TimberSlsSettings LoadSettings()
        {
            TimberSlsSettings s = new TimberSlsSettings();
            for (int i = 1; i <= 8; i++) s.FloorLines.Add(i);
            s.RoofLines.Add(9); s.RoofLines.Add(10);
            return s;
        }
        public override string SaveSettings(TimberSlsSettings st) { return null; }
        private static Vec[] Ends(int id)
        {
            if (id <= 6) return new[] { new Vec((id - 1) * 1.2, 0, 3), new Vec((id - 1) * 1.2, 4.8, 3) };
            if (id <= 8) return new[] { new Vec(0, (id - 7) * 4.8, 3), new Vec(6, (id - 7) * 4.8, 3) };
            return new[] { new Vec((id - 9) * 6, 0, 5), new Vec((id - 9) * 6, 4.8, 6.4) };
        }
        internal override Bar3 Bar(int id)
        {
            Vec[] e = Ends(id);
            return new Bar3(id, new System.Windows.Media.Media3D.Point3D(e[0].X, e[0].Y, e[0].Z), new System.Windows.Media.Media3D.Point3D(e[1].X, e[1].Y, e[1].Z)) { Width = 0.12, Depth = 0.28, Tip = "Rib " + id };
        }
        public override string[] LineCells(int id) { return new[] { "4.800", "GL24h", "120x280", "0.60", "1" }; }
        public override string Describe(int id) { return "Line " + id + "   L = 4.800 m   GL24h  120x280"; }
        public override List<ModelLoadCase> ReadLoadCases()
        {
            return new List<ModelLoadCase>
            {
                new ModelLoadCase { Id = 1, Name = "Permanent", Type = "Standard", Default = new SlsLoadCase { Id = 1, Name = "Permanent", Role = LoadRole.Permanent, Group = "Permanent", Psi0 = 1, Psi1 = 1, Psi2 = 1 } },
                new ModelLoadCase { Id = 2, Name = "Imposed", Type = "Standard", Default = new SlsLoadCase { Id = 2, Name = "Imposed", Role = LoadRole.Variable, Group = "Imposed", Psi0 = 0.4, Psi1 = 0.5, Psi2 = 0.3, Imposed = true } }
            };
        }
        public override List<ModelCombination> ReadCombinations() { return new List<ModelCombination> { new ModelCombination { Id = 1, Name = "SLS characteristic", Type = AxisVM.ECombinationType.ctSLSChar } }; }
        public override SlsRun Run(TimberSlsSettings st, List<ModelLoadCase> modelCases)
        {
            SlsRun run = new SlsRun { Settings = st, Cases = EffectiveCases(modelCases, st) };
            run.Combinations = Combinations(st, run.Cases, run.Notes);
            for (int id = 1; id <= 10; id++)
            {
                Vec[] e = Ends(id); double l = (e[1] - e[0]).Length;
                SpanInfo s = new SpanInfo { Index = id - 1, Group = id > 8 ? "Roof" : "Floor", Label = "L" + id, Start = e[0], End = e[1], Length = l, Material = "GL24h", Section = "120x280", E = 1.16e10, Iy = 2.195e-4, IsTimber = true };
                s.Lines.Add(id);
                SpanDeflections d = new SpanDeflections { Length = l, X = new double[21] };
                double[] g = new double[21], q = new double[21];
                for (int k = 0; k <= 20; k++) { double t = k / 20.0, f = 3.2 * t * (1 - 2 * t * t + t * t * t); d.X[k] = t * l; g[k] = f * (2 + id * 0.6); q[k] = f * (3 + id * 0.7); }
                d.W[1] = g; d.W[2] = q;
                GroupSettings gs = st.Group(s.Group);
                SpanResult r = new SpanResult { Span = s, Defl = d, Settings = gs, Kdef = 0.6, KdefNote = "from AxisVM", LRep = l, Type = SpanType.Auto, Reference = "span, relative to both ends", VibUc = id <= 8 ? 0.4 + id * 0.05 : double.NaN };
                foreach (LimitRow row in gs.Rows)
                {
                    if (!row.Enabled) continue;
                    RowResult rr = TimberSlsMath.CheckRow(d, run.Combinations, row, r.Kdef, gs.PrecamberMm, l);
                    r.Rows.Add(rr); if (r.Governing == null || rr.Uc > r.Governing.Uc) r.Governing = rr;
                }
                r.DeflUc = r.Governing.Uc; run.Spans.Add(r);
            }
            return run;
        }
        public override string ShowOverlay(IList<Piece> pieces, IList<KeyValuePair<SpanInfo, string>> labels, DisplaySettings display) { return null; }
        public override void HideOverlay(bool redraw = true) { }
    }

    private static LinkDiffPlan SomeChanges(string file)
    {
        RhinoModel m = RhinoModel.FromJson(LinkFile.Read(file), new List<string>());
        LinkDiffPlan p = new LinkDiffPlan { Changed = 2, Added = 1, Neighbours = 2, Unchanged = m.Lines.Count + m.Domains.Count + m.Points.Count - 5 };
        for (int i = 0; i < Math.Min(5, m.Lines.Count); i++) { p.Build.Add(m.Lines[i].Guid); if (i > 2) p.PulledIn.Add(m.Lines[i].Guid); }
        return p;
    }

    /// <summary>Four members at one node, two combinations.</summary>
    private static ExtractionResult Loads()
    {
        ExtractionResult r = new ExtractionResult { Axes = ForceAxes.Global }; int line = 1;
        foreach (Vec3 d in new[] { new Vec3(1, 0, 0), new Vec3(-1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, -1) })
        {
            LocalFrame f = d.Z < 0 ? new LocalFrame(d, new Vec3(0, 1, 0), new Vec3(1, 0, 0)) : new LocalFrame(d, new Vec3(-d.Y, d.X, 0), new Vec3(0, 0, 1));
            MemberEnd e = new MemberEnd { NodeId = 12, LineId = line, MemberId = line, IsStart = true, NodePoint = new Vec3(6, 5, 3.5), Inward = d, LineLength = d.Z < 0 ? 3.5 : 5, Frame = f };
            r.Ends.Add(e);
            for (int c = 1; c <= 2; c++)
            {
                double k = line * (c == 1 ? 1 : -0.6);
                r.All.Add(new EndLoadRow { End = e, ComboId = c, ComboName = c == 1 ? "ULS 01 permanent + imposed" : "ULS 02 wind x", Global = new[] { 12.4 * k, -6.1 * k, -38.7 * Math.Abs(k), 1.2 * k, 18.4 * k, -3 * k }, NodeLocal = new[] { 12.4 * k, -6.1 * k, -38.7, 1.2 * k, 18.4 * k, -3 * k } });
            }
            line++;
        }
        r.TargetNodeIds.Add(12);
        r.Checks.Add("Joint equilibrium at node 12: largest difference 0.002 kN.");
        ConnectionLoadExtractorFunction.Recompute(r, r.Axes, r.Custom);
        return r;
    }

    private static Plate3 Bay(int i, double z) { Plate3 p = new Plate3 { Id = i, Alpha = 45 }; foreach (double[] c in new[] { new double[] { 0, 0 }, new double[] { 6, 0 }, new double[] { 6, 5 }, new double[] { 0, 5 } }) p.Outline.Add(P(i * 6 + c[0], c[1], z)); return p; }

    private static OneWayPreview Bays(OneWayPanelOptions o)
    {
        OneWayPreview p = new OneWayPreview { Scene = Hall(true) };
        p.Scene.Bars.RemoveAll(delegate(Bar3 b) { return b.Id > 10 && b.Id != 11 && b.Id != 14 && b.Id != 17; });
        bool x = o.UseSpanAngle ? o.SpanAngleDeg == 0 : o.SpanningDirection == 3;
        foreach (Bar3 b in p.Scene.Bars) if (!b.Context) b.Colour = (b.Id >= 11) == x ? Scene3.Blue : Scene3.Quiet;
        for (int i = 0; i < 2; i++) { p.Scene.Plates.Add(Bay(i, 3.5)); p.Scene.Arrows.Add(new Arrow3 { At = P(i * 6 + 3, 2.5, 3.5), Direction = x ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0), Metres = 3, Both = true }); }
        p.Scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Blue, "receives load")); p.Scene.Key.Add(new KeyValuePair<System.Windows.Media.Color, string>(Scene3.Red, "span"));
        return p;
    }

    internal static KeyValuePair<string, string> F(string v, string n) { return new KeyValuePair<string, string>(v, n); }
    internal static IEnumerable<Control> Deep(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (Control d in Deep(k)) yield return d; } }
}
