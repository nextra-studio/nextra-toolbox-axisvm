using System;
using System.Collections.Generic;
using System.Linq;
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
        // the pictures use a made-up joist table (the real ones belong to their makers)
        string joists = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nextra-preview-joists.csv");
        System.IO.File.WriteAllText(joists, "name,family,b_f_mm,h_f_mm,h_mm,b_w_mm,weight_kg_m,A_F_mm2,E_mean_MPa,G_w_MPa,EI_kNm2,GA_kN,source\n" + string.Join("\n", new[] { 200, 240, 300, 360, 400 }.Select(h => "Example 60x" + h + ",Example joist,60,40," + h + ",10," + (2.6 + h * 0.005).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",2300,13000,1800," + (2 * 2300 * 13000.0 * Math.Pow((h - 40) / 2.0, 2) / 1e9).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "," + (18 * h) + ",made-up example")));
        List<TimberMaterial> boards = new List<TimberMaterial> { new TimberMaterial { Name = "OSB/3 example", Board = true, E = 3800, G = 1080, Rho = 600 }, new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 } };
        UiPreview.Render("ConnectionCheck", delegate { return Joint(JointKind.InclinedScrews, "150"); });
        foreach (JointKind k in new[] { JointKind.PlateInside, JointKind.Angles, JointKind.OnTop, JointKind.SideBySide, JointKind.HoldDown, JointKind.Splice, JointKind.Hanger, JointKind.Tenon, JointKind.EndGrain, JointKind.Step, JointKind.Bolts, JointKind.Plates, JointKind.Along, JointKind.SplicePlates, JointKind.SpliceBoards }) { JointKind now = k; UiPreview.Render("ConnectionCheck" + k, delegate { return Joint(now, "0"); }); }
        UiPreview.Render("ConnectionCheckPlatesSloped", delegate { ConnectionCheckForm f = Joint(JointKind.Plates, "0"); f.Members(PlateSet.Outside, new object[] { "Post", 160, 320, 90, 1, 0, 0, 0 }, new object[] { "Rafter", 160, 360, 30, 0, -12, 6, -8 }); return f; });
        foreach (ConnectionCheckForm.Example x in ConnectionCheckForm.Examples) { string name = x.Name; UiPreview.Render("ConnectionCheckStart" + name.Replace(" ", "").Replace(",", ""), delegate { ConnectionCheckForm f = Joint(JointKind.Bolts, "0"); f.Start(name); return f; }); }
        UiPreview.Render("ConnectionCheckBase", delegate { return Joint(JointKind.Base, "0"); });
        UiPreview.Render("ConnectionCheckSlant", delegate { ConnectionCheckForm f = Joint(JointKind.InclinedScrews, "8"); f.Turn("30", "25", "0"); return f; });
        UiPreview.Render("ConnectionCheckButtRidge", delegate { return Joint(JointKind.Butt, "0"); });
        UiPreview.Render("ConnectionCheckButtSplice", delegate { ConnectionCheckForm f = Joint(JointKind.Butt, "0"); f.Members(JointKind.Butt, PlateSet.Middle, new object[] { "Left", 120, 200, 190, 0, 4, 6, 0 }, new object[] { "Right", 120, 200, -10, 0, 0, 0, 0 }); return f; });
        UiPreview.Render("ConnectionCheckButtKnee", delegate { ConnectionCheckForm f = Joint(JointKind.Butt, "0"); f.Members(JointKind.Butt, PlateSet.Middle, new object[] { "Beam", 140, 280, 0, 0, -6, 8, 0 }, new object[] { "Post", 140, 280, 270, 0, 0, 0, 0 }); return f; });
        UiPreview.Render("ConnectionCheckPlatesGusset", delegate { ConnectionCheckForm f = Joint(JointKind.Plates, "0"); f.Members(PlateSet.TwoMiddle, new object[] { "Chord", 160, 240, 0, 2, 0, 0, 0 }, new object[] { "Tie", 160, 160, 120, 0, 25, 0, 0 }, new object[] { "Strut", 160, 160, 45, 0, -30, 0, 0 }); return f; });
        UiPreview.Render("JoistCheck", delegate { return new JoistCheckForm(JoistExample()); });
        UiPreview.Render("JoistCheckUnknown", delegate { JoistModel m = JoistExample(); m.Matches[0].How = "not known"; m.Give(m.Matches[0], null); return new JoistCheckForm(m); });
        UiPreview.Render("JoistChoose", delegate { JoistModel m = JoistExample(); JoistSectionForm f = new JoistSectionForm(m.Table, "", 0, m.Wood, "I58x300-39-10_KertoS_OSB3"); f.Start(new JoistMatch { Section = "I58x300-39-10_KertoS_OSB3", Width = 58, Depth = 300 }); return f; });
        UiPreview.Render("WallBrace", delegate { return new WallBraceForm(new List<WallBraceFunction.Found> { new WallBraceFunction.Found { DomainUid = 1, Name = "domain 4", B = 2.4, H = 2.7, T = 12, Material = "OSB/3 example", A = new double[3], U = new[] { 1.0, 0 } } }, boards, Fasteners.Load().Where(x => x.Status == "SIZE").ToList()); });
        UiPreview.Render("PanelFastener", delegate { return new PanelFastenerForm(4, 0, "OSB/3", 18, JoistTables.Read(joists), new List<TimberMaterial> { new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 } }, Fasteners.Load().Where(x => x.Status == "SIZE").ToList()); });
        UiPreview.Render("JoistSection", delegate { return new JoistSectionForm(JoistTables.Read(joists), "", 6, new List<TimberMaterial> { new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420 }, new TimberMaterial { Name = "KERTO-S", E = 13800, G = 600, Rho = 510 }, new TimberMaterial { Name = "OSB/3 example", Board = true, Unverified = true, E = 3800, G = 1080, Rho = 600 } }); },
            UiPreview.Then("own", delegate(Form f) { ((JoistSectionForm)f).BuildOwn("My joist 58x300", 58, 39, 300, 10, "KERTO-S", "OSB/3 example"); }));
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
            UiPreview.Then("5vibration", delegate(Form f) { UiPreview.Get<Segment>(f, "radVib").Checked = true; }),
            UiPreview.Then("5calculation", delegate(Form f) { UiPreview.Get<KitTabs>(f, "spanTabs").SelectedIndex = 2; }),
            UiPreview.Then("6guide", delegate(Form f) { UiPreview.Get<KitTabs>(f, "tabs").SelectedIndex = 5; }));

        UiPreview.Render("TimberTwice", delegate { return new TimberSlsForm(new FloorBackend(true)); }, UiPreview.Then("results", delegate(Form f) { typeof(TimberSlsForm).GetMethod("RunCheck", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, null); UiPreview.Get<Segment>(f, "radVib").Checked = true; }), UiPreview.Then("deflection", delegate(Form f) { UiPreview.Get<Segment>(f, "radDefl").Checked = true; }));
        UiPreview.Render("FloorVibration", delegate { return new FloorVibrationForm(Slab()); }, UiPreview.Then("mode", delegate(Form f) { ((FloorVibrationForm)f).Choose(4); }), UiPreview.Then("resonance", delegate(Form f) { ((FloorVibrationForm)f).Choose(1); ((FloorVibrationForm)f).Below(3); }), UiPreview.Then("short", delegate(Form f) { FloorVibrationForm w = (FloorVibrationForm)f; w.Method(1); w.Aim(1); w.Below(1); w.Push(); }));
        UiPreview.Render("FloorPanels", delegate { FloorVibrationForm w = new FloorVibrationForm(PanelFloor()); w.Method(1); w.Where(false, true, true); w.Push(); w.Below(4); return w; }, UiPreview.Then("panel", delegate(Form f) { ((FloorVibrationForm)f).PickPlace(5); }));
        UiPreview.Render("Terms", delegate { return new AgreementForm(); });
        UiPreview.Render("FloorVibrationLevels", delegate { return new LevelGuideForm(); });
        UiPreview.Render("BoardsOnJoists", delegate
        {
            DeckSettings deck = new DeckSettings { On = true }; deck.Bottom.On = true; List<DeckJoist> shown = new List<DeckJoist> { new DeckJoist { Name = "Floor L1  60x240, 4.80 m", E = 11000, A = 60 * 240, I = 60 * System.Math.Pow(240, 3) / 12, B = 60, H = 240, Length = 4.8, Spacing = 0.6 } };
            return new PanelDeckForm(deck, shown, TimberMaterials.Load(null, null), Fasteners.Load());
        });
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

    /// <summary>Four beams of 5 m under three load panels, with a mode for each beam.</summary>
    private static FloorModel PanelFloor()
    {
        FloorModel m = new FloorModel(); FloorLevel l = new FloorLevel { Height = 3, Span = 5 }; double[] ys = { 0, 1.8, 3.6, 5.0 }; for (int b = 0; b < 4; b++) for (int i = 0; i <= 8; i++) { l.Points.Add(m.Points.Count); m.Points.Add(new System.Windows.Media.Media3D.Point3D(i * 0.625, ys[b], 3)); if (i > 0) m.Lines.Add(new[] { b * 9 + i - 1, b * 9 + i }); } l.Part = l.Points.Select(p => p / 9).ToArray(); m.Levels.Add(l);
        for (int b = 0; b < 3; b++) { FloorPanel p = new FloorPanel { Id = b + 1, Outline = new[] { new[] { 0, ys[b], 3 }, new[] { 5, ys[b], 3 }, new[] { 5, ys[b + 1], 3 }, new[] { 0, ys[b + 1], 3 } } }; p.Beams.AddRange(m.Lines.Where(e => e[0] / 9 == b || e[0] / 9 == b + 1)); m.Panels.Add(p); }
        double[] soft = { 1.1, 0.7, 0.8, 1.2 }; m.Flex = g => g.Select(on => { double[,] w = new double[on.Length, on.Length]; for (int x = 0; x < on.Length; x++) for (int y = 0; y < on.Length; y++) w[x, y] = on[x] / 9 == on[y] / 9 ? soft[on[x] / 9] : 0; return w; }).ToArray(); m.Calculate = delegate { return null; }; m.Masses.Add(new KeyValuePair<string, int>("Load case G", 1));
        ModeSet s = new ModeSet { Name = "G", F = new[] { 7.2, 7.9, 8.6, 9.0 }, TotalMass = 2400, Mass = new[] { 300.0, 300, 300, 300 }, Complete = true }; s.Z = Enumerable.Range(0, 4).Select(k => m.Points.Select((p, i) => i / 9 == k ? System.Math.Sin(System.Math.PI * p.X / 5) : 0).ToArray()).ToArray(); m.Sets.Add(s); return m;
    }

    /// <summary>A slab of 6 x 8 m on two walls, with the modes of a plate.</summary>
    private static FloorModel Slab()
    {
        FloorModel m = new FloorModel(); m.Shares = new List<SlsLoadCase> { new SlsLoadCase { Id = 1, Name = "Self-weight", Role = LoadRole.Permanent, Mass = 100 }, new SlsLoadCase { Id = 2, Name = "Finishes", Role = LoadRole.Permanent, Mass = 100 }, new SlsLoadCase { Id = 3, Name = "Live load homes", Role = LoadRole.Variable, Imposed = true, Psi0 = 0.7, Psi1 = 0.5, Psi2 = 0.3, Mass = 10 }, new SlsLoadCase { Id = 4, Name = "Live load roof", Role = LoadRole.Variable, Imposed = true }, new SlsLoadCase { Id = 5, Name = "Snow", Role = LoadRole.Variable, Psi0 = 0.5, Psi1 = 0.2 } }; foreach (SlsLoadCase c in m.Shares) if (double.IsNaN(c.Mass)) c.Mass = MassShare.Of(c); m.Weigh = delegate { return 1; }; int a = 24, b = 32; FloorLevel l = new FloorLevel { Height = 3, Span = 6 }; for (int j = 0; j <= b; j++) for (int i = 0; i <= a; i++) { l.Points.Add(m.Points.Count); m.Points.Add(new System.Windows.Media.Media3D.Point3D(i * 6.0 / a, j * 8.0 / b, 3)); }
        for (int j = 0; j < b; j++) for (int i = 0; i < a; i++) { int p = j * (a + 1) + i; m.Faces.Add(new[] { p, p + 1, p + a + 2, p + a + 1 }); } m.Levels.Add(l); m.Masses.Add(new KeyValuePair<string, int>("Combination Vibration", 1)); m.Calculate = delegate { return null; }; m.Flex = g => g.Select(on => { double[,] w = new double[on.Length, on.Length]; for (int x = 0; x < on.Length; x++) for (int y = 0; y < on.Length; y++) w[x, y] = (x == y ? 0.62 : 0.3) * System.Math.Sin(System.Math.PI * m.Points[on[x]].X / 6); return w; }).ToArray(); FloorSheet one = new FloorSheet { Id = 1 }; one.Faces.AddRange(m.Faces); m.Sheets.Add(one);
        double[] hz = { 6.1, 7.4, 12.2, 21.5 }; ModeSet s = new ModeSet { Name = "Vibration", F = hz, TotalMass = 15500, Mass = new[] { 7750.0, 3900, 3900, 3900 } }; s.Z = System.Linq.Enumerable.Range(0, 4).Select(k => m.Points.Select(p => System.Math.Sin(System.Math.PI * p.X / 6) * System.Math.Cos(k * System.Math.PI * p.Y / 8)).ToArray()).ToArray(); m.Sets.Add(s); return m;
    }

    /// <summary>Six joists over two girders and two rafters, without AxisVM. Saves nothing.</summary>
    private sealed class FloorBackend : TimberSlsBackend
    {
        private readonly bool twice; private int Count { get { return twice ? 12 : 10; } }
        /// <param name="twice">with a second beam in the place of L3 and a short one inside L7</param>
        public FloorBackend(bool twice = false) : base(null, null) { this.twice = twice; }
        public override string ModelPath { get { return ""; } }
        public override TimberSlsSettings LoadSettings()
        {
            TimberSlsSettings s = new TimberSlsSettings();
            for (int i = 1; i <= 8; i++) s.FloorLines.Add(i);
            s.RoofLines.Add(9); s.RoofLines.Add(10); if (twice) { s.FloorLines.Add(11); s.FloorLines.Add(12); }
            return s;
        }
        public override string SaveSettings(TimberSlsSettings st) { return null; }
        private static Vec[] Ends(int id)
        {
            if (id == 11) return Ends(3); if (id == 12) return new[] { new Vec(1.2, 0, 3), new Vec(3.6, 0, 3) };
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
        private static SpanInfo Beam(int id)
        {
            Vec[] e = Ends(id); bool main = id == 7 || id == 8; SpanInfo s = new SpanInfo { Index = id - 1, Group = id > 8 && id < 11 ? "Roof" : "Floor", Label = "L" + id, Start = e[0], End = e[1], Length = (e[1] - e[0]).Length, Material = "GL24h", Section = main ? "160x400" : "120x280", E = 1.16e10, Iy = main ? 8.533e-4 : 2.195e-4, Width = main ? 0.16 : 0.12, Depth = main ? 0.4 : 0.28, IsTimber = true, KdefModel = 0.6, ServiceClass = 1, Carries = main ? 4 : 0 };
            s.Lines.Add(id); return s;
        }
        public override List<SpanInfo> Preview(TimberSlsSettings st, List<string> notes) { List<SpanInfo> all = st.FloorLines.Concat(st.RoofLines).OrderBy(i => i).Select(Beam).ToList(); FindFields(all, st); return all; }
        public override void FindFields(List<SpanInfo> spans, TimberSlsSettings st)
        {
            List<FieldLine> beside = Enumerable.Range(1, 10).Select(i => { Vec[] e = Ends(i); return new FieldLine { A = new[] { e[0].X, e[0].Y, e[0].Z }, B = new[] { e[1].X, e[1].Y, e[1].Z } }; }).ToList();
            foreach (SpanInfo s in spans) { VibOverride o = st.VibFor(s.Lines); FloorField f = s.Field = JoistField.Look(new[] { s.Start.X, s.Start.Y, s.Start.Z }, new[] { s.End.X, s.End.Y, s.End.Z }, new int[0], beside); if (s.Group == "Roof") { f.Role = FloorRole.None; f.Why = "slopes"; } else JoistField.Decide(f, s.Length, s.Carries); JoistField.Take(f, o == null ? FloorRole.Auto : o.Role, o == null ? double.NaN : o.Width, o == null ? double.NaN : o.Spacing, 0.6); f.Across = 3500; f.AcrossFrom = "the board in the model, 22 mm particleboard"; }
        }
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
            for (int id = 1; id <= Count; id++)
            {
                Vec[] e = Ends(id); double l = (e[1] - e[0]).Length;
                SpanInfo s = Beam(id);
                SpanDeflections d = new SpanDeflections { Length = l, X = new double[21] };
                double[] g = new double[21], q = new double[21];
                for (int k = 0; k <= 20; k++) { double t = k / 20.0, f = 3.2 * t * (1 - 2 * t * t + t * t * t); d.X[k] = t * l; g[k] = f * (2 + id * 0.6); q[k] = f * (3 + id * 0.7); }
                d.W[1] = g; d.W[2] = q;
                GroupSettings gs = st.Group(s.Group);
                SpanResult r = new SpanResult { Span = s, Defl = d, Settings = gs, Kdef = 0.6, KdefNote = "from AxisVM", LRep = l, Type = SpanType.Auto, Reference = "span, relative to both ends" };
                foreach (LimitRow row in gs.Rows)
                {
                    if (!row.Enabled) continue;
                    RowResult rr = TimberSlsMath.CheckRow(d, run.Combinations, row, r.Kdef, gs.PrecamberMm, l);
                    r.Rows.Add(rr); if (r.Governing == null || rr.Uc > r.Governing.Uc) r.Governing = rr;
                }
                if (id <= 8) { FindFields(new List<SpanInfo> { s }, st); r.SingleBeam = s.Field.Role == FloorRole.Beam; r.MassFrom = "typed"; r.Vib25In = new TimberSlsMath.En2025Input { Single = r.SingleBeam, Span = l, Width = s.Field.Width, EiL = s.E * s.Iy / s.Field.Each, EiT = s.Field.Across, Mass = 120, Zeta = 0.03, Fw = 1.5 }; r.Vib25 = TimberSlsMath.En2025Vibration(r.Vib25In); r.VibUc = r.Vib25.Uc; r.VibNote = (r.SingleBeam ? "beam, " : "") + "level " + (r.Vib25.AchievedLevel < 0 ? "none" : TimberSlsMath.Levels[r.Vib25.AchievedLevel]); }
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

    /// <summary>A joint with own values and sizes.</summary>
    private static ConnectionCheckForm Joint(JointKind k, string head)
    {
        TimberMaterial c24 = new TimberMaterial { Name = "C24", E = 11000, G = 690, Rho = 420, RhoK = 350, Fm = 24, Ft = 14.5, Fc = 21, Fc90 = 2.5, Fv = 4 }; ConnectionCheckForm f = new ConnectionCheckForm(new ConnectionModel(), new List<TimberMaterial> { c24 }, Fasteners.Load().Where(x => x.Status == "SIZE" || x.Type == "Bolt").ToList());
        f.Choose(k); if (k == JointKind.Step) f.Sideways("1.5"); if (k == JointKind.InclinedScrews) { f.Own("11", "10", "20", "8"); f.Sample("220", "3", "5"); } if (k == JointKind.OnTop) f.Notch("60"); return f;
    }

    /// <summary>A made-up floor joist over two spans.</summary>
    private static JoistModel JoistExample()
    {
        Joist j = new Joist { Name = "Example 58x300", Bf = 58, Hf = 39, H = 300, Bw = 10, E = 13000, E05 = 11000, Fm = 38, Ft = 28, Fc = 28, Fwm = 7, Fv = 7, Fvp = 2, Ew = 3000, Gw = 1000, EI = 1000, GA = 3000, Mk = 14, Vk = 14, Weight = 4, FlangeMaterial = "LVL" }; j.End.Add(new[] { 45, 10, 12.0 }); j.Inner.Add(new[] { 89, 20, 22.0 });
        JoistModel m = new JoistModel(); m.Cases[1] = new DesignCase { Load = new SlsLoadCase { Id = 1, Name = "Dead load", Role = LoadRole.Permanent, Group = "G" }, Duration = LoadDuration.Permanent }; m.Cases[2] = new DesignCase { Load = new SlsLoadCase { Id = 2, Name = "Live load", Role = LoadRole.Variable, Group = "Q", Psi0 = 0.7, Psi1 = 0.5, Psi2 = 0.3 }, Duration = LoadDuration.MediumTerm };
        for (int k = 0; k < 2; k++)
        {
            JoistSpan s = new JoistSpan { Section = "FJI58x300_LVL_OSB", Label = "L" + (12 + k) + " (span " + (k + 1) + "/2)", Joist = j, Length = 4.8, Chain = 1, ServiceClass = 1, X = Enumerable.Range(0, 25).Select(i => i * 0.2).ToArray() };
            foreach (int c in new[] { 1, 2 }) { double q = c == 1 ? 0.6 : 1.5, r = 0.375 * q * 4.8; Func<double, double> x = t => k == 0 ? t : 4.8 - t; s.M[c] = s.X.Select(t => r * x(t) - q * x(t) * x(t) / 2).ToArray(); s.V[c] = s.X.Select(t => (k == 0 ? 1 : -1) * (r - q * x(t))).ToArray(); s.N[c] = new double[25]; } m.Spans.Add(s);
        }
        m.Table = JoistTables.BuiltIn(); m.Wood = new List<TimberMaterial> { new TimberMaterial { Name = "Kerto-S", E = 13800, G = 600, Rho = 510, E05 = 11600, Fm = 44, Ft = 35, Fc = 35, Fv = 4.1 }, new TimberMaterial { Name = "OSB/3", Board = true, E = 3800, G = 1080, Rho = 600, Fm = 15, Fv = 6.8 } };
        m.Matches.Add(JoistMatch.Find("FJI58x300_LVL_OSB", 58, 300, 1057, m.Table, m.Wood, null)); m.Give(m.Matches[0], m.Matches[0].Joist); return m;
    }
}
