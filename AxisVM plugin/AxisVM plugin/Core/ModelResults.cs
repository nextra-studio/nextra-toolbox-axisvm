using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AxisVM;
using Nextra.Results;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// Reads every sort of static result, linear and nonlinear, of the open model. Lengths in m, forces in kN.
    /// Nothing here changes the model or shows a window.
    /// </summary>
    public sealed class ModelResults
    {
        private readonly IAxisVMModel model;
        private readonly Dictionary<string, ResultElement> elements = new Dictionary<string, ResultElement>();
        private Dictionary<int, int> domainOfSurface;

        private static readonly Dictionary<string, Action<ModelResults, ResultCase, ResultTable>> Readers = new Dictionary<string, Action<ModelResults, ResultCase, ResultTable>>
        {
            { "displacements", (m, c, t) => m.NodeDisplacements(c, t) },
            { "line_displacements", (m, c, t) => m.LineDisplacements(c, t) },
            { "line_forces", (m, c, t) => m.LineForces(c, t) },
            { "line_stresses", (m, c, t) => m.LineStresses(c, t) },
            { "nodal_reactions", (m, c, t) => m.NodalReactions(c, t) },
            { "line_reactions", (m, c, t) => m.LineReactions(c, t) },
            { "surface_reactions", (m, c, t) => m.SurfaceReactions(c, t) },
            { "edge_hinges", (m, c, t) => m.EdgeHinges(c, t) },
            { "springs", (m, c, t) => m.Springs(c, t) },
            { "gaps", (m, c, t) => m.Gaps(c, t) },
            { "links", (m, c, t) => m.Links(c, t) },
            { "surface_forces", (m, c, t) => m.SurfaceForces(c, t) },
            { "surface_stresses", (m, c, t) => m.SurfaceStresses(c, t, false) },
            { "surface_strains", (m, c, t) => m.SurfaceStresses(c, t, true) },
        };

        public ModelResults(IAxisVMModel model) { this.model = model; }

        // ==================================================================
        // Load cases and combinations
        // ==================================================================

        /// <summary>The load cases and combinations that have results of the given analysis.</summary>
        public List<ResultCase> Cases(bool nonlinear)
        {
            List<ResultCase> list = new List<ResultCase>();
            EAnalysisType analysis = nonlinear ? EAnalysisType.atNonLinearStatic : EAnalysisType.atLinearStatic;
            if (Try(() => model.Results.get_ResultCaseCount(analysis)) <= 0) return list; var results = model.Results; var ofCase = model.LoadCases; var ofCombo = model.LoadCombinations;

            int cases = Try(() => model.LoadCases.Count), combos = Try(() => model.LoadCombinations.Count);
            for (int i = 1; i <= cases + combos; i++)
            {
                bool combo = i > cases;
                ResultCase c = new ResultCase { Id = combo ? i - cases : i, Combination = combo, Nonlinear = nonlinear };
                if (nonlinear)
                {
                    if (!ResultLevels.Last(model, c.Id, combo, analysis, out c.Level, out c.LoadFactor, out c.Converged)) continue;
                    c.Levels = c.Level;
                }
                else if (!combo && Try(() => results.get_ResultCaseOfLoadCase(analysis, c.Id)) <= 0) continue;
                try
                {
                    c.Name = ((combo ? ofCombo.get_Name(c.Id) : ofCase.get_Name(c.Id)) ?? "").Trim();
                    if (combo) c.Group = LinkLibrary.CombinationGroup(ofCombo.get_CombinationType(c.Id));
                }
                catch { }
                if (c.Name.Length == 0) c.Name = (combo ? "Combination " : "Load case ") + c.Id;
                list.Add(c);
            }
            return list;
        }

        /// <summary>The rows of some lines for several cases, without the rest of the model.</summary>
        internal List<ResultTable> OfLines(ResultKind kind, IEnumerable<ResultCase> of, IEnumerable<int> lines)
        {
            LinkState.BeginCache(model); Only = new HashSet<int>(lines);
            try { return of.Select(c => Read(kind, c)).ToList(); } finally { Only = null; LinkState.EndCache(); }
        }

        public ResultTable Read(ResultKind kind, ResultCase c)
        {
            ResultTable t = new ResultTable { Kind = kind, Case = c };
            if (c.Warning.Length > 0) t.Notes.Add(c.Warning);
            try { Readers[kind.Key](this, c, t); }
            catch (Exception ex) { t.Rows.Clear(); t.Notes.Add(kind.Name + ", " + c.Title + ": AxisVM could not give them (" + ex.Message + ")."); }
            if (!c.Nonlinear && t.Rows.Count > 0 && (kind.Key == "displacements" || kind.Key == "line_displacements") && Creep().Length > 0) t.Notes.Add(Creep());
            return t;
        }

        private string creep;
        /// <summary>AxisVM calculates timber with E/(1 + kdef): its linear displacements hold the creep already, 1.6 to 3 times the instantaneous ones.</summary>
        private string Creep()
        {
            if (creep != null) return creep; creep = "";
            int lines = Try(() => model.Lines.Count);
            for (int l = 1; l <= lines; l++)
            {
                RLineAttr a; if (!LinkState.TryLineAttr(model, l, out a) || a.LineType == ELineType.ltSimpleLine || a.LineType == ELineType.ltEdge || a.LineType == ELineType.ltHole || !IsTimber(a.MaterialIndex)) continue;
                double k = Kdef(l); if (k <= 0) continue;
                string one = (1 + k).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                return creep = "Timber: these displacements include creep. AxisVM divides the stiffness of timber by 1 + kdef (line " + l + ": " + one + "), for every load. A timber beam that stands alone moves " + one + " times less at first. For the limits of Eurocode 5 use the tool Timber SLS.";
            }
            return creep;
        }

        // ==================================================================
        // The sorts of results
        // ==================================================================

        private static EAnalysisType Analysis(ResultCase c) { return c.Nonlinear ? EAnalysisType.atNonLinearStatic : EAnalysisType.atLinearStatic; }

        internal void NodeDisplacements(ResultCase c, ResultTable t)
        {
            IAxisVMDisplacements d = model.Results.Displacements;
            InGlobal(d, () =>
            {
                Array all = null;
                if (!c.Nonlinear)
                {
                    int rc = c.Combination
                        ? d.GetAllNodalDisplacementsByLoadCombinationId(c.Id, c.Level, Analysis(c), ELongBoolean.lbFalse, out all)
                        : d.GetAllNodalDisplacementsByLoadCaseId(c.Id, c.Level, Analysis(c), ELongBoolean.lbFalse, out all);
                    if (rc <= 0) all = null;
                    if (all == null) return;
                }
                // the linear list goes on after the nodes with the middles of the mesh edges and elements
                int n = c.Nonlinear ? model.Nodes.Count : Math.Min(model.Nodes.Count, all.Length);
                for (int i = 1; i <= n; i++)
                {
                    RDisplacementValues v = new RDisplacementValues();
                    if (!c.Nonlinear) v = (RDisplacementValues)all.GetValue(all.GetLowerBound(0) + i - 1);
                    else
                    {
                        // AxisVM 27 ignores the load level in the bulk call, so nonlinear ones are read node by node.
                        string from;
                        int rc = c.Combination
                            ? d.GetNodalDisplacementByLoadCombinationId(i, c.Id, c.Level, Analysis(c), ELongBoolean.lbFalse, ref v, out from)
                            : d.GetNodalDisplacementByLoadCaseId(i, c.Id, c.Level, Analysis(c), ELongBoolean.lbFalse, ref v, out from);
                        if (rc <= 0) continue;
                    }
                    ResultElement e = Node(i);
                    Add(t, e, "", e.Points.FirstOrDefault(), Disp(v));
                }
            });
        }

        internal void LineDisplacements(ResultCase c, ResultTable t)
        {
            IAxisVMDisplacements d = model.Results.Displacements;
            InGlobal(d, () =>
            {
                Array counts, values, pos;
                int rc = c.Combination
                    ? d.GetAllLineDisplacementsByLoadCombinationId(c.Id, c.Level, Analysis(c), ELongBoolean.lbFalse, out counts, out values, out pos)
                    : d.GetAllLineDisplacementsByLoadCaseId(c.Id, c.Level, Analysis(c), ELongBoolean.lbFalse, out counts, out values, out pos);
                if (rc > 0) Sections(counts, values, pos, i => i, t, o => Disp((RDisplacementValues)o));
            });
        }

        /// <summary>AxisVM gives displacements in the system the user looks at; it is put back afterwards.</summary>
        private static void InGlobal(IAxisVMDisplacements d, Action read)
        {
            EDisplacementSystem before = d.DisplacementSystem;
            try { d.DisplacementSystem = EDisplacementSystem.dsGlobal; read(); }
            finally { try { d.DisplacementSystem = before; } catch { } }
        }

        internal void LineForces(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array counts, values, pos;
            int rc = c.Combination ? f.GetAllLineForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out counts, out values, out pos)
                                   : f.GetAllLineForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out counts, out values, out pos);
            if (rc > 0) Sections(counts, values, pos, i => i, t, o =>
            {
                RLineForceValues v = (RLineForceValues)o;
                return new[] { v.lfvNx, v.lfvVy, v.lfvVz, v.lfvTx, v.lfvMy, v.lfvMz };
            });
        }

        internal void LineStresses(ResultCase c, ResultTable t)
        {
            IAxisVMStresses s = model.Results.Stresses;
            Array counts, values, pos;
            int rc = c.Combination ? s.GetAllLineStressesByLoadCombinationId(c.Id, c.Level, Analysis(c), out counts, out values, out pos)
                                   : s.GetAllLineStressesByLoadCaseId(c.Id, c.Level, Analysis(c), out counts, out values, out pos);
            if (rc > 0) Sections(counts, values, pos, i => i, t, o => Extremes((RLineStressValues)o));
        }

        /// <summary>Smallest and largest normal stress, largest shear and von Mises over the stress points of one section, N/mm².</summary>
        private static double[] Extremes(RLineStressValues v)
        {
            double[] s = { v.lsvS1, v.lsvS2, v.lsvS3, v.lsvS4, v.lsvS5, v.lsvS6, v.lsvS7, v.lsvS8, v.lsvS9 };
            double[] q = { v.lsvV1, v.lsvV2, v.lsvV3, v.lsvV4, v.lsvV5, v.lsvV6, v.lsvV7, v.lsvV8, v.lsvV9 };
            double min = double.NaN, max = double.NaN, shear = double.NaN, mises = double.NaN;
            int n = v.lsvPointCount >= 1 && v.lsvPointCount <= 9 ? v.lsvPointCount : 9;
            for (int i = 0; i < n; i++)
            {
                if (!Real(s[i]) || !Real(q[i])) continue;
                double a = s[i] / 1000, b = Math.Abs(q[i]) / 1000, m = Math.Sqrt(a * a + 3 * b * b);
                if (!(min <= a)) min = a;
                if (!(max >= a)) max = a;
                if (!(shear >= b)) shear = b;
                if (!(mises >= m)) mises = m;
            }
            return new[] { min, max, shear, mises };
        }

        internal void NodalReactions(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values;
            int rc = c.Combination ? f.GetAllNodalSupportForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values)
                                   : f.GetAllNodalSupportForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values);
            if (rc <= 0) return;
            int i = 0;
            foreach (object o in values)
            {
                i++;
                RNodalSupportForceValues v = (RNodalSupportForceValues)o;
                IAxisVMNodalSupport s = model.NodalSupports.Item[i];
                ResultElement e = Node(s.NodeId);
                if (e.Support.Length == 0) e.Support = s.SupportType == ENodalSupportType.nstNodalGlobal ? "nodal support" : "nodal support, own axes";
                Add(t, e, "support " + i, e.Points.FirstOrDefault(), new[] { v.Rx, v.Ry, v.Rz, v.Rxx, v.Ryy, v.Rzz });
            }
        }

        internal void LineReactions(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array counts, values, pos;
            int rc = c.Combination ? f.GetAllLineSupportForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out counts, out values, out pos)
                                   : f.GetAllLineSupportForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out counts, out values, out pos);
            if (rc <= 0) return;
            Sections(counts, values, pos, i =>
            {
                int line = Math.Abs(model.LineSupports.get_LineId(i));
                ResultElement e = line > 0 ? Line(line) : null;
                if (e != null && e.Support.Length == 0)
                {
                    ELineSupportType type = model.LineSupports.Item[i].SupportType;
                    e.Support = type == ELineSupportType.lstEdgeGlobal ? "line support" : "line support, own axes";
                }
                return line;
            }, t, o =>
            {
                RLineSupportForceValues v = (RLineSupportForceValues)o;
                return new[] { v.Rx, v.Ry, v.Rz, v.Rxx, v.Ryy, v.Rzz };
            });
        }

        internal void SurfaceReactions(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values;
            int rc = c.Combination ? f.GetAllSurfaceSupportForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values)
                                   : f.GetAllSurfaceSupportForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values);
            if (rc <= 0) return;
            int i = 0;
            foreach (object o in values)
            {
                i++;
                RSurfaceSupportForces v = (RSurfaceSupportForces)o;
                int surface = model.SurfaceSupports.Item[i].SurfaceId;
                ResultElement e = Surface(surface, v.ContourPointCount, v.ContourPoint1Id, v.ContourPoint2Id, v.ContourPoint3Id, v.ContourPoint4Id);
                e.Support = "surface support";
                Add(t, e, "centre", Centre(e), new[] { v.ssfvCenterPoint.Rx, v.ssfvCenterPoint.Ry, v.ssfvCenterPoint.Rz });
            }
        }

        internal void EdgeHinges(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values;
            int rc = c.Combination ? f.GetAllEdgeConnectionForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values)
                                   : f.GetAllEdgeConnectionForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values);
            if (rc <= 0) return;
            int i = 0;
            foreach (object o in values)
            {
                i++;
                REdgeConnectionForces v = (REdgeConnectionForces)o;
                REdgeConnectionRec rec = new REdgeConnectionRec();
                if (model.EdgeConnections.GetRec(i, ref rec) <= 0) { t.Notes.Add("Edge hinge " + i + ": its edge could not be read; left out."); continue; }
                int line = Math.Abs(rec.LineId);
                ResultElement e = Line(line);
                REdgeConnectionForceValues[] s = { v.ecfSection1, v.ecfSection2, v.ecfSection3 };
                for (int k = 0; k < 3; k++)
                    Add(t, e, (k == 0 ? "start" : k == 1 ? "middle" : "end") + ", domain " + rec.DomainId, OnLine(line, k / 2.0),
                        new[] { s[k].ecfvNx, s[k].ecfvVy, s[k].ecfvVz, s[k].ecfvTx, s[k].ecfvMy, s[k].ecfvMz });
            }
        }

        internal void Springs(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values, lines;
            int rc = c.Combination ? f.GetAllSpringForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values, out lines)
                                   : f.GetAllSpringForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values, out lines);
            if (rc <= 0) return;
            List<int> ids = LinkState.IntList(lines);
            int i = 0;
            foreach (object o in values)
            {
                RSpringForceValues v = (RSpringForceValues)o;
                int line = ids[i++];
                Add(t, Line(line), "middle", OnLine(line, 0.5), new[] { v.Rx, v.Ry, v.Rz, v.Rxx, v.Ryy, v.Rzz });
            }
        }

        internal void Gaps(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values, lines;
            int rc = c.Combination ? f.GetAllGapForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values, out lines)
                                   : f.GetAllGapForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values, out lines);
            if (rc <= 0) return;
            List<int> ids = LinkState.IntList(lines);
            int i = 0;
            foreach (object o in values) { int line = ids[i++]; Add(t, Line(line), "middle", OnLine(line, 0.5), new[] { Convert.ToDouble(o) }); }
        }

        internal void Links(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values;
            int rc = c.Combination ? f.GetAllLinkElementForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values)
                                   : f.GetAllLinkElementForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values);
            if (rc <= 0) return;
            int i = 0;
            foreach (object o in values)
            {
                i++;
                RLinkElementForces v = (RLinkElementForces)o;
                RLinkElementRec rec = new RLinkElementRec();
                if (model.LinkElements.GetRec(i, ref rec) <= 0) { t.Notes.Add("Link element " + i + ": it could not be read; left out."); continue; }
                bool nodes = v.lefLinkElementType == ELinkElementType.letNN;
                int line = Math.Abs(nodes ? rec.NNLinkElementRec.LineId : rec.LLLinkElementRec.SlaveLine);
                RLinkElementForceValues[] s = { v.lefSection1, v.lefSection2, v.lefSection3 };
                for (int k = 0; k < (nodes ? 1 : 3); k++)
                    Add(t, Line(line), nodes ? "middle" : k == 0 ? "start" : k == 1 ? "middle" : "end", OnLine(line, nodes ? 0.5 : k / 2.0),
                        new[] { s[k].lefvNx, s[k].lefvVy, s[k].lefvVz, s[k].lefvTx, s[k].lefvMy, s[k].lefvMz });
            }
        }

        internal void SurfaceForces(ResultCase c, ResultTable t)
        {
            IAxisVMForces f = model.Results.Forces;
            Array values;
            int rc = c.Combination ? f.GetAllSurfaceForcesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values)
                                   : f.GetAllSurfaceForcesByLoadCaseId(c.Id, c.Level, Analysis(c), out values);
            if (rc <= 0) return;
            int i = 0;
            foreach (object o in values)
            {
                i++;
                RSurfaceForces s = (RSurfaceForces)o;
                RSurfaceForceValues v = s.sfvCenterPoint;
                ResultElement e = Surface(i, s.ContourPointCount, s.ContourPoint1Id, s.ContourPoint2Id, s.ContourPoint3Id, s.ContourPoint4Id);
                Add(t, e, "centre", Centre(e), new[] { v.sfvNx, v.sfvNy, v.sfvNxy, v.sfvMx, v.sfvMy, v.sfvMxy, v.sfvVxz, v.sfvVyz });
            }
        }

        internal void SurfaceStresses(ResultCase c, ResultTable t, bool strains)
        {
            if (strains && c.Nonlinear)
            {
                t.Notes.Add("Strains are calculated from the linear stresses. AxisVM does not hand strains to add-ons, so there are none for a nonlinear analysis.");
                return;
            }
            IAxisVMStresses f = model.Results.Stresses;
            Array values;
            int rc = c.Combination ? f.GetAllSurfaceStressesByLoadCombinationId(c.Id, c.Level, Analysis(c), out values)
                                   : f.GetAllSurfaceStressesByLoadCaseId(c.Id, c.Level, Analysis(c), out values);
            if (rc <= 0) return;
            if (strains) t.Notes.Add("Calculated from the stresses with E and ν of the material (plane stress, elastic). Free temperature and shrinkage strain is not included.");
            SortedSet<string> without = new SortedSet<string>();
            int i = 0;
            foreach (object o in values)
            {
                i++;
                RSurfaceStresses s = (RSurfaceStresses)o;
                ResultElement e = Surface(i, s.ContourPointCount, s.ContourPoint1Id, s.ContourPoint2Id, s.ContourPoint3Id, s.ContourPoint4Id);
                double young = 0, nu = 0;
                if (strains && !Isotropic(e, out young, out nu)) { without.Add(e.Material.Length > 0 ? e.Material : "no material"); continue; }
                RSurfaceStressValues[] faces = { s.ssvtmbCenterPoint.ssvTop, s.ssvtmbCenterPoint.ssvMiddle, s.ssvtmbCenterPoint.ssvBottom };
                double[] at = Centre(e);
                for (int k = 0; k < 3; k++)
                {
                    RSurfaceStressValues v = faces[k];
                    double[] row = strains
                        ? Strain(v.ssvSxx, v.ssvSyy, v.ssvSxy, young, nu)
                        : new[] { v.ssvSxx, v.ssvSyy, v.ssvSxy, v.ssvSxz, v.ssvSyz, v.ssvSVM, v.ssvS1, v.ssvS2 }.Select(x => Real(x) ? x / 1000 : double.NaN).ToArray();
                    Add(t, e, k == 0 ? "top" : k == 1 ? "middle" : "bottom", at, row);
                }
            }
            if (without.Count > 0) t.Notes.Add("No strains for " + string.Join(", ", without) + ": they are only calculated for materials with the same stiffness in every direction.");
        }

        /// <summary>Elastic plane-stress strain in ‰: εxx, εyy, γxy and the principal strains. Stresses and E in the same unit.</summary>
        public static double[] Strain(double sx, double sy, double sxy, double young, double nu)
        {
            if (!Real(sx) || !Real(sy) || !Real(sxy) || !(young > 0)) return new[] { double.NaN, double.NaN, double.NaN, double.NaN, double.NaN };
            double ex = (sx - nu * sy) / young * 1000, ey = (sy - nu * sx) / young * 1000, g = 2 * (1 + nu) * sxy / young * 1000;
            double mean = (ex + ey) / 2, radius = Math.Sqrt((ex - ey) * (ex - ey) / 4 + g * g / 4);
            return new[] { ex, ey, g, mean + radius, mean - radius };
        }

        private readonly Dictionary<int, double[]> stiffness = new Dictionary<int, double[]>();

        private bool Isotropic(ResultElement surface, out double young, out double nu)
        {
            double[] hit;
            if (!stiffness.TryGetValue(surface.Domain, out hit))
            {
                hit = null;
                try
                {
                    RSurfaceAttr a;
                    if (surface.Domain > 0 && LinkState.TrySurfaceAttr(model, surface.Domain, out a) && a.MaterialId > 0)
                    {
                        IAxisVMMaterial m = model.Materials.Item[a.MaterialId];
                        if (m.MaterialType != EMaterialType.mtTimber && m.ex > 0 && Math.Abs(m.ex - m.ey) <= 1e-6 * m.ex) hit = new[] { m.ex, m.Nux };
                    }
                }
                catch { }
                stiffness[surface.Domain] = hit;
            }
            young = hit == null ? 0 : hit[0]; nu = hit == null ? 0 : hit[1];
            return hit != null;
        }

        // ==================================================================
        // Helpers
        // ==================================================================

        private static double[] Disp(RDisplacementValues v)
        {
            return new[] { v.ex * 1000, v.ey * 1000, v.ez * 1000, v.Fx * 1000, v.Fy * 1000, v.Fz * 1000, v.eR * 1000 };
        }

        /// <summary>
        /// Splits AxisVM's "one long list with the number of sections per item" into rows. <paramref name="lineOf"/> gives
        /// the line of the i-th item.
        /// </summary>
        /// <summary>Only these lines get rows; null: all.</summary>
        internal HashSet<int> Only;
        private void Sections(Array counts, Array values, Array pos, Func<int, int> lineOf, ResultTable t, Func<object, double[]> read)
        {
            if (counts == null || values == null || pos == null) return;
            int k = values.GetLowerBound(0), shift = pos.GetLowerBound(0) - k, item = 0;
            foreach (object count in counts)
            {
                item++;
                int n = Convert.ToInt32(count);
                if (n <= 0) continue;
                int line = lineOf(item); if (Only != null && !Only.Contains(line)) { k += n; continue; }
                ResultElement e = Line(line);
                double length = Length(line);
                for (int j = 0; j < n; j++, k++)
                {
                    double x = Convert.ToDouble(pos.GetValue(k + shift));
                    Add(t, e, "x = " + x.ToString("0.000", CultureInfo.InvariantCulture) + " m", OnLine(line, length > 0 ? x / length : 0), read(values.GetValue(k)));
                }
            }
        }

        /// <summary>A number that can be used. AxisVM writes 1e31 where it has none; 1e-43 can be a real zero (the shear at midspan).</summary>
        internal static bool Real(double v) { return !double.IsNaN(v) && Math.Abs(v) < 1e9; }

        /// <summary>Records without any value hold only numbers like 1e31 and 1e-43; one sane number makes the record a real one.</summary>
        internal static bool Sane(double v) { return !double.IsNaN(v) && Math.Abs(v) < 1e9 && (v == 0 || Math.Abs(v) > 1e-30); }

        private static void Add(ResultTable t, ResultElement e, string at, double[] point, double[] values)
        {
            bool any = false;
            for (int i = 0; i < values.Length; i++)
            {
                any |= Sane(values[i]);
                if (!Real(values[i])) values[i] = double.NaN;
                else if (Math.Abs(values[i]) < 1e-9) values[i] = 0;
            }
            if (any) t.Rows.Add(new ResultRow { Element = e, At = at, Point = point, Values = values });
        }

        /// <summary>The Rhino ids of an element. Which elements have any is asked once per kind: a mesh has thousands of nodes without.</summary>
        private readonly Dictionary<string, HashSet<int>> marked = new Dictionary<string, HashSet<int>>();
        private List<string> Linked(Func<AxisVMAttachments> all, int id, [System.Runtime.CompilerServices.CallerMemberName] string kind = "")
        {
            HashSet<int> with;
            if (!marked.TryGetValue(kind, out with))
            {
                try { Array ids; all().GetIndexesByName(LinkState.Guid, out ids); with = ids == null ? new HashSet<int>() : new HashSet<int>(LinkState.IntList(ids)); } catch { with = null; }
                marked[kind] = with;
            }
            return with == null || with.Contains(id) ? LinkState.Guids(Get(all), id) : new List<string>();
        }

        private ResultElement Node(int id)
        {
            return Element("node", id, e =>
            {
                double[] p = LinkState.NodeXyz(model, id);
                if (p != null) e.Points.Add(p);
                e.Type = "Node";
                e.Rhino = Linked(() => model.Nodes.Attachments, id);
            });
        }

        private ResultElement Line(int id)
        {
            return Element("line", id, e =>
            {
                RLineAttr a = new RLineAttr();
                if (LinkState.TryLineAttr(model, id, out a))
                {
                    e.Type = LinkState.LineTypeName(a.LineType);
                    e.Material = LinkState.MaterialName(model, a.MaterialIndex);
                    e.Section = LinkState.SectionName(model, a.StartCrossSectionIndex);
                    string end = LinkState.SectionName(model, a.EndCrossSectionIndex);
                    if (end.Length > 0 && end != e.Section) e.Section += " to " + end;
                }
                if (e.Type.Length == 0) e.Type = "Line";
                int n = LinkState.IsArc(model, id) ? 12 : 1;
                for (int i = 0; i <= n; i++) { double[] p = OnLine(id, i / (double)n); if (p != null) e.Points.Add(p); }
                if (e.Type != "Line") { e.LocalZ = LocalZ(id, e.Points); if (IsTimber(a.MaterialIndex)) e.Kdef = Kdef(id); }
                e.Rhino = Linked(() => model.Lines.Attachments, id);
            });
        }

        private readonly Dictionary<int, bool> timber = new Dictionary<int, bool>();
        /// <summary>AxisVM gives a kdef for members of every material; it only uses it for timber.</summary>
        private bool IsTimber(int material)
        {
            bool yes; if (material <= 0) return false;
            if (!timber.TryGetValue(material, out yes)) { try { yes = model.Materials.Item[material].MaterialType == EMaterialType.mtTimber; } catch { } timber[material] = yes; }
            return yes;
        }
        private double Kdef(int line)
        {
            RLineAttr a; if (LinkState.Cached && LinkState.TryLineAttr(model, line, out a)) return a.kdef > 0 && a.kdef <= 100 ? Math.Round(a.kdef, 6) : 0;
            try { double k = model.Lines.Item[line].Timber_kdef; return k > 0 && k <= 100 ? k : 0; } catch { return 0; }
        }

        /// <summary>
        /// Local z of a member in global axes, from its member's matrix. Whether the axes are the rows or the columns is
        /// decided by which x runs along the line (see ConnectionLoadExtractorFunction.ResolveFrames). Null when unknown.
        /// </summary>
        private readonly Dictionary<string, double[]> zOf = new Dictionary<string, double[]>();
        private double[] LocalZ(int line, List<double[]> points)
        {
            if (!ReadDirections(line) || !ByDirection(references[line]) || points.Count != 2) return AskLocalZ(line, points);
            // one question for each reference and direction
            double[] a = points[0], b = points[1], d = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }; double l = Math.Sqrt(d.Sum(v => v * v)); double[] z;
            if (l < 1e-9) return AskLocalZ(line, points);
            string key = references[line] + ": " + string.Join(" ", d.Select(v => (Math.Round(v / l, 5) + 0.0).ToString("0.00000", CultureInfo.InvariantCulture)));
            if (!zOf.TryGetValue(key, out z)) { z = AskLocalZ(line, points); if (z != null) zOf[key] = z; }
            return z;
        }
        private readonly Dictionary<int, bool> byDirection = new Dictionary<int, bool>();
        /// <summary>True when the axes of a member with this reference follow from its direction alone: no reference, a vector or an angle. With a point or an axis they also depend on where the member is.</summary>
        private bool ByDirection(int reference)
        {
            bool yes; if (reference == 0) return true; if (byDirection.TryGetValue(reference, out yes)) return yes;
            try { RReference r = new RReference(); yes = model.References.GetItem(reference, ref r) > 0 && (r.ReferenceType == EReferenceType.rtVector || r.ReferenceType == EReferenceType.rtBeta); } catch { }
            return byDirection[reference] = yes;
        }
        private double[] AskLocalZ(int line, List<double[]> points)
        {
            try
            {
                int member = memberOf != null && line < memberOf.Length ? memberOf[line] : model.Lines.Item[line].MemberID;
                RMatrix3x3 m = new RMatrix3x3();
                if (member <= 0 || points.Count < 2 || model.Members.Item[member].GetTrMatrix(ref m) < 0) return null;
                double[] a = points[0], b = points[points.Count - 1], d = { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
                double rows = Math.Abs(m.e11 * d[0] + m.e12 * d[1] + m.e13 * d[2]), columns = Math.Abs(m.e11 * d[0] + m.e21 * d[1] + m.e31 * d[2]);
                double[] z = rows >= columns - 1e-9 ? new[] { m.e31, m.e32, m.e33 } : new[] { m.e13, m.e23, m.e33 };
                return z.Sum(v => v * v) > 0.5 ? z : null;
            }
            catch { return null; }
        }

        private ResultElement Surface(int id, int corners, params int[] nodes)
        {
            return Element("surface", id, e =>
            {
                foreach (int n in nodes.Take(Math.Max(3, Math.Min(4, corners)))) { double[] p = LinkState.NodeXyz(model, n); if (p != null) e.Points.Add(p); }
                if (domainOfSurface == null) ReadDomains();
                domainOfSurface.TryGetValue(id, out e.Domain);
                if (e.Domain <= 0) { e.Type = "Surface"; return; }
                ResultElement d = Element("domain", e.Domain, x => ReadDomain(x));
                e.Type = d.Type; e.Material = d.Material; e.Thickness = d.Thickness; e.Rhino = d.Rhino;
            });
        }

        private void ReadDomain(ResultElement e)
        {
            RSurfaceAttr a;
            if (LinkState.TrySurfaceAttr(model, e.Id, out a))
            {
                e.Type = LinkState.SurfaceTypeName(a.SurfaceType);
                e.Material = LinkState.MaterialName(model, a.MaterialId);
                e.Thickness = a.Thickness;
            }
            e.Rhino = Linked(() => model.Domains.Attachments, e.Id);
        }

        private void ReadDomains()
        {
            domainOfSurface = new Dictionary<int, int>();
            var all = model.Domains; int n = Try(() => all.Count);
            for (int d = 1; d <= n; d++)
                try { foreach (int s in LinkState.IntList(all.Item[d].MeshSurfaceIds)) domainOfSurface[s] = d; } catch { }
        }

        private ResultElement Element(string what, int id, Action<ResultElement> fill)
        {
            ResultElement e;
            string key = what + id;
            if (elements.TryGetValue(key, out e)) return e;
            e = new ResultElement { What = what, Id = id };
            fill(e);
            elements[key] = e;
            return e;
        }

        private readonly Dictionary<int, double> lengths = new Dictionary<int, double>();

        private double Length(int line)
        {
            double l;
            if (lengths.TryGetValue(line, out l)) return l;
            if (LinkState.Cached && !LinkState.IsArc(model, line))   // straight: from its nodes, without a call per line
            {
                int[] n = LinkState.LineNodes(model, line); double[] a = n == null ? null : LinkState.NodeXyz(model, Math.Abs(n[0])), b = n == null ? null : LinkState.NodeXyz(model, Math.Abs(n[1]));
                if (a != null && b != null) return lengths[line] = Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
            }
            return lengths[line] = Get(() => (object)model.Lines.Item[line].Length) as double? ?? 0;
        }

        private readonly Dictionary<int, int[]> localEnds = new Dictionary<int, int[]>();
        private bool[] turned; private int[] references, memberOf;
        /// <summary>Reads which way local x runs on all lines, once. AxisVM says it as "from the lower node number to the higher" or the other way.</summary>
        private bool ReadDirections(int line)
        {
            if (turned == null)
            {
                turned = new bool[0]; references = new int[0];
                try
                {
                    int n = model.Lines.Count; int[] ids = Enumerable.Range(1, n).ToArray(); Array got, of;
                    if (n > 0 && model.Lines.BulkGetAttr_V161(ids, out got) > 0 && got != null && got.Length == n)
                    {
                        bool[] t = new bool[n + 1]; int[] r = new int[n + 1]; int i = 1;
                        foreach (object o in got) { RLineAttr_V161 a = (RLineAttr_V161)o; t[i] = a.LocalXOrientation == EMemberLocXOrientation.mlxo_ji; r[i++] = a.Reference; }
                        references = r; turned = t;
                        if (model.Lines.BulkGetMemberIds(ids, out of) > 0 && of != null && of.Length == n) { int[] m = new int[n + 1]; Array.Copy(of, of.GetLowerBound(0), m, 1, n); memberOf = m; }
                    }
                }
                catch { turned = new bool[0]; references = new int[0]; memberOf = null; }
            }
            return line > 0 && line < turned.Length;
        }

        /// <summary>
        /// The end nodes in the direction of local x, which is how AxisVM counts the positions of results. The bulk cache of
        /// LinkState gives them in the order the line was drawn, so a member with local x turned round would be mirrored.
        /// </summary>
        private int[] LocalEnds(int line)
        {
            int[] e;
            if (localEnds.TryGetValue(line, out e)) return e;
            RLineAttr type; int[] drawn;
            if (LinkState.Cached && LinkState.TryLineAttr(model, line, out type) && ReadDirections(line) && (drawn = LinkState.LineNodes(model, line)) != null
                && (type.LineType == ELineType.ltBeam || type.LineType == ELineType.ltRib || type.LineType == ELineType.ltTruss || Math.Abs(drawn[0]) < Math.Abs(drawn[1])))   // a mesh or edge line runs as it was drawn
            {
                int i = Math.Min(Math.Abs(drawn[0]), Math.Abs(drawn[1])), j = Math.Max(Math.Abs(drawn[0]), Math.Abs(drawn[1]));
                bool plain = type.LineType != ELineType.ltBeam && type.LineType != ELineType.ltRib && type.LineType != ELineType.ltTruss;
                return localEnds[line] = turned[line] && !plain ? new[] { j, i } : new[] { i, j };
            }
            try { IAxisVMLine l = model.Lines.Item[line]; e = new[] { l.StartNode, l.EndNode }; }
            catch { e = LinkState.LineNodes(model, line); }
            return localEnds[line] = e;
        }

        private double[] OnLine(int line, double share)
        {
            if (LinkState.IsArc(model, line)) return LinkState.ArcPoint(model, line, share);
            int[] ends = LocalEnds(line);
            double[] a = ends == null ? null : LinkState.NodeXyz(model, Math.Abs(ends[0])), b = ends == null ? null : LinkState.NodeXyz(model, Math.Abs(ends[1]));
            if (a == null || b == null) return null;
            return new[] { a[0] + (b[0] - a[0]) * share, a[1] + (b[1] - a[1]) * share, a[2] + (b[2] - a[2]) * share };
        }

        /// <summary>Every member and every domain, with its geometry and attributes: the model the values are shown on.</summary>
        public List<ResultElement> Geometry()
        {
            List<ResultElement> all = new List<ResultElement>();
            int lines = Try(() => model.Lines.Count), domains = Try(() => model.Domains.Count);
            for (int i = 1; i <= lines; i++)
            {
                RLineAttr a;   // plain lines are mesh and slab edges
                if (!LinkState.TryLineAttr(model, i, out a) || a.LineType == ELineType.ltSimpleLine || a.LineType == ELineType.ltEdge || a.LineType == ELineType.ltHole) continue;
                ResultElement e = Line(i); if (e.Points.Count > 1) all.Add(e);
            }
            for (int i = 1; i <= domains; i++)
            {
                ResultElement d = Element("domain", i, x => ReadDomain(x));
                if (d.Points.Count == 0) d.Points.AddRange(Outline(LinkState.ContourLines(model, i)));
                if (d.Points.Count > 2) all.Add(d);
            }
            return all;
        }

        /// <summary>The corners of a contour, line after line; arcs as twelve pieces.</summary>
        private List<double[]> Outline(List<int> contour)
        {
            List<double[]> ring = new List<double[]>();
            List<int[]> ends = contour.Select(l => LocalEnds(l)).ToList();
            if (ends.Count < 2 || ends.Any(e => e == null)) return ring;
            int at = ends[0][0] == ends[1][0] || ends[0][0] == ends[1][1] ? ends[0][1] : ends[0][0];
            for (int i = 0; i < contour.Count; i++)
            {
                bool forward = ends[i][0] == at;
                List<double[]> pts = Line(contour[i]).Points;
                for (int k = 0; k + 1 < pts.Count; k++) ring.Add(pts[forward ? k : pts.Count - 1 - k]);
                at = forward ? ends[i][1] : ends[i][0];
            }
            // the mesh splits a straight edge into many lines; keep the corners only
            for (int i = ring.Count - 1; i >= 0 && ring.Count > 3; i--)
                if (Straight(ring[(i + ring.Count - 1) % ring.Count], ring[i], ring[(i + 1) % ring.Count])) ring.RemoveAt(i);
            return ring;
        }

        /// <summary>True when b lies on the straight line from a to c (1 mm per m or less beside it).</summary>
        private static bool Straight(double[] a, double[] b, double[] c)
        {
            double[] u = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, v = { c[0] - b[0], c[1] - b[1], c[2] - b[2] };
            double lu = Math.Sqrt(u.Sum(x => x * x)), lv = Math.Sqrt(v.Sum(x => x * x));
            if (lu < 1e-9 || lv < 1e-9) return true;
            double x1 = u[1] * v[2] - u[2] * v[1], y1 = u[2] * v[0] - u[0] * v[2], z1 = u[0] * v[1] - u[1] * v[0];
            return Math.Sqrt(x1 * x1 + y1 * y1 + z1 * z1) < 1e-3 * lu * lv && u[0] * v[0] + u[1] * v[1] + u[2] * v[2] > 0;
        }

        private static double[] Centre(ResultElement e)
        {
            if (e.Points.Count == 0) return null;
            return new[] { e.Points.Average(p => p[0]), e.Points.Average(p => p[1]), e.Points.Average(p => p[2]) };
        }

        private static int Try(Func<int> read) { try { return read(); } catch { return 0; } }
        private static T Get<T>(Func<T> read) where T : class { try { return read(); } catch { return null; } }
    }
}
