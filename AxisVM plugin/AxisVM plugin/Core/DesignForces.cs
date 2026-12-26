using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>A load case with its load duration, for the design of timber.</summary>
    public sealed class DesignCase { public SlsLoadCase Load; public LoadDuration Duration; public bool FromModel; }

    /// <summary>Factors per load case, and the shortest load in it, which sets k_mod.</summary>
    public sealed class DesignCombination
    {
        public string Name = ""; public LoadDuration Duration; public readonly Dictionary<int, double> Factors = new Dictionary<int, double>();
        public double Sum(Func<int, double> value) { double s = 0; foreach (KeyValuePair<int, double> f in Factors) s += f.Value * value(f.Key); return s; }
    }

    /// <summary>
    /// Combinations for timber: a combination with its short loads is checked with the k_mod of the shortest one, and also without them with the k_mod
    /// of what stays, because dead load alone can govern (k_mod of an OSB web is 0.30 to 0.40 for it).
    /// </summary>
    public static class DesignCombinations
    {
        public static readonly string[] Names = { "Permanent", "Long-term", "Medium-term", "Short-term", "Instantaneous" };

        /// <summary>One combination of the model and what is left of it when the shorter loads are gone.</summary>
        public static List<DesignCombination> Split(string name, IEnumerable<KeyValuePair<int, double>> factors, IDictionary<int, DesignCase> cases)
        {
            List<KeyValuePair<int, double>> used = factors.Where(f => f.Value != 0 && cases.ContainsKey(f.Key) && cases[f.Key].Load.Role != LoadRole.Ignore).ToList(); List<DesignCombination> all = new List<DesignCombination>(); List<LoadDuration> kinds = used.Select(f => cases[f.Key].Duration).Distinct().OrderByDescending(d => (int)d).ToList();
            foreach (LoadDuration d in kinds)
            {
                DesignCombination c = new DesignCombination { Name = name + (d == kinds[0] ? "" : ", " + Names[(int)d].ToLowerInvariant() + " part"), Duration = d }; foreach (KeyValuePair<int, double> f in used.Where(f => cases[f.Key].Duration <= d)) { double was; c.Factors.TryGetValue(f.Key, out was); c.Factors[f.Key] = was + f.Value; } all.Add(c);
            }
            return all;
        }

        /// <summary>EN 1990 (6.10): 1.35 or 1.0 G + 1.5 Q + 1.5 ψ0 Q, every variable group leading once. For models without ULS combinations.</summary>
        public static List<DesignCombination> Generate(IDictionary<int, DesignCase> cases, double gammaG, double gammaQ, out string note)
        {
            List<DesignCombination> all = new List<DesignCombination>();
            foreach (SlsCombination s in TimberSlsMath.Generate(cases.Values.Select(c => c.Load).Where(c => c.Role != LoadRole.Ignore).ToList(), 500, out note))
                foreach (double g in new[] { gammaG, 1.0 }) all.AddRange(Split(g.ToString("0.##") + " " + s.Name.Replace(" + ", " + " + gammaQ.ToString("0.##") + " "), s.Terms.Select(t => new KeyValuePair<int, double>(t.CaseId, t.Inst * (cases[t.CaseId].Load.Role == LoadRole.Permanent ? g : gammaQ))), cases));
            return Distinct(all);
        }

        /// <summary>Without those that are the same load twice.</summary>
        public static List<DesignCombination> Distinct(IEnumerable<DesignCombination> all) { return all.GroupBy(c => string.Join(";", c.Factors.OrderBy(f => f.Key).Select(f => f.Key + "x" + f.Value.ToString("R")))).Select(g => g.First()).ToList(); }
    }
}
