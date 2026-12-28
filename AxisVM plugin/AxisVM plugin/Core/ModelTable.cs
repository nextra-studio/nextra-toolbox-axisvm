using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;

namespace AxisVM_plugin.Core
{
    internal sealed class MaterialRow { public string Name = ""; public double Rho, E, Ex, Ey; public bool Timber; public ETimberType Kind = ETimberType.ttOther; }
    internal sealed class SectionRow { public string Name = ""; public double Iy, Iz, A, Width, Depth; }

    /// <summary>A domain: whether it lies level, its thickness and material.</summary>
    internal sealed class SlabRow { public bool Level; public double T; public MaterialRow Material = new MaterialRow(); }
    /// <summary>What one load case puts on the domains and ribs as distributed load. Left: kinds of load that are on a domain but cannot be given per m².</summary>
    internal sealed class SlabLoads { public Dictionary<int, double> Down = new Dictionary<int, double>(); public HashSet<int> Own = new HashSet<int>(), RibOwn = new HashSet<int>(), Left = new HashSet<int>(); }

    /// <summary>Displacements or forces of every line for one load case, as AxisVM gives them in one go. Values of line i: First[i-1] ... First[i]-1.</summary>
    internal sealed class LineValues<T>
    {
        public int[] First; public double[] X; public T[] V;
        /// <summary>The values of one line; false when it has none.</summary>
        public bool Of(int line, out double[] x, out T[] v)
        {
            x = null; v = null; if (line < 1 || line >= First.Length) return false; int from = First[line - 1], n = First[line] - from; if (n <= 0) return false;
            x = new double[n]; v = new T[n]; Array.Copy(X, from, x, 0, n); Array.Copy(V, from, v, 0, n); return true;
        }
    }

    /// <summary>
    /// The lines, nodes, sections and results of the model, read in bulk. One call per line takes AxisVM milliseconds, which is
    /// hours in a model with a meshed floor; the bulk calls give the whole model in less than a second. Nothing here changes the model.
    /// Read it again after the model changed.
    /// </summary>
    internal sealed class ModelTable
    {
        private readonly IAxisVMModel model;
        public readonly int Nodes, Lines;
        /// <summary>Per node id (1 = first; index 0 is empty), m.</summary>
        public readonly double[] X, Y, Z;
        /// <summary>Per line id.</summary>
        public readonly int[] A, B, Material, Section, ServiceClass, Domain1, Domain2, Member; public readonly ELineType[] Type; public readonly double[] Kdef; public readonly bool[] Straight;
        private readonly int[] firstLine, lineAt;
        private readonly Dictionary<int, MaterialRow> materials = new Dictionary<int, MaterialRow>(); private readonly Dictionary<int, SectionRow> sections = new Dictionary<int, SectionRow>();
        private readonly Dictionary<int, LineValues<RDisplacementValues>> moves = new Dictionary<int, LineValues<RDisplacementValues>>(); private readonly Dictionary<int, LineValues<RLineForceValues>> forces = new Dictionary<int, LineValues<RLineForceValues>>();
        private HashSet<int> supported;

        public ModelTable(IAxisVMModel model)
        {
            this.model = model; Nodes = model.Nodes.Count; Lines = model.Lines.Count; X = new double[Nodes + 1]; Y = new double[Nodes + 1]; Z = new double[Nodes + 1];
            A = new int[Lines + 1]; B = new int[Lines + 1]; Material = new int[Lines + 1]; Section = new int[Lines + 1]; ServiceClass = new int[Lines + 1]; Domain1 = new int[Lines + 1]; Domain2 = new int[Lines + 1]; Member = new int[Lines + 1]; Type = new ELineType[Lines + 1]; Kdef = new double[Lines + 1]; Straight = new bool[Lines + 1];
            if (Nodes > 0) { Array c; if (model.Nodes.BulkGetCoord(Ids(Nodes), out c) <= 0) throw new InvalidOperationException("AxisVM did not give the nodes."); RPoint3d[] p = Copy<RPoint3d>(c); Whole(p.Length, Nodes, "nodes"); for (int i = 0; i < p.Length; i++) { X[i + 1] = p[i].x; Y[i + 1] = p[i].y; Z[i + 1] = p[i].z; } }
            if (Lines > 0)
            {
                Array d, t, m; int[] ids = Ids(Lines); if (model.Lines.BulkGetLineData(ids, out d) <= 0 || model.Lines.BulkGetAttr(ids, out t) <= 0) throw new InvalidOperationException("AxisVM did not give the lines.");
                RLineData[] data = Copy<RLineData>(d); Whole(data.Length, Lines, "lines"); for (int i = 0; i < data.Length; i++) { A[i + 1] = Math.Abs(data[i].NodeId1); B[i + 1] = Math.Abs(data[i].NodeId2); Straight[i + 1] = data[i].GeomType == ELineGeomType.lgtStraightLine; }
                RLineAttr[] attr = Copy<RLineAttr>(t); Whole(attr.Length, Lines, "lines"); for (int i = 0; i < attr.Length; i++) { RLineAttr r = attr[i]; int k = i + 1; Type[k] = r.LineType; Material[k] = r.MaterialIndex; Section[k] = r.StartCrossSectionIndex; ServiceClass[k] = r.ServiceClass; Kdef[k] = Math.Round(r.kdef, 6); Domain1[k] = r.Domain1; Domain2[k] = r.Domain2; }
                if (model.Lines.BulkGetMemberIds(ids, out m) > 0 && m != null) { int[] of = Copy<int>(m); for (int i = 0; i < of.Length; i++) Member[i + 1] = of[i]; }
            }
            // lines at each node
            firstLine = new int[Nodes + 2]; for (int i = 1; i <= Lines; i++) { firstLine[A[i] + 1]++; firstLine[B[i] + 1]++; } for (int i = 1; i < firstLine.Length; i++) firstLine[i] += firstLine[i - 1];
            lineAt = new int[2 * Lines]; int[] next = (int[])firstLine.Clone(); for (int i = 1; i <= Lines; i++) { lineAt[next[A[i]]++] = i; lineAt[next[B[i]]++] = i; }
        }

        private static void Whole(int got, int all, string what) { if (got != all) throw new InvalidOperationException("AxisVM gave " + got + " of " + all + " " + what + ". Try again when it is not busy."); }
        private static int[] Ids(int n) { int[] a = new int[n]; for (int i = 0; i < n; i++) a[i] = i + 1; return a; }
        /// <summary>AxisVM's arrays start at 1; these start at 0.</summary>
        internal static T[] Copy<T>(Array a) { T[] r = new T[a == null ? 0 : a.Length]; if (r.Length > 0) Array.Copy(a, a.GetLowerBound(0), r, 0, r.Length); return r; }

        public bool Has(int line) { return line >= 1 && line <= Lines; }
        public bool IsMember(int line) { return Has(line) && (Type[line] == ELineType.ltBeam || Type[line] == ELineType.ltRib); }
        /// <summary>A beam, rib or truss: anything that is built, not an edge or a line of the mesh.</summary>
        public bool IsBuilt(int line) { return Has(line) && (Type[line] == ELineType.ltBeam || Type[line] == ELineType.ltRib || Type[line] == ELineType.ltTruss); }
        public int Other(int line, int node) { return A[line] == node ? B[line] : A[line]; }
        public IEnumerable<int> LinesAt(int node) { if (node < 1 || node > Nodes) yield break; for (int i = firstLine[node]; i < firstLine[node + 1]; i++) yield return lineAt[i]; }
        public double Length(int line) { double x = X[A[line]] - X[B[line]], y = Y[A[line]] - Y[B[line]], z = Z[A[line]] - Z[B[line]]; return Math.Sqrt(x * x + y * y + z * z); }

        public MaterialRow MaterialOf(int id)
        {
            MaterialRow r; if (materials.TryGetValue(id, out r)) return r; r = new MaterialRow();
            if (id > 0) try
                {
                    IAxisVMMaterial m = model.Materials.Item[id]; r.Name = m.Name; r.Rho = m.Rho; double ex = m.ex;
                    // AxisVM COM works in kN and m (E in kN/m²); a value that looks like N/mm² is converted too
                    Func<double, double> si = v => v > 1e5 ? v * 1000.0 : v * 1e6; r.E = r.Ex = r.Ey = si(ex); try { r.Ey = si(m.ey); } catch { }
                    if (m.MaterialType == EMaterialType.mtTimber) { r.Timber = true; r.Kind = m.TimberType; }
                }
                catch { }
            return materials[id] = r;
        }
        public SectionRow SectionOf(int id)
        {
            SectionRow r; if (sections.TryGetValue(id, out r)) return r; r = new SectionRow();
            if (id > 0) try { IAxisVMCrossSection c = model.CrossSections.Item[id]; r.Name = c.Name; r.Iy = c.Iy; r.A = c.aX; r.Width = c.Hy; r.Depth = c.Hz; r.Iz = c.Iz; } catch { }
            return sections[id] = r;
        }

        /// <summary>Nodes with a support.</summary>
        public HashSet<int> Supported
        {
            get
            {
                if (supported != null) return supported; HashSet<int> s = new HashSet<int>();
                try { IAxisVMNodesSupports ns = model.NodesSupports; for (int i = 1, n = ns.Count; i <= n; i++) { try { s.Add(ns.get_NodeId(i)); } catch { } } } catch { }
                try { IAxisVMNodalSupports ns = model.NodalSupports; for (int i = 1, n = ns.Count; i <= n; i++) { try { s.Add(ns.Item[i].NodeId); } catch { } } } catch { }
                return supported = s;
            }
        }

        private readonly Dictionary<int, SlabRow> slabs = new Dictionary<int, SlabRow>(); private Dictionary<int, SlabLoads> slabLoads;
        private IAxisVMDomains domainList;
        public SlabRow SlabOf(int domain)
        {
            SlabRow r; if (slabs.TryGetValue(domain, out r)) return r; r = new SlabRow();
            try
            {
                IAxisVMDomain d = (domainList ?? (domainList = model.Domains)).Item[domain]; RSurfaceAttr a = new RSurfaceAttr(); d.GetSurfaceAttr(ref a); r.T = a.Thickness; r.Material = MaterialOf(a.MaterialId); double low = double.MaxValue, high = double.MinValue;
                foreach (object o in d.ContourLines) { int l = Math.Abs(Convert.ToInt32(o)); if (!Has(l)) continue; low = Math.Min(low, Math.Min(Z[A[l]], Z[B[l]])); high = Math.Max(high, Math.Max(Z[A[l]], Z[B[l]])); } r.Level = high >= low && high - low < 0.05;
            }
            catch { }
            return slabs[domain] = r;
        }

        /// <summary>The loads per m² on the domains, per load case, kN/m² downwards.</summary>
        public SlabLoads LoadsOnSlabs(int loadCase)
        {
            if (slabLoads == null)
            {
                slabLoads = new Dictionary<int, SlabLoads>(); IAxisVMLoads all = model.Loads; int n = 0; try { n = all.Count; } catch { }
                for (int i = 1; i <= n; i++) try
                    {
                        ELoadType t = all.get_LoadType(i); bool even = t == ELoadType.ltDomainDistributed || t == ELoadType.ltDomainConstant, own = t == ELoadType.ltDomainSelfWeight, rib = t == ELoadType.ltRibSelfWeight, other = t == ELoadType.ltDomainPolyArea || t == ELoadType.ltDomainLinear || t == ELoadType.ltDomainConcentrated || t == ELoadType.ltLoadDomainPolyLine || t == ELoadType.ltSurfaceDistributed || t == ELoadType.ltSurfaceSelfWeight;
                        if (!even && !own && !rib && !other) continue; int c = all.get_LoadCaseId(i), e = all.get_ElementId(i); SlabLoads s; if (!slabLoads.TryGetValue(c, out s)) slabLoads[c] = s = new SlabLoads(); if (own) s.Own.Add(e); else if (rib) s.RibOwn.Add(e); else if (other) s.Left.Add(e); if (!even) continue;
                        Array data; all.GetLoad(i, out data); byte[] raw = Copy<byte>(data); if (raw.Length < 40) { s.Left.Add(e); continue; }
                        // case, domain, system (0 global), then qx, qy, qz; on a level domain the local z is upright as well
                        double q; s.Down.TryGetValue(e, out q); s.Down[e] = q - BitConverter.ToDouble(raw, 32) * (raw[8] == 0 ? 1 : Up(e));
                    }
                    catch { }
            }
            SlabLoads r; return slabLoads.TryGetValue(loadCase, out r) ? r : new SlabLoads();
        }
        private double Up(int domain) { try { RMatrix3x3 m = new RMatrix3x3(); model.Domains.Item[domain].GetTrMatrix(ref m); return m.e33 < 0 ? -1 : 1; } catch { return 1; } }

        /// <summary>True when the model holds results of the linear static analysis. Without them AxisVM breaks off in its bulk call.</summary>
        public bool Analysed { get { try { return model.Results.get_ResultCaseCount(EAnalysisType.atLinearStatic) > 0; } catch { return false; } } }
        /// <summary>Global displacements of every line from the linear analysis; null when the case has none. Ask for all cases before going parallel.</summary>
        public LineValues<RDisplacementValues> Moves(int loadCase)
        {
            LineValues<RDisplacementValues> r; if (moves.TryGetValue(loadCase, out r)) return r; if (!Analysed) return null;
            try
            {
                IAxisVMDisplacements d = model.Results.Displacements; d.DisplacementSystem = EDisplacementSystem.dsGlobal; Array n, v, x;
                if (d.GetAllLineDisplacementsByLoadCaseId(loadCase, 0, EAnalysisType.atLinearStatic, ELongBoolean.lbFalse, out n, out v, out x) > 0) r = Values<RDisplacementValues>(n, v, x);
            }
            catch { r = null; }
            return moves[loadCase] = r;
        }
        /// <summary>Section forces of every line from the linear analysis; null when the case has none.</summary>
        public LineValues<RLineForceValues> Forces(int loadCase)
        {
            LineValues<RLineForceValues> r; if (forces.TryGetValue(loadCase, out r)) return r;
            try { Array n, v, x; if (model.Results.Forces.GetAllLineForcesByLoadCaseId(loadCase, 0, EAnalysisType.atLinearStatic, out n, out v, out x) > 0) r = Values<RLineForceValues>(n, v, x); }
            catch { r = null; }
            return forces[loadCase] = r;
        }
        private LineValues<T> Values<T>(Array counts, Array values, Array places)
        {
            int[] n = Copy<int>(counts); LineValues<T> r = new LineValues<T> { V = Copy<T>(values), X = Copy<double>(places), First = new int[n.Length + 1] }; for (int i = 0; i < n.Length; i++) r.First[i + 1] = r.First[i] + n[i];
            return n.Length == Lines && r.First[n.Length] == r.V.Length && r.X.Length == r.V.Length ? r : null;   // anything else would give a line the values of another
        }
    }
}
