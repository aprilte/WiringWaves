using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>系統図の編集面。</summary>
    internal class DiagramCanvas : Control
    {
        /// <summary>パレットからのドラッグで渡すデータ形式（中身はカタログ登録番号）。</summary>
        public const string DragFormat = "WiringSystemDiagrammer.CatalogId";

        private enum Mode { None, Pan, Move, Band, Wire, Route }

        private const float MinZoom = 0.15f;
        private const float MaxZoom = 4f;

        private readonly ProjectDocument _document;
        private readonly DiagramRenderer _renderer;
        private readonly HashSet<string> _selection = new HashSet<string>();
        private readonly Dictionary<string, PointF> _moveOrigin = new Dictionary<string, PointF>();
        private Mode _mode;
        private Point _downAt;
        private Point _lastAt;
        private PointF _origin = new PointF(20, 20);
        private float _zoom = 1f;
        private float _routeOrigin;
        private bool _moved;
        private Device _wireDevice;
        private Port _wirePort;

        public DiagramCanvas(ProjectDocument document, ConnectorImageStore images)
        {
            _document = document;
            _renderer = new DiagramRenderer(images);
            images.Changed += (s, e) => Invalidate();
            _renderer.Selection = _selection;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            AllowDrop = true;
            TabStop = true;
            _document.Changed += (s, e) => OnDocumentChanged();
        }

        public Func<string, CatalogItem> FindCatalogItem { get; set; }
        public event EventHandler SelectionChanged;
        public event EventHandler ItemActivated;
        public event Action<string> Status;

        /// <summary>カタログから機器を 1 台配置した。</summary>
        public event Action<Device> DevicePlaced;

        public bool ShowProcurement
        {
            get { return _renderer.ShowProcurement; }
            set { _renderer.ShowProcurement = value; Invalidate(); }
        }

        /// <summary>表示モード。切り替えると全体表示に戻す。</summary>
        public DiagramViewMode ViewMode
        {
            get { return _renderer.Mode; }
            set
            {
                if (_renderer.Mode == value) return;
                CancelDrag();
                _renderer.Mode = value;
                ZoomToFit();
            }
        }

        private DiagramGeometry Geometry { get { return DiagramGeometry.For(_renderer.Mode); } }

        public float Zoom { get { return _zoom; } }

        public Device SelectedDevice
        {
            get { return _selection.Count == 1 ? _document.Project.FindDevice(_selection.First()) : null; }
        }

        public Connection SelectedConnection
        {
            get { return _selection.Count == 1 ? _document.Project.FindConnection(_selection.First()) : null; }
        }

        public void Select(IEnumerable<string> ids)
        {
            _selection.Clear();
            _selection.UnionWith(ids);
            RaiseSelection();
        }

        public void SelectAll()
        {
            Select(_document.Project.Devices.Select(d => d.Id).Concat(_document.Project.Connections.Select(c => c.Id)));
        }

        public void ZoomToFit()
        {
            var content = RectangleF.Inflate(Geometry.ContentBounds(_document.Project), 20, 20);
            if (_document.Project.Devices.Count == 0 || Width <= 0 || Height <= 0)
            {
                _zoom = 1f;
                _origin = new PointF(20, 20);
            }
            else
            {
                _zoom = Math.Max(MinZoom, Math.Min(1.5f, Math.Min(Width / content.Width, Height / content.Height)));
                _origin = new PointF((Width - content.Width * _zoom) / 2 - content.X * _zoom,
                    (Height - content.Height * _zoom) / 2 - content.Y * _zoom);
            }
            Invalidate();
        }

        public void ZoomAt(Point p, float factor)
        {
            var world = ToWorld(p);
            _zoom = Math.Max(MinZoom, Math.Min(MaxZoom, _zoom * factor));
            _origin = new PointF(p.X - world.X * _zoom, p.Y - world.Y * _zoom);
            Invalidate();
            Say("表示倍率 " + (_zoom * 100).ToString("0") + "%");
        }

        /// <summary>カタログ品目を追加する。中継部品は配線の上へ、その他は図面へ配置する。</summary>
        public void AddItem(CatalogItem item, Point? client)
        {
            var project = _document.Project;
            if (item.IsRelay)
            {
                var connection = client == null ? SelectedConnection : HitConnection(ToWorld(client.Value));
                if (connection == null)
                {
                    Say("中継部品は配線の上へドロップするか、配線を選択してから追加してください。");
                    return;
                }
                ConnectionChecker.InsertRelay(project, connection, item);
                Select(new[] { connection.Id });
                _document.Commit();
                return;
            }
            var at = ToWorld(client ?? new Point(Width / 2, Height / 2));
            var x = Snap((at.X - DiagramGeometry.DeviceWidth / 2) / Geometry.ScaleX);
            var y = Snap((at.Y - DiagramGeometry.HeaderHeight / 2) / Geometry.ScaleY);
            // 同じ位置へ続けて追加しても重ならないよう下へずらす。
            while (client == null && project.Devices.Any(d => Math.Abs(d.X - x) < 5 && Math.Abs(d.Y - y) < 5)) y += 100;
            var device = project.AddDevice(item, x, y);
            Select(new[] { device.Id });
            _document.Commit();
            if (DevicePlaced != null) DevicePlaced(device);
        }

        public void DeleteSelection()
        {
            if (_selection.Count == 0) return;
            var project = _document.Project;
            foreach (var id in _selection.ToList())
            {
                project.RemoveDevice(id);
                project.Connections.RemoveAll(c => c.Id == id);
            }
            _document.Commit();
        }

        public void DuplicateSelection()
        {
            var copies = _document.Project.Duplicate(_selection, 40, 40);
            if (copies.Count == 0) return;
            Select(copies.Select(d => d.Id));
            _document.Commit();
        }

        public void MirrorSelection()
        {
            var devices = _document.Project.Devices.Where(d => _selection.Contains(d.Id)).ToList();
            foreach (var d in devices) d.Mirrored = !d.Mirrored;
            if (0 < devices.Count) _document.Commit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            DrawGrid(g);
            g.TranslateTransform(_origin.X, _origin.Y);
            g.ScaleTransform(_zoom, _zoom);
            _renderer.Draw(g, _document.Project);
            if (_mode == Mode.Wire) DrawPendingWire(g);
            g.ResetTransform();

            if (_mode == Mode.Band)
            {
                var r = BandBounds();
                using (var brush = new SolidBrush(Color.FromArgb(40, 70, 150, 255))) g.FillRectangle(brush, r);
                g.DrawRectangle(Pens.SteelBlue, r);
            }
            if (_document.Project.Devices.Count == 0)
                TextRenderer.DrawText(g, "左のカタログから制御盤をドラッグして配置してください\n接続口から接続口へドラッグすると配線できます",
                    Ui.Font, ClientRectangle, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            _downAt = _lastAt = e.Location;
            _moved = false;
            if (e.Button == MouseButtons.Middle || e.Button == MouseButtons.Right)
            {
                _mode = Mode.Pan;
                Cursor = Cursors.SizeAll;
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            var world = ToWorld(e.Location);
            var toggle = (ModifierKeys & Keys.Control) != 0;
            if (HitPort(world, out _wireDevice, out _wirePort))
            {
                _mode = Mode.Wire;
                Say(_wireDevice.Tag + " / " + _wirePort.Name + "（" + _wirePort.End.Summary + "）から接続先の接続口へドラッグしてください。");
                return;
            }
            var device = HitDevice(world);
            var connection = device == null ? HitConnection(world) : null;
            var id = device != null ? device.Id : connection != null ? connection.Id : null;
            if (id == null)
            {
                if (!toggle) Select(new string[0]);
                _mode = Mode.Band;
                return;
            }
            if (toggle)
            {
                if (!_selection.Remove(id)) _selection.Add(id);
                RaiseSelection();
                return;
            }
            if (!_selection.Contains(id)) Select(new[] { id });
            if (device != null)
            {
                _mode = Mode.Move;
                _moveOrigin.Clear();
                foreach (var d in _document.Project.Devices.Where(d => _selection.Contains(d.Id)))
                    _moveOrigin[d.Id] = new PointF(d.X, d.Y);
            }
            else
            {
                _mode = Mode.Route;
                _routeOrigin = connection.RouteOffset;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_mode == Mode.None)
            {
                Device device;
                Port port;
                Cursor = HitPort(ToWorld(e.Location), out device, out port) ? Cursors.Cross : Cursors.Default;
                return;
            }
            var drag = SystemInformation.DragSize;
            if (!_moved && Math.Abs(e.X - _downAt.X) < drag.Width && Math.Abs(e.Y - _downAt.Y) < drag.Height) return;
            _moved = true;
            var dx = (e.X - _downAt.X) / _zoom;
            var dy = (e.Y - _downAt.Y) / _zoom;
            switch (_mode)
            {
                case Mode.Pan:
                    _origin = new PointF(_origin.X + e.X - _lastAt.X, _origin.Y + e.Y - _lastAt.Y);
                    break;
                case Mode.Move:
                    foreach (var pair in _moveOrigin)
                    {
                        var device = _document.Project.FindDevice(pair.Key);
                        if (device == null) continue;
                        device.X = Snap(pair.Value.X + dx / Geometry.ScaleX);
                        device.Y = Snap(pair.Value.Y + dy / Geometry.ScaleY);
                    }
                    break;
                case Mode.Route:
                    var connection = SelectedConnection;
                    var layout = connection == null ? null : Geometry.Layout(_document.Project, connection);
                    if (layout != null) connection.RouteOffset = _routeOrigin + (layout.OffsetIsVertical ? dy : dx);
                    break;
            }
            _lastAt = e.Location;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var mode = _mode;
            _mode = Mode.None;
            Cursor = Cursors.Default;
            _lastAt = e.Location;
            if (mode == Mode.Wire) FinishWire(e.Location);
            else if (mode == Mode.Band && _moved) FinishBand();
            else if ((mode == Mode.Move || mode == Mode.Route) && _moved) _document.Commit();
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || _selection.Count != 1) return;
            _mode = Mode.None;
            var handler = ItemActivated;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAt(e.Location, 0 < e.Delta ? 1.15f : 1 / 1.15f);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                CancelDrag();
                return;
            }
            if (e.KeyCode == Keys.Delete)
            {
                DeleteSelection();
                return;
            }
            var dx = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0;
            var dy = e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            var devices = _document.Project.Devices.Where(d => _selection.Contains(d.Id)).ToList();
            if (devices.Count == 0) return;
            foreach (var d in devices)
            {
                d.X += dx * DiagramGeometry.Grid;
                d.Y += dy * DiagramGeometry.Grid;
            }
            _document.Commit();
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            var item = FindCatalogItem == null ? null : FindCatalogItem(e.Data.GetData(DragFormat) as string);
            if (item != null) AddItem(item, PointToClient(new Point(e.X, e.Y)));
            Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _renderer.Dispose();
            base.Dispose(disposing);
        }

        private void CancelDrag()
        {
            if (_mode == Mode.Move)
            {
                foreach (var pair in _moveOrigin)
                {
                    var device = _document.Project.FindDevice(pair.Key);
                    if (device == null) continue;
                    device.X = pair.Value.X;
                    device.Y = pair.Value.Y;
                }
            }
            else if (_mode == Mode.Route && SelectedConnection != null) SelectedConnection.RouteOffset = _routeOrigin;
            _mode = Mode.None;
            Invalidate();
        }

        private void FinishWire(Point location)
        {
            Device target;
            Port port;
            if (!HitPort(ToWorld(location), out target, out port))
            {
                Say("");
                return;
            }
            if (target.Id == _wireDevice.Id && port.Id == _wirePort.Id) return;
            var reason = _document.Project.WhyCannotConnect(_wireDevice, _wirePort, target, port);
            if (reason != null)
            {
                Say(reason);
                return;
            }
            var connection = _document.Project.Connect(_wireDevice, _wirePort, target, port);
            Select(new[] { connection.Id });
            _document.Commit();
            var issues = ConnectionChecker.Check(_document.Project, connection);
            var relays = connection.Relays.Count == 0 ? "" : string.Join("・", connection.Relays.Select(r => r.Spec.Model)) + " を入れました。";
            Say(connection.WireNo + "：" + relays + (issues.Count == 0 ? "接続しました。" : string.Join(" / ", issues.Select(i => i.Text))));
        }

        private void FinishBand()
        {
            var screen = BandBounds();
            var a = ToWorld(screen.Location);
            var b = ToWorld(new Point(screen.Right, screen.Bottom));
            var band = RectangleF.FromLTRB(a.X, a.Y, b.X, b.Y);
            var inside = _document.Project.Devices.Where(d => band.IntersectsWith(Geometry.BoundsOf(d))).Select(d => d.Id);
            Select(_selection.Concat(inside).ToList());
        }

        private void OnDocumentChanged()
        {
            var p = _document.Project;
            _selection.RemoveWhere(id => p.FindDevice(id) == null && p.FindConnection(id) == null);
            RaiseSelection();
        }

        private void RaiseSelection()
        {
            Invalidate();
            var handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private bool HitPort(PointF p, out Device device, out Port port)
        {
            foreach (var d in Enumerable.Reverse(_document.Project.Devices))
            {
                foreach (var candidate in d.Spec.Ports)
                {
                    if (!RectangleF.Inflate(Geometry.GlyphBounds(d, candidate), 3, 3).Contains(p)) continue;
                    device = d;
                    port = candidate;
                    return true;
                }
            }
            device = null;
            port = null;
            return false;
        }

        private Device HitDevice(PointF p)
        {
            return Enumerable.Reverse(_document.Project.Devices).FirstOrDefault(d => Geometry.BoundsOf(d).Contains(p));
        }

        private Connection HitConnection(PointF p)
        {
            Connection best = null;
            var bestDistance = 7 / _zoom;
            foreach (var c in _document.Project.Connections)
            {
                var layout = Geometry.Layout(_document.Project, c);
                if (layout == null) continue;
                if (layout.Relays.Any(r => r.Bounds.Contains(p))) return c;
                var distance = DiagramGeometry.DistanceToPath(layout.Points, p);
                if (bestDistance < distance) continue;
                bestDistance = distance;
                best = c;
            }
            return best;
        }

        private void DrawPendingWire(Graphics g)
        {
            var from = Geometry.TipOf(_wireDevice, _wirePort);
            var to = ToWorld(_lastAt);
            Device target;
            Port port;
            var color = Color.SteelBlue;
            if (HitPort(to, out target, out port) && target.Id != _wireDevice.Id)
            {
                var level = _document.Project.WhyCannotConnect(_wireDevice, _wirePort, target, port) != null
                    ? IssueLevel.Error
                    : ConnectionChecker.Worst(ConnectionChecker.CheckJoint(_wirePort.End, port.End));
                color = level == IssueLevel.Ok ? Color.SeaGreen : DiagramRenderer.LevelColor(level);
            }
            using (var pen = new Pen(color, 2) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, from, to);
        }

        private void DrawGrid(Graphics g)
        {
            var step = DiagramGeometry.Grid * 5 * _zoom;
            if (step < 12) return;
            using (var pen = new Pen(Color.FromArgb(240, 243, 246)))
            {
                for (var x = _origin.X % step; x < Width; x += step) g.DrawLine(pen, x, 0, x, Height);
                for (var y = _origin.Y % step; y < Height; y += step) g.DrawLine(pen, 0, y, Width, y);
            }
        }

        private Rectangle BandBounds()
        {
            return Rectangle.FromLTRB(Math.Min(_downAt.X, _lastAt.X), Math.Min(_downAt.Y, _lastAt.Y),
                Math.Max(_downAt.X, _lastAt.X), Math.Max(_downAt.Y, _lastAt.Y));
        }

        private PointF ToWorld(Point p)
        {
            return new PointF((p.X - _origin.X) / _zoom, (p.Y - _origin.Y) / _zoom);
        }

        private static float Snap(float value)
        {
            return (float)Math.Round(value / DiagramGeometry.Grid) * DiagramGeometry.Grid;
        }

        private void Say(string text)
        {
            var handler = Status;
            if (handler != null) handler(text);
        }
    }
}
