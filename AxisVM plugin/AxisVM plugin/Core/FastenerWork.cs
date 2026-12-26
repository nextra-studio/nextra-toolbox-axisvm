using System;
using System.Collections.Generic;
using System.Globalization;
using AxisVM_plugin.Functions;
using Nextra.Report;

namespace AxisVM_plugin.Core
{
    /// <summary>The slip of one fastener for a report: the same numbers as Fastener.Kser and Slip.Of, step by step.</summary>
    internal static class FastenerWork
    {
        private const double Open = double.NaN;
        public static readonly string[] For = { "serviceability, at once", "serviceability, with creep", "strength (ULS)" };
        internal static string N(double v, string f = "0.##") { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }

        /// <summary>K of one fastener down to the chosen limit state. pin null: ownK was typed. kdef 0 for steel. Returns N/mm.</summary>
        public static double Steps(WorkStep s, Fastener pin, double ownK, double rho1, double rho2, SlipFor use, double kdef1, double kdef2, double was)
        {
            double k = ownK;
            if (pin == null) s("K_SLS = K_typed", "N/mm", "typed value", ownK, "K_typed", ownK);
            else
            {
                k = pin.Kser(rho1, rho2); double rho = s("rho_mean = sqrt(rho_1*rho_2)", "kg/m³", "(11.27)", Open, "rho_1", rho1, "rho_2", rho2);
                if (pin.Nail) s("K_SLS = rho_mean^1.5*d^0.8/30", "N/mm", "Table 11.12", k, "rho_mean", rho, "d", pin.D);
                else
                {
                    string d = "d"; if (pin.Screw) { d = "d_1"; if (double.IsNaN(pin.DInner)) s("d_1 = " + N(pin.Inner / pin.D) + "*d", "mm", "11.2.3.6", pin.Inner, "d", pin.D); else s("d_1 = d_1.decl", "mm", "declared", pin.Inner, "d_1.decl", pin.DInner); }
                    s("K_SLS = 60*" + d + "^1.7*(rho_mean/420)^1.1", "N/mm", "Table 11.12", k, d, pin.Inner, "rho_mean", rho);
                }
            }
            if (use == SlipFor.Strength) s("K_ULS = 2*K_SLS/3", "N/mm", "(4.4)", was, "K_SLS", k);
            if (use == SlipFor.Final) { double j = s("k_def = 2*sqrt(k_def.1*k_def.2)", "", "(5.2), Table 5.5", Open, "k_def.1", kdef1, "k_def.2", kdef2); s("K_fin = K_SLS/(1 + k_def)", "N/mm", "(4.3)", was, "K_SLS", k, "k_def", j); }
            return was;
        }
        /// <summary>The name that the last step gave the stiffness.</summary>
        public static string Name(SlipFor use) { return use == SlipFor.Strength ? "K_ULS" : use == SlipFor.Final ? "K_fin" : "K_SLS"; }

        /// <summary>What goes in: the fastener, the woods and the spacing.</summary>
        public static void Facts(ReportPaper p, SlipBasis b)
        {
            Fastener f = b.Pin; p.Facts("Fastener", f == null ? "own slip modulus, " + N(b.OwnK) + " N/mm" : f.Id + (f.Unverified ? " (its values still have to be compared with the product)" : ""), "$d", f == null ? "" : N(f.D) + " mm", "Length", f == null || f.L <= 0 ? "" : N(f.L) + " mm", "Source", f == null ? "" : f.Source,
                "Sheet", b.Sheet + (b.Thickness > 0 ? ", " + N(b.Thickness) + " mm" : "") + ", mean density " + N(b.RhoSheet) + " kg/m³", "Joists or studs", b.Wood + (b.Wood.Length > 0 ? ", " : "") + "mean density " + N(b.RhoWood) + " kg/m³", "Rows", b.Rows.ToString(), "Spacing", N(b.AtEdges) + " mm at the edges, " + N(b.Inside) + " mm inside", "Service class", b.ServiceClass.ToString(), "Stiffness for", For[(int)b.Use]);
        }
        public static double Steps(WorkStep s, SlipBasis b) { return Steps(s, b.Pin, b.OwnK, b.RhoSheet, b.RhoWood, b.Use, Creep.Of(b.SheetKind, b.ServiceClass), Creep.Of(0, b.ServiceClass), b.K); }
    }

    /// <summary>The report of "Panel fasteners".</summary>
    internal static class PanelFastenerReport
    {
        public static ReportPaper Build(SlipBasis b, JoistRow row, int sheets, int members, double sheetWidth, string path, System.Drawing.Bitmap picture, IEnumerable<string> notes)
        {
            ReportPaper p = new ReportPaper("Panel fasteners", "Slip stiffness of the connection between sheets and joists or studs, by EN 1995-1-1:2025", path); double edge = Slip.PerMetre(b.K, b.Rows, b.AtEdges), inside = Slip.PerMetre(b.K, b.Rows, b.Inside); string k = FastenerWork.Name(b.Use);
            p.Chapter("Summary"); if (picture != null) p.Picture(picture, "The fasteners on a sheet of 2.4 x 1.2 m", 0.75);
            p.Table(new[] { "Where", "In the model", "Stiffness along the line" }, new[] { new[] { "Edges and sheet joints", "edge hinge on each sheet", FastenerWork.N(edge, "0") + " kN/m per m" }, new[] { "Inside a sheet", "line-to-line link", FastenerWork.N(inside, "0") + " kN/m per m" } }, "llr"); p.Notes(notes);
            p.Chapter("Basis"); FastenerWork.Facts(p, b);
            p.Facts("Domains", sheets.ToString(), "Sheet width", sheetWidth > 0 ? FastenerWork.N(sheetWidth) + " mm: the domains are cut at the joints" : "", "Members", row == null ? members + " in the model" : "made by the tool: " + (row.Joist != null ? row.Joist.Name : FastenerWork.N(row.Width) + " x " + FastenerWork.N(row.Depth) + " mm" + (row.Material == null ? "" : ", " + row.Material.Name)) + " at " + FastenerWork.N(row.Spacing) + " mm");
            p.Chapter("Stiffness"); p.Section("One fastener"); FastenerWork.Steps(p.Step, b); p.Section("Per metre of line");
            p.Step("k_edge = 1000*n*" + k + "/a_edge", "kN/m²", "edges, joints", edge, "n", b.Rows, k, b.K, "a_edge", b.AtEdges); p.Step("k_in = 1000*n*" + k + "/a_in", "kN/m²", "inside", inside, "n", b.Rows, k, b.K, "a_in", b.Inside);
            p.Note("n rows of fasteners at the spacing a in mm, K in N/mm. The slip acts in both directions in the plane of the sheet; out of the plane the connection is rigid, and it can turn freely about the line.");
            if (b.Use == SlipFor.Serviceability) p.Note("Without creep. AxisVM divides the stiffness of the timber members by 1 + k_def in a static analysis, but not this slip."); return p;
        }
    }
}
