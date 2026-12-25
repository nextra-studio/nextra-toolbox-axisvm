using System.Globalization;
using AxisVM;

namespace AxisVM_plugin.Core
{
    /// <summary>Which stored load level of an analysis to read.</summary>
    public static class ResultLevels
    {
        /// <summary>
        /// The load level that holds the full load. Linear results sit at level 0. Nonlinear ones are stored once per load
        /// increment, 1 .. n, and only the last is the whole load: level 1 of ten is a tenth of it.
        /// </summary>
        /// <returns>False when this load case or combination has no results of that analysis.</returns>
        public static bool Last(IAxisVMModel model, int id, bool combination, EAnalysisType analysis, out int level, out double factor, out bool converged)
        {
            level = 0; factor = double.NaN; converged = true;
            if (analysis != EAnalysisType.atNonLinearStatic) return true;
            try
            {
                IAxisVMResults r = model.Results;
                int resultCase = combination ? r.get_ResultCaseOfLoadCombination(analysis, id) : r.get_ResultCaseOfLoadCase(analysis, id);
                if (resultCase <= 0) return false;
                level = r.get_LoadLevelCount(analysis, resultCase);
                if (level <= 0) return false;
                RNonLinearAnalysisResultInfo info = new RNonLinearAnalysisResultInfo();
                if (r.GetNonLinearAnalysisResultInfo(resultCase, level, ref info) > 0)
                {
                    factor = info.Lambda;
                    converged = info.Convergence != ELongBoolean.lbFalse;
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>What the user must know before using a nonlinear result; "" when there is nothing.</summary>
        public static string Warning(string name, double factor, bool converged)
        {
            if (!converged) return name + ": the nonlinear analysis did not converge at its last load level.";
            if (!double.IsNaN(factor) && factor < 0.999)
                return name + ": the nonlinear analysis stopped at " + (factor * 100).ToString("0.#", CultureInfo.InvariantCulture) + " % of the load.";
            return "";
        }
    }
}
