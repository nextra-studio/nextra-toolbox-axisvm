using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    /// <summary>The assistant: a line named as joist or beam names its whole span, also over a role of another line of it.</summary>
    private static void SpanRoles()
    {
        List<List<int>> spans = new List<List<int>> { new List<int> { 10, 11 }, new List<int> { 12 }, new List<int> { 13, 14 } };
        Dictionary<int, FloorRole> r = Nextra.Assistant.Tools.TimberSls.Roles(spans, new List<int> { 13 }, new List<int> { 11 });
        Check(r.Count == 4 && r[10] == FloorRole.Beam && r[11] == FloorRole.Beam && r[13] == FloorRole.Joist && r[14] == FloorRole.Joist, "one line of a span names the whole span");
        string said = ""; try { Nextra.Assistant.Tools.TimberSls.Roles(spans, new List<int> { 10 }, new List<int> { 11 }); } catch (Exception ex) { said = ex.Message; } Check(said.Contains("one span"), "joist and beam in one span is refused: " + said);
        TimberSlsSettings st = new TimberSlsSettings(); st.VibOverrides[10] = new VibOverride { Line = 10, Width = 2.5 }; st.VibOverrides[11] = new VibOverride { Line = 11, Role = FloorRole.Beam }; VibOverride v = st.VibFor(new[] { 10, 11 });
        Check(v.Role == FloorRole.Beam && v.Width == 2.5, "a width on one line and the role on the next both count");
    }

    /// <summary>Boards on joists by Annex B, by hand and against another engine.</summary>
    private static void BoardMath()
    {
        // T: board 600 x 18 (E 3000) on 60 x 240 C24, K 1000 N/mm every 150 mm, 4 m
        Func<DeckJoist> joist = () => new DeckJoist { Name = "j", E = 11000, A = 60 * 240, I = 60 * Math.Pow(240, 3) / 12, B = 60, H = 240, Rho = 420, Length = 4, Spacing = 0.6 }; DeckLayer d = new DeckLayer { On = true, Material = "OSB3", E = 3000, T = 18, Width = 600, FastenerId = "", Kser = 1000, Spacing = 150 }; DeckSettings s = new DeckSettings { On = true, Top = d }; DeckResult r = PanelDeck.Of(s, joist());
        double A1 = 600 * 18, g = 1 / (1 + Math.PI * Math.PI * 3000 * A1 * 150 / (1000 * 16e6)), E1 = g * 3000 * A1, E2 = 11000.0 * 14400, a2 = E1 * 258 / 2 / (E1 + E2), a1 = 129 - a2, ei = 11000 * 60 * Math.Pow(240, 3) / 12 + 3000 * 600 * Math.Pow(18, 3) / 12 + E1 * a1 * a1 + E2 * a2 * a2; Near(r.GammaTop, g, 1e-12, "boards: gamma (B.5)"); Near(r.Together / ei, 1, 1e-12, "boards: EI of joist and board (B.1)");
        s.Bottom = d.Copy(); r = PanelDeck.Of(s, joist()); Near(r.Together, 11000 * 60 * Math.Pow(240, 3) / 12 + 2 * (3000 * 600 * Math.Pow(18, 3) / 12 + E1 * 129 * 129), 1e-12, "boards on both sides: the joist stays in the middle"); Check(r.RatioAfterCreep < r.Ratio && r.RatioAfterCreep > 1, "the gain shrinks with creep: " + r.Ratio.ToString("0.000") + " to " + r.RatioAfterCreep.ToString("0.000")); Check(r.Rigid > r.Together, "glued would be stiffer");
        d.Width = double.NaN; s.Bottom.On = false; Near(PanelDeck.Of(s, joist()).WidthTop, 600, 1e-9, "width that works: spacing 600 before 60 + 0.15 x 4000"); DeckJoist far = joist(); far.Continuous = true; far.Length = 3; Near(PanelDeck.Of(s, far).WidthTop, 60 + 0.15 * 2400, 1e-9, "a continuous joist works with 0.8 of its span"); d.On = false; Near(PanelDeck.Of(s, joist()).Ratio, 1, 1e-12, "no board, no gain"); d.On = true; d.Kser = 0; Refuses(delegate { PanelDeck.Of(s, joist()); }, "a board without fasteners is refused");
        string root = Environment.GetEnvironmentVariable("NEXTRA_EC5_CASES"); if (string.IsNullOrEmpty(root) || !System.IO.File.Exists(TimberMaterials.File)) return; List<TimberMaterial> wood = TimberMaterials.Read(TimberMaterials.File);
        Compare(root, "gamma_beam", (i, want, test) =>
        {
            TimberMaterial m1 = TimberMaterials.Find(wood, Of(i, "material_1").AsString("")), m2 = TimberMaterials.Find(wood, Of(i, "material_2").AsString("")), m3 = TimberMaterials.Find(wood, Of(i, "material_3").AsString("")); string type = Of(i, "fastener_type").AsString(""), at = Of(i, "support").AsString(""); bool I = Of(i, "section").AsString("") == "I"; double e1 = Num(i, "E_1_MPa", m1 == null ? 0 : m1.E), e2 = Num(i, "E_2_MPa", m2 == null ? 0 : m2.E), e3 = Num(i, "E_3_MPa", m3 == null ? 0 : m3.E), k1 = Num(want, "K_ser_1_N_per_mm", 0), k3 = Num(want, "K_ser_3_N_per_mm", 0);
            if (e1 <= 0 || e2 <= 0 || I && e3 <= 0 || m1 != null && m1.Board || m3 != null && m3.Board || Num(want, "EI_ef_ser_kNm2", 0) <= 0 || k1 <= 0) return; double pitch = Num(want, "s_ef_mm", Num(i, "s_mm", 0)), bw = Num(i, "b_2_mm", 0), hw = Num(i, "h_2_mm", 0);
            DeckSettings q = new DeckSettings { On = true, Top = new DeckLayer { On = true, Material = "C24", E = e1, T = Num(i, "h_1_mm", 0), Width = Num(i, "b_1_mm", 0), Kser = k1, Spacing = pitch, Rows = Of(i, "planes_1").AsInt(1) }, Bottom = new DeckLayer { On = I, Material = "C24", E = e3, T = Num(i, "h_3_mm", 0), Width = Num(i, "b_3_mm", 0), Kser = k3, Spacing = Num(i, "s_3_mm", pitch), Rows = Of(i, "planes_3").AsInt(1) } }; DeckResult o = PanelDeck.Of(q, new DeckJoist { E = e2, A = bw * hw, I = bw * hw * hw * hw / 12, B = bw, H = hw, Length = Num(i, "span_m", 0), Continuous = at == "continuous", Cantilever = at == "cantilever" }); test("EI_ef_ser_kNm2", o.Together / 1e9); test("gamma_1_ser", o.GammaTop);
        });
    }

    /// <summary>Annex E.3 of the second generation: one mode by hand, several modes against a step by step sum, and the simplified method against a published example.</summary>
    /// <summary>What decides whether AxisVM counts creep in the deflection of a timber beam under 1 kN. A measurement: prints, checks nothing.</summary>
    private static void CreepProbe()
    {
        int c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), sec = m.CrossSections.AddRectangular("creep 100x200", 0.1, 0.2, ECrossSectionProcess.cspOther); RPoint3d e0 = new RPoint3d(); int[] mid = new int[4], first = new int[4], second = new int[4];
        for (int b = 0; b < 4; b++)
        {
            int[] n = Enumerable.Range(0, 3).Select(i => m.Nodes.Add(2 * i, b, 3)).ToArray(); mid[b] = n[1]; foreach (int i in new[] { n[0], n[2] }) { RStiffnesses s = new RStiffnesses { x = K, y = K, z = K, xx = K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, i); }
            first[b] = Line(n[0], n[1]); second[b] = Line(n[1], n[2]); foreach (int l in new[] { first[b], second[b] }) { IAxisVMLine x = m.Lines.Item[l]; int rc = b == 0 ? x.DefineAsBeam(c24, sec, sec, ref e0, ref e0) : x.DefineAsTimberBeam(c24, 1, b == 1 ? 0.8 : b == 2 ? 0.0 : 0.3, sec, sec, ref e0, ref e0); if (b == 3) x.Timber_kdef = 0.1; Console.WriteLine("      beam " + b + " rc " + rc + ", k_def reads " + x.Timber_kdef); }
        }
        if (updating) { m.EndUpdate(); updating = false; } foreach (ELoadDurationClass k in Enum.GetValues(typeof(ELoadDurationClass)))
        {
            int g = m.LoadCases.Add("P " + k, ELoadCaseType.lctStandard); try { m.LoadCases.set_LoadDurationClass(g, k); } catch (Exception ex) { Console.WriteLine("      duration " + k + ": " + ex.Message); } foreach (int n in mid) { RLoadNodalForce f = new RLoadNodalForce { LoadCaseId = g, NodeId = n, Fz = -1 }; m.Loads.AddNodalForce(ref f); }
        }
        m.SaveToFile(System.IO.Path.Combine(folder, "Creep.axs"), No); string why; Check(m.Calculation.LinearAnalysis2(ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow, No, out why) == Yes, "analysis " + why); IAxisVMDisplacements d = m.Results.Displacements;
        foreach (ELongBoolean on in new[] { No, Yes }) { int set = d.SetUserCreep(on); for (int g = 1; g <= m.LoadCases.Count; g++) Console.WriteLine("      user creep " + on + " (" + set + "), " + m.LoadCases.get_Name(g) + ": " + string.Join("  ", mid.Select(n => { RDisplacementValues v = new RDisplacementValues(); string from; int rc = d.GetNodalDisplacementByLoadCaseId(n, g, 1, EAnalysisType.atLinearStatic, No, ref v, out from); return rc > 0 ? (-1000 * v.ez).ToString("0.0000") : "rc " + rc; }).ToArray()) + " mm; elastic 1.8182"); }
    }

    private static void PublishedExample()
    {
        // a published example: CLT 150, 4.6 x 5.0 m, 2.83 kN/m², 4 %, 2 Hz, looked at in the middle. The article gives no stiffness: along the span from its 7.36 Hz, across from the layers 30l-30w (E 11000, G E/16), so the modes are of an orthotropic plate, by hand: Rayleigh-Ritz with free edges
        {
            double mass = 2830 / 9.81, L = 4.6, B = 5, Dx = Math.Pow(7.36 * 2 * Math.PI, 2) * mass / Math.Pow(Math.PI / L, 4), Dy = 11e9 * 5.85e-5, k = Math.Pow(Dy / mass, 0.5) * 4.7300407 * 4.7300407 / B / B; double f3 = Math.Sqrt(7.36 * 7.36 + Math.Pow(k / 2 / Math.PI, 2)), c0 = 1.2156; // second symmetric shape: free-free beam, its middle moves 1.2156 when the mean square is 1
            WalkInput clt = new WalkInput { Zeta = 0.04, Fw = 2, Span = L, Simple = true }; FloorMode[] two = { new FloorMode { F = 7.36, Mass = mass * L * B / 2, Shape = new[] { 1.0 } }, new FloorMode { F = f3, Mass = mass * L * B / 2, Shape = new[] { c0 } } }; WalkCurve hit = FloorWalk.Step(two, 0, clt), hum = FloorWalk.Walk(two, 0, clt, 2); Console.WriteLine("      second mode " + f3.ToString("0.00") + " Hz; v_peak " + (hit.Peak / 1000).ToString("0.0000") + " (published 0.0042), v_rms " + FloorWalk.Velocity(two, 0, clt).ToString("0.0000") + " (0.0013), a_peak " + hum.Peak.ToString("0.0000") + " (0.076)");
            Near(FloorWalk.Impulse(7.36, 2), 5.9136, 1e-3, "published example: impulse [Ns]"); Near(FloorWalk.At(two, 0, clt).A, 0.054, 0.02, "published example: a_rms [m/s²]"); Near(hum.Peak, 0.076, 0.02, "published example: peak of the time history [m/s²]"); Near(FloorWalk.Velocity(two, 0, clt), 0.0013, 0.12, "published example: v_rms, 12 % allowed: printed with two digits, stiffness across and of the screed not published [m/s]"); Near(hit.Peak / 1000, 0.0042, 0.08, "published example: v_peak [m/s]"); Check(FloorModes.Level(7.36, 0.0013, 0.054, 2, false) == 3, "published example: level IV, as published");
            // the lines against the numbers, and against a step by step solution
            double mean = Math.Sqrt(hit.Y.Skip(1).Select((y, i) => (y * y + hit.Y[i] * hit.Y[i]) / 2).Average()); Near(mean, FloorWalk.Velocity(two, 0, clt) * 1000, 1e-3, "the mean square of the drawn line is v_rms"); WalkInput annex = new WalkInput { Zeta = 0.04, Fw = 1.84, Span = 60 }; WalkCurve steps = FloorWalk.Walk(two, 0, annex, 1.84); double[] q = new double[4]; int n1 = 40000; double dt = 2.0 / n1; int spot = steps.X.Select((x, i) => i).First(i => steps.X[i] >= 2 - 1e-9), whole = (int)Math.Round(steps.X[spot] / dt); double acc = 0;
            Func<double, double> push = t => Enumerable.Range(1, 4).Sum(h => 700 * FloorModes.Load(h, h * 1.84) * Math.Sin(2 * Math.PI * h * 1.84 * t)); for (int z = 0; z < 2; z++) { double o = 2 * Math.PI * two[z].F, g = two[z].Shape[0], x = 0, v = 0; Func<double, double, double, double> a = (t, u, s) => g * g / two[z].Mass * push(t) - 0.08 * o * s - o * o * u; for (int i = 0; i < whole; i++) { double t = i * dt, k1 = v, l1 = a(t, x, v), k2 = v + dt / 2 * l1, l2 = a(t + dt / 2, x + dt / 2 * k1, k2), k3 = v + dt / 2 * l2, l3 = a(t + dt / 2, x + dt / 2 * k2, k3), k4 = v + dt * l3, l4 = a(t + dt, x + dt * k3, k4); x += dt / 6 * (k1 + 2 * k2 + 2 * k3 + k4); v += dt / 6 * (l1 + 2 * l2 + 2 * l3 + l4); } acc += a(steps.X[spot], x, v); } Near(steps.Y[spot], acc, 1e-4, "walking for " + steps.X[spot].ToString("0.0") + " s against a step by step solution [m/s²]");
            Check(FloorModes.Stiff(0.22, 4.6) == 0 && FloorModes.Stiff(0.45, 4.6) == 2 && FloorModes.Stiff(0.79, 4.6) == 4 && FloorModes.Stiff(3, 4.6) == 8, "levels for the deflection under 1 kN"); Check(FloorModes.ChoiceOf(0, 0) == "premium" && FloorModes.ChoiceOf(0, 4) == "standard" && FloorModes.ChoiceOf(0, 7) == "" && FloorModes.ChoiceOf(1, 7) == "base" && FloorModes.ChoiceOf(2, 2) == "standard", "uses of Table 9.2");
        }
    }

    private static void FloorMath()
    {
        PublishedExample(); SpanByHand(); PanelByHand(); MassKinds();
        // a stiffer joist in a whole model: alone, half of the flexibility from the supports, a tenth of the stiffness
        Near(PanelDeck.Frequency(8, 8, 1.44), 9.6, 1e-9, "the joist alone: root of the gain [Hz]"); Near(PanelDeck.Frequency(8 / Math.Sqrt(2), 8, 2), 1 / Math.Sqrt(1.5 / 64), 1e-9, "supports as soft as the joist [Hz]"); Near(PanelDeck.Frequency(5, Math.Sqrt(2.5), 4), 5 * Math.Sqrt(1.3), 1e-9, "a joist with a tenth of the stiffness [Hz]");
        WalkInput w = new WalkInput { Zeta = 0.04, Fw = 2, Span = 4.6 }; FloorMode one = new FloorMode { F = 7.36, Mass = 1659, Shape = new[] { 1.0, 0.5 } }, two = new FloorMode { F = 9.1, Mass = 1500, Shape = new[] { 0.8, 1.0 } }, high = new FloorMode { F = 16, Mass = 1000, Shape = new[] { 1.0, 1.0 } }; List<FloorMode> all = new List<FloorMode> { one, two, high };
        double sum = 0, n = 200000, T = 0.5; for (int i = 0; i < n; i++) { double t = (i + 0.5) * T / n, v = 0; foreach (FloorMode m in new[] { one, two }) v += m.Shape[0] * m.Shape[0] * 54 * Math.Pow(2, 1.43) / Math.Pow(m.F, 1.3) / m.Mass * Math.Exp(-2 * Math.PI * 0.04 * m.F * t) * Math.Sin(2 * Math.PI * m.F * t); sum += v * v / n; } Near(FloorModes.Velocity(all, 0, w), Math.Sqrt(sum), 1e-6, "walking: v_rms of the modes up to 2 f1, against a step by step sum");
        // one mode, fourth harmonic only counts most: by hand for every harmonic
        double R2 = 0; for (int h = 1; h <= 4; h++) { double fh = 2.0 * h, x = fh / 7.36, k = new[] { Math.Min(0.41 * 1.05, 0.56), 0.069 + 0.0056 * 4, 0.033 + 0.0064 * 6, 0.013 + 0.0065 * 8 }[h - 1], amp = x * x * 700 * k * (1 - Math.Exp(-2 * Math.PI * 0.04 * 0.55 * h * 4.6 / 0.7)) / 1659 / Math.Sqrt(Math.Pow(1 - x * x, 2) + Math.Pow(0.08 * x, 2)), b = fh < 4 ? 0.0141 / Math.Sqrt(fh) : 0.0071; R2 += amp * amp / b / b; }
        Near(FloorModes.Resonance(new[] { one }, 0, w, 2), Math.Sqrt(R2), 1e-12, "walking: response factor of one mode, (E.7) to (E.19)"); Near(FloorModes.Resonance(new[] { one }, 1, w, 2), Math.Sqrt(R2) / 4, 1e-12, "half the movement: a quarter of the response"); FloorMode scaled = new FloorMode { F = 7.36, Mass = 1659 * 9, Shape = new[] { 3.0, 1.5 } }; Near(FloorModes.At(new[] { scaled }, 0, w).A, FloorModes.At(new[] { one }, 0, w).A, 1e-12, "the scale of the mode shape does not matter");
        Check(FloorModes.At(new[] { new FloorMode { F = 8.2, Mass = 1659, Shape = new[] { 1.0 } } }, 0, w).A == 0, "above 4 times the walking frequency nothing resonates"); Check(FloorModes.Level(7.36, 0.00125, 0.054, 2, false) == 3 && FloorModes.Level(7.36, 0.0011, 0.054, 2, false) == 2 && FloorModes.Level(4.2, 0.0001, 0.001, 2, false) == 8 && FloorModes.Level(9, 0.0045, 0, 2, false) == 7, "levels of Table 9.1");
        Near(42 * Math.Pow(2, 1.43) / Math.Pow(7.36, 1.3) * 0.7, 5.91, 0.002, "simplified method: impulse of the published CLT example [Ns]"); TimberSlsMath.En2025Result s = TimberSlsMath.En2025Vibration(new TimberSlsMath.En2025Input { Span = 4.6, Width = 5, EiL = 1, EiT = 1, F1Given = 7.36, Mass = 2.83 * 1000 / 9.81, Zeta = 0.04, Fw = 2, KRed = 0.7, MuRes = 0.4, FDyn = 50, ModalMassDivisor = 4, TargetLevel = 3, Table = new TimberSlsMath.Table91(), WSysMm = double.NaN }); Near(s.IMod * 0.7, 5.91, 0.002, "and as the tool calculates it");
    }

    /// <summary>A slab strip of 4.6 x 5.0 m on two line supports, with g and q as loads.</summary>
    private static int slab;
    private static void SlabModel(double E, double t, double load, double size, bool ribs = false)
    {
        int c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"); IAxisVMMaterial mat = m.Materials.Item[c24]; mat.ex = E; mat.ey = E; mat.ez = E; mat.Nux = 0;
        RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = t, MaterialId = c24 }; double[][] c = { new double[] { 0, 0, 0 }, new[] { 4.6, 0, 0 }, new[] { 4.6, 5.0, 0 }, new[] { 0, 5.0, 0 } };
        int[] n = c.Select(q => m.Nodes.Add(q[0], q[1], q[2])).ToArray(), e = Enumerable.Range(0, 4).Select(i => Line(n[i], n[(i + 1) % 4])).ToArray(); slab = m.Domains.Add(Ids(e), ref at); Check(slab > 0, "slab");
        if (ribs) { int sec = m.CrossSections.AddRectangular("rib 100x250", 0.1, 0.25, ECrossSectionProcess.cspOther); RPoint3d e0 = new RPoint3d(); foreach (int l in new[] { e[0], e[2] }) Check(m.Lines.Item[l].DefineAsRib(c24, sec, sec, ref e0, ref e0) > 0, "rib"); }
        foreach (int l in new[] { e[1], e[3] }) { RStiffnesses s = new RStiffnesses { x = K, y = K, z = K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); Check(m.LineSupports.AddEdgeGlobal(ref s, ref nl, ref rs, l, 0, 0, slab, 0) > 0, "edge support"); }
        int g = Case("G"); RLoadDomainConstant q1 = new RLoadDomainConstant { LoadCaseId = g, DomainId = slab, SystemGLR = ESystem.sysGlobal, qz = -load }; Check(m.Loads.AddDomainConstant(ref q1) > 0, "load"); Mesh(size);
    }

    /// <summary>The slab of the published example on two supports: modes, masses, response and window.</summary>
    private static void VibrationLive()
    {
        double t = 0.15, E = 11e6, load = 2.83 + 0.3; SlabModel(E, t, load, 0.3); if (updating) { m.EndUpdate(); updating = false; } m.SaveToFile(System.IO.Path.Combine(folder, "Vibration.axs"), No);
        FloorModel f = FloorVibrationFunction.Read(m); Check(f.Sets.Count == 0 && f.Levels.Count == 1 && f.Levels[0].Points.Count == f.Points.Count && f.Faces.Count > 200, "the slab is one floor: " + f.Levels[0] + ", " + f.Faces.Count + " elements, no modes yet"); Near(f.Levels[0].Span, 4.6, 1e-6, "its span [m]");
        using (FloorVibrationForm w = new FloorVibrationForm(f))
        {
            Check(w.Problem.Length > 0, "without modes: " + w.Problem); int at = f.Masses.FindIndex(x => x.Key == "Load case G"); ModeSet s = f.Calculate(f.Masses[at].Value, 12, false); f.Sets.Add(s); double kg = 23 * load / 9.81 * 1000; Near(s.TotalMass, kg, 1e-6, "all mass [kg]"); Near(s.F[0], Math.PI / 2 / 4.6 / 4.6 * Math.Sqrt(E * t * t * t / 12 / (load / 9.81)), 0.02, "f1 as a strip on two supports [Hz]");
            double top = s.Z[0].Max(x => Math.Abs(x)); Near(s.Mass[0] / top / top, kg / 2, 0.03, "modal mass of the first mode: half of all [kg]"); List<FloorMode> modes = f.Rate(s, f.Levels[0], new WalkInput(), false).Modes; Check(modes.Count >= 3, modes.Count + " modes up to 25 Hz move the floor");
        }
        using (FloorVibrationForm w = new FloorVibrationForm(FloorVibrationFunction.Read(m)))
        {
            Check(w.Problem.Length == 0 && w.Response.Length == f.Points.Count, "opened again, the modes of the model are there: " + w.Outcome); WalkResult worst = w.Response.OrderByDescending(x => x.V).First(); double wide = w.Used[0].F;
            Vec3 where = new Vec3(f.Points[f.Levels[0].Points[Array.IndexOf(w.Response, worst)]].X, 0, 0); Check(Math.Abs(where.X - 2.3) < 0.35, "the worst point lies in the middle of the span, x = " + where.X.ToString("0.00") + " m"); Check(w.Response.Min(x => x.V) < 1e-6, "nothing moves at the supports"); Console.WriteLine("      v_rms " + (worst.V * 1000).ToString("0.000") + " mm/s, a_rms " + w.Response.Max(x => x.A).ToString("0.000") + " m/s²"); w.Choose(0); Paper(w.Paper(true), "vibration-E3", true); w.Method(1); Paper(w.Paper(true), "vibration-932", true); w.Method(0); w.Choose(1); w.Choose(3);
        }
        FloorModel part = FloorVibrationFunction.Read(m, null, new List<int> { slab }); Check(part.Levels.Count == 1 && part.Levels[0].Name == "Selected", "the whole slab chosen is the floor itself");
    }

    /// <summary>A building of two storeys on columns: the modes of each floor are found by themselves, also when far too few were asked for at first.</summary>
    private static void TwoStoreys()
    {
        int c24 = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24"), beam = m.CrossSections.AddRectangular("storey 200x400", 0.2, 0.4, ECrossSectionProcess.cspOther), post = m.CrossSections.AddRectangular("post 120x120", 0.12, 0.12, ECrossSectionProcess.cspOther), g = Case("G"); RPoint3d e0 = new RPoint3d(); double[][] c = { new double[] { 0, 0 }, new double[] { 5, 0 }, new double[] { 5, 6 }, new double[] { 0, 6 } }; double[] load = { 2, 4 };
        int[] low = c.Select(p => m.Nodes.Add(p[0], p[1], 0)).ToArray(); foreach (int n in low) { RStiffnesses s = new RStiffnesses { x = K, y = K, z = K, xx = K, yy = K, zz = K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); Check(m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, n) > 0, "support"); }
        for (int f = 0; f < 2; f++)
        {
            int[] top = c.Select(p => m.Nodes.Add(p[0], p[1], 3 * f + 3)).ToArray(); for (int i = 0; i < 4; i++) Check(m.Lines.Item[Line(low[i], top[i])].DefineAsBeam(c24, post, post, ref e0, ref e0) > 0, "post"); int[] e = Enumerable.Range(0, 4).Select(i => Line(top[i], top[(i + 1) % 4])).ToArray();
            RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.14, MaterialId = c24 }; int d = m.Domains.Add(Ids(e), ref at); Check(d > 0, "slab"); foreach (int l in e) Check(m.Lines.Item[l].DefineAsRib(c24, beam, beam, ref e0, ref e0) > 0, "rib"); RLoadDomainConstant q = new RLoadDomainConstant { LoadCaseId = g, DomainId = d, SystemGLR = ESystem.sysGlobal, qz = -load[f] }; Check(m.Loads.AddDomainConstant(ref q) > 0, "load"); low = top;
        }
        Mesh(0.6); if (updating) { m.EndUpdate(); updating = false; } m.SaveToFile(System.IO.Path.Combine(folder, "TwoStoreys.axs"), No); FloorModel model = FloorVibrationFunction.Read(m); FloorLevel a = model.Levels.First(l => Math.Abs(l.Height - 3) < 0.01), b = model.Levels.First(l => Math.Abs(l.Height - 6) < 0.01); int from = model.Masses.First(x => x.Key == "Load case G").Value; WalkInput w = new WalkInput { Fw = 1.5, Span = 5 }; Near(model.Levels.First(l => !l.All && Math.Abs(l.Height - 3) < 0.01).Span, 6, 1e-6, "span of a storey on columns: its longest edge beam [m]");
        ModeSet few = model.Calculate(from, 8, false), set = model.Enough(from, 8, false, a, w); FloorRating lower = model.Rate(set, a, w, false), upper = model.Rate(set, b, w, false); Check(set.F.Length > few.F.Length && (set.Complete || set.F.Last() >= lower.Needs), "asked for 8 modes, calculated " + set.F.Length + ", up to " + set.F.Last().ToString("0.0") + " Hz; needed " + lower.Needs.ToString("0.0") + " Hz");
        Console.WriteLine("      all modes " + string.Join(", ", set.F.Select(x => x.ToString("0.00")).ToArray())); Console.WriteLine("      lower floor " + string.Join(", ", lower.Numbers.Select(x => x.ToString()).ToArray()) + "; upper floor " + string.Join(", ", upper.Numbers.Select(x => x.ToString()).ToArray()));
        Func<FloorRating, FloorLevel, FloorRating, double> biggest = (r, l, o) => { int k = Enumerable.Range(0, r.Modes.Count).OrderByDescending(i => { double z = r.Modes[i].Shape.Max(x => Math.Abs(x)); return z * z / r.Modes[i].Mass / r.Modes[i].F; }).First(); return r.Modes[k].F; };
        List<int> low1 = model.Spots(a, lower.Modes, 40); int down = low1[0]; double modal = lower.Modes.Sum(x => { double z = x.Shape[down]; return z * z / x.Mass / Math.Pow(2 * Math.PI * x.F, 2); }) * 1e6, pushed = model.Push(new[] { a.Points[down] })[0]; Check(pushed > modal * 0.99 && pushed < modal * 2, "1 kN on the lower floor: " + pushed.ToString("0.0000") + " mm, more than its modes up to 25 Hz give: " + modal.ToString("0.0000"));
        double[] many = model.Push(low1.Concat(low1[0] == 0 ? new int[0] : new[] { a.Points.Count / 2 }).Distinct().Select(i => a.Points[i]).ToList()); Near(many[0], pushed, 0.01, many.Length + " points at once give the same as one alone [mm]"); int g1 = m.LoadCases.Add("own 1 kN", ELoadCaseType.lctStandard); RLoadNodalForce one = new RLoadNodalForce { LoadCaseId = g1, NodeId = a.Points[down] + 1, Fz = -1 }; m.Loads.AddNodalForce(ref one); string why; Check(m.Calculation.LinearAnalysis2(ECalculationUserInteraction.cuiNoUserInteractionWithAutoCorrectNoShow, No, out why) == Yes, "linear analysis"); RDisplacementValues dv = new RDisplacementValues(); string from1; m.Results.Displacements.GetNodalDisplacementByLoadCaseId(a.Points[down] + 1, g1, 1, EAnalysisType.atLinearStatic, No, ref dv, out from1); Check(-1000 * dv.ez >= pushed * 0.999 && -1000 * dv.ez <= pushed * 1.8, "the static analysis, with creep in the members, gives more: " + (-1000 * dv.ez).ToString("0.0000") + " mm");
        FloorLevel both = model.Levels.Last(); FloorRating together = model.Rate(set, both, w, false); Check(both.All && both.Points.Count == a.Points.Count + b.Points.Count && together.Level.Max() == Math.Max(lower.Level.Max(), upper.Level.Max()) && Math.Abs(together.At.Max(x => x.V) - Math.Max(lower.At.Max(x => x.V), upper.At.Max(x => x.V))) < 1e-12, "all floors at once give the same as one by one: " + both);
        double fa = biggest(lower, a, upper), fb = biggest(upper, b, lower); Near(fa / fb, Math.Sqrt(load[1] / load[0]), 0.08, "the same slab with half the load: frequencies as the root of the masses"); Check(set.Z.All(z => z.Max(x => Math.Abs(x)) > 1e-9), "every mode moves a floor up and down, none is only sway"); Check(lower.Still == 0 && upper.Still == 0 && lower.Level.Max() >= 0, "both storeys are rated: level " + lower.Level.Max() + " and " + upper.Level.Max());
    }

    /// <summary>Beams and a slab together: both stiffnesses count, and choosing the beams or the slab rates only that part.</summary>
    /// <summary>The first tick of a load: floors 10 %; roof, snow and wind 0, also when all variable loads share one plain group.</summary>
    private static void MassKinds()
    {
        Func<string, string, double> of = (name, group) => MassShare.Of(new SlsLoadCase { Name = name, Group = group, Role = LoadRole.Variable, Imposed = true, Psi0 = 0.7, Psi1 = 0.5, Psi2 = 0.3 });
        foreach (string s in new[] { "Snow", "Wind Y", "ST_wind+x", "Schnee", "雪荷重", "Live roof" }) Check(of(s, "Variable") == 0, s + " does not count as mass"); Check(of("Q1", "Snow loads") == 0, "nor a case in a group of snow"); foreach (string s in new[] { "Live", "Q homes", "Window side", "Winding room" }) Check(of(s, "Variable") == 10, s + " counts 10 %");
    }

    /// <summary>Where 1 kN in the middle of a load panel goes: no AxisVM in it.</summary>
    private static void PanelByHand()
    {
        Func<double, double, double, double, double[][]> beam = (a, b, c, d) => new[] { new[] { a, b }, new[] { c, d } }; double[] share; double[][] at; double[] mid = PanelLoad.Middle(new[] { new double[] { 10, 5, 3 }, new double[] { 14, 5, 3 }, new double[] { 14, 7, 3 }, new double[] { 10, 7, 3 } }); Near(mid[0], 12, 1e-9, "middle of a panel, x [m]"); Near(mid[1], 6, 1e-9, "and y [m]");
        Check(PanelLoad.Middle(new[] { new double[] { 0, 0, 0 }, new double[] { 5, 0, 0 }, new double[] { 5, 5, 0 }, new double[] { 4.8, 5, 0 }, new double[] { 4.8, 0.2, 0 }, new double[] { 0, 0.2, 0 } }) == null, "the centre of an L lies outside it: no place for the load");
        int[] on = PanelLoad.Carry(new[] { 2.0, 0.5 }, new[] { beam(0, 0, 4, 0), beam(0, 2, 4, 2), beam(0, 0, 0, 2), beam(4, 0, 4, 2) }, out share, out at); Check(on.SequenceEqual(new[] { 0, 1 }), "four beams around it: the two with the short way between them"); Near(share[0], 0.75, 1e-9, "0.5 m from one and 1.5 m from the other: lever rule"); Near(share.Sum(), 1, 1e-12, "all of the 1 kN");
        on = PanelLoad.Carry(new[] { 2.0, 0.5 }, new[] { beam(0, 0, 4, 0), beam(0, 2, 4, 2), beam(0, 0.9, 4, 0.9) }, out share, out at); Check(on.SequenceEqual(new[] { 0, 2 }), "a beam under the panel takes the load before the far edge"); Check(PanelLoad.Carry(new[] { 2.0, 2.0 }, new[] { beam(0, 0, 4, 0), beam(0, 2, 4, 2) }, out share, out at).Single() == 1 && share[0] == 1, "on a beam: all on that one"); Check(PanelLoad.Carry(new[] { 2.0, 1.0 }, new double[0][][], out share, out at).Length == 0, "no beams: nothing carries it");
        LoadSpot s = new LoadSpot { Nodes = new[] { 4, 9 }, Share = new[] { 0.75, 0.25 } }; s.Move(new[,] { { 1.0, 0.2 }, { 0.2, 2.0 } }); Near(s.NodeMm[0], 0.8, 1e-12, "first beam under both loads [mm]"); Near(s.Mm, 0.75 * 0.8 + 0.25 * 0.65, 1e-12, "and the panel between them [mm]");
    }

    /// <summary>The span of floors made by hand: no AxisVM in it.</summary>
    private static void SpanByHand()
    {
        Func<double[][], FloorModel> make = p => { FloorModel f = new FloorModel(); foreach (double[] q in p) f.Points.Add(new System.Windows.Media.Media3D.Point3D(q[0], q[1], 0)); return f; }; Action<FloorModel, int, int> hold = (f, a, b) => f.Held.Add(new[] { f.Points[a], f.Points[b] });
        FloorModel strip = make(Enumerable.Range(0, 22).Select(i => new double[] { i % 2, i / 2 * 0.5 }).ToArray()); for (int i = 0; i < 10; i++) strip.Faces.Add(new[] { 2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2 }); List<int> all = Enumerable.Range(0, 22).ToList(); hold(strip, 0, 1); hold(strip, 20, 21); Near(strip.SpanOf(all), 5, 1e-6, "a slab 1 m wide that spans 5 m [m]");
        hold(strip, 8, 9); Near(strip.SpanOf(all), 3, 1e-6, "with a support at 2 m: the longer part [m]"); strip.Held.Clear(); Near(strip.SpanOf(all), 5, 1e-6, "no supports known: the long side [m]");
        FloorModel beam = make(new[] { new double[] { 0, 0 }, new double[] { 2, 0 }, new double[] { 6, 0 }, new double[] { 11, 0 }, new double[] { 2, 3 } }); beam.Lines.AddRange(new[] { new[] { 0, 1 }, new[] { 2, 1 }, new[] { 2, 3 }, new[] { 1, 4 } }); all = Enumerable.Range(0, 5).ToList(); Near(beam.SpanOf(all), 11, 1e-6, "a beam in three pieces, one drawn the other way round [m]"); hold(beam, 2, 2); Near(beam.SpanOf(all), 6, 1e-6, "with a column under it [m]");
    }

    private static void RibFloor()
    {
        double t = 0.15, E = 11e6, load = 3.13, I = 5 * t * t * t / 12 + 2 * 0.1 * Math.Pow(0.25, 3) / 12; SlabModel(E, t, load, 0.4, true); if (updating) { m.EndUpdate(); updating = false; } m.SaveToFile(System.IO.Path.Combine(folder, "RibFloor.axs"), No);
        List<int> beams = Enumerable.Range(1, m.Lines.Count).Where(l => m.Lines.Item[l].LineType == ELineType.ltRib).ToList(); FloorModel f = FloorVibrationFunction.Read(m, beams, null); FloorLevel some = f.Levels[0], all = f.Levels.Last(); Check(some.Name == "Selected" && some.Points.Count == beams.Count + 2 && some.Part.Distinct().Count() == 2 && all.Part.Distinct().Count() == 1, "slab with beams: " + all + "; the beams: " + some); Near(all.Span, 4.6, 1e-6, "span of the slab with beams [m]"); Near(some.Span, 4.6, 1e-6, "span of its beams [m]");
        ModeSet s = f.Calculate(f.Masses.First(x => x.Key == "Load case G").Value, 12, false); WalkInput w = new WalkInput { Span = 4.6 }; FloorRating r = f.Rate(s, all, w, false), one = f.Rate(s, some, w, false); Near(s.F[0], Math.PI / 2 / 4.6 / 4.6 * Math.Sqrt(E * I / (load * 5 / 9.81)), 0.03, "f1 with the stiffness of slab and beams [Hz]"); Near(one.Lowest, r.Lowest, 1e-9, "the beams alone move with the same mode [Hz]");
        Check(one.At.Max(x => x.V) < r.At.Max(x => x.V) + 1e-12 && one.At.Max(x => x.V) > 0, "the beams move " + (one.At.Max(x => x.V) * 1000).ToString("0.00") + ", the whole floor " + (r.At.Max(x => x.V) * 1000).ToString("0.00") + " mm/s");
    }

    private static void Shares(ModeSet set, List<List<int>> beams, double[] spans, double q)
    {
        // the masses from ticked load cases: 100 % dead and 10 % of a live load that is as large
        int groupG = m.LoadGroups.Add("Dead floor", ELoadGroupType.lgtPermanent, ELongBoolean.lbFalse, EGroupCombinationType.gctAdditive), groupQ = m.LoadGroups.Add("Live floor", ELoadGroupType.lgtIncidental, ELongBoolean.lbFalse, EGroupCombinationType.gctAdditive); m.LoadCases.set_GroupID(m.LoadCases.Count, groupG); m.LoadGroups.Item[groupQ].Psi0 = 0.7; m.LoadGroups.Item[groupQ].Psi1 = 0.5; m.LoadGroups.Item[groupQ].Psi2 = 0.3;
        int live = m.LoadCases.AddWithGroup("Qb", ELoadCaseType.lctStandard, groupQ), snow = m.LoadCases.Add("Snow b", ELoadCaseType.lctSnow); for (int b = 0; b < 2; b++) foreach (int l in beams[b]) { RLoadBeamDistributed d = new RLoadBeamDistributed { LoadCaseId = live, LineId = l, qz1 = -q, qz2 = -q, Position1 = 0, Position2 = spans[b] / 8, SystemGLR = ESystem.sysGlobal, DistributionType = EBeamRibDistributionType.brdtLength }; m.Loads.AddBeamDistributed(ref d); }
        FloorModel f = FloorVibrationFunction.Read(m); SlsLoadCase gb = f.Shares.First(x => x.Name == "Gb"), qb = f.Shares.First(x => x.Name == "Qb"); Check(gb.Mass == 100 && qb.Mass == 10 && f.Shares.Where(x => x.Name.StartsWith("Snow")).All(x => x.Mass == 0), "shares at the start: dead 100 %, live 10 %, snow 0 %"); foreach (SlsLoadCase x in f.Shares) if (x != gb && x != qb) x.Mass = 0;
        int load = f.Weigh(); Check(load == m.LoadCases.Count + m.LoadCombinations.Count && m.LoadCombinations.get_Name(m.LoadCombinations.Count) == FloorVibrationFunction.MassName, "a combination holds the shares"); ModeSet ticked = f.Calculate(load, 8, false); Near(ticked.F[0], set.F[0] / Math.Sqrt(1.1), 0.001, "f1 with 100 % dead and 10 % live [Hz]");
        qb.Mass = 50; Check(f.Weigh() == load, "another share changes the same combination"); ticked = f.Calculate(load, 8, false); Near(ticked.F[0], set.F[0] / Math.Sqrt(1.5), 0.001, "f1 with 50 % of the live load [Hz]"); Check(FloorVibrationFunction.Read(m).Shares.First(x => x.Name == "Qb").Mass == 50, "the typed share is remembered for this model"); qb.Mass = 0; Check(f.Weigh() == gb.Id, "one load case in full needs no combination"); gb.Mass = 0; Refuses(delegate { f.Weigh(); }, "no load ticked is refused");
    }

    /// <summary>Beams alone, and beams under a load panel: each beam is a floor part of its own, with its own frequency; a choice of beams rates only those.</summary>
    private static void BeamFloors() { Beams(false); }
    /// <summary>The masses from ticked load cases with their shares.</summary>
    private static void MassShares()
    {
        // a share typed for a load case leaves its role to the load groups of AxisVM
        TimberSlsSettings typed = new TimberSlsSettings(); SlsLoadCase bare = new SlsLoadCase { Id = 1, Name = "Live", Role = LoadRole.Ignore, Mass = 20 }; typed.TakeShares(new[] { bare }); List<ModelLoadCase> later = new List<ModelLoadCase> { new ModelLoadCase { Id = 1, Name = "Live", Default = new SlsLoadCase { Id = 1, Name = "Live", Role = LoadRole.Variable, Group = "Office", Imposed = true, Psi0 = 0.7, Psi1 = 0.5, Psi2 = 0.3 } } };
        SlsLoadCase now = TimberSlsBackend.EffectiveCases(later, typed)[1]; Check(now.Role == LoadRole.Variable && now.Psi2 == 0.3 && now.Group == "Office" && now.Mass == 20, "a typed mass share keeps no old role: the load group given later counts"); Check(double.IsNaN(later[0].Default.Mass), "and the case as read from the model keeps no typed share"); now.Mass = MassShare.Of(now); typed.TakeShares(new[] { now }); Check(typed.Cases.Count == 0, "back to the usual share: nothing is kept");
        string kept = Path.Combine(Environment.GetEnvironmentVariable("NEXTRA_TIMBERSLS_DIR"), "models"); if (Directory.Exists(kept)) foreach (string old in Directory.GetFiles(kept, "unsaved-*.json").Concat(Directory.GetFiles(kept, "BeamFloors-*.json"))) File.Delete(old); Beams(true);   // a run before this one left its shares
    }
    private static void Beams(bool sharesOnly)
    {
        m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C24");
        int from = m.Nodes.Count, c24 = m.Materials.IndexOf("C24"), sec = m.CrossSections.AddRectangular("vib 100x200", 0.1, 0.2, ECrossSectionProcess.cspOther), g = Case("Gb"); double E = 11e6, I = 0.1 * 0.008 / 12, q = 1.5; double[] spans = { 4.0, 3.0 }; List<List<int>> beams = new List<List<int>>(); RPoint3d e0 = new RPoint3d();
        for (int b = 0; b < 2; b++)
        {
            List<int> own = new List<int>(); int last = 0; for (int i = 0; i <= 8; i++)
            {
                int n = m.Nodes.Add(20 + spans[b] * i / 8, b * 1.0, 3); if (i % 8 == 0) { RStiffnesses s = new RStiffnesses { x = K, y = K, z = K, xx = K }; RNonLinearity nl = new RNonLinearity(); RResistances rs = new RResistances(); Check(m.NodalSupports.AddNodalGlobal(ref s, ref nl, ref rs, n) > 0, "support"); }
                if (i > 0) { int l = Line(last, n); Check(m.Lines.Item[l].DefineAsBeam(c24, sec, sec, ref e0, ref e0) > 0, "beam"); own.Add(l); RLoadBeamDistributed d = new RLoadBeamDistributed { LoadCaseId = g, LineId = l, qz1 = -q, qz2 = -q, Position1 = 0, Position2 = spans[b] / 8, SystemGLR = ESystem.sysGlobal, DistributionType = EBeamRibDistributionType.brdtLength }; Check(m.Loads.AddBeamDistributed(ref d) > 0, "beam load"); } last = n;
            }
            beams.Add(own);
        }
        if (updating) { m.EndUpdate(); updating = false; } m.SaveToFile(System.IO.Path.Combine(folder, "BeamFloors.axs"), No); FloorModel f = FloorVibrationFunction.Read(m, beams[1], null); FloorLevel some = f.Levels[0], all = f.Levels.First(l => l.Name.Length == 0 && Math.Abs(l.Height - 3) < 0.01); Check(some.Name == "Selected" && some.Points.Count == 9 && all.Points.Count == 18 && all.Part.Distinct().Count() == 2, "beams alone: " + all + " in 2 parts; chosen: " + some); Near(all.Span, 4, 1e-6, "span taken from the model: the longest beam, not the distance between them [m]"); Near(some.Span, 3, 1e-6, "span of the chosen beam [m]"); Check(f.Notes.Count == 0, "divided beams give no warning");
        ModeSet set = f.Calculate(f.Masses.First(x => x.Key == "Load case Gb").Value, 20, false); WalkInput w = new WalkInput { Span = 4 }; FloorRating r = f.Rate(set, all, w, false), one = f.Rate(set, some, w, false);
        if (sharesOnly) { Shares(set, beams, spans, q); return; }
        for (int b = 0; b < 2; b++) { int at = all.Points.IndexOf(from + b * 9 + 4); double hand = Math.PI / 2 / spans[b] / spans[b] * Math.Sqrt(E * I / (q / 9.81)); Near(r.F1[at], hand, 0.02, "beam " + (b + 1) + ": its own f1 [Hz]"); Check(r.At[at].V > r.At[at - 2].V, "beam " + (b + 1) + ": worst in the middle, " + (r.At[at].V * 1000).ToString("0.00") + " mm/s"); }
        Near(one.Lowest, r.F1[all.Points.IndexOf(from + 13)], 1e-9, "the chosen beam alone keeps its f1 [Hz]"); Near(one.At[4].V, r.At[all.Points.IndexOf(from + 13)].V, 1e-9, "and its velocity");
        // 1 kN on the softest point: P L³ / 48 EI and P L / 4 GA; the load case goes away again
        int cases = m.LoadCases.Count; List<int> spots = f.Spots(all, r.Modes, 40); Check(spots.Count == 2 && all.Points[spots[0]] == from + 4 && all.Points[spots[1]] == from + 13, "softest points: the middle of each beam, the long one first"); Func<string> stored = () => { string o = ""; foreach (EAnalysisType k in new[] { EAnalysisType.atLinearStatic, EAnalysisType.atLinearVibration }) { int count = -1; try { count = m.Results.get_ResultCaseCount(k); } catch { } o += " " + k + " " + count; } return o; }; string before = stored();
        double[] mm = f.Push(spots.Select(i => all.Points[i]).ToList()); for (int b = 0; b < 2; b++) Near(mm[b], Math.Pow(spans[b], 3) / (48 * E * I) * 1000, 0.005, "beam " + (b + 1) + ": deflection under 1 kN [mm]"); Check(m.LoadCases.Count == cases && m.LoadCases.get_Name(cases) == "Gb", "the load cases of the 1 kN are gone"); FloorModel reread = FloorVibrationFunction.Read(m); Check(reread.Notes.Count == 0, "no notes when read again");  ModeSet still = reread.Sets.Single(); Check(still.F.Length == set.F.Length && Math.Abs(still.F[0] - set.F[0]) < 1e-9, "the modes of the floor are still in the model"); Console.WriteLine("      results in the model before:" + before + "; after:" + stored());
        // masses from a combination: its number is the one that the load case of the 1 kN had
        Array fac = Array.CreateInstance(typeof(double), new[] { 1 }, new[] { 1 }), ids1 = Array.CreateInstance(typeof(int), new[] { 1 }, new[] { 1 }); fac.SetValue(1.2, 1); ids1.SetValue(cases, 1); int comb = m.LoadCombinations.Add("VIB", ECombinationType.ctULS, fac, ids1); Check(comb > 0, "combination");
        f = FloorVibrationFunction.Read(m); ModeSet mix = f.Calculate(f.Masses.First(x => x.Key == "Combination VIB").Value, 8, false); all = f.Levels.First(l => Math.Abs(l.Height - 3) < 0.01); Near(mix.F[0], set.F[0] / Math.Sqrt(1.2), 0.001, "f1 with the masses of a combination [Hz]"); r = f.Rate(mix, all, w, false); Near(f.Push(new[] { all.Points[spots[0]] })[0], mm[0], 0.001, "1 kN again [mm]"); string twin = System.IO.Path.Combine(folder, "BeamFloors-copy.axs"); System.IO.File.Copy(m.FileName, twin, true);
        f = FloorVibrationFunction.Read(m); Check(f.Sets.Count >= 1 && f.Sets.All(x => x.Name == "Gb" || x.Name == "VIB" && Math.Abs(x.F[0] - mix.F[0]) < 1e-9) && f.Notes.Count == 2 - f.Sets.Count, "the result of the 1 kN is not taken for a floor; AxisVM loses the shapes of a combination when a load case goes, and that is said: " + string.Join(", ", f.Sets.Select(x => x.Name + " " + x.F[0].ToString("0.00")).ToArray()) + "; " + string.Join(" ", f.Notes.ToArray())); ModeSet twice = f.Calculate(f.Masses.First(x => x.Key == "Combination VIB").Value, 8, false); Near(twice.F[0], mix.F[0], 1e-6, "the combination calculated again [Hz]");
        // the same beams under a load panel: the panel brings mass and no stiffness
        int p = Case("Gp"); int[] c = { from + 1, from + 9, from + 18, from + 10 };
        Array contour = Ids(beams[0].Concat(new[] { Line(c[1], c[2]) }).Concat(beams[1]).Concat(new[] { Line(c[3], c[0]) }).ToArray()); int panel = m.LoadPanels.AddFromLineIDs(ref contour); Check(panel > 0, "load panel between the beams (" + panel + ")");
        RLoadPanelLinear v = new RLoadPanelLinear { LoadCaseId = p, LoadPanelId = panel, Component = EAxis.aZ, P1 = -2, P2 = -2, P3 = -2, x1 = 20, y1 = 0, z1 = 3, x2 = 24, y2 = 0, z2 = 3, x3 = 20, y3 = 1, z3 = 3 }; Check(m.Loads.AddLoadPanelLinear(ref v) > 0, "panel load");
        f = FloorVibrationFunction.Read(m); all = f.Levels.First(l => Math.Abs(l.Height - 3) < 0.01); Check(all.Points.Count == 18 && all.Part.Distinct().Count() == 2, "beams and a load panel: " + all); set = f.Calculate(f.Masses.First(x => x.Key == "Load case Gp").Value, 20, false); r = f.Rate(set, all, w, false);
        Near(set.TotalMass, 2 * 3.5 / 9.81 * 1000, 0.01, "the load on the panel is mass on the beams [kg]"); Check(r.Still == 0 && r.F1.All(x => x > 0), "both beams under the panel are rated: f1 " + r.F1[4].ToString("0.00") + " and " + r.F1[13].ToString("0.00") + " Hz");
        // 1 kN in the middle of the panel: on both beams, and how two points of one beam move each other; by hand
        Func<double, double, double, double> beamUnder = (L, a, x) => { double y = x <= a ? x : L - x, far = x <= a ? L - a : a; return 1000 * far * y * (L * L - far * far - y * y) / (6 * E * I * L); };   // mm at x under 1 kN at a
        double[,] both = f.Flex(new[] { new[] { from + 2, from + 5 } })[0]; Near(both[0, 0], beamUnder(4, 1, 1), 0.005, "1 kN at 1 m of a beam of 4 m [mm]"); Near(both[0, 1], beamUnder(4, 2.5, 1), 0.005, "at 1 m under 1 kN at 2.5 m [mm]"); Near(both[1, 0], both[0, 1], 1e-9, "and the other way round");
        List<string> told = new List<string>(); FloorPanel fp = f.Panels.Single(); List<LoadSpot> three = f.Load(f.Places(all, r.Modes, true, true, true, told)); LoadSpot mp = three.Single(z => z.Kind == SpotKind.Panel); Check(told.Count == 0 && three.Count == 3 && f.Sheets.Count == 0, "places: two beams and the panel, " + mp.Name + ", " + FloorVibrationReport.Carried(mp)); Near(mp.Share.Sum(), 1, 1e-12, "its shares together");
        double by = 0; for (int k = 0; k < 2; k++) { int b = mp.Nodes[k] < from + 9 ? 0 : 1; double x = f.Points[mp.Nodes[k]].X - 20; by += mp.Share[k] * mp.Share[k] * beamUnder(spans[b], x, x); } Near(mp.Mm, by, 0.005, "the middle of the panel goes down with both beams [mm]"); Check(m.LoadCases.Count == cases + 1, "the load cases of the 1 kN are gone again");
        f.Sets.Clear(); f.Sets.Add(set); using (FloorVibrationForm win = new FloorVibrationForm(f)) { win.Method(1); win.Where(false, true, true); win.Push(); Check(win.Pushed.Count == 3 && win.Problem.Length == 0, "the window: " + win.Outcome); win.Below(4); for (int k = 0; k < 3; k++) win.PickPlace(k); Paper(win.Paper(true), "vibration-panel", true); }
        int x1 = m.Nodes.Add(20, 5, 3), x2 = m.Nodes.Add(24, 5, 3), whole = Line(x1, x2); m.Lines.Item[whole].DefineAsBeam(c24, sec, sec, ref e0, ref e0); Check(FloorVibrationFunction.Read(m).Notes.Any(n => n.StartsWith("1 level beam has")), "a beam in one piece gives a warning");
        int own0 = beams[0][0]; Check(FloorVibrationFunction.Weight(false, true) == "" && FloorVibrationFunction.Weight(true, false) == "" && f.OwnWeight(set).StartsWith("No self weight") && FloorVibrationFunction.Weight(true, true).Contains("twice"), "own weight: told when it is missing or counts twice"); m.Loads.AddBeamSelfWeight(own0, set.Case); Check(FloorVibrationFunction.Read(m).OwnWeight(set) == "", "a self weight load in the case is seen"); 
        m.LoadFromFile(twin); Check(m.LoadCases.Count == cases && !Enumerable.Range(1, m.LoadCases.Count).Any(i => m.LoadCases.get_Name(i).StartsWith("Nextra")), "the file on disk has no load case of the 1 kN either");
    }
}
