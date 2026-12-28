using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxisVM;
using Nextra.Results;

namespace AxisVM_plugin.Core
{
    /// <summary>The results of the open model, read when they are asked for and kept while the window is open.</summary>
    public sealed class LiveResults : IResultSource
    {
        private readonly ModelResults reader;
        private readonly List<ResultCase> cases; private readonly List<ResultKind> kinds; private List<ResultElement> geometry;
        private readonly Dictionary<string, ResultTable> tables = new Dictionary<string, ResultTable>();
        private readonly string name, read = DateTime.Now.ToString("t");
        public readonly IAxisVMModel Source;

        public LiveResults(IAxisVMModel model)
        {
            Source = model; reader = new ModelResults(model);
            try { name = Path.GetFileNameWithoutExtension(model.FileName ?? ""); } catch { }
            if (string.IsNullOrEmpty(name)) name = "Model";
            LinkState.RestoreMarks(model);
            LinkState.BeginCache(model);
            try
            {
                cases = reader.Cases(false).Concat(reader.Cases(true)).ToList();
                kinds = ResultKind.All.Where(k => Present(model, k.Key)).ToList();
            }
            finally { LinkState.EndCache(); }
        }

        public string Name { get { return name; } }
        public string Title { get { return name + ", read at " + read; } }
        public List<ResultCase> Cases { get { return cases; } }
        public List<ResultKind> Kinds { get { return kinds; } }
        public List<ResultElement> Model
        {
            get
            {
                if (geometry == null) { LinkState.BeginCache(Source); try { geometry = reader.Geometry(); } finally { LinkState.EndCache(); } }
                return geometry;
            }
        }

        private List<PropertySet> properties;
        public List<PropertySet> Properties { get { return properties ?? (properties = PropertyReader.Read(Source)); } }

        public ResultTable Table(ResultKind kind, ResultCase c)
        {
            string key = kind.Key + "|" + c.Id + c.Combination + c.Nonlinear; ResultTable t;
            if (tables.TryGetValue(key, out t)) return t;
            LinkState.BeginCache(Source);
            try { t = reader.Read(kind, c); } finally { LinkState.EndCache(); }
            return tables[key] = t;
        }

        /// <summary>The rows of some lines for several cases, without the rest of the model.</summary>
        internal List<ResultTable> OfLines(ResultKind kind, IEnumerable<ResultCase> of, IEnumerable<int> lines)
        {
            LinkState.BeginCache(Source); reader.Only = new HashSet<int>(lines);
            try { return of.Select(c => reader.Read(kind, c)).ToList(); } finally { reader.Only = null; LinkState.EndCache(); }
        }

        /// <summary>Leaves out the sorts whose elements the model does not have, so the list stays short.</summary>
        private static bool Present(IAxisVMModel m, string key)
        {
            Func<Func<int>, bool> any = count => { try { return count() > 0; } catch { return true; } };
            switch (key)
            {
                case "line_displacements": case "line_forces": case "line_stresses": return any(() => m.Members.Count);
                case "nodal_reactions": return any(() => m.NodalSupports.Count);
                case "line_reactions": return any(() => m.LineSupports.Count);
                case "surface_reactions": return any(() => m.SurfaceSupports.Count) || Enumerable.Range(1, Math.Max(0, Count(() => m.Domains.Count))).Any(i => Founded(m, i));
                case "edge_hinges": return any(() => m.EdgeConnections.Count);
                case "links": return any(() => m.LinkElements.Count);
                case "springs": return HasType(m, ELineType.ltSpring);
                case "gaps": return HasType(m, ELineType.ltGap);
                case "surface_forces": case "surface_stresses": case "surface_strains": return any(() => m.Surfaces.Count);
            }
            return true;
        }
        private static int Count(Func<int> f) { try { return f(); } catch { return 0; } }
        private static bool Founded(IAxisVMModel m, int domain) { try { return m.Domains.Item[domain].ElasticFoundationExists == ELongBoolean.lbTrue; } catch { return false; } }
        private static bool HasType(IAxisVMModel m, ELineType type)
        {
            int n = Count(() => m.Lines.Count); if (n > 1500) try { return Array.IndexOf(new ModelTable(m).Type, type, 1) > 0; } catch { }
            for (int i = 1; i <= n; i++) { RLineAttr a; if (LinkState.TryLineAttr(m, i, out a) && a.LineType == type) return true; }
            return false;
        }
    }
}
