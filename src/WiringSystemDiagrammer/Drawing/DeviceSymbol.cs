using System.Drawing;
using System.Drawing.Drawing2D;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Drawing
{
    /// <summary>機器区分ごとの略図と基調色。</summary>
    internal static class DeviceSymbol
    {
        public static Color ColorOf(PartCategory category)
        {
            switch (category)
            {
                case PartCategory.Panel:
                case PartCategory.RelayBox: return Color.FromArgb(52, 73, 94);
                case PartCategory.Remote: return Color.FromArgb(41, 98, 155);
                case PartCategory.Sensor: return Color.FromArgb(0, 121, 107);
                case PartCategory.Motor:
                case PartCategory.Actuator: return Color.FromArgb(104, 78, 148);
                case PartCategory.DoorSwitch:
                case PartCategory.DoorLock:
                case PartCategory.LightCurtain: return Color.FromArgb(168, 110, 0);
                case PartCategory.SignalLight:
                case PartCategory.Buzzer: return Color.FromArgb(170, 60, 60);
                default: return Color.FromArgb(96, 104, 112);
            }
        }

        public static void Draw(Graphics g, PartCategory category, RectangleF b)
        {
            var color = ColorOf(category);
            var state = g.Save();
            g.TranslateTransform(b.X, b.Y);
            g.ScaleTransform(b.Width / 32f, b.Height / 32f);
            using (var pen = new Pen(color, 2f) { LineJoin = LineJoin.Round })
            using (var fill = new SolidBrush(Color.FromArgb(50, color)))
            using (var solid = new SolidBrush(color))
            {
                switch (category)
                {
                    case PartCategory.Panel:
                        Box(g, pen, fill, 5, 2, 22, 28);
                        g.DrawLine(pen, 16, 2, 16, 30);
                        g.FillRectangle(solid, 12, 14, 2, 5);
                        g.FillRectangle(solid, 18, 14, 2, 5);
                        break;
                    case PartCategory.RelayBox:
                        Box(g, pen, fill, 2, 3, 28, 26);
                        for (var y = 7; y <= 21; y += 7)
                        {
                            g.FillRectangle(solid, 6, y, 5, 4);
                            g.FillRectangle(solid, 21, y, 5, 4);
                            g.DrawLine(pen, 11, y + 2, 21, y + 2);
                        }
                        break;
                    case PartCategory.Remote:
                        Box(g, pen, fill, 2, 7, 28, 18);
                        for (var i = 0; i < 4; i++) g.FillEllipse(solid, 5 + i * 6, 17, 4, 4);
                        g.DrawLine(pen, 5, 12, 18, 12);
                        break;
                    case PartCategory.Sensor:
                        Box(g, pen, fill, 2, 10, 16, 12);
                        g.DrawArc(pen, 15, 10, 8, 12, -70, 140);
                        g.DrawArc(pen, 17, 6, 12, 20, -70, 140);
                        break;
                    case PartCategory.Motor:
                        g.FillEllipse(fill, 3, 3, 26, 26);
                        g.DrawEllipse(pen, 3, 3, 26, 26);
                        g.DrawLines(pen, new[] { new PointF(10, 22), new PointF(10, 10), new PointF(16, 18), new PointF(22, 10), new PointF(22, 22) });
                        break;
                    case PartCategory.Actuator:
                        Box(g, pen, fill, 2, 9, 18, 14);
                        g.DrawLine(pen, 12, 9, 12, 23);
                        g.DrawLine(pen, 12, 16, 30, 16);
                        break;
                    case PartCategory.DoorSwitch:
                        Box(g, pen, fill, 3, 8, 13, 18);
                        g.DrawLines(pen, new[] { new PointF(29, 6), new PointF(29, 26) });
                        g.DrawLine(pen, 17, 14, 29, 14);
                        break;
                    case PartCategory.DoorLock:
                        Box(g, pen, fill, 6, 14, 20, 15);
                        g.DrawArc(pen, 10, 3, 12, 18, 180, 180);
                        g.FillEllipse(solid, 14, 19, 4, 4);
                        break;
                    case PartCategory.LightCurtain:
                        Box(g, pen, fill, 2, 2, 6, 28);
                        Box(g, pen, fill, 24, 2, 6, 28);
                        using (var beam = new Pen(color, 1f) { DashStyle = DashStyle.Dash })
                            for (var y = 6; y <= 26; y += 5) g.DrawLine(beam, 9, y, 23, y);
                        break;
                    case PartCategory.SignalLight:
                        g.FillRectangle(Brushes.IndianRed, 10, 2, 12, 7);
                        g.FillRectangle(Brushes.Goldenrod, 10, 9, 12, 7);
                        g.FillRectangle(Brushes.SeaGreen, 10, 16, 12, 7);
                        g.DrawRectangle(pen, 10, 2, 12, 21);
                        g.DrawLine(pen, 16, 23, 16, 29);
                        g.DrawLine(pen, 10, 29, 22, 29);
                        break;
                    case PartCategory.Buzzer:
                        using (var path = new GraphicsPath())
                        {
                            path.AddPolygon(new[]
                            {
                                new PointF(3, 12), new PointF(9, 12), new PointF(17, 5), new PointF(17, 27),
                                new PointF(9, 20), new PointF(3, 20)
                            });
                            g.FillPath(fill, path);
                            g.DrawPath(pen, path);
                        }
                        g.DrawArc(pen, 15, 10, 9, 12, -60, 120);
                        g.DrawArc(pen, 15, 5, 15, 22, -60, 120);
                        break;
                    case PartCategory.Branch:
                        g.DrawLines(pen, new[] { new PointF(8, 8), new PointF(16, 16), new PointF(8, 24) });
                        g.DrawLine(pen, 16, 16, 24, 16);
                        g.FillEllipse(solid, 2, 3, 9, 9);
                        g.FillEllipse(solid, 2, 20, 9, 9);
                        g.FillEllipse(solid, 21, 11, 10, 10);
                        break;
                    case PartCategory.RelayCable:
                        g.DrawBezier(pen, 6, 16, 12, 2, 20, 30, 26, 16);
                        g.FillEllipse(solid, 1, 12, 8, 8);
                        g.FillEllipse(solid, 23, 12, 8, 8);
                        break;
                    case PartCategory.RelayConnector:
                        Box(g, pen, fill, 3, 8, 11, 16);
                        Box(g, pen, fill, 18, 8, 11, 16);
                        break;
                    default:
                        Box(g, pen, fill, 4, 4, 24, 24);
                        break;
                }
            }
            g.Restore(state);
        }

        private static void Box(Graphics g, Pen pen, Brush fill, float x, float y, float w, float h)
        {
            g.FillRectangle(fill, x, y, w, h);
            g.DrawRectangle(pen, x, y, w, h);
        }
    }
}
