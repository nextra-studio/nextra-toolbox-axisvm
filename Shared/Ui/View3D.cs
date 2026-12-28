// The 3D view of the Nextra windows: solid members, plates, arrows, hinge rings, values and a colour scale.
// Drag = turn, Shift or middle drag = move, wheel = zoom, double click = everything in view, Ctrl + click = one more member. WPF inside WinForms, C# 5.
// A window fills a Scene3 (metres, z up) and gives it to the view; nothing in here knows AxisVM or Rhino.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace Nextra.Ui
{
    /// <summary>A member: its axis (two or more points), section size, and one colour or a value at every point.</summary>
    internal sealed class Bar3
    {
        public int Id;
        public List<Point3D> Path = new List<Point3D>();
        public double Width = 0.1, Depth = 0.2;          // m; Depth lies in the plane of the axis and Up
        public Vector3D Up = new Vector3D(0, 0, 1);
        public Color Colour = Scene3.Quiet;
        public double[] Values;                          // one per point: coloured by the scale instead of Colour
        public string Tip;                               // shown when the pointer is on it
        public bool Context;                             // the rest of the model: thin and grey, not used to fit the view
        public double Least;                             // m: drawn at least this thick, to stand in front of another member in the same place
        public bool Round;                               // a bolt or screw: Width is its diameter
        public Bar3() { }
        public Bar3(int id, Point3D a, Point3D b) { Id = id; Path.Add(a); Path.Add(b); }
    }
    internal sealed class Plate3 { public int Id; public List<Point3D> Outline = new List<Point3D>(); public Color Colour = Scene3.Blue; public byte Alpha = 70; public string Tip; public bool Context; }
    /// <summary>A small flat piece coloured by the scale: a finite element, a strip of a force diagram.</summary>
    internal sealed class Face3 { public int Id; public Point3D[] Corners; public double[] Values; public string Tip; }
    /// <summary>An arrow; Length 0..1 of the largest arrow in the scene. Both = a head at each end (a span direction).</summary>
    internal sealed class Arrow3 { public Point3D At; public Vector3D Direction; public double Length = 1; public double Metres; public Color Colour = Scene3.Red; public string Label; public bool Both, PointsAt, Moment; /* drawn over the members, so it is never hidden inside one */ public bool OnTop; }
    internal enum Sign3 { Hinge, Spring, Fixed, Dot, Support }
    internal sealed class Mark3 { public Point3D At; public Sign3 Sign; public Color Colour = Scene3.Blue; public string Label; }

    internal sealed class Scene3
    {
        public static readonly Color Quiet = Color.FromRgb(0xB4, 0xBF, 0xCB), Blue = Color.FromRgb(0x1F, 0x55, 0xD6), Orange = Color.FromRgb(0xD9, 0x6A, 0x0B),
            Green = Color.FromRgb(0x13, 0x8A, 0x3E), Red = Color.FromRgb(0xC0, 0x27, 0x1B), Dark = Color.FromRgb(0x3A, 0x4A, 0x60);

        public readonly List<Bar3> Bars = new List<Bar3>();
        public readonly List<Plate3> Plates = new List<Plate3>();
        public readonly List<Face3> Faces = new List<Face3>();
        public readonly List<Arrow3> Arrows = new List<Arrow3>();
        public readonly List<Mark3> Marks = new List<Mark3>();
        public readonly List<KeyValuePair<Color, string>> Key = new List<KeyValuePair<Color, string>>(); // names of the colours
        public string ScaleTitle;                        // title of the colour scale when bars carry values
        public double ScaleMin, ScaleMax;
        public double Limit = double.NaN;                // marked on the scale
        public Color? Over; public string OverName = ""; // colour for values above ScaleMax, shown above the scale
        public Func<double, Color> Paint;                // colour of a value; without it blue to red
        /// <summary>The colour of a value on this scene's scale.</summary>
        public Color At(double v)
        {
            if (Paint != null) return Paint(v);
            double t = ScaleMax > ScaleMin ? Math.Max(0, Math.Min(1, (v - ScaleMin) / (ScaleMax - ScaleMin))) * (View3D.Ramp.Length - 1) : 0;
            int i = Math.Min(View3D.Ramp.Length - 2, (int)t); double f = t - i; Color a = View3D.Ramp[i], b = View3D.Ramp[i + 1];
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));
        }
        public bool Empty { get { return Bars.Count == 0 && Plates.Count == 0 && Faces.Count == 0; } }
    }

    internal sealed class View3D : ElementHost, IFit
    {
        private readonly Viewport3D viewport = new Viewport3D { ClipToBounds = true };
        private readonly Canvas under = new Canvas { IsHitTestVisible = false }, over = new Canvas { IsHitTestVisible = false };
        private readonly PerspectiveCamera camera = new PerspectiveCamera { FieldOfView = 32 };
        private readonly ModelVisual3D solid = new ModelVisual3D(), chosen = new ModelVisual3D(), lights = new ModelVisual3D();
        private readonly System.Windows.Threading.DispatcherTimer rest = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) }; private Point pointer;
        private readonly Border tip; private readonly TextBlock tipText = new TextBlock { FontSize = 12 };
        private readonly int logicalHeight;
        private Scene3 scene = new Scene3();
        private Point3D target; private double distance = 10, yaw = -60, pitch = 26, size = 1; private Rect3D bounds;
        private Point last; private bool drag;
        private readonly Dictionary<GeometryModel3D, List<Bar3>> owner = new Dictionary<GeometryModel3D, List<Bar3>>();
        private readonly Dictionary<GeometryModel3D, List<int>> firstTriangle = new Dictionary<GeometryModel3D, List<int>>();
        private Bar3 hot;

        /// <summary>A member was clicked.</summary>
        public event Action<int> Picked;
        /// <summary>True while Picked runs when Ctrl was held: the member comes to the others.</summary>
        public bool Adding { get; private set; }
        public int Selected { get { return selected.Count == 1 ? one : -1; } set { if (selected.Count == 1 && one == value) return; Mark(value == -1 ? new int[0] : new[] { value }); } }
        private readonly HashSet<int> selected = new HashSet<int>(); private int one = -1;
        /// <summary>Marks members without building the scene again, so it stays quick with thousands of them.</summary>
        public void Mark(IEnumerable<int> ids)
        {
            bool faces = scene.Faces.Exists(f => selected.Contains(f.Id)); selected.Clear(); foreach (int i in ids) { selected.Add(i); one = i; } if (faces || scene.Faces.Exists(f => selected.Contains(f.Id))) Build(); else Choose();
        }
        /// <summary>Draws signs, labels and scale again after a change of the scene's marks; the members stay as they are.</summary>
        public void Again() { Overlay(); }
        /// <summary>Turns to these members and leaves the rest of the scene around them.</summary>
        public void ZoomTo(ICollection<int> ids)
        {
            Rect3D r = Rect3D.Empty; foreach (Bar3 b in scene.Bars) if (ids.Contains(b.Id)) foreach (Point3D p in b.Path) r.Union(p); if (r.IsEmpty) return;
            target = new Point3D(r.X + r.SizeX / 2, r.Y + r.SizeY / 2, r.Z + r.SizeZ / 2); distance = Math.Max(1, Math.Sqrt(r.SizeX * r.SizeX + r.SizeY * r.SizeY + r.SizeZ * r.SizeZ)) / Math.Tan(camera.FieldOfView * Math.PI / 360) * 0.9; Moved = true; Place();
        }

        public View3D(int logicalHeight)
        {
            this.logicalHeight = logicalHeight; Height = Kit.S(logicalHeight); BackColor = Kit.Paper;
            Grid root = new Grid { Background = new LinearGradientBrush(Color.FromRgb(0xF7, 0xF9, 0xFC), Color.FromRgb(0xE9, 0xEE, 0xF4), 90), ClipToBounds = true, SnapsToDevicePixels = true };
            Model3DGroup g = new Model3DGroup();
            g.Children.Add(new AmbientLight(Color.FromRgb(0x96, 0x96, 0x9A)));
            g.Children.Add(new DirectionalLight(Color.FromRgb(0x7E, 0x7E, 0x7A), new Vector3D(-0.4, 0.7, -1)));
            g.Children.Add(new DirectionalLight(Color.FromRgb(0x2E, 0x30, 0x36), new Vector3D(0.9, -0.3, -0.1)));
            lights.Content = g;
            viewport.Camera = camera; viewport.Children.Add(lights); viewport.Children.Add(solid); viewport.Children.Add(chosen); rest.Tick += delegate { rest.Stop(); Hover(pointer); };
            tip = new Border { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x7A, 0x8E)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 5, 8, 5), Child = tipText, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
            root.Children.Add(under); root.Children.Add(viewport); root.Children.Add(over); root.Children.Add(buttons = Views()); root.Children.Add(tip);
            System.Windows.Documents.TextElement.SetFontFamily(root, new FontFamily("Segoe UI"));
            root.MouseDown += OnDown; root.MouseMove += OnMove; root.MouseUp += OnUp; root.MouseWheel += OnWheel;
            root.MouseLeave += delegate { rest.Stop(); tip.Visibility = Visibility.Collapsed; };
            root.SizeChanged += delegate { Fit(); };
            Child = root;
        }

        public int FitHeight(int width) { return Kit.S(logicalHeight); }

        /// <summary>Pictures of the window (DrawToBitmap): the control prints at 96 dpi by itself, whatever the screen has.</summary>
        protected override void OnPrint(System.Windows.Forms.PaintEventArgs e)
        {
            FrameworkElement root = (FrameworkElement)Child; double k = Kit.Scale;
            Size size = new Size(Width / k, Height / k);
            root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout(); Fit(); root.UpdateLayout();
            System.Windows.Media.Imaging.RenderTargetBitmap shot = new System.Windows.Media.Imaging.RenderTargetBitmap(Width, Height, 96 * k, 96 * k, PixelFormats.Pbgra32);
            shot.Render(root);
            System.Windows.Media.Imaging.BmpBitmapEncoder enc = new System.Windows.Media.Imaging.BmpBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
            using (System.IO.MemoryStream m = new System.IO.MemoryStream())
            {
                enc.Save(m); m.Position = 0;
                using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(m)) e.Graphics.DrawImage(b, new System.Drawing.Rectangle(0, 0, Width, Height));
            }
        }

        private readonly FrameworkElement buttons;
        /// <summary>The scene for a report, turned as it is now, without the buttons; also when the window was never shown. Pixels are twice width and height.</summary>
        public System.Drawing.Bitmap Picture(int width = 860, int height = 430)
        {
            using (View3D v = new View3D(height))
            {
                v.Width = width; v.Height = height; v.yaw = yaw; v.pitch = pitch; v.buttons.Visibility = Visibility.Collapsed; FrameworkElement root = (FrameworkElement)v.Child; Size size = new Size(width, height); root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout(); v.Show(scene, false); root.UpdateLayout(); v.Fit(); root.UpdateLayout();
                System.Windows.Media.Imaging.RenderTargetBitmap shot = new System.Windows.Media.Imaging.RenderTargetBitmap(2 * width, 2 * height, 192, 192, PixelFormats.Pbgra32); shot.Render(root); System.Windows.Media.Imaging.BmpBitmapEncoder enc = new System.Windows.Media.Imaging.BmpBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
                using (System.IO.MemoryStream m = new System.IO.MemoryStream()) { enc.Save(m); m.Position = 0; using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(m)) return new System.Drawing.Bitmap(b); }
            }
        }

        public Scene3 Scene { get { return scene; } }

        /// <summary>Shows a scene; keepView leaves the camera where the user put it.</summary>
        public void Show(Scene3 s, bool keepView)
        {
            scene = s ?? new Scene3(); selected.Clear(); one = -1;
            Build();
            if (!keepView) Fit(); else Place();
        }

        // -------------------------------------------------------------- camera

        private StackPanel viewBar;
        private FrameworkElement Views()
        {
            StackPanel p = viewBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0) };
            p.Children.Add(ViewButton("3D", -60, 26)); p.Children.Add(ViewButton("Top", -90, 89.9)); p.Children.Add(ViewButton("Front", -90, 0)); p.Children.Add(ViewButton("Side", 0, 0));
            return p;
        }
        private FrameworkElement ViewButton(string text, double y, double t)
        {
            Border b = new Border { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0xC4, 0xCF, 0xDB)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = text == "3D" ? "3D view" : text + " view" };
            b.Child = new TextBlock { Text = text, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B)) };
            b.MouseDown += delegate(object s, MouseButtonEventArgs e) { yaw = y; pitch = t; Fit(); e.Handled = true; };
            return b;
        }

        private Vector3D Back()
        {
            double a = yaw * Math.PI / 180, b = pitch * Math.PI / 180;
            return new Vector3D(Math.Cos(b) * Math.Cos(a), Math.Cos(b) * Math.Sin(a), Math.Sin(b));
        }

        /// <summary>True when the user turned, moved or zoomed the view since it was last fitted.</summary>
        public bool Moved { get; private set; }

        private void Fit()
        {
            double w = viewport.ActualWidth, h = viewport.ActualHeight;
            if (w < 20 || h < 20) { w = Math.Max(20, Width / Kit.Scale); h = Math.Max(20, Height / Kit.Scale); }
            bounds = Rect3D.Empty; List<Point3D> seen = new List<Point3D>();
            for (int pass = 0; pass < 2 && bounds.IsEmpty; pass++)
            {
                foreach (Bar3 b in scene.Bars) if (pass == 1 || !b.Context) foreach (Point3D p in b.Path) { bounds.Union(p); seen.Add(p); }
                foreach (Plate3 b in scene.Plates) if (pass == 1 || !b.Context) foreach (Point3D p in b.Outline) { bounds.Union(p); seen.Add(p); }
            }
            foreach (Face3 f in scene.Faces) foreach (Point3D p in f.Corners) { bounds.Union(p); seen.Add(p); }
            double longest = 0; foreach (Arrow3 a in scene.Arrows) longest = Math.Max(longest, Math.Abs(a.Length));
            foreach (Arrow3 a in scene.Arrows) { Point3D tail, head; Ends(a, longest, out tail, out head); bounds.Union(tail); bounds.Union(head); seen.Add(tail); seen.Add(head); }
            if (bounds.IsEmpty) bounds = new Rect3D(0, 0, 0, 1, 1, 1);
            Moved = false;
            target = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
            // the middle of what is seen from here, then the smallest distance at which every point lies inside the window, with room for labels
            Vector3D back = Back(), right, up; Axes(back, out right, out up); if (seen.Count == 0) seen.Add(target);
            double r0 = double.MaxValue, r1 = double.MinValue, u0 = double.MaxValue, u1 = double.MinValue;
            foreach (Point3D p in seen) { Vector3D c = p - target; double r = Vector3D.DotProduct(c, right), u = Vector3D.DotProduct(c, up); r0 = Math.Min(r0, r); r1 = Math.Max(r1, r); u0 = Math.Min(u0, u); u1 = Math.Max(u1, u); }
            u1 += 0.12 * (u1 - u0);   // the buttons lie at the top
            target += right * ((r0 + r1) / 2) + up * ((u0 + u1) / 2);
            double tx = Math.Tan(camera.FieldOfView * Math.PI / 360) * 0.80, ty = tx * h / w; distance = 0.5;
            foreach (Point3D p in seen)
            {
                Vector3D c = p - target;
                double z = Vector3D.DotProduct(c, back);
                distance = Math.Max(distance, z + Math.Max(Math.Abs(Vector3D.DotProduct(c, right)) / tx, Math.Abs(Vector3D.DotProduct(c, up)) / ty));
            }
            Place();
        }

        private static void Axes(Vector3D back, out Vector3D right, out Vector3D up)
        {
            right = Vector3D.CrossProduct(new Vector3D(0, 0, 1), back);
            if (right.Length < 1e-9) right = new Vector3D(1, 0, 0);
            right.Normalize(); up = Vector3D.CrossProduct(back, right); up.Normalize();
        }

        private void Place()
        {
            Vector3D back = Back(), right, up; Axes(back, out right, out up);
            camera.Position = target + back * distance; camera.LookDirection = -back; camera.UpDirection = up;
            camera.NearPlaneDistance = Math.Max(0.01, distance / 500); camera.FarPlaneDistance = distance * 20 + size * 10;
            Overlay();
        }

        /// <summary>Window position of a model point; false behind the camera.</summary>
        private bool Project(Point3D p, out Point at)
        {
            Vector3D back = Back(), right, up; Axes(back, out right, out up);
            Vector3D v = p - camera.Position; double z = -Vector3D.DotProduct(v, back);
            double w = viewport.ActualWidth, h = viewport.ActualHeight;
            if (w < 20) { w = Width / Kit.Scale; h = Height / Kit.Scale; }
            double f = w / 2 / Math.Tan(camera.FieldOfView * Math.PI / 360);
            at = new Point(w / 2 + f * Vector3D.DotProduct(v, right) / Math.Max(z, 1e-6), h / 2 - f * Vector3D.DotProduct(v, up) / Math.Max(z, 1e-6));
            return z > camera.NearPlaneDistance;
        }

        private void OnDown(object s, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { Fit(); return; }
            last = e.GetPosition(viewport); drag = false; ((UIElement)s).CaptureMouse();
        }
        private void OnUp(object s, MouseButtonEventArgs e)
        {
            ((UIElement)s).ReleaseMouseCapture();
            if (drag || e.ChangedButton != MouseButton.Left) return;
            Bar3 b = Under(e.GetPosition(viewport));
            if (b == null || b.Context || Picked == null) return; Adding = (Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0; try { Picked(b.Id); } finally { Adding = false; }
        }
        private void OnMove(object s, MouseEventArgs e)
        {
            Point p = e.GetPosition(viewport); Vector d = p - last;
            bool any = e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed;
            if (!any || !((UIElement)s).IsMouseCaptured) { pointer = p; rest.Stop(); rest.Start(); return; }   // looks for the member when the pointer rests, not at every step
            if (!drag && d.Length < 3) return;
            drag = true; last = p; tip.Visibility = Visibility.Collapsed;
            if (e.MiddleButton == MouseButtonState.Pressed || (Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0)
            {
                Vector3D right, up; Axes(Back(), out right, out up);
                double m = distance * 2 * Math.Tan(camera.FieldOfView * Math.PI / 360) / Math.Max(1, viewport.ActualWidth);
                target += right * (-d.X * m) + up * (d.Y * m);
            }
            else { yaw -= d.X * 0.4; pitch = Math.Max(-89.9, Math.Min(89.9, pitch + d.Y * 0.4)); } Moved = true;
            Place();
        }
        private void OnWheel(object s, MouseWheelEventArgs e) { Moved = true; distance = Math.Max(size / 200, Math.Min(size * 50, distance * Math.Pow(0.88, e.Delta / 120.0))); Rethick(); Place(); e.Handled = true; }

        private Bar3 Under(Point p)
        {
            RayMeshGeometry3DHitTestResult hit = VisualTreeHelper.HitTest(viewport, p) as RayMeshGeometry3DHitTestResult;
            GeometryModel3D m = hit == null ? null : hit.ModelHit as GeometryModel3D;
            List<Bar3> bars; if (m == null || !owner.TryGetValue(m, out bars)) return null;
            int i = firstTriangle[m].BinarySearch(hit.VertexIndex1);
            return bars[i >= 0 ? i : ~i - 1];
        }
        private void Hover(Point p)
        {
            Bar3 b = Under(p); hot = b;
            if (b == null || string.IsNullOrEmpty(b.Tip)) { tip.Visibility = Visibility.Collapsed; return; }
            tipText.Text = hot.Tip; tip.Visibility = Visibility.Visible;
            tip.Measure(new Size(400, 400));
            tip.Margin = new Thickness(Math.Min(p.X + 14, Math.Max(0, viewport.ActualWidth - tip.DesiredSize.Width - 4)), Math.Min(p.Y + 14, Math.Max(0, viewport.ActualHeight - tip.DesiredSize.Height - 4)), 0, 0);
        }

        // -------------------------------------------------------------- solids

        internal static readonly Color[] Ramp = { Color.FromRgb(0x2B, 0x3F, 0xC9), Color.FromRgb(0x1E, 0x9B, 0xD8), Color.FromRgb(0x2F, 0xB5, 0x6B), Color.FromRgb(0xE8, 0xC5, 0x2A), Color.FromRgb(0xE8, 0x7A, 0x1E), Color.FromRgb(0xC9, 0x22, 0x1C) };
        private LinearGradientBrush RampBrush(Point a, Point b)
        {
            LinearGradientBrush br = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = a, EndPoint = b };
            if (scene.Paint != null)
            {
                for (int i = 0; i <= 60; i++) br.GradientStops.Add(new GradientStop(scene.Paint(scene.ScaleMin + (scene.ScaleMax - scene.ScaleMin) * i / 60), i / 60.0));
                return br;
            }
            for (int i = 0; i < Ramp.Length; i++) br.GradientStops.Add(new GradientStop(Ramp[i], i / (Ramp.Length - 1.0)));
            return br;
        }

        private static MeshGeometry3D NewMesh() { return new MeshGeometry3D { Positions = new Point3DCollection(), Normals = new Vector3DCollection(), TextureCoordinates = new PointCollection(), TriangleIndices = new Int32Collection() }; }
        private sealed class Batch { public MeshGeometry3D Mesh = NewMesh(); public List<Bar3> Bars = new List<Bar3>(); public List<int> First = new List<int>(); }

        private void Build()
        {
            owner.Clear(); firstTriangle.Clear();
            Rect3D all = Rect3D.Empty;
            foreach (Bar3 b in scene.Bars) if (!b.Context) foreach (Point3D p in b.Path) all.Union(p);
            foreach (Plate3 b in scene.Plates) if (!b.Context) foreach (Point3D p in b.Outline) all.Union(p);
            foreach (Face3 f in scene.Faces) foreach (Point3D p in f.Corners) all.Union(p);
            size = all.IsEmpty ? 1 : Math.Max(0.1, Math.Sqrt(all.SizeX * all.SizeX + all.SizeY * all.SizeY + all.SizeZ * all.SizeZ));

            seen = Seen(); Model3DGroup group = new Model3DGroup();
            Dictionary<Color, Batch> plain = new Dictionary<Color, Batch>(); Batch scale = new Batch();
            foreach (Bar3 b in scene.Bars)
            {
                if (b.Path.Count < 2) continue;
                bool valued = b.Values != null && b.Values.Length == b.Path.Count;
                Color c = b.Colour; double more = 0;
                if (valued)
                {
                    // where members touch or cross, the higher value stands in front instead of flickering through; one value along the member: its exact colour, not the scale as a picture, which blurs when small
                    double low = Lowest(b.Values), high = Highest(b.Values); more = Least(b) * 0.3 * Share(high); if (high - low < 1e-9 || scene.Over != null && low > scene.ScaleMax + 1e-9) { valued = false; c = Exact(high); }
                }
                Batch t = scale;
                if (!valued && !plain.TryGetValue(c, out t)) plain[c] = t = new Batch();
                t.Bars.Add(b); t.First.Add(t.Mesh.Positions.Count);
                double least = Least(b);
                AddBar(t.Mesh, b, Math.Max(b.Context ? 0 : Math.Max(b.Width, b.Least), least) + more, Math.Max(b.Context ? 0 : Math.Max(b.Depth, b.Least), least) + more, valued);
            }
            foreach (Face3 f in scene.Faces)
            {
                if (f.Corners.Length < 3) continue;
                Batch t = scale;
                if (selected.Contains(f.Id) && !plain.TryGetValue(Scene3.Orange, out t))
                    plain[Scene3.Orange] = t = new Batch();
                t.Bars.Add(new Bar3 { Id = f.Id, Tip = f.Tip }); t.First.Add(t.Mesh.Positions.Count);
                Point3D[] c = f.Corners; int last = c.Length > 3 ? 3 : 2; bool own = selected.Contains(f.Id);
                Quad(t.Mesh, c[0], c[1], c[2], c[last], own ? 0 : Share(f.Values[0]), own ? 0 : Share(f.Values[1]));
                if (own) continue;
                PointCollection uv = t.Mesh.TextureCoordinates; int n = uv.Count;
                uv[n - 2] = new Point(Share(f.Values[2]), 0.5); uv[n - 1] = new Point(Share(f.Values[last]), 0.5);
            }
            foreach (KeyValuePair<Color, Batch> kv in plain) Register(group, kv.Value, new SolidColorBrush(kv.Key), true);
            if (scale.Bars.Count > 0) { Corners(scale.Mesh); Register(group, scale, ScaleBrush(), true); }

            double longest = 0; foreach (Arrow3 a in scene.Arrows) longest = Math.Max(longest, Math.Abs(a.Length));
            Dictionary<Color, MeshGeometry3D> arrows = new Dictionary<Color, MeshGeometry3D>();
            foreach (Arrow3 a in scene.Arrows)
            {
                if (a.OnTop) continue;
                MeshGeometry3D m; if (!arrows.TryGetValue(a.Colour, out m)) arrows[a.Colour] = m = NewMesh();
                AddArrow(m, a, longest);
            }
            foreach (KeyValuePair<Color, MeshGeometry3D> kv in arrows) group.Children.Add(Model(kv.Value, new SolidColorBrush(kv.Key), true));

            // see-through plates last, or what lies behind them is not drawn
            Dictionary<Color, MeshGeometry3D> plates = new Dictionary<Color, MeshGeometry3D>();
            foreach (Plate3 p in scene.Plates)
            {
                Color c = Color.FromArgb(p.Alpha, p.Colour.R, p.Colour.G, p.Colour.B); MeshGeometry3D m;
                if (!plates.TryGetValue(c, out m)) plates[c] = m = NewMesh();
                AddPlate(m, p);
            }
            foreach (KeyValuePair<Color, MeshGeometry3D> kv in plates) group.Children.Add(Model(kv.Value, new SolidColorBrush(kv.Key), false));
            solid.Content = group; last2 = null; Choose();
        }

        /// <summary>A member of 100 mm in a 60 m model would be a hair: never thinner than 0.35 % of the model.</summary>
        private double Least(Bar3 b) { return seen * (b.Context ? 0.0015 : 0.0035); }
        /// <summary>What the picture shows across, m: the whole model, or less when zoomed in, so that near members get their own thickness and do not swallow each other.</summary>
        private double seen = 1;
        private double Seen() { return Math.Min(size, Math.Max(size / 60, distance * 0.6)); }
        /// <summary>Draws the members again after zooming far enough, when some of them are drawn thicker than they are.</summary>
        private void Rethick()
        {
            double s = Seen(); if (scene == null || s > seen / 1.35 && s < seen * 1.35 || scene.Faces.Count > 0 || scene.Bars.Count == 0 || scene.Bars.Count > 6000) return; Build();
        }
        private static double Lowest(double[] v) { double r = double.MaxValue; foreach (double x in v) r = Math.Min(r, x); return r; }
        private static double Highest(double[] v) { double r = double.MinValue; foreach (double x in v) r = Math.Max(r, x); return r; }
        /// <summary>The colour of one value in steps of a hundredth of the scale.</summary>
        private Color Exact(double v)
        {
            double r = scene.ScaleMax - scene.ScaleMin; if (scene.Over != null && v > scene.ScaleMax + 1e-9) return scene.Over.Value; if (r <= 1e-12) return scene.At(scene.ScaleMin);
            return scene.At(scene.ScaleMin + r * Math.Round(100 * Math.Max(0, Math.Min(1, (v - scene.ScaleMin) / r))) / 100);
        }
        /// <summary>A triangle without area over the whole picture of the scale: WPF stretches the picture over the part that is used.</summary>
        private static void Corners(MeshGeometry3D m)
        {
            int i = m.Positions.Count; Point3D p = m.Positions[0]; for (int k = 0; k < 3; k++) { m.Positions.Add(p); m.Normals.Add(new Vector3D(0, 0, 1)); m.TriangleIndices.Add(i + k); }
            m.TextureCoordinates.Add(new Point(0, 0)); m.TextureCoordinates.Add(new Point(1, 0)); m.TextureCoordinates.Add(new Point(1, 1));
        }
        /// <summary>The marked members, a little thicker around the others.</summary>
        private void Choose()
        {
            if (selected.Count == 0) { chosen.Content = null; return; } Batch t = new Batch(); double more = seen * 0.0024;
            foreach (Bar3 b in scene.Bars) { if (b.Context || b.Path.Count < 2 || !selected.Contains(b.Id)) continue; t.Bars.Add(b); t.First.Add(t.Mesh.Positions.Count); AddBar(t.Mesh, b, Math.Max(Math.Max(b.Width, b.Least), Least(b)) + more, Math.Max(Math.Max(b.Depth, b.Least), Least(b)) + more, false); }
            if (last2 != null) { owner.Remove(last2); firstTriangle.Remove(last2); last2 = null; } if (t.Bars.Count == 0) { chosen.Content = null; return; }
            Model3DGroup g = new Model3DGroup(); Register(g, t, new SolidColorBrush(Scene3.Orange), true); last2 = (GeometryModel3D)g.Children[0]; chosen.Content = g;
        }
        private GeometryModel3D last2;

        private void Register(Model3DGroup group, Batch t, Brush brush, bool gloss)
        {
            GeometryModel3D m = Model(t.Mesh, brush, gloss); group.Children.Add(m); owner[m] = t.Bars; firstTriangle[m] = t.First;
        }
        private static GeometryModel3D Model(MeshGeometry3D mesh, Brush brush, bool lit)
        {
            if (mesh.CanFreeze && !mesh.IsFrozen) mesh.Freeze(); if (brush.CanFreeze) brush.Freeze(); Material mat = new DiffuseMaterial(brush);
            if (!lit) { MaterialGroup g = new MaterialGroup(); g.Children.Add(mat); mat = g; }
            return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        }

        /// <summary>With a colour for too much, the scale fills the first 95 % of the brush and that colour the rest.</summary>
        private const double Room = 0.95;
        private double Share(double v)
        {
            double r = scene.ScaleMax - scene.ScaleMin; if (r <= 1e-12) return 0.5; double s = (v - scene.ScaleMin) / r; if (scene.Over == null) return Math.Max(0.002, Math.Min(0.998, s));
            return s > 1 + 1e-9 ? 0.98 : Math.Max(0.002, Math.Min(0.999, s)) * Room;
        }
        private Brush ScaleBrush()
        {
            LinearGradientBrush b = RampBrush(new Point(0, 0), new Point(1, 0)); if (scene.Over == null) return b; GradientStopCollection s = new GradientStopCollection(); Color end = b.GradientStops[b.GradientStops.Count - 1].Color;
            foreach (GradientStop g in b.GradientStops) s.Add(new GradientStop(g.Color, g.Offset * Room)); s.Add(new GradientStop(end, Room)); s.Add(new GradientStop(scene.Over.Value, Room + 0.0001)); s.Add(new GradientStop(scene.Over.Value, 1)); b.GradientStops = s; return b;
        }

        private static void Quad(MeshGeometry3D m, Point3D a, Point3D b, Point3D c, Point3D d, double ua, double ub)
        {
            int i = m.Positions.Count;
            m.Positions.Add(a); m.Positions.Add(b); m.Positions.Add(c); m.Positions.Add(d);
            Vector3D n = Vector3D.CrossProduct(b - a, d - a); if (n.Length > 0) n.Normalize();
            for (int k = 0; k < 4; k++) m.Normals.Add(n);
            m.TextureCoordinates.Add(new Point(ua, 0.5)); m.TextureCoordinates.Add(new Point(ub, 0.5)); m.TextureCoordinates.Add(new Point(ub, 0.5)); m.TextureCoordinates.Add(new Point(ua, 0.5));   // the same height everywhere: else the colours blur when the member is small
            foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(i + k);
        }

        private void AddBar(MeshGeometry3D m, Bar3 b, double w, double d, bool valued)
        {
            if (b.Round) { Cone(m, b.Path[0], b.Path[1], w / 2, w / 2); Cone(m, b.Path[1], b.Path[0], w / 2, w / 2); return; }
            int n = b.Path.Count; Point3D[][] ring = new Point3D[n][];
            for (int i = 0; i < n; i++)
            {
                Vector3D x = b.Path[Math.Min(i + 1, n - 1)] - b.Path[Math.Max(i - 1, 0)];
                if (x.Length < 1e-9) x = new Vector3D(1, 0, 0); x.Normalize();
                Vector3D side = Vector3D.CrossProduct(b.Up, x);
                if (side.Length < 1e-3) side = Vector3D.CrossProduct(new Vector3D(1, 0, 0), x);
                if (side.Length < 1e-3) side = Vector3D.CrossProduct(new Vector3D(0, 1, 0), x);
                side.Normalize(); Vector3D up = Vector3D.CrossProduct(x, side);
                Vector3D s = side * (w / 2), u = up * (d / 2); Point3D p = b.Path[i];
                ring[i] = new[] { p + s + u, p - s + u, p - s - u, p + s - u };
            }
            for (int i = 0; i + 1 < n; i++)
            {
                double ua = valued ? Share(b.Values[i]) : 0, ub = valued ? Share(b.Values[i + 1]) : 0;
                for (int k = 0; k < 4; k++) { int q = (k + 1) % 4; Quad(m, ring[i][k], ring[i + 1][k], ring[i + 1][q], ring[i][q], ua, ub); }
            }
            double u0 = valued ? Share(b.Values[0]) : 0, u1 = valued ? Share(b.Values[n - 1]) : 0;
            Quad(m, ring[0][0], ring[0][1], ring[0][2], ring[0][3], u0, u0);
            Quad(m, ring[n - 1][3], ring[n - 1][2], ring[n - 1][1], ring[n - 1][0], u1, u1);
        }

        private static void Cone(MeshGeometry3D m, Point3D a, Point3D b, double ra, double rb)
        {
            Vector3D x = b - a; if (x.Length < 1e-12) return; x.Normalize();
            Vector3D s = Vector3D.CrossProduct(x, Math.Abs(x.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0)); s.Normalize(); Vector3D t = Vector3D.CrossProduct(x, s);
            const int N = 12;
            for (int i = 0; i < N; i++)
            {
                double p = 2 * Math.PI * i / N, q = 2 * Math.PI * (i + 1) / N;
                Vector3D u = s * Math.Cos(p) + t * Math.Sin(p), v = s * Math.Cos(q) + t * Math.Sin(q);
                Quad(m, a + u * ra, b + u * rb, b + v * rb, a + v * ra, 0, 0);
                Quad(m, a, a + v * ra, a + u * ra, a, 0, 0);
            }
        }

        private double ArrowMetres(Arrow3 a, double longest) { return a.Metres > 0 ? a.Metres : size * (a.OnTop ? 0.26 : 0.16) * Math.Max(0.18, longest <= 0 ? 1 : Math.Abs(a.Length) / longest); }
        private void Ends(Arrow3 a, double longest, out Point3D tail, out Point3D head)
        {
            Vector3D d = a.Direction; if (d.Length < 1e-12) d = new Vector3D(0, 0, -1); d.Normalize();
            double len = ArrowMetres(a, longest);
            if (a.Both) { tail = a.At - d * (len / 2); head = a.At + d * (len / 2); }
            else if (a.PointsAt) { tail = a.At - d * len; head = a.At; }
            else { tail = a.At; head = a.At + d * len; }
        }
        private void AddArrow(MeshGeometry3D m, Arrow3 a, double longest)
        {
            Point3D tail, head; Ends(a, longest, out tail, out head);
            Vector3D d = head - tail; double len = d.Length; d.Normalize();
            double r = Math.Min(size * 0.0030, len * 0.06), hl = Math.Min(size * 0.024, len * 0.35), hr = hl * 0.36;
            Cone(m, a.Both ? tail + d * hl : tail, head - d * hl, r, r); Cone(m, head - d * hl, head, hr, 0);
            if (a.Both) Cone(m, tail + d * hl, tail, hr, 0);
            if (a.Moment) Cone(m, head - d * (hl * 1.9), head - d * (hl * 0.9), hr, 0);   // a moment: two heads
        }

        private static void AddPlate(MeshGeometry3D m, Plate3 p)
        {
            List<Point3D> o = p.Outline; if (o.Count < 3) return;
            Vector3D n = new Vector3D();
            for (int i = 0; i < o.Count; i++) { Point3D a = o[i], b = o[(i + 1) % o.Count]; n += new Vector3D((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y)); }
            if (n.Length < 1e-12) return; n.Normalize();
            int first = m.Positions.Count;
            foreach (Point3D q in o) { m.Positions.Add(q); m.Normals.Add(n); m.TextureCoordinates.Add(new Point(0, 0)); }
            // ear clipping in the plane of the outline
            List<int> left = new List<int>(); for (int i = 0; i < o.Count; i++) left.Add(i);
            int guard = o.Count * o.Count;
            while (left.Count > 2 && guard-- > 0)
            {
                bool cut = false;
                for (int i = 0; i < left.Count && !cut; i++)
                {
                    int ia = left[(i + left.Count - 1) % left.Count], ib = left[i], ic = left[(i + 1) % left.Count];
                    double area = Vector3D.DotProduct(Vector3D.CrossProduct(o[ib] - o[ia], o[ic] - o[ib]), n);
                    if (Math.Abs(area) < 1e-12) { left.RemoveAt(i); cut = true; break; }
                    if (area < 0) continue;
                    bool free = true;
                    foreach (int k in left) if (k != ia && k != ib && k != ic && Inside(o[k], o[ia], o[ib], o[ic], n)) { free = false; break; }
                    if (!free) continue;
                    m.TriangleIndices.Add(first + ia); m.TriangleIndices.Add(first + ib); m.TriangleIndices.Add(first + ic); left.RemoveAt(i); cut = true;
                }
                if (!cut) break;
            }
        }
        private static bool Inside(Point3D p, Point3D a, Point3D b, Point3D c, Vector3D n)
        {
            return Vector3D.DotProduct(Vector3D.CrossProduct(b - a, p - a), n) > 1e-12 && Vector3D.DotProduct(Vector3D.CrossProduct(c - b, p - b), n) > 1e-12 && Vector3D.DotProduct(Vector3D.CrossProduct(a - c, p - c), n) > 1e-12;
        }

        // -------------------------------------------------------------- signs and text

        private static Brush B(byte r, byte g, byte b) { SolidColorBrush x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        private static readonly Brush GridLine = B(0xD3, 0xDB, 0xE4), InkBrush = B(0x0E, 0x1A, 0x2B), Plain = B(0x54, 0x61, 0x6F);

        private void Overlay()
        {
            under.Children.Clear(); over.Children.Clear();
            DrawGrid(); DrawPlateEdges();
            double w = viewport.ActualWidth > 20 ? viewport.ActualWidth : Width / Kit.Scale, h = viewport.ActualHeight > 20 ? viewport.ActualHeight : Height / Kit.Scale;
            Point p;
            foreach (Mark3 m in scene.Marks) if (Project(m.At, out p)) DrawMark(m, p);
            List<Rect> taken = new List<Rect>(); if (viewBar != null && viewBar.ActualWidth > 0) taken.Add(new Rect(Math.Max(0, w - viewBar.ActualWidth - 8), 0, viewBar.ActualWidth + 8, viewBar.ActualHeight + 12)); /* no label under the view viewBar */
            double longest = 0; foreach (Arrow3 a in scene.Arrows) longest = Math.Max(longest, Math.Abs(a.Length));
            foreach (Arrow3 a in scene.Arrows) if (a.OnTop) DrawArrow(a, longest);
            foreach (Mark3 m in scene.Marks) if (!string.IsNullOrEmpty(m.Label) && Project(m.At, out p)) Tag(m.Label, p, m.Colour, taken, w, h);
            foreach (Arrow3 a in scene.Arrows)
            {
                if (string.IsNullOrEmpty(a.Label)) continue;
                Point3D tail, head; Ends(a, longest, out tail, out head);
                if (Project(a.PointsAt ? tail : head, out p)) Tag(a.Label, p, a.Colour, taken, w, h);
            }
            DrawAxes(h); DrawKey(w, h); DrawScale(w, h);
        }

        private void DrawGrid()
        {
            if (scene.Empty) return;
            double span = Math.Max(bounds.SizeX, bounds.SizeY) * 1.6 + 1e-6, step = Math.Pow(10, Math.Floor(Math.Log10(span / 5)));
            if (span / step > 25) step *= 5; else if (span / step > 12) step *= 2;
            double z = bounds.Z, x0 = Math.Floor((target.X - span / 2) / step) * step, y0 = Math.Floor((target.Y - span / 2) / step) * step;
            int n = (int)Math.Ceiling(span / step) + 1;
            for (int i = 0; i <= n; i++)
            {
                Segment3(new Point3D(x0 + i * step, y0, z), new Point3D(x0 + i * step, y0 + n * step, z), GridLine, 1, under);
                Segment3(new Point3D(x0, y0 + i * step, z), new Point3D(x0 + n * step, y0 + i * step, z), GridLine, 1, under);
            }
        }
        private void DrawPlateEdges()
        {
            foreach (Plate3 p in scene.Plates)
            {
                Brush b = new SolidColorBrush(Color.FromArgb(p.Context ? (byte)90 : (byte)200, p.Colour.R, p.Colour.G, p.Colour.B));
                for (int i = 0; i < p.Outline.Count; i++) Segment3(p.Outline[i], p.Outline[(i + 1) % p.Outline.Count], b, 1.2, over);
            }
        }
        private void Segment3(Point3D a, Point3D b, Brush brush, double width, Canvas on)
        {
            Point p, q; if (!Project(a, out p) || !Project(b, out q)) return;
            on.Children.Add(new Line { X1 = p.X, Y1 = p.Y, X2 = q.X, Y2 = q.Y, Stroke = brush, StrokeThickness = width });
        }
        private void DrawArrow(Arrow3 a, double longest)
        {
            Point3D tail, head; Ends(a, longest, out tail, out head); Point p, q;
            if (!Project(tail, out p) || !Project(head, out q)) return;
            Vector d = q - p; if (d.Length < 2) return;
            double l = d.Length, h = Math.Min(13, l * 0.6); d.Normalize(); Vector n = new Vector(-d.Y, d.X) * (h * 0.42);
            Brush b = new SolidColorBrush(a.Colour);
            over.Children.Add(new Line { X1 = p.X, Y1 = p.Y, X2 = (q - d * h).X, Y2 = (q - d * h).Y, Stroke = b, StrokeThickness = 3.2 });
            for (int i = 0; i < (a.Moment ? 2 : 1); i++) // a moment: two heads
            {
                Point t = q - d * (h * 0.85 * i);
                over.Children.Add(new Polygon { Points = new PointCollection { t, t - d * h + n, t - d * h - n }, Fill = b });
            }
        }
        private void DrawMark(Mark3 m, Point p)
        {
            Brush c = new SolidColorBrush(m.Colour); double r = m.Sign == Sign3.Dot ? 3.5 : 6.5;
            Shape s;
            if (m.Sign == Sign3.Fixed) s = new Rectangle { Width = 11, Height = 11, Fill = c };
            else if (m.Sign == Sign3.Support) s = new Polygon { Points = new PointCollection { new Point(6.5, 0), new Point(13, 12), new Point(0, 12) }, Fill = c, Width = 13, Height = 12 };
            else s = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = m.Sign == Sign3.Dot ? c : Brushes.White, Stroke = c, StrokeThickness = 2.4 };
            Canvas.SetLeft(s, p.X - s.Width / 2); Canvas.SetTop(s, m.Sign == Sign3.Support ? p.Y : p.Y - s.Height / 2); over.Children.Add(s);
            if (m.Sign == Sign3.Spring)
                over.Children.Add(new Polyline { Points = new PointCollection { new Point(p.X - 3.5, p.Y + 2), new Point(p.X - 1.5, p.Y - 2.5), new Point(p.X + .8, p.Y + 2.5), new Point(p.X + 3.5, p.Y - 2) }, Stroke = c, StrokeThickness = 1.4 });
        }
        private static TextBlock Block(string text, double px, Brush b) { return new TextBlock { Text = text, FontSize = px, Foreground = b }; }
        private void Tag(string text, Point p, Color c, List<Rect> taken, double w, double h)
        {
            Border b = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), BorderBrush = new SolidColorBrush(c), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1), Child = Block(text, 11.5, InkBrush) };
            b.Measure(new Size(400, 100)); Size s = b.DesiredSize;
            // beside the point; where another label already is, the next free place; without one the label stays away
            foreach (Point t in new[] { new Point(p.X + 9, p.Y - s.Height - 4), new Point(p.X - s.Width - 9, p.Y - s.Height - 4), new Point(p.X + 9, p.Y + 5), new Point(p.X - s.Width - 9, p.Y + 5), new Point(p.X - s.Width / 2, p.Y - s.Height - 14) })
            {
                Rect r = new Rect(t, s); bool free = r.Left >= 2 && r.Top >= 2 && r.Right <= w - 2 && r.Bottom <= h - 2;
                foreach (Rect o in taken) if (o.IntersectsWith(r)) free = false;
                if (!free) continue;
                taken.Add(r); Canvas.SetLeft(b, t.X); Canvas.SetTop(b, t.Y); over.Children.Add(b); return;
            }
        }
        private void DrawAxes(double h)
        {
            Vector3D right, up; Axes(Back(), out right, out up); Point o = new Point(34, h - 34);
            string[] name = { "x", "y", "z" }; Vector3D[] axis = { new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1) }; Color[] c = { Scene3.Red, Scene3.Green, Scene3.Blue };
            for (int i = 0; i < 3; i++)
            {
                double x = Vector3D.DotProduct(axis[i], right) * 22, y = -Vector3D.DotProduct(axis[i], up) * 22; Brush b = new SolidColorBrush(c[i]);
                over.Children.Add(new Line { X1 = o.X, Y1 = o.Y, X2 = o.X + x, Y2 = o.Y + y, Stroke = b, StrokeThickness = 2 });
                if (Math.Abs(x) + Math.Abs(y) < 4) continue;
                TextBlock t = Block(name[i], 11, b); Canvas.SetLeft(t, o.X + x * 1.3 - 3); Canvas.SetTop(t, o.Y + y * 1.3 - 8); over.Children.Add(t);
            }
        }
        private void DrawKey(double w, double h)
        {
            if (scene.Key.Count == 0) return;
            WrapPanel row = new WrapPanel { MaxWidth = Math.Max(80, w - 90) };
            foreach (KeyValuePair<Color, string> k in scene.Key)
            {
                StackPanel one = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
                one.Children.Add(new Rectangle { Width = 12, Height = 5, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(k.Key), Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center });
                one.Children.Add(Block(k.Value, 11.5, Plain)); row.Children.Add(one);
            }
            row.Measure(new Size(row.MaxWidth, 200)); Canvas.SetLeft(row, 74); Canvas.SetTop(row, h - row.DesiredSize.Height - 8); over.Children.Add(row);
        }
        private void DrawScale(double w, double h)
        {
            if (string.IsNullOrEmpty(scene.ScaleTitle)) return;
            double top = scene.Over != null ? 58 : 34; const double bar = 150;
            TextBlock t = Block(scene.ScaleTitle, 11.5, InkBrush); Canvas.SetLeft(t, 12); Canvas.SetTop(t, 10); over.Children.Add(t);
            Rectangle r = new Rectangle { Width = 12, Height = bar, RadiusX = 3, RadiusY = 3, Fill = RampBrush(new Point(0, bar), new Point(0, 0)) };
            Canvas.SetLeft(r, 12); Canvas.SetTop(r, top); over.Children.Add(r);
            if (scene.Over != null)
            {
                Rectangle o = new Rectangle { Width = 12, Height = 14, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(scene.Over.Value) }; Canvas.SetLeft(o, 12); Canvas.SetTop(o, 34); over.Children.Add(o);
                TextBlock n = Block(scene.OverName, 11, InkBrush); n.FontWeight = FontWeights.SemiBold; Canvas.SetLeft(n, 30); Canvas.SetTop(n, 33); over.Children.Add(n);
            }
            for (int i = 0; i <= 5; i++)
            {
                double v = scene.ScaleMin + (scene.ScaleMax - scene.ScaleMin) * i / 5;
                TextBlock n = Block(Number(v), 11, Plain); Canvas.SetLeft(n, 30); Canvas.SetTop(n, top + bar * (1 - i / 5.0) - 8); over.Children.Add(n);
            }
            if (!double.IsNaN(scene.Limit) && scene.Limit > scene.ScaleMin && scene.Limit < scene.ScaleMax)
            {
                double y = top + bar * (1 - (scene.Limit - scene.ScaleMin) / (scene.ScaleMax - scene.ScaleMin));
                over.Children.Add(new Line { X1 = 8, X2 = 28, Y1 = y, Y2 = y, Stroke = InkBrush, StrokeThickness = 2 });
            }
        }
        public static string Number(double v)
        {
            double a = Math.Abs(v); if (a < 0.005 && a >= 1e-9) v = 0;   // not "-0.00"
            return v.ToString(a >= 100 ? "0" : a >= 10 ? "0.0" : a < 1e-9 ? "0" : "0.00", CultureInfo.CurrentCulture);
        }
    }
}
