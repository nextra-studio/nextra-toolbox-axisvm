using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.UI;
using Nextra.Results;
using Nextra.Ui;

namespace AxisVM_plugin.Functions
{
    /// <summary>One span of a joist with its forces per load case. X in m from the start; M (sagging above 0) in kNm, V and N in kN.</summary>
    internal sealed class JoistSpan
    {
        public string Label = "", Section = ""; /* null: the section is not known and no joist was chosen yet */ public Joist Joist; public double Length; public bool FreeStart, FreeEnd; public int Chain, ServiceClass; public double[] X; public List<int> Lines = new List<int>();
        public readonly Dictionary<int, double[]> M = new Dictionary<int, double[]>(), V = new Dictionary<int, double[]>(), N = new Dictionary<int, double[]>();
        /// <summary>The same with the load inside each mesh piece of a rib; null: M and V are right as they are.</summary>
        public Dictionary<int, double[]> M2, V2;
    }

    /// <summary>What was read from the model; the window calculates from it as often as it wants.</summary>
    internal sealed class JoistModel
    {
        public readonly List<JoistSpan> Spans = new List<JoistSpan>(); public readonly Dictionary<int, DesignCase> Cases = new Dictionary<int, DesignCase>(); public readonly List<string> Notes = new List<string>();
        /// <summary>ULS and SLS characteristic combinations of the model, by name; empty: the tool makes them.</summary>
        public string Path = ""; /// <summary>The sections of the selected members and their joists; what the window needs to choose another one.</summary>
        public readonly List<JoistMatch> Matches = new List<JoistMatch>(); public List<Joist> Table = new List<Joist>(); public List<TimberMaterial> Wood = new List<TimberMaterial>();
        public void Give(JoistMatch m, Joist joist) { m.Joist = joist; foreach (JoistSpan s in Spans.Where(s => s.Section == m.Section)) s.Joist = joist; }
        public readonly List<KeyValuePair<string, Dictionary<int, double>>> Uls = new List<KeyValuePair<string, Dictionary<int, double>>>();
    }

    internal sealed class JoistOptions
    {
        public JoistMethod Method = JoistMethod.Eurocode2026; public double Restraint = 300, GammaM = 1.2, EndLength = 45, InnerLength = 89, Instant = 300, Final = 250; public bool Stiffeners; public int ServiceClass;
    }

    /// <summary>The worst place of one check in a span.</summary>
    internal sealed class JoistWorst { public CheckRow Row; public string Combination = ""; public LoadDuration Duration; public double X; public JoistForces Forces; }

    internal sealed class JoistResult
    {
        public JoistSpan Span; public JoistUse Use; public readonly List<JoistWorst> Rows = new List<JoistWorst>(); /// <summary>Largest use at every station.</summary>
        public double[] Along; public double[] Sag = new double[0];
        public double Eta { get { return Rows.Where(r => r.Row.Done).Select(r => r.Row.Eta).DefaultIfEmpty(double.NaN).Max(); } }
        public bool Open { get { return Rows.Any(r => !r.Row.Done); } }
        public JoistWorst Governing { get { return Rows.Where(r => r.Row.Done).OrderByDescending(r => r.Row.Eta).FirstOrDefault(); } }
    }

    /// <summary>"I-joist check": bending, shear, bearing and deflection of I-joists, by their approval or by EN 1995-1-1:2025.</summary>
    public static class JoistCheckFunction
    {
        private const string Title = "I-joist check";

        public static int Execute(IAxisVMApplication app)
        {
            Bitmap icon = ModelScene.Icon("JoistCheck");
            try
            {
                IAxisVMModel model = app.Models.Item[1]; if (model == null) return -1; List<int> lines = SectionModifierFunction.SelectedLines(model); if (lines.Count == 0) { Kit.Say(null, icon, Title, "Nothing is selected", "Select the I-joists in AxisVM, then start this tool again.", Tone.Info); return 1; }
                JoistModel j = Read(app, model, lines, JoistTables.Load(), TimberMaterials.Load(app, model)); if (j.Spans.Count == 0) { Kit.Say(null, icon, Title, "No I-joist to check", string.Join(" ", j.Notes), Tone.Info); return 1; }
                using (JoistCheckForm f = new JoistCheckForm(j)) f.ShowDialog();
            }
            catch (Exception ex) { Kit.Say(null, icon, Title, "I-joist check stopped", ex.Message, Tone.Bad); return 0; }
            return 1;
        }

        internal static JoistModel Read(IAxisVMApplication app, IAxisVMModel m, List<int> lines, List<Joist> table, List<TimberMaterial> wood = null)
        {
            TimberSlsBackend b = new TimberSlsBackend(app, m); JoistModel j = new JoistModel { Path = b.ModelPath, Table = table, Wood = wood ?? new List<TimberMaterial>() }; LiveResults live = new LiveResults(m); List<ResultCase> has = live.Cases.Where(c => !c.Nonlinear && !c.Combination).ToList();
            if (has.Count == 0) { j.Notes.Add("The model has no linear results. Run the linear analysis first."); return j; }
            DesignReader.Cases(m, b, j.Cases);
            string[] none = j.Cases.Where(c => c.Value.Load.Role != LoadRole.Ignore && has.All(h => h.Id != c.Key)).Select(c => c.Value.Load.Name).ToArray(); if (none.Length > 0) { j.Notes.Add("No results for " + string.Join(", ", none) + ". Run the analysis again."); return j; }
            string[] left = j.Cases.Values.Where(c => c.Load.Role == LoadRole.Ignore).Select(c => c.Load.Name).ToArray(); if (left.Length > 0) j.Notes.Add("Left out, because they are in no permanent or variable load group: " + string.Join(", ", left) + ".");
            DesignReader.Combinations(b, j.Uls, j.Notes);
            int more = b.AddContinuing(lines); if (more > 0) j.Notes.Add(Kit.Count(more, "line", "lines") + " in line with the selected joists were added, because the forces at a support come from both sides.");
            List<SpanInfo> spans = b.BuildSpans(lines, "Joists", new GeneralSettings(), j.Notes); List<string> other = new List<string>(); ResultKind kind = ResultKind.Find("line_forces");
            Dictionary<int, Dictionary<int, List<ResultRow>>> forces = live.OfLines(kind, has.Where(h => j.Cases.ContainsKey(h.Id) && j.Cases[h.Id].Load.Role != LoadRole.Ignore), spans.SelectMany(s => s.Lines)).ToDictionary(h => h.Case.Id, h => h.Rows.Where(r => r.Element.What == "line").GroupBy(r => r.Element.Id).ToDictionary(g => g.Key, g => g.ToList()));
            foreach (SpanInfo s in spans)
            {
                string[] sections = s.Lines.Select(b.SectionOf).Distinct().ToArray(); if (sections.Length > 1) { j.Notes.Add(s.Label + " was left out: it has more than one section, " + string.Join(" and ", sections) + "."); continue; }
                if (!s.IsTimber) { other.Add(s.Section); continue; } JoistMatch match = j.Matches.FirstOrDefault(q => q.Section == s.Section); if (match == null) j.Matches.Add(match = JoistMatch.Find(s.Section, s.Width * 1e3, s.Depth * 1e3, s.E * s.Iy / 1e3, table, j.Wood, JoistChoices.Get(j.Path, s.Section))); JoistSpan x = new JoistSpan { Label = s.Label, Section = s.Section, Joist = match.Joist, Length = s.Length, Chain = s.ChainId, ServiceClass = s.ServiceClass == 2 ? 2 : 1, FreeStart = s.FreeStart, FreeEnd = s.FreeEnd, Lines = s.Lines };
                if (s.ServiceClass > 2) { j.Notes.Add(s.Label + " was left out: service class " + s.ServiceClass + ", and I-joists are for 1 and 2 only."); continue; } Vec dir = (s.End - s.Start).Unit; string bad = null; bool coarse = false, rib = s.Lines.All(l => m.Lines.Item[l].LineType == ELineType.ltRib); List<int> from = new List<int>(), to = new List<int>(); if (rib) { x.M2 = new Dictionary<int, double[]>(); x.V2 = new Dictionary<int, double[]>(); }
                foreach (KeyValuePair<int, Dictionary<int, List<ResultRow>>> c in forces)
                {
                    List<double[]> all = new List<double[]>(); from.Clear(); to.Clear();
                    foreach (int l in s.Lines)
                    {
                        List<ResultRow> rows; if (!c.Value.TryGetValue(l, out rows) || rows.Count < 2) { bad = "line " + l + " has no forces"; break; } Func<ResultRow, double> along = r => (new Vec(r.Point[0], r.Point[1], r.Point[2]) - s.Start).Dot(dir); bool back = along(rows[rows.Count - 1]) < along(rows[0]);
                        IEnumerable<double[]> part = rows.Select(r => new[] { along(r), -r.Values[4], r.Values[2], r.Values[0] }); from.Add(all.Count); all.AddRange(back ? part.Reverse() : part); to.Add(all.Count - 1);   // My of AxisVM is below 0 where the lower side is in tension
                    }
                    if (bad != null) break; double[] at = all.Select(a => a[0]).ToArray(); if (x.X == null) x.X = at; else if (at.Length != x.X.Length || at.Where((v, i) => Math.Abs(v - x.X[i]) > 1e-4).Any()) { bad = "its load cases have results at different places; run the analysis again"; break; }
                    // V along the span as the slope of M, whichever way the lines were drawn
                    for (int k = 0; k < from.Count; k++) { double turn = 0; for (int i = from[k] + 1; i <= to[k]; i++) turn += (all[i][1] - all[i - 1][1]) * (all[i][2] + all[i - 1][2]); if (turn < 0) for (int i = from[k]; i <= to[k]; i++) all[i][2] = -all[i][2]; }
                    double[] mm = x.M[c.Key] = all.Select(a => a[1]).ToArray(), vv = x.V[c.Key] = all.Select(a => a[2]).ToArray(), m2, v2; if (rib) { if (!JoistDesign.Recover(x.X, mm, vv, from.ToArray(), to.ToArray(), out m2, out v2)) coarse = true; x.M2[c.Key] = m2; x.V2[c.Key] = v2; }
                    x.N[c.Key] = all.Select(a => a[3]).ToArray();
                }
                if (coarse) j.Notes.Add(s.Label + " is one single mesh piece. AxisVM then gives only the mean shear force, which is too small at the supports: divide its ribs into 4 pieces or more and run the analysis again."); if (bad != null) j.Notes.Add(s.Label + " was left out: " + bad + "."); else if (x.X != null) j.Spans.Add(x);
            }
            if (other.Count > 0) j.Notes.Add("Left out, because they are not of timber: " + string.Join(", ", other.Distinct().Take(6)) + "."); return j;
        }

        /// <summary>The combinations the check uses: those of the model, or made by (6.10).</summary>
        internal static List<DesignCombination> Combinations(JoistModel j, List<string> notes)
        {
            return DesignReader.Design(j.Uls, j.Cases, notes);
        }

        internal static List<JoistResult> Check(JoistModel j, JoistOptions o, List<string> notes)
        {
            List<DesignCombination> combos = Combinations(j, notes); string cap; List<SlsCombination> sls = TimberSlsMath.Generate(j.Cases.Values.Select(c => c.Load).Where(c => c.Role != LoadRole.Ignore).ToList(), 500, out cap); if (sls.Count > 0 && sls.Any(c => c.Terms.Any(t => j.Cases[t.CaseId].Load.Role == LoadRole.Variable))) sls.Add(new SlsCombination { Name = "G", Terms = j.Cases.Values.Where(c => c.Load.Role == LoadRole.Permanent).Select(c => TimberSlsMath.PermanentTerm(c.Load.Id, 1)).ToList() }); List<JoistResult> all = new List<JoistResult>();
            foreach (JoistSpan s in j.Spans.Where(s => s.Joist != null))
            {
                int n = s.X.Length, index = j.Spans.IndexOf(s); JoistResult r = new JoistResult { Span = s, Along = new double[n] }; JoistUse u = r.Use = new JoistUse { Joist = s.Joist, ServiceClass = o.ServiceClass > 0 ? o.ServiceClass : s.ServiceClass, Restraint = o.Restraint, GammaM = o.GammaM, EndLength = o.EndLength, InnerLength = o.InnerLength, Stiffeners = o.Stiffeners }; Dictionary<string, JoistWorst> worst = new Dictionary<string, JoistWorst>();
                JoistSpan before = index > 0 && j.Spans[index - 1].Chain == s.Chain ? j.Spans[index - 1] : null, after = index + 1 < j.Spans.Count && j.Spans[index + 1].Chain == s.Chain ? j.Spans[index + 1] : null;
                foreach (DesignCombination c in combos)
                    for (int i = 0; i < n; i++)
                    {
                        JoistForces f = new JoistForces { M = Larger(c, s.M, s.M2, i), V = Larger(c, s.V, s.V2, i), N = c.Sum(k => s.N[k][i]) };
                        if (i == 0 && !s.FreeStart) { double was = before == null ? 0 : c.Sum(k => (before.V2 ?? before.V)[k][before.X.Length - 1]); if (before == null) f.End = Math.Abs(f.V); else f.Inner = Math.Abs(c.Sum(k => (s.V2 ?? s.V)[k][i]) - was); }
                        if (i == n - 1 && !s.FreeEnd) { double next = after == null ? 0 : c.Sum(k => (after.V2 ?? after.V)[k][0]); if (after == null) f.End = Math.Abs(f.V); else f.Inner = Math.Abs(c.Sum(k => (s.V2 ?? s.V)[k][i]) - next); }
                        foreach (CheckRow w in JoistDesign.Check(o.Method, u, f, c.Duration))
                        {
                            JoistWorst was; if (w.Done) r.Along[i] = Math.Max(r.Along[i], w.Eta); if (!worst.TryGetValue(w.Name, out was)) { worst[w.Name] = was = new JoistWorst(); r.Rows.Add(was); } else if (w.Done ? was.Row.Done && was.Row.Eta >= w.Eta : was.Row.Done || was.Row.Ed >= w.Ed) continue;
                            was.Row = w; was.Combination = c.Name; was.Duration = c.Duration; was.X = s.X[i]; was.Forces = f;
                        }
                    }
                Deflect(j, s, before, after, sls, o, u, r); all.Add(r);
            }
            return all;
        }

        /// <summary>
        /// Deflection against the line between the supports, from the moments of the model and the mean stiffnesses of the joist. The displacements of AxisVM are not used:
        /// they hold (1 + k_def) of one number, but bending (flange) and shear (web) of an I-joist creep differently.
        /// </summary>
        private static void Deflect(JoistModel j, JoistSpan s, JoistSpan before, JoistSpan after, List<SlsCombination> combos, JoistOptions o, JoistUse u, JoistResult r)
        {
            JoistSectionValues v = JoistSectionValues.Of(s.Joist); double EI = v["EIy"], GA = v["GAz"], kb = JoistDesign.Kdef(false, u.ServiceClass), ks = JoistDesign.Kdef(true, u.ServiceClass), length = s.Length * (s.FreeStart || s.FreeEnd ? 2 : 1); Dictionary<int, double[][]> w = new Dictionary<int, double[][]>();
            foreach (int c in s.M.Keys)
            {
                double[] b, q, a0, a1, slope = { 0, 0 };
                if (s.FreeEnd || s.FreeStart)
                {
                    JoistSpan next = s.FreeEnd ? before : after; if (next != null) { JoistSectionValues nv = next.Joist == null ? null : JoistSectionValues.Of(next.Joist); JoistMatch raw = nv != null ? null : j.Matches.FirstOrDefault(z => z.Section == next.Section && z.EI > 0);   // a neighbour that is not checked: its stiffness in the model
                        JoistDesign.Deflection(next.X, next.M[c], nv != null ? nv["EIy"] : raw != null ? raw.EI : EI, nv != null ? nv["GAz"] : GA, false, null, out b, out q, out a0, out a1); slope = s.FreeEnd ? a1 : new[] { -a0[0], -a0[1] }; }
                    double[] x = s.FreeEnd ? s.X : s.X.Reverse().Select(t => s.Length - t).ToArray(), M = s.FreeEnd ? s.M[c] : s.M[c].Reverse().ToArray(); JoistDesign.Deflection(x, M, EI, GA, true, slope, out b, out q, out a0, out a1); if (!s.FreeEnd) { b = b.Reverse().ToArray(); q = q.Reverse().ToArray(); }
                }
                else JoistDesign.Deflection(s.X, s.M[c], EI, GA, false, null, out b, out q, out a0, out a1);
                w[c] = new[] { b, q };
            }
            JoistWorst first = null, last = null;
            foreach (SlsCombination c in combos)
            {
                List<SlsTerm> t = c.Terms.Where(x => w.ContainsKey(x.CaseId)).ToList();
                for (int i = 0; i < s.X.Length; i++)
                {
                    double now = t.Sum(x => x.Inst * (w[x.CaseId][0][i] + w[x.CaseId][1][i])), later = now + t.Sum(x => x.Creep * (kb * w[x.CaseId][0][i] + ks * w[x.CaseId][1][i])); int at = i; Func<Func<SlsTerm, double>, int, double> sum = (part, which) => t.Sum(x => part(x) * w[x.CaseId][which][at]);
                    if (first == null || Math.Abs(now) > first.Row.Ed) first = Row("Deflection at once", "l / " + o.Instant.ToString("0"), now, length * 1000 / o.Instant, c.Name, s.X[i], Sag(sum, null, kb, ks, now, length, o.Instant)); if (last == null || Math.Abs(later) > last.Row.Ed) { last = Row("Final deflection", "l / " + o.Final.ToString("0"), later, length * 1000 / o.Final, c.Name, s.X[i], Sag(sum, x => x.Creep, kb, ks, later, length, o.Final)); r.Sag = Enumerable.Range(0, s.X.Length).Select(k => t.Sum(x => (x.Inst + x.Creep * kb) * w[x.CaseId][0][k] + (x.Inst + x.Creep * ks) * w[x.CaseId][1][k])).ToArray(); }
                }
            }
            if (first != null) { r.Rows.Add(first); r.Rows.Add(last); }
        }
        /// <summary>The way to a deflection: bending and shear from the moments and shear forces of the model, each with its creep.</summary>
        private static Action<WorkStep> Sag(Func<Func<SlsTerm, double>, int, double> sum, Func<SlsTerm, double> creep, double kb, double ks, double w, double length, double limit)
        {
            return s =>
            {
                double b = sum(x => x.Inst, 0), v = sum(x => x.Inst, 1); if (creep == null) s("w_inst = abs(w_M + w_V)", "mm", "bending, shear", Math.Abs(w), "w_M", b, "w_V", v);
                else s("w_fin = abs(w_M + w_V + k_def.f*w_M.qp + k_def.w*w_V.qp)", "mm", "k_def of flange and web", Math.Abs(w), "w_M", b, "w_V", v, "k_def.f", kb, "w_M.qp", sum(creep, 0), "k_def.w", ks, "w_V.qp", sum(creep, 1)); s("w_lim = l_rep/n", "mm", "", length * 1000 / limit, "l_rep", length * 1000, "n", limit);
            };
        }
        private static double Larger(DesignCombination c, Dictionary<int, double[]> raw, Dictionary<int, double[]> better, int i) { double a = c.Sum(k => raw[k][i]); if (better == null) return a; double b = c.Sum(k => better[k][i]); return Math.Abs(a) > Math.Abs(b) ? a : b; }
        private static JoistWorst Row(string name, string limit, double ed, double rd, string combo, double x, Action<WorkStep> work) { return new JoistWorst { Row = new CheckRow { Work = work, Name = name, Clause = limit, Unit = "mm", Ed = Math.Abs(ed), Rd = rd, Eta = Math.Abs(ed) / rd }, Combination = combo, X = x }; }
    }
}
