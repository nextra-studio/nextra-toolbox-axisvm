using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;

// Offline visual check: renders synthetic data, never connects to or modifies an AxisVM model.
internal static partial class UiPreview
{
    private static string output;
    private static string only;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [STAThread]
    private static void Main(string[] args)
    {
        SetProcessDPIAware(); // before any window, as in AxisVM; WPF would otherwise switch it halfway and fonts would grow
        output = Path.GetFullPath(args[0]);
        only = args.Length > 1 ? args[1] : "";
        Directory.CreateDirectory(output);
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
        {
            string dll = Path.Combine(@"C:\AXISVM X8", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(dll) ? Assembly.LoadFrom(dll) : null;
        };
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        UiPreviewWindows.All();
        if (only.Length == 0 || only == "icons") Icons();
        Console.WriteLine("Rendered to " + output);
    }

    /// <summary>Renders one window; the actions afterwards each change it and give a second picture.</summary>
    internal static void Render(string name, Func<Form> make, params KeyValuePair<string, Action<Form>>[] variants)
    {
        if (only.Length > 0 && name.IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0) return;
        using (Form form = make())
        {
            Save(form, name);
            foreach (KeyValuePair<string, Action<Form>> v in variants) { v.Value(form); Save(form, name + "-" + v.Key); }
        }
    }
    internal static KeyValuePair<string, Action<Form>> Then(string name, Action<Form> a) { return new KeyValuePair<string, Action<Form>>(name, a); }
    internal static T Get<T>(Form f, string field) where T : class
    {
        for (Type t = f.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo i = t.GetField(field, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (i != null) return (T)i.GetValue(f);
        }
        throw new MissingFieldException(f.GetType().Name, field);
    }

    private static void Save(Form form, string name)
    {
        // This is a self-contained rendering fixture with synthetic inputs, never the user's app.
        // An off-screen form lets native ComboBoxes render their selected text in WM_PRINT.
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-20000, -20000);
        form.Show();
        Application.DoEvents();
        form.PerformLayout();
        Audit(form, name);
        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(output, name + ".png"), ImageFormat.Png);
        }
        Console.WriteLine(name + ": " + form.ClientSize + "; Accept=" + (form.AcceptButton == null ? "none" : ((Control)form.AcceptButton).Text) + "; Cancel=" + (form.CancelButton == null ? "none" : ((Control)form.CancelButton).Text));
        form.Hide();
    }

    private static void Audit(Control parent, string name)
    {
        foreach (Control child in parent.Controls)
        {
            Label label = child as Label;
            if (label != null && label.Visible && !label.AutoSize && label.Text.Length > 0)
            {
                Size text = TextRenderer.MeasureText(label.Text, label.Font,
                    new Size(Math.Max(1, label.ClientSize.Width - label.Padding.Horizontal), int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                if (text.Height > label.ClientSize.Height - label.Padding.Vertical + 2)
                    Console.WriteLine("TEXT HEIGHT " + name + ": " + label.Text.Replace("\n", " ") + " needs " + text.Height + " has " + label.Height);
            }
            Audit(child, name);
        }
    }

    // One transparent PNG per tool (native 16 px and a 4x nearest-neighbour copy) so a new tool only adds files.
    private static void Icons()
    {
        string[] names = { "RhinoImport", "OneWayLoadPanel", "LoadPanelTools", "EndPinAssign", "ReactionTransfer", "SectionModifier", "ConnectionLoadExtractor", "TimberSls", "Results", "JoistSection", "PanelFastener", "WallBrace", "JoistCheck", "ConnectionCheck", "FloorVibration", "Assistant" };
        string folder = Path.Combine(output, "icons");
        Directory.CreateDirectory(folder);
        foreach (string name in names)
        using (Bitmap icon = AddonIcons.Preview(name))
        {
            icon.MakeTransparent(Color.Magenta);
            icon.Save(Path.Combine(output, name + "-icon.png"), ImageFormat.Png);
            icon.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
            using (Bitmap big = new Bitmap(64, 64))
            using (Graphics g = Graphics.FromImage(big))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(icon, new Rectangle(0, 0, 64, 64));
                big.Save(Path.Combine(folder, name + "@4x.png"), ImageFormat.Png);
            }
        }
    }
}
