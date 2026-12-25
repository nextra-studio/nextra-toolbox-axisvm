using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Media.Media3D;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using Nextra.Ui;
using Colour3 = System.Windows.Media.Color;

namespace AxisVM_plugin.UI
{
    /// <summary>The member ends of a connection, its axes and its loads, for the 3D view.</summary>
    internal static class ConnectionScene
    {
        private static readonly Colour3[] AxisColour = { Scene3.Red, Scene3.Green, Scene3.Blue };

        private static Point3D P(Vec3 v) { return new Point3D(v.X, v.Y, v.Z); }
        private static Vector3D V(Vec3 v) { return new Vector3D(v.X, v.Y, v.Z); }

        public static Scene3 Members(IList<MemberEnd> ends)
        {
            Scene3 s = new Scene3(); HashSet<int> lines = new HashSet<int>(), nodes = new HashSet<int>();
            foreach (MemberEnd e in ends)
            {
                if (lines.Add(e.LineId))
                    s.Bars.Add(new Bar3(e.LineId, P(e.NodePoint), P(e.NodePoint + e.LineLength * e.Inward)) { Width = .1, Depth = .16, Tip = "Line " + e.LineId + "\nMember " + e.MemberId + "\n" + e.LineLength.ToString("0.00") + " m" });
                if (nodes.Add(e.NodeId)) s.Marks.Add(new Mark3 { At = P(e.NodePoint), Sign = Sign3.Dot, Colour = Scene3.Dark, Label = ends.Count <= 40 ? "Node " + e.NodeId : null });
            }
            return s;
        }

        public static LocalFrame Frame(MemberEnd end, ForceAxes system, CustomAxes custom)
        {
            return system == ForceAxes.Local ? end.Frame : system == ForceAxes.Custom ? custom.Frame : LocalFrame.GlobalAxes;
        }

        /// <summary>The three axes at the first node of every member direction shown (local) or once (global, custom).</summary>
        public static void AddAxes(Scene3 s, IList<MemberEnd> ends, ForceAxes system, CustomAxes custom)
        {
            string[] names = system == ForceAxes.Global ? new[] { "X", "Y", "Z" } : system == ForceAxes.Custom ? new[] { "x'", "y'", "z'" } : new[] { "x", "y", "z" };
            int count = Math.Min(ends.Count, system == ForceAxes.Local ? 8 : 1);
            for (int i = 0; i < count; i++)
            {
                LocalFrame f = Frame(ends[i], system, custom); Vec3[] axis = { f.Ex, f.Ey, f.Ez };
                for (int k = 0; k < 3; k++) s.Arrows.Add(new Arrow3 { At = P(ends[i].NodePoint), Direction = V(axis[k]), Length = 1, OnTop = true, Colour = AxisColour[k], Label = names[k] });
            }
        }

        /// <summary>The three forces or the three moments of one row, along the axes they are given in.</summary>
        public static void AddLoads(Scene3 s, EndLoadRow row, ForceAxes system, CustomAxes custom, bool moments)
        {
            LocalFrame f = Frame(row.End, system, custom); Vec3[] axis = { f.Ex, f.Ey, f.Ez };
            double[] v = row.In(system); string[] names = ConnectionLoadMath.Names(system); int at = moments ? 3 : 0;
            for (int k = 0; k < 3; k++)
            {
                double value = v[at + k];
                if (Math.Abs(value) < 5e-4) continue;
                s.Arrows.Add(new Arrow3
                {
                    At = P(row.End.NodePoint), Direction = V((value < 0 ? -1.0 : 1.0) * axis[k]), Length = Math.Abs(value), Moment = moments, OnTop = true, Colour = AxisColour[k],
                    Label = names[at + k] + " " + View3D.Number(value) + " " + ConnectionLoadMath.Unit(at + k)
                });
            }
        }
    }

    /// <summary>Global, along the member, or turned: which axes the loads are given in.</summary>
    internal class AxesPicker : Stack
    {
        private readonly Segment radGlobal, radLocal, radCustom;
        private readonly TextBox txtZ = new TextBox { Text = "0" }, txtX = new TextBox { Text = "0" };
        private readonly Stack angles; private bool quiet;
        public event EventHandler Changed;

        public AxesPicker()
        {
            radGlobal = new Segment("Global") { Checked = true }; radLocal = new Segment("Member"); radCustom = new Segment("Turned");
            Put(new Columns(3, radGlobal, radLocal, radCustom));
            angles = Put(new Stack { Gap = Kit.S(8) });
            angles.Put(new Field("First about Z", txtZ, "°", "", 130, 90, Turn(txtZ)));
            angles.Put(new Field("Then about x'", txtX, "°", "", 130, 90, Turn(txtX)));
            foreach (Segment r in new[] { radGlobal, radLocal, radCustom }) r.CheckedChanged += delegate(object s, EventArgs e) { if (((Segment)s).Checked) Raise(); };
            txtZ.TextChanged += delegate { Raise(); }; txtX.TextChanged += delegate { Raise(); };
            Stack.Show(angles, false);
        }

        private KitButton Turn(TextBox t)
        {
            KitButton b = new KitButton("+90°", Look.Quiet);
            b.Click += delegate { double a; Kit.TryNumber(t.Text, out a); a += 90; if (a > 180) a -= 360; t.Text = a.ToString("0.#"); };
            return b;
        }

        public ForceAxes System { get { return radLocal.Checked ? ForceAxes.Local : radCustom.Checked ? ForceAxes.Custom : ForceAxes.Global; } }

        /// <summary>False while a turned angle is not a number; nothing may be read or exported then.</summary>
        public bool Valid { get { double v; return !radCustom.Checked || (Kit.TryNumber(txtZ.Text, out v) && Kit.TryNumber(txtX.Text, out v)); } }

        /// <summary>The turned axes; only to be used while <see cref="Valid"/>.</summary>
        public CustomAxes Custom
        {
            get
            {
                double z, x;
                bool okZ = Kit.TryNumber(txtZ.Text, out z), okX = Kit.TryNumber(txtX.Text, out x);
                return new CustomAxes(okZ ? z : 0, okX ? x : 0);
            }
        }

        public void Set(ForceAxes system, CustomAxes custom)
        {
            quiet = true;
            txtZ.Text = custom.AzDeg.ToString("0.#"); txtX.Text = custom.AxDeg.ToString("0.#");
            (system == ForceAxes.Local ? radLocal : system == ForceAxes.Custom ? radCustom : radGlobal).Checked = true;
            quiet = false; Stack.Show(angles, radCustom.Checked);
        }

        private void Raise()
        {
            Stack.Show(angles, radCustom.Checked);
            foreach (Control c in angles.Controls)
            {
                Field f = (Field)c; double v;
                f.Error = Kit.TryNumber(f.Input.Text, out v) ? "" : "Enter an angle in degrees.";
            }
            if (!quiet && Changed != null) Changed(this, EventArgs.Empty);
        }
    }
}
