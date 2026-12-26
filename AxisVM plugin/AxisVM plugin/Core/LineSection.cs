using System;
using AxisVM;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// Gives a beam, rib or truss another section (and material) and keeps everything else it has.
    /// AxisVM has no "set section": the line is defined again, so everything the definition does not carry is read first and put back.
    /// </summary>
    internal static class LineSection
    {
        public const string NoSection = "no new section";
        private static readonly ELineStiffnessReduction[] Reductions = (ELineStiffnessReduction[])Enum.GetValues(typeof(ELineStiffnessReduction));

        /// <summary>Returns null when done, otherwise why not; <see cref="NoSection"/> when newSection gave none.</summary>
        /// <param name="newMaterial">0: the material stays.</param>
        /// <param name="newServiceClass">0: stays; otherwise timber with this class and newKdef.</param>
        /// <param name="asRib">A beam becomes a rib: AxisVM counts shear deformation only in ribs.</param>
        public static string Change(IAxisVMModel model, int lineId, Func<int, int> newSection, int newMaterial = 0, int newServiceClass = 0, double newKdef = 0, bool asRib = false)
        {
            try
            {
                IAxisVMLine line = model.Lines.Item[lineId];
                ELineType type = line.LineType;
                int material, start, end;
                RPoint3d startExc = new RPoint3d(), endExc = new RPoint3d();
                ELineNonLinearity trussType = ELineNonLinearity.lnlTensionAndCompression;
                double resistance = 0, kx = 0;
                EAutoExcentricityType auto = EAutoExcentricityType.aetCustom;
                int domain1 = 0, domain2 = 0;

                if (type == ELineType.ltBeam) line.GetBeamData(out material, out start, out end, ref startExc, ref endExc);
                else if (type == ELineType.ltTruss) { line.GetTrussData(out material, out start, out trussType, out resistance); end = start; }
                else if (type == ELineType.ltRib)
                {
                    line.GetRibData(out material, out start, out end, ref startExc, ref endExc);
                    int m, s, e;
                    if (line.GetRibDataWithAutoExcentricity(out m, out s, out e, out auto, out kx, out domain1, out domain2) <= 0) auto = EAutoExcentricityType.aetCustom;
                }
                else return "not a beam, rib or truss";
                if (start <= 0) return "has no section";
                if (end <= 0) end = start;

                int newStart = newSection(start);
                if (newStart <= 0) return NoSection;
                int newEnd = end == start ? newStart : newSection(end);
                if (newEnd <= 0) return NoSection;

                int serviceClass = 0, reference = line.Reference;
                double kdef = 0;
                bool timber = type == ELineType.ltBeam ? line.GetTimberBeamData(out material, out serviceClass, out kdef, out start, out end, ref startExc, ref endExc) > 0
                    : type == ELineType.ltTruss ? line.GetTimberTrussData(out material, out serviceClass, out kdef, out start, out trussType, out resistance) > 0
                    : line.GetTimberRibData(out material, out serviceClass, out kdef, out start, out end, ref startExc, ref endExc) > 0;
                RReleases startReleases = new RReleases(), endReleases = new RReleases();
                bool hasReleases = type != ELineType.ltTruss && line.GetStartReleases(ref startReleases) > 0 && line.GetEndReleases(ref endReleases) > 0;
                double[] reductions = new double[Reductions.Length];
                for (int i = 0; i < reductions.Length; i++) reductions[i] = line.get_StiffnessReduction(Reductions[i]);

                if (newMaterial > 0) material = newMaterial;
                if (newServiceClass > 0) { timber = true; serviceClass = newServiceClass; kdef = newKdef; }
                if (asRib && type == ELineType.ltBeam) type = ELineType.ltRib;

                int rc;
                if (type == ELineType.ltBeam)
                    rc = timber ? line.DefineAsTimberBeam(material, serviceClass, kdef, newStart, newEnd, ref startExc, ref endExc)
                                : line.DefineAsBeam(material, newStart, newEnd, ref startExc, ref endExc);
                else if (type == ELineType.ltTruss)
                    rc = timber ? line.DefineAsTimberTruss(material, serviceClass, kdef, newStart, trussType, resistance)
                                : line.DefineAsTruss(material, newStart, trussType, resistance);
                else if (auto != EAutoExcentricityType.aetCustom)
                    rc = timber ? line.DefineAsTimberRibWithAutoExcentricity(material, serviceClass, kdef, newStart, newEnd, auto, kx, domain1, domain2)
                                : line.DefineAsRibWithAutoExcentricity(material, newStart, newEnd, auto, kx, domain1, domain2);
                else
                    rc = timber ? line.DefineAsTimberRib(material, serviceClass, kdef, newStart, newEnd, ref startExc, ref endExc)
                                : line.DefineAsRib(material, newStart, newEnd, ref startExc, ref endExc);
                if (rc <= 0) return "AxisVM refused the new section (error " + rc + ")";

                line = model.Lines.Item[lineId];
                if (line.Reference != reference) line.Reference = reference;
                for (int i = 0; i < reductions.Length; i++)
                    if (line.get_StiffnessReduction(Reductions[i]) != reductions[i]) line.set_StiffnessReduction(Reductions[i], reductions[i]);
                if (hasReleases && (line.SetStartReleases(ref startReleases) <= 0 || line.SetEndReleases(ref endReleases) <= 0))
                    return "section changed, but the end releases could not be put back; check them";
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>A rectangle whose area is not width x depth stands for something else, such as an I-joist (tool I-joist section).</summary>
        public static bool IsEquivalent(IAxisVMCrossSection c)
        {
            return c.CrossSectionShape == ECrossSectionShape.cssRectangular && c.Hy > 0 && c.Hz > 0 && Math.Abs(c.aX / (c.Hy * c.Hz) - 1) > 0.02;
        }
        public static string EquivalentWords(string name) { return "\"" + name + "\" is a rectangle that stands for another section, such as an I-joist; choose another size with the tool I-joist section"; }
    }
}
