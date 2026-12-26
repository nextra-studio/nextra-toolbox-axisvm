using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// Text-free 16 px toolbar pictograms. Retains AxisVM's magenta transparency key and the existing
    /// engineering line-art style: grey geometry, blue structure and an orange action or force arrow.
    /// Coordinates are integral and anti-aliasing is off, keeping edges legible at native toolbar size.
    /// </summary>
    public static class AddonIcons
    {
        private static readonly Color Blue = Color.FromArgb(0, 102, 180);
        private static readonly Color Orange = Color.FromArgb(216, 103, 18);
        private static readonly Color Geometry = Color.FromArgb(65, 77, 90);

        public static byte[] OneWayLoadPanel() { return ToBmp(Preview("OneWayLoadPanel")); }
        public static byte[] LoadPanelTools() { return ToBmp(Preview("LoadPanelTools")); }
        public static byte[] EndPinAssign() { return ToBmp(Preview("EndPinAssign")); }
        public static byte[] ReactionTransfer() { return ToBmp(Preview("ReactionTransfer")); }
        public static byte[] JoistSection() { return ToBmp(Preview("JoistSection")); }
        public static byte[] PanelFastener() { return ToBmp(Preview("PanelFastener")); }
        public static byte[] WallBrace() { return ToBmp(Preview("WallBrace")); }
        public static byte[] JoistCheck() { return ToBmp(Preview("JoistCheck")); }
        public static byte[] ConnectionCheck() { return ToBmp(Preview("ConnectionCheck")); }
        public static byte[] FloorVibration() { return ToBmp(Preview("FloorVibration")); }
        public static byte[] SectionModifier() { return ToBmp(Preview("SectionModifier")); }
        public static byte[] ConnectionLoadExtractor() { return ToBmp(Preview("ConnectionLoadExtractor")); }
        /// <summary>The same drawing scaled to <paramref name="size"/> px (nearest neighbour), for toolbars with larger buttons.</summary>
        public static byte[] ConnectionLoadExtractor(int size) { return ToBmp(Scale(Preview("ConnectionLoadExtractor"), size), size); }
        public static byte[] RhinoImport() { return ToBmp(Preview("RhinoImport")); }
        public static byte[] Results(int size) { return ToBmp(Scale(Preview("Results"), size), size); }
        public static byte[] Assistant(int size) { return ToBmp(Scale(Preview("Assistant"), size), size); }
        public static byte[] TimberSls() { return ToBmp(Preview("TimberSls")); }
        public static byte[] TimberSls(int size) { return ToBmp(Scale(Preview("TimberSls"), size), size); }

        /// <summary>Native-size bitmap; callers own it. Documentation uses the same drawing code.</summary>
        public static Bitmap Preview(string name)
        {
            Bitmap bitmap = new Bitmap(16, 16, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (Pen blue = new Pen(Blue, 2))
            using (Pen orange = new Pen(Orange, 1))
            using (Pen grey = new Pen(Geometry, 1))
            using (Brush node = new SolidBrush(Blue))
            {
                g.Clear(Color.Magenta);
                g.SmoothingMode = SmoothingMode.None;
                g.PixelOffsetMode = PixelOffsetMode.None;
                switch (name)
                {
                    case "OneWayLoadPanel":
                        // A panel, its two receiving supports and a double-headed span arrow.
                        g.DrawRectangle(grey, 2, 1, 11, 13);
                        g.DrawLine(blue, 2, 2, 13, 2);
                        g.DrawLine(blue, 2, 13, 13, 13);
                        Arrow(g, orange, 8, 10, 8, 5);
                        g.DrawLine(orange, 8, 10, 6, 8);
                        g.DrawLine(orange, 8, 10, 10, 8);
                        break;
                    case "LoadPanelTools":
                        // Two panel regions separated by a diagonal cutting line.
                        g.DrawRectangle(blue, 2, 2, 11, 11);
                        g.DrawLine(orange, 1, 14, 14, 1);
                        g.DrawLine(orange, 2, 14, 14, 2);
                        break;
                    case "EndPinAssign":
                        // Two beam segments meeting at a hollow hinge.
                        g.DrawLine(blue, 1, 8, 5, 8);
                        g.DrawLine(blue, 10, 8, 14, 8);
                        g.DrawEllipse(orange, 5, 5, 5, 5);
                        g.DrawLine(grey, 3, 12, 12, 12);
                        g.DrawLine(grey, 5, 11, 7, 10);
                        g.DrawLine(grey, 10, 11, 9, 10);
                        break;
                    case "ReactionTransfer":
                        // A source beam, downward force, and receiving foundation.
                        g.DrawLine(blue, 2, 2, 13, 2);
                        Arrow(g, orange, 8, 5, 8, 11);
                        g.DrawLine(blue, 2, 13, 13, 13);
                        for (int x = 3; x <= 12; x += 3) g.DrawLine(grey, x, 14, x - 1, 15);
                        break;
                    case "TimberSls":
                        // A beam on two supports with its sagging deflection line below it.
                        g.DrawLine(blue, 1, 4, 14, 4);
                        g.DrawLine(grey, 2, 5, 0, 8);
                        g.DrawLine(grey, 2, 5, 4, 8);
                        g.DrawLine(grey, 13, 5, 11, 8);
                        g.DrawLine(grey, 13, 5, 15, 8);
                        g.DrawLines(orange, new[] { new Point(2, 6), new Point(5, 10), new Point(8, 12), new Point(10, 11), new Point(13, 6) });
                        g.DrawLine(orange, 8, 12, 8, 14);
                        break;
                    case "FloorVibration":
                        // a floor between two walls and the wave of a step on it
                        g.FillRectangle(Brushes.Gray, 0, 9, 2, 7); g.FillRectangle(Brushes.Gray, 14, 9, 2, 7); g.FillRectangle(Brushes.Peru, 0, 8, 16, 2);
                        g.DrawCurve(new Pen(Color.FromArgb(0x1F, 0x55, 0xD6), 1.6f), new[] { new Point(1, 5), new Point(4, 1), new Point(8, 6), new Point(11, 3), new Point(15, 5) });
                        break;
                    case "ConnectionCheck":
                        // a beam on a post, held by two inclined screws
                        g.FillRectangle(Brushes.SaddleBrown, 1, 0, 4, 16); g.FillRectangle(Brushes.Peru, 5, 4, 11, 8);
                        g.DrawLine(new Pen(Color.FromArgb(0x1F, 0x55, 0xD6), 1.6f), 10, 13, 2, 5); g.DrawLine(new Pen(Color.FromArgb(0x1F, 0x55, 0xD6), 1.6f), 10, 3, 2, 11);
                        break;
                    case "JoistCheck":
                        // an I-section and a tick
                        g.FillRectangle(Brushes.Peru, 1, 1, 9, 3); g.FillRectangle(Brushes.Peru, 1, 12, 9, 3); g.FillRectangle(Brushes.Peru, 4, 3, 3, 10);
                        g.DrawLines(new Pen(Color.FromArgb(0x1B, 0x70, 0x40), 2), new[] { new Point(8, 8), new Point(11, 11), new Point(15, 4) });
                        break;
                    case "WallBrace":
                        // studs and rails, and the diagonal that stands for the sheet
                        foreach (int x in new[] { 1, 7, 13 }) g.FillRectangle(Brushes.Peru, x, 1, 2, 14); g.FillRectangle(Brushes.Peru, 1, 1, 14, 2); g.FillRectangle(Brushes.Peru, 1, 13, 14, 2);
                        g.DrawLine(new Pen(Blue, 2), 2, 14, 14, 2);
                        break;
                    case "PanelFastener":
                        // a sheet on two studs, with a row of fasteners
                        g.FillRectangle(Brushes.Peru, 2, 6, 3, 9); g.FillRectangle(Brushes.Peru, 11, 6, 3, 9); g.FillRectangle(new SolidBrush(Blue), 0, 3, 16, 3);
                        g.DrawLine(orange, 3, 0, 3, 9); g.DrawLine(orange, 12, 0, 12, 9);
                        break;
                    case "JoistSection":
                        // I-joist: two broad flanges, a thin web, and the rectangle that stands for it.
                        g.FillRectangle(Brushes.Peru, 1, 1, 8, 3); g.FillRectangle(Brushes.Peru, 1, 12, 8, 3); g.DrawLine(orange, 5, 4, 5, 11);
                        g.DrawRectangle(new Pen(Blue, 1), 11, 1, 4, 13);
                        break;
                    case "SectionModifier":
                        // I section with a double-headed depth dimension beside it.
                        g.DrawLine(blue, 1, 2, 9, 2);
                        g.DrawLine(blue, 5, 3, 5, 12);
                        g.DrawLine(blue, 1, 13, 9, 13);
                        Arrow(g, orange, 13, 11, 13, 4);
                        g.DrawLine(orange, 13, 11, 11, 9);
                        g.DrawLine(orange, 13, 11, 15, 9);
                        break;
                    case "ConnectionLoadExtractor":
                        // Member ends at a connection node; an incoming force arrow identifies loads.
                        g.DrawLine(blue, 1, 11, 10, 11);
                        g.DrawLine(grey, 3, 14, 9, 8);
                        g.FillRectangle(node, 10, 9, 4, 4);
                        Arrow(g, orange, 12, 1, 12, 7);
                        break;
                    case "Results":
                        // A beam with its moment diagram below it, and the value read from it.
                        g.DrawLine(blue, 1, 4, 14, 4);
                        g.DrawLines(grey, new[] { new Point(1, 5), new Point(3, 10), new Point(6, 13), new Point(9, 13), new Point(12, 10), new Point(14, 5) });
                        Arrow(g, orange, 8, 5, 8, 11);
                        break;
                    case "Assistant":
                        // A question in a balloon, about the frame below it.
                        g.DrawRectangle(orange, 1, 1, 13, 6);
                        g.DrawLine(orange, 4, 8, 4, 9);
                        g.DrawLine(orange, 5, 8, 5, 8);
                        foreach (int x in new[] { 4, 7, 10 }) g.FillRectangle(node, x, 4, 2, 1);
                        g.DrawLines(blue, new[] { new Point(8, 15), new Point(8, 11), new Point(14, 11), new Point(14, 15) });
                        break;
                    case "RhinoImport":
                        // A wireframe model entering the target: the standard import metaphor.
                        g.DrawRectangle(grey, 1, 4, 7, 8);
                        g.DrawLine(grey, 1, 4, 4, 1);
                        g.DrawLine(grey, 4, 1, 11, 1);
                        g.DrawLine(grey, 8, 4, 11, 1);
                        g.DrawLine(grey, 11, 1, 11, 5);
                        g.DrawLine(blue, 13, 8, 13, 14);
                        g.DrawLine(blue, 9, 14, 13, 14);
                        Arrow(g, orange, 5, 8, 14, 8);
                        break;
                    default: throw new ArgumentException("Unknown add-on icon", "name");
                }
            }
            return bitmap;
        }

        /// <summary>Nearest-neighbour scale of a 16 px drawing (no blending into the transparent magenta).</summary>
        private static Bitmap Scale(Bitmap source, int size)
        {
            using (source)
            {
                Bitmap result = new Bitmap(size, size, PixelFormat.Format24bppRgb);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++) result.SetPixel(x, y, source.GetPixel(x * 16 / size, y * 16 / size));
                return result;
            }
        }

        /// <summary>One small arrow with an integral, two-pixel head, horizontal or vertical.</summary>
        private static void Arrow(Graphics g, Pen pen, int x1, int y1, int x2, int y2)
        {
            g.DrawLine(pen, x1, y1, x2, y2);
            int dx = Math.Sign(x2 - x1), dy = Math.Sign(y2 - y1);
            g.DrawLine(pen, x2, y2, x2 - 2 * dx + 2 * dy, y2 - 2 * dy - 2 * dx);
            g.DrawLine(pen, x2, y2, x2 - 2 * dx - 2 * dy, y2 - 2 * dy + 2 * dx);
        }

        /// <summary>
        /// Toolbar bytes for AxisVM. AxisVM only accepts the 32 bpp BMP that a plain new Bitmap(16, 16) saves
        /// (what every add-on used before the shared icons); a 24 bpp BMP is rejected and AxisVM shows its default
        /// "+" icon instead. So the 24 bpp drawing is copied pixel for pixel into a 32 bpp bitmap before saving.
        /// </summary>
        private static byte[] ToBmp(Bitmap bitmap, int size = 16)
        {
            using (bitmap)
            using (Bitmap argb = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (MemoryStream stream = new MemoryStream())
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        Color c = bitmap.GetPixel(x, y); // exact copy, alpha 255
                        // The larger result toolbars (Static, ...) ignore the transparent colour and use the alpha
                        // channel instead, so there the magenta background also gets alpha 0 (it stays magenta,
                        // so a colour-keyed toolbar still sees it as transparent)
                        if (size != 16 && c.R == 255 && c.G == 0 && c.B == 255) c = Color.FromArgb(0, 255, 0, 255);
                        argb.SetPixel(x, y, c);
                    }
                argb.Save(stream, ImageFormat.Bmp);
                return stream.ToArray();
            }
        }
    }
}
