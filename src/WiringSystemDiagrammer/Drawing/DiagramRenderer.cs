using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Drawing
{
    /// <summary>系統図の描画。画面・PNG・印刷で共用する。</summary>
    internal class DiagramRenderer : IDisposable
    {
        private readonly Font _tagFont = new Font(Ui.FontName, 14, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _textFont = new Font(Ui.FontName, 11, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _smallFont = new Font(Ui.FontName, 10, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly StringFormat _near = Format(StringAlignment.Near);
        private readonly StringFormat _far = Format(StringAlignment.Far);
        private readonly StringFormat _center = Format(StringAlignment.Center);

        private readonly ConnectorImageStore _images;
        private DiagramGeometry _geometry = DiagramGeometry.Concept;

        public DiagramRenderer(ConnectorImageStore images)
        {
            _images = images;
        }

        public DiagramViewMode Mode
        {
            get { return _geometry.Mode; }
            set { _geometry = DiagramGeometry.For(value); }
        }

        public ISet<string> Selection { get; set; } = new HashSet<string>();

        /// <summary>機器の手配状態を右上の印で表示するか。</summary>
        public bool ShowProcurement { get; set; }

        public void Draw(Graphics g, Project project)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var records = new Dictionary<string, ProcurementStatus>();
            if (ShowProcurement)
                foreach (var r in project.Procurements) records[r.Key] = r.Status;

            var layouts = project.Connections
                .Select(c => new { Connection = c, Layout = _geometry.Layout(project, c) })
                .Where(x => x.Layout != null).ToList();
            foreach (var x in layouts) DrawWire(g, project, x.Connection, x.Layout);
            foreach (var x in layouts) DrawRelays(g, x.Connection, x.Layout, records);
            foreach (var device in project.Devices) DrawDevice(g, device, records);
        }

        public static Color LevelColor(IssueLevel level)
        {
            if (level == IssueLevel.Error) return Color.FromArgb(200, 30, 30);
            return level == IssueLevel.Warning ? Color.FromArgb(205, 120, 0) : Color.FromArgb(60, 80, 105);
        }

        public static Color StatusColor(ProcurementStatus status)
        {
            switch (status)
            {
                case ProcurementStatus.Ordered: return Color.FromArgb(33, 118, 200);
                case ProcurementStatus.PartiallyReceived: return Color.FromArgb(0, 150, 160);
                case ProcurementStatus.Received:
                case ProcurementStatus.Stock: return Color.FromArgb(46, 140, 70);
                case ProcurementStatus.Quoting: return Color.FromArgb(205, 140, 0);
                default: return Color.FromArgb(150, 150, 150);
            }
        }

        private void DrawWire(Graphics g, Project project, Connection c, ConnectionLayout layout)
        {
            var level = ConnectionChecker.Worst(ConnectionChecker.Check(project, c));
            if (Selection.Contains(c.Id))
                using (var halo = new Pen(Color.FromArgb(120, 70, 150, 255), 8) { LineJoin = LineJoin.Round })
                    g.DrawLines(halo, layout.Points);
            using (var pen = new Pen(LevelColor(level), 1.8f) { LineJoin = LineJoin.Round })
            {
                if (level == IssueLevel.Error) pen.DashStyle = DashStyle.Dash;
                g.DrawLines(pen, layout.Points);
            }
            var prefix = level == IssueLevel.Error ? "×" : level == IssueLevel.Warning ? "△" : "";
            using (var brush = new SolidBrush(LevelColor(level)))
                g.DrawString(prefix + c.WireNo, _smallFont, brush, layout.LabelAt.X, layout.LabelAt.Y - 15);
        }

        private void DrawRelays(Graphics g, Connection c, ConnectionLayout layout, IDictionary<string, ProcurementStatus> records)
        {
            foreach (var item in layout.Relays)
            {
                var r = item.Bounds;
                var relay = item.Relay;
                var glyph = Math.Min(_geometry.GlyphWidth, r.Width * 0.3f);
                var left = 0 < item.Direction ? relay.FromEnd : relay.ToEnd;
                var right = 0 < item.Direction ? relay.ToEnd : relay.FromEnd;
                using (var back = new SolidBrush(Color.White)) g.FillRectangle(back, r);
                var body = RectangleF.FromLTRB(r.Left + glyph, r.Top + r.Height / 2 - 8, r.Right - glyph, r.Top + r.Height / 2 + 8);
                var cable = relay.Spec.Category == PartCategory.RelayCable;
                var name = string.IsNullOrWhiteSpace(relay.Spec.Model) ? relay.Spec.Name : relay.Spec.Model;
                using (var brush = new SolidBrush(cable ? Color.FromArgb(70, 82, 98) : Color.FromArgb(225, 230, 237)))
                    g.FillRectangle(brush, body);
                using (var pen = new Pen(Color.FromArgb(70, 82, 98))) g.DrawRectangle(pen, body.X, body.Y, body.Width, body.Height);
                // 隣の行と重ならないよう、型式と長さは部品の本体内に描く。長さは省略されない位置に置く。
                var lengthWidth = relay.Spec.LengthText == "" ? 0f : Math.Min(34f, body.Width * 0.4f);
                g.DrawString(name, _smallFont, cable ? Brushes.White : Brushes.Black,
                    new RectangleF(body.X, body.Y, body.Width - lengthWidth, body.Height), _center);
                if (0 < lengthWidth)
                    g.DrawString(relay.Spec.LengthText, _smallFont, Brushes.Gold,
                        new RectangleF(body.Right - lengthWidth, body.Y, lengthWidth, body.Height), _center);
                DrawEnd(g, left, new RectangleF(r.Left, r.Top, glyph, r.Height), -1);
                DrawEnd(g, right, new RectangleF(r.Right - glyph, r.Top, glyph, r.Height), 1);
                DrawStatusDot(g, relay.Spec, records, body.Right - 5, body.Top - 6);
            }
        }

        private void DrawDevice(Graphics g, Device device, IDictionary<string, ProcurementStatus> records)
        {
            var b = _geometry.BoundsOf(device);
            var color = DeviceSymbol.ColorOf(device.Spec.Category);
            if (Selection.Contains(device.Id))
                using (var halo = new Pen(Color.FromArgb(120, 70, 150, 255), 8)) g.DrawRectangle(halo, b.X, b.Y, b.Width, b.Height);
            g.FillRectangle(Brushes.White, b);
            using (var header = new SolidBrush(Color.FromArgb(28, color)))
                g.FillRectangle(header, b.X, b.Y, b.Width, DiagramGeometry.HeaderHeight - 4);
            using (var pen = new Pen(color, device.Spec.IsHost ? 2.4f : 1.4f)) g.DrawRectangle(pen, b.X, b.Y, b.Width, b.Height);

            DeviceSymbol.Draw(g, device.Spec.Category, new RectangleF(b.X + 6, b.Y + 6, 34, 34));
            using (var brush = new SolidBrush(color))
                g.DrawString(device.Tag, _tagFont, brush, new RectangleF(b.X + 45, b.Y + 2, 72, 18), _near);
            if (!string.IsNullOrEmpty(device.Location))
                g.DrawString(device.Location, _smallFont, Brushes.DimGray, new RectangleF(b.X + 116, b.Y + 3, b.Width - 134, 16), _far);
            g.DrawString(device.Spec.Name, _textFont, Brushes.Black, new RectangleF(b.X + 45, b.Y + 18, b.Width - 48, 15), _near);
            g.DrawString(device.Spec.Model, _smallFont, Brushes.DimGray, new RectangleF(b.X + 45, b.Y + 31, b.Width - 48, 14), _near);
            DrawStatusDot(g, device.Spec, records, b.Right - 14, b.Y + 5);

            var bothSides = device.Spec.Ports.Select(p => p.Side).Distinct().Skip(1).Any();
            foreach (var port in device.Spec.Ports)
            {
                var glyph = _geometry.GlyphBounds(device, port);
                var direction = DiagramGeometry.DirectionOf(device, port);
                DrawEnd(g, port.End, glyph, direction);
                var middle = glyph.Y + glyph.Height / 2;
                var width = bothSides ? b.Width / 2 - 6 : b.Width - 10;
                var x = 0 < direction ? b.Right - width - 4 : b.X + 4;
                var format = 0 < direction ? _far : _near;
                g.DrawString(port.Name, _textFont, Brushes.Black, new RectangleF(x, middle - 13, width, 14), format);
                g.DrawString(port.End.Summary, _smallFont, Brushes.DimGray, new RectangleF(x, middle - 1, width, 13), format);
            }
        }

        private void DrawEnd(Graphics g, Termination end, RectangleF bounds, int direction)
        {
            if (Mode == DiagramViewMode.Appearance) ConnectorPicture.Draw(g, _images, end, bounds, direction);
            else ShapeGlyph.Draw(g, end, bounds, direction);
        }

        private void DrawStatusDot(Graphics g, CatalogItem part, IDictionary<string, ProcurementStatus> records, float x, float y)
        {
            if (!ShowProcurement || !part.IncludeInParts) return;
            ProcurementStatus status;
            if (!records.TryGetValue(PartsList.KeyOf(part), out status)) status = ProcurementStatus.NotOrdered;
            using (var brush = new SolidBrush(StatusColor(status))) g.FillEllipse(brush, x, y, 9, 9);
            g.DrawEllipse(Pens.White, x, y, 9, 9);
        }

        private static StringFormat Format(StringAlignment alignment)
        {
            return new StringFormat(StringFormatFlags.NoWrap)
            {
                Alignment = alignment, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter
            };
        }

        public void Dispose()
        {
            _tagFont.Dispose();
            _textFont.Dispose();
            _smallFont.Dispose();
            _near.Dispose();
            _far.Dispose();
            _center.Dispose();
        }
    }
}
