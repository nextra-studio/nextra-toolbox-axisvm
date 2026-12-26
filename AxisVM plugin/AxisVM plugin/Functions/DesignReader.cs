using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;

namespace AxisVM_plugin.Functions
{
    /// <summary>Load cases with their durations and the ULS combinations of the model, for the timber checks.</summary>
    internal static class DesignReader
    {
        internal static void Cases(IAxisVMModel m, TimberSlsBackend b, Dictionary<int, DesignCase> cases)
        {
            foreach (ModelLoadCase c in b.ReadLoadCases()) { ELoadDurationClass d = ELoadDurationClass.ldcOther; try { d = m.LoadCases.get_LoadDurationClass(c.Id); } catch { } bool known = d != ELoadDurationClass.ldcOther; cases[c.Id] = new DesignCase { Load = c.Default, FromModel = known, Duration = known ? (LoadDuration)((int)d - 1) : c.Default.Role == LoadRole.Permanent ? LoadDuration.Permanent : c.Default.Imposed ? LoadDuration.MediumTerm : LoadDuration.ShortTerm }; }
        }

        internal static void Combinations(TimberSlsBackend b, List<KeyValuePair<string, Dictionary<int, double>>> uls, List<string> notes)
        {
            foreach (ModelCombination c in b.ReadCombinations())
            {
                if (c.Type != ECombinationType.ctULS && c.Type != ECombinationType.ctULSa && c.Type != ECombinationType.ctULSb && c.Type != ECombinationType.ctULSab && c.Type != ECombinationType.ctULSALL && c.Type != ECombinationType.ctULSALLab) continue; List<int> ids; List<double> f;
                if (!b.ReadCombinationFactors(c.Id, out ids, out f)) { notes.Add("Combination " + c.Name + " could not be read."); continue; } Dictionary<int, double> sum = new Dictionary<int, double>(); for (int i = 0; i < ids.Count; i++) { double was; sum.TryGetValue(ids[i], out was); sum[ids[i]] = was + f[i]; } uls.Add(new KeyValuePair<string, Dictionary<int, double>>(c.Name, sum));
            }
        }

        /// <summary>The combinations a check uses: those of the model, or made by (6.10).</summary>
        internal static List<DesignCombination> Design(List<KeyValuePair<string, Dictionary<int, double>>> uls, Dictionary<int, DesignCase> cases, List<string> notes)
        {
            if (uls.Count > 0) return DesignCombinations.Distinct(uls.SelectMany(u => DesignCombinations.Split(u.Key, u.Value, cases))); string note; List<DesignCombination> made = DesignCombinations.Generate(cases, 1.35, 1.5, out note);
            notes.Add("The model has no ULS combinations, so they were made by EN 1990 (6.10): 1.35 G + 1.5 Q + 1.5 ψ0 Q."); if (note != null) notes.Add(note); return made;
        }
    }
}
