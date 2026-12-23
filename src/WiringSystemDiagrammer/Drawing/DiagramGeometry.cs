using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Drawing
{
    internal class RelayLayout
    {
        public RelayPart Relay;
        public RectangleF Bounds;

        /// <summary>接続元から接続先へ向かう方向。左 -1、右 +1。</summary>
        public int Direction;
    }

    internal class ConnectionLayout
    {
        public PointF[] Points;
        public List<RelayLayout> Relays = new List<RelayLayout>();
        public PointF LabelAt;

        /// <summary>経路調整のドラッグ方向。true なら上下。</summary>
        public bool OffsetIsVertical;
    }

    /// <summary>
    /// 機器・接続口・配線経路の座標計算（単位は表示座標）。
    /// コネクタ外観モードは端末の絵が大きいため、行を高くし、機器の間隔も同じ比率以上に広げる。
    /// 保存する機器座標は両モード共通で、切り替えても変化しない。
    /// </summary>
    internal class DiagramGeometry
    {
        public static readonly DiagramGeometry Concept = new DiagramGeometry(DiagramViewMode.Concept, 26, 20, 20, 1f, 1f);
        public static readonly DiagramGeometry Appearance = new DiagramGeometry(DiagramViewMode.Appearance, 52, 60, 46, 1.6f, 2f);

        public const float DeviceWidth = 210;
        public const float HeaderHeight = 50;
        public const float Grid = 10;
        private const float Stub = 16;
        private const float TrunkPitch = 10;

        public readonly DiagramViewMode Mode;
        public readonly float RowHeight;
        public readonly float GlyphWidth;
        public readonly float GlyphHeight;

        /// <summary>機器座標から表示座標への倍率。</summary>
        public readonly float ScaleX;
        public readonly float ScaleY;

        private DiagramGeometry(DiagramViewMode mode, float rowHeight, float glyphWidth, float glyphHeight, float scaleX, float scaleY)
        {
            Mode = mode;
            RowHeight = rowHeight;
            GlyphWidth = glyphWidth;
            GlyphHeight = glyphHeight;
            ScaleX = scaleX;
            ScaleY = scaleY;
        }

        public static DiagramGeometry For(DiagramViewMode mode)
        {
            return mode == DiagramViewMode.Appearance ? Appearance : Concept;
        }

        public RectangleF BoundsOf(Device device)
        {
            var rows = Math.Max(1, Math.Max(
                device.Spec.Ports.Count(p => p.Side == PortSide.Left), device.Spec.Ports.Count(p => p.Side == PortSide.Right)));
            return new RectangleF(device.X * ScaleX, device.Y * ScaleY, DeviceWidth, HeaderHeight + rows * RowHeight + 6);
        }

        public static int DirectionOf(Device device, Port port)
        {
            return device.SideOf(port) == PortSide.Left ? -1 : 1;
        }

        public RectangleF GlyphBounds(Device device, Port port)
        {
            var index = device.Spec.Ports.Where(p => p.Side == port.Side).TakeWhile(p => p.Id != port.Id).Count();
            var body = BoundsOf(device);
            var y = body.Y + HeaderHeight + index * RowHeight + (RowHeight - GlyphHeight) / 2;
            var x = 0 < DirectionOf(device, port) ? body.Right : body.Left - GlyphWidth;
            return new RectangleF(x, y, GlyphWidth, GlyphHeight);
        }

        /// <summary>配線がつながる点。</summary>
        public PointF TipOf(Device device, Port port)
        {
            var r = GlyphBounds(device, port);
            return new PointF(0 < DirectionOf(device, port) ? r.Right : r.Left, r.Top + r.Height / 2);
        }

        /// <summary>配線の経路と中継部品の位置。接続先が見つからないときは null。</summary>
        public ConnectionLayout Layout(Project project, Connection c)
        {
            var from = project.FindDevice(c.FromDevice);
            var to = project.FindDevice(c.ToDevice);
            var fromPort = from == null ? null : from.FindPort(c.FromPort);
            var toPort = to == null ? null : to.FindPort(c.ToPort);
            if (fromPort == null || toPort == null) return null;

            var layout = new ConnectionLayout();
            layout.Points = Route(from, fromPort, to, toPort, c.RouteOffset, layout);
            PlaceRelays(layout, c);
            return layout;
        }

        private PointF[] Route(Device from, Port fromPort, Device to, Port toPort, float offset, ConnectionLayout layout)
        {
            var a = TipOf(from, fromPort);
            var b = TipOf(to, toPort);
            var da = DirectionOf(from, fromPort);
            var db = DirectionOf(to, toPort);
            var siblings = from.Spec.Ports.Where(p => p.Side == fromPort.Side).ToList();
            var index = siblings.FindIndex(p => p.Id == fromPort.Id);
            // 下向きの配線は下の口ほど内側、上向きは上の口ほど内側に縦線を置くと、同じ機器から出る線が交差しない。
            var lane = a.Y < b.Y ? siblings.Count - 1 - index : index;

            if (da != db && 2 * Stub <= (b.X - a.X) * da)
            {
                var trunk = a.X + da * (Stub + lane * TrunkPitch) + offset;
                var low = Math.Min(a.X + da * Stub, b.X - da * Stub);
                var high = Math.Max(a.X + da * Stub, b.X - da * Stub);
                trunk = Math.Max(low, Math.Min(high, trunk));
                return new[] { a, new PointF(trunk, a.Y), new PointF(trunk, b.Y), b };
            }
            if (da == db)
            {
                var edge = 0 < da ? Math.Max(a.X, b.X) : Math.Min(a.X, b.X);
                var trunk = edge + da * (Stub + lane * TrunkPitch) + offset;
                trunk = 0 < da ? Math.Max(edge + Stub, trunk) : Math.Min(edge - Stub, trunk);
                return new[] { a, new PointF(trunk, a.Y), new PointF(trunk, b.Y), b };
            }

            layout.OffsetIsVertical = true;
            var ra = BoundsOf(from);
            var rb = BoundsOf(to);
            float middle;
            if (ra.Bottom + 40 <= rb.Top) middle = (ra.Bottom + rb.Top) / 2;
            else if (rb.Bottom + 40 <= ra.Top) middle = (rb.Bottom + ra.Top) / 2;
            else middle = Math.Max(ra.Bottom, rb.Bottom) + 30;
            middle += lane * TrunkPitch + offset;
            var ax = a.X + da * (Stub + lane * TrunkPitch);
            var bx = b.X + db * Stub;
            return new[] { a, new PointF(ax, a.Y), new PointF(ax, middle), new PointF(bx, middle), new PointF(bx, b.Y), b };
        }

        private void PlaceRelays(ConnectionLayout layout, Connection c)
        {
            var best = 0;
            var bestLength = -1f;
            for (var i = 0; i < layout.Points.Length - 1; i++)
            {
                if (0.01f < Math.Abs(layout.Points[i].Y - layout.Points[i + 1].Y)) continue;
                var length = Math.Abs(layout.Points[i].X - layout.Points[i + 1].X);
                if (bestLength < length)
                {
                    bestLength = length;
                    best = i;
                }
            }
            var s = layout.Points[best];
            var e = layout.Points[best + 1];
            var direction = s.X <= e.X ? 1 : -1;
            layout.LabelAt = new PointF(Math.Min(s.X, e.X) + 4, s.Y);
            if (c.Relays.Count == 0) return;

            const float gap = 12;
            var height = GlyphHeight + 2;
            const float labelSpace = 40;
            var widths = c.Relays.Select(r => r.Spec.Category == PartCategory.RelayCable ? 190f + 2 * GlyphWidth : 130f + 2 * GlyphWidth).ToList();
            var total = widths.Sum() + gap * c.Relays.Count;
            var scale = Math.Max(0.3f, Math.Min(1f, (bestLength - labelSpace) / total));
            // 接続先側へ寄せ、機器がそろっていれば中継部品も縦にそろうようにする。
            var x = e.X - direction * total * scale;
            for (var i = 0; i < c.Relays.Count; i++)
            {
                var width = widths[i] * scale;
                var next = x + direction * width;
                layout.Relays.Add(new RelayLayout
                {
                    Relay = c.Relays[i], Direction = direction,
                    Bounds = new RectangleF(Math.Min(x, next), s.Y - height / 2, width, height)
                });
                x = next + direction * gap * scale;
            }
        }

        public RectangleF ContentBounds(Project project)
        {
            var result = RectangleF.Empty;
            var first = true;
            foreach (var r in project.Devices.Select(d => RectangleF.Inflate(BoundsOf(d), GlyphWidth, 0))
                .Concat(project.Connections.Select(c => Layout(project, c)).Where(l => l != null).Select(l => RectangleF.FromLTRB(
                    l.Points.Min(p => p.X), l.Points.Min(p => p.Y) - GlyphHeight, l.Points.Max(p => p.X), l.Points.Max(p => p.Y) + GlyphHeight))))
            {
                result = first ? r : RectangleF.Union(result, r);
                first = false;
            }
            return result;
        }

        public static float DistanceToPath(PointF[] points, PointF p)
        {
            var best = float.MaxValue;
            for (var i = 0; i < points.Length - 1; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                var dx = b.X - a.X;
                var dy = b.Y - a.Y;
                var lengthSquared = dx * dx + dy * dy;
                var t = lengthSquared <= 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared));
                var ex = p.X - (a.X + t * dx);
                var ey = p.Y - (a.Y + t * dy);
                best = Math.Min(best, (float)Math.Sqrt(ex * ex + ey * ey));
            }
            return best;
        }
    }
}
