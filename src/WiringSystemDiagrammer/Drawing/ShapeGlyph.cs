using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Drawing
{
    /// <summary>
    /// 端末形状（コネクタ正面・バラ線・端子台）の略図。
    /// オスはピンを塗りつぶし、メスは白抜きで表す。ピン配置は極数を示す略図で、実際のピン番号配置ではない。
    /// </summary>
    internal static class ShapeGlyph
    {
        private static readonly Color Body = Color.FromArgb(55, 71, 90);
        private static readonly Color MaleFace = Color.FromArgb(214, 228, 245);
        private static readonly Color FemaleFace = Color.FromArgb(84, 100, 122);
        private static readonly Color[] Strands =
        {
            Color.FromArgb(121, 85, 72), Color.FromArgb(120, 144, 156), Color.FromArgb(30, 100, 200),
            Color.FromArgb(40, 40, 40), Color.FromArgb(230, 140, 0)
        };

        /// <param name="direction">バラ線の先端が向く方向。左 -1、右 +1。</param>
        public static void Draw(Graphics g, Termination end, RectangleF bounds, int direction)
        {
            var size = Math.Min(bounds.Width, bounds.Height);
            var r = new RectangleF(bounds.X + (bounds.Width - size) / 2, bounds.Y + (bounds.Height - size) / 2, size, size);
            if (end.Kind == TerminationKind.LooseWire) DrawLoose(g, end.Pins, r, direction);
            else if (end.Kind == TerminationKind.Terminal) DrawTerminal(g, r);
            else DrawConnector(g, end, r);
        }

        private static void DrawLoose(Graphics g, int cores, RectangleF r, int direction)
        {
            var count = Math.Max(2, Math.Min(5, cores <= 0 ? 3 : cores));
            var root = 0 < direction ? r.Left : r.Right;
            var tip = 0 < direction ? r.Right : r.Left;
            var mid = r.Top + r.Height / 2;
            var strip = r.Width * 0.22f * direction;
            for (var i = 0; i < count; i++)
            {
                var y = r.Top + r.Height * (0.1f + 0.8f * i / (count - 1));
                using (var pen = new Pen(Strands[i % Strands.Length], r.Width * 0.09f))
                {
                    var knee = root + (tip - root) * 0.45f;
                    g.DrawLines(pen, new[] { new PointF(root, mid), new PointF(knee, y), new PointF(tip - strip, y) });
                }
                using (var pen = new Pen(Color.FromArgb(200, 120, 50), r.Width * 0.05f))
                    g.DrawLine(pen, tip - strip, y, tip, y);
            }
        }

        private static void DrawTerminal(Graphics g, RectangleF r)
        {
            var box = RectangleF.Inflate(r, -r.Width * 0.08f, -r.Height * 0.08f);
            using (var brush = new SolidBrush(Color.FromArgb(222, 226, 214))) g.FillRectangle(brush, box);
            using (var pen = new Pen(Body, r.Width * 0.06f))
            {
                g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                var screw = RectangleF.Inflate(box, -box.Width * 0.2f, -box.Height * 0.2f);
                g.FillEllipse(Brushes.White, screw);
                g.DrawEllipse(pen, screw);
                g.DrawLine(pen, screw.X + screw.Width * 0.2f, screw.Bottom - screw.Height * 0.2f,
                    screw.Right - screw.Width * 0.2f, screw.Y + screw.Height * 0.2f);
            }
        }

        private static void DrawConnector(Graphics g, Termination end, RectangleF r)
        {
            var male = end.Gender != ConnectorGender.Female;
            using (var pen = new Pen(Body, r.Width * 0.07f))
            using (var face = new SolidBrush(male ? MaleFace : FemaleFace))
            using (var path = Outline(end.Shape, RectangleF.Inflate(r, -r.Width * 0.05f, -r.Height * 0.05f)))
            {
                g.FillPath(face, path);
                g.DrawPath(pen, path);
            }
            var pins = end.Pins <= 0 ? 4 : end.Pins;
            switch (end.Shape)
            {
                case ConnectorShape.M8:
                case ConnectorShape.M12:
                case ConnectorShape.Inch78:
                case ConnectorShape.MetalCircular:
                    RingPins(g, r, pins, male);
                    break;
                case ConnectorShape.Rj45:
                    GridPins(g, new RectangleF(r.X + r.Width * 0.18f, r.Y + r.Height * 0.36f, r.Width * 0.64f, r.Height * 0.2f), Math.Min(pins, 8), 1, male);
                    break;
                default:
                    GridPins(g, RectangleF.Inflate(r, -r.Width * 0.22f, -r.Height * 0.3f), Math.Min(pins, 10), pins <= 3 ? 1 : 2, male);
                    break;
            }
        }

        private static GraphicsPath Outline(ConnectorShape shape, RectangleF r)
        {
            var path = new GraphicsPath();
            switch (shape)
            {
                case ConnectorShape.M8:
                    path.AddEllipse(RectangleF.Inflate(r, -r.Width * 0.1f, -r.Height * 0.1f));
                    break;
                case ConnectorShape.M12:
                case ConnectorShape.Inch78:
                case ConnectorShape.MetalCircular:
                    path.AddEllipse(r);
                    break;
                case ConnectorShape.DSub:
                    path.AddPolygon(new[]
                    {
                        new PointF(r.X, r.Y + r.Height * 0.2f), new PointF(r.Right, r.Y + r.Height * 0.2f),
                        new PointF(r.Right - r.Width * 0.12f, r.Bottom - r.Height * 0.2f),
                        new PointF(r.X + r.Width * 0.12f, r.Bottom - r.Height * 0.2f)
                    });
                    break;
                case ConnectorShape.Rj45:
                    path.AddPolygon(new[]
                    {
                        new PointF(r.X, r.Y + r.Height * 0.2f), new PointF(r.Right, r.Y + r.Height * 0.2f),
                        new PointF(r.Right, r.Y + r.Height * 0.7f), new PointF(r.X + r.Width * 0.7f, r.Y + r.Height * 0.7f),
                        new PointF(r.X + r.Width * 0.7f, r.Y + r.Height * 0.9f), new PointF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.9f),
                        new PointF(r.X + r.Width * 0.3f, r.Y + r.Height * 0.7f), new PointF(r.X, r.Y + r.Height * 0.7f)
                    });
                    break;
                default:
                    path.AddRectangle(new RectangleF(r.X, r.Y + r.Height * 0.12f, r.Width, r.Height * 0.76f));
                    break;
            }
            return path;
        }

        private static void RingPins(Graphics g, RectangleF r, int pins, bool male)
        {
            // 5 極、7 極以上は中心に 1 極置く。
            var center = pins == 5 || 7 <= pins ? 1 : 0;
            var ring = Math.Min(pins - center, 12);
            var c = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
            var size = r.Width * (8 < ring ? 0.1f : 0.14f);
            for (var i = 0; i < ring; i++)
            {
                var angle = 2 * Math.PI * i / ring - Math.PI * 0.75;
                Pin(g, c.X + (float)Math.Cos(angle) * r.Width * 0.27f, c.Y + (float)Math.Sin(angle) * r.Width * 0.27f, size, male);
            }
            if (center == 1) Pin(g, c.X, c.Y, size, male);
        }

        private static void GridPins(Graphics g, RectangleF r, int pins, int rows, bool male)
        {
            var columns = (pins + rows - 1) / rows;
            var size = Math.Min(r.Width / columns * 0.7f, r.Height / rows * 0.8f);
            for (var i = 0; i < pins; i++)
            {
                var row = i / columns;
                Pin(g, r.X + r.Width * (i % columns + 0.5f) / columns, r.Y + r.Height * (row + 0.5f) / rows, size, male);
            }
        }

        private static void Pin(Graphics g, float x, float y, float size, bool male)
        {
            var r = new RectangleF(x - size / 2, y - size / 2, size, size);
            if (male)
            {
                using (var brush = new SolidBrush(Color.FromArgb(176, 122, 20))) g.FillEllipse(brush, r);
            }
            else g.FillEllipse(Brushes.White, r);
        }
    }
}
