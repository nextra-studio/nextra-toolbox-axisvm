using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using Nextra.Ui;

namespace AxisVM_plugin.UI
{
    /// <summary>The card "Screws or nails" of the sheathing tools: fastener from the list or an own K, spacing at the edges and inside, limit state.</summary>
    internal sealed class FastenerChoice
    {
        private const string OwnK = "Own slip modulus"; private readonly List<Fastener> all; private bool filling = true; private readonly Field fastenerField, ownField;
        private readonly Picker kind = new Picker(), fastener = new Picker(), use = new Picker(); private readonly TextBox own = new TextBox(), rows = new TextBox { Text = "1" }, edge = new TextBox { Text = "150" }, inside = new TextBox { Text = "300" }; private readonly Tick predrilled;
        public event Action Changed = delegate { };

        public FastenerChoice(Card c, List<Fastener> all, string useHint)
        {
            this.all = all; kind.Items.AddRange(new object[] { "Nail", "Screw", OwnK }); kind.SelectedIndex = 0; c.Put(new Field("Type", kind, null, null, 130, 220)); fastenerField = c.Put(new Field("Size", fastener, null, null, 130, 220));
            ownField = c.Put(new Field("K per fastener", own, "N/mm", "In service, K_ser.", 130, 110)); predrilled = c.Put(new Tick("Pre-drilled", null)); c.Put(new Field("Rows", rows, null, null, 130, 110)); c.Put(new Field("Spacing at edges", edge, "mm", null, 130, 110)); c.Put(new Field("Spacing inside", inside, "mm", null, 130, 110));
            use.Items.AddRange(new object[] { "Serviceability, at once", "Serviceability, with creep", "Strength (ULS)" }); use.SelectedIndex = 0; c.Put(new Field("Stiffness for", use, null, useHint, 130, 220));
            kind.SelectedIndexChanged += delegate { Fill(); Tell(); }; foreach (ComboBox p in new ComboBox[] { fastener, use }) p.SelectedIndexChanged += delegate { Tell(); }; foreach (TextBox t in new[] { own, rows, edge, inside }) t.TextChanged += delegate { Tell(); }; predrilled.CheckedChanged += delegate { Tell(); }; Fill(); filling = false;
        }
        private void Tell() { if (!filling) Changed(); }
        private void Fill()
        {
            bool was = filling; filling = true; fastener.Items.Clear(); foreach (Fastener f in all.Where(f => f.Type == (string)kind.SelectedItem)) fastener.Items.Add(f);
            if (fastener.Items.Count > 0) fastener.SelectedItem = fastener.Items.Cast<Fastener>().FirstOrDefault(f => f.Id == "Nail 2.8x65" || f.Id == "Screw 4.5x60") ?? fastener.Items[0]; filling = was;
        }
        public void Choose(string id) { Fastener f = Fasteners.Find(all, id); if (f == null) return; kind.SelectedItem = f.Type; fastener.SelectedItem = f; }

        public static double Number(TextBox t, string what) { double v; if (!Kit.TryNumber(t.Text.Trim(), out v) || v <= 0) throw new ArgumentException(what + (t.Text.Trim().Length == 0 ? " is still empty." : " is not a number above 0.")); return v; }

        public Fastener Fastener { get { return (string)kind.SelectedItem == OwnK ? null : fastener.SelectedItem as Fastener; } }
        public SlipFor Use { get { return (SlipFor)use.SelectedIndex; } }
        /// <summary>N/mm: K_ser, and the value for the chosen limit state. mm: spacings.</summary>
        public double Kser, K, AtEdges, Inside; public int Rows; public readonly List<string> Warnings = new List<string>();

        /// <summary>Reads the card; throws with a sentence for the user.</summary>
        public void Read(double rhoSheet, double rhoWood, int sheetKind, int serviceClass, double thickness)
        {
            bool ownK = (string)kind.SelectedItem == OwnK, nail = (string)kind.SelectedItem == "Nail", pre = predrilled.Checked && nail; Stack.Show(fastenerField, !ownK); Stack.Show(ownField, ownK); Stack.Show(predrilled, nail); Fastener f = Fastener; Warnings.Clear();
            double n = Number(rows, "Rows"); AtEdges = Number(edge, "The spacing at the edges"); Inside = Number(inside, "The spacing inside"); if (n != Math.Round(n)) throw new ArgumentException("Rows must be a whole number."); Rows = (int)n;
            Kser = ownK ? Number(own, "K per fastener") : f.Kser(rhoSheet, rhoWood); double k1 = Creep.Of(sheetKind, serviceClass), k2 = Creep.Of(0, serviceClass); if (Use == SlipFor.Final && double.IsNaN(k1)) throw new ArgumentException(Creep.Kinds[sheetKind] + " is not allowed in service class " + serviceClass + "."); K = Slip.Of(Kser, Use, k1, k2);
            Basis = new SlipBasis { Pin = f, OwnK = ownK ? Kser : double.NaN, RhoSheet = rhoSheet, RhoWood = rhoWood, SheetKind = sheetKind, ServiceClass = serviceClass, Thickness = thickness, Use = Use, Rows = Rows, AtEdges = AtEdges, Inside = Inside, K = K };
            if (f != null)
            {
                if (f.Unverified) Warnings.Add("The list marks " + f.Id + " as not checked yet."); if (f.L > 0 && f.L < thickness + 6 * f.D) Warnings.Add(f.Id + " is short for a sheet of " + thickness.ToString("0.#") + " mm.");
                // Table 8.2 along the grain, x 0.85 for boards on timber, 8.3.1.3(1); screws up to 6 mm follow the nails, 8.7.1(5)
                double min = (pre ? 5 : f.D < 5 ? 10 : 12) * f.D * 0.85; if (Math.Min(AtEdges, Inside) < min) Warnings.Add("Closer together than EN 1995-1-1 Table 8.2 allows along the grain, " + min.ToString("0") + " mm.");
            }
            if (Inside > 300 || AtEdges > 150) Warnings.Add("Walls usually need at most 150 mm at the edges and 300 mm inside (EN 1995-1-1 10.8.2).");
        }
        /// <summary>What Read took, for the report.</summary>
        public SlipBasis Basis { get; private set; }
        /// <summary>First row of a result grid: K_ser and what became of it.</summary>
        public void Show(DataGridView grid) { grid.Rows.Add("Per fastener, K_ser", Kser.ToString("0"), "N/mm"); if (Use != SlipFor.Serviceability) grid.Rows.Add(Use == SlipFor.Strength ? "For strength, 2/3 K_ser" : "With creep, K_ser / " + (Kser / K).ToString("0.00"), K.ToString("0"), "N/mm"); }
    }
}
