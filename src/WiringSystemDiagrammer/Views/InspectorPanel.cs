using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Dialogs;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>選択中の機器・配線の内容表示と編集。</summary>
    internal class InspectorPanel : UserControl
    {
        private readonly ProjectDocument _document;
        private readonly DiagramCanvas _canvas;
        private readonly Func<Catalog> _catalog;
        private readonly ConnectorImageStore _images;

        private readonly TableLayoutPanel _devicePanel = NewTable();
        private readonly TextBox _tag = NewText();
        private readonly TextBox _location = NewText();
        private readonly TextBox _deviceNote = NewText(true);
        private readonly CheckBox _mirrored = new CheckBox { Text = "接続口を左右反転", AutoSize = true };
        private readonly Label _spec = NewInfo();

        private readonly Label _adapter = NewInfo();
        private readonly Button _clearAdapter;
        private readonly Control _adapterBar;

        private readonly TableLayoutPanel _wirePanel = NewTable();
        private readonly TextBox _wireNo = NewText();
        private readonly TextBox _wireNote = NewText(true);
        private readonly Label _ends = NewInfo();
        private readonly ListBox _relays = new ListBox { Dock = DockStyle.Fill, Height = 110, HorizontalScrollbar = true };
        private readonly Label _result = NewInfo();
        private readonly Label _trace = NewInfo();
        private readonly Label _empty = new Label
        {
            Dock = DockStyle.Fill, ForeColor = Color.DimGray, Padding = new Padding(8), TextAlign = ContentAlignment.TopLeft
        };

        private bool _loading;

        public InspectorPanel(ProjectDocument document, DiagramCanvas canvas, Func<Catalog> catalog, ConnectorImageStore images)
        {
            _document = document;
            _canvas = canvas;
            _catalog = catalog;
            _images = images;
            AutoScroll = true;

            AddRow(_devicePanel, "タグ", _tag);
            AddRow(_devicePanel, "設置場所", _location);
            AddRow(_devicePanel, "備考", _deviceNote);
            AddWide(_devicePanel, _mirrored);
            AddWide(_devicePanel, _spec);
            _clearAdapter = Ui.Button("解除", () => SetAdapter(null));
            _adapterBar = Flow(Ui.Button("変換を選ぶ...", PickAdapter), _clearAdapter);
            AddWide(_devicePanel, _adapter);
            AddWide(_devicePanel, _adapterBar);
            AddWide(_devicePanel, Ui.Button("機器仕様を編集...", EditDevice));

            AddRow(_wirePanel, "線番", _wireNo);
            AddRow(_wirePanel, "備考", _wireNote);
            AddWide(_wirePanel, _ends);
            AddWide(_wirePanel, Ui.Label("中継部品（接続元 → 接続先の順）"));
            AddWide(_wirePanel, _relays);
            AddWide(_wirePanel, Flow(Ui.Button("カタログから追加...", AddRelayFromCatalog), Ui.Button("手入力で追加...", AddRelayManually)));
            AddWide(_wirePanel, Flow(Ui.Button("編集...", EditRelay), Ui.Button("↑", () => MoveRelay(-1)), Ui.Button("↓", () => MoveRelay(1)),
                Ui.Button("向き反転", FlipRelay), Ui.Button("削除", RemoveRelay)));
            AddWide(_wirePanel, Ui.Label("接続判定"));
            AddWide(_wirePanel, _result);
            AddWide(_wirePanel, Ui.Label("信号の行き先"));
            AddWide(_wirePanel, _trace);

            Controls.Add(_devicePanel);
            Controls.Add(_wirePanel);
            Controls.Add(_empty);

            foreach (var box in new[] { _tag, _location, _deviceNote, _wireNo, _wireNote })
            {
                var target = box;
                target.Leave += (s, e) => Apply();
                target.KeyDown += (s, e) =>
                {
                    if (e.KeyCode != Keys.Enter || target.Multiline) return;
                    e.SuppressKeyPress = true;
                    Apply();
                };
            }
            _mirrored.CheckedChanged += (s, e) => Apply();
            _relays.DoubleClick += (s, e) => EditRelay();
            canvas.SelectionChanged += (s, e) => ShowSelection();
            ShowSelection();
        }

        private Device ShownDevice { get; set; }
        private Connection ShownWire { get; set; }

        /// <summary>入力途中の値を図面へ反映する。保存や選択変更の前にも呼ぶ。</summary>
        public void Apply()
        {
            if (_loading) return;
            var changed = false;
            if (ShownDevice != null)
            {
                var tag = _tag.Text.Trim();
                if (tag == "") tag = ShownDevice.Tag;
                changed = ShownDevice.Tag != tag || ShownDevice.Location != _location.Text ||
                          !SameText(ShownDevice.Note, _deviceNote.Text) || ShownDevice.Mirrored != _mirrored.Checked;
                ShownDevice.Tag = tag;
                ShownDevice.Location = _location.Text;
                ShownDevice.Note = _deviceNote.Text;
                ShownDevice.Mirrored = _mirrored.Checked;
            }
            else if (ShownWire != null)
            {
                changed = ShownWire.WireNo != _wireNo.Text.Trim() || !SameText(ShownWire.Note, _wireNote.Text);
                ShownWire.WireNo = _wireNo.Text.Trim();
                ShownWire.Note = _wireNote.Text;
            }
            if (changed) _document.Commit();
        }

        public void EditDevice()
        {
            Apply();
            var device = ShownDevice;
            if (device == null) return;
            using (var dialog = new CatalogItemDialog(device.Spec, device.Tag + " の仕様（この図面だけに反映）", false, _images))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var removed = _document.Project.ReplaceSpec(device, dialog.Result);
                _document.Commit();
                if (0 < removed) Ui.Info(this, "接続口の削除に伴い、配線を " + removed + " 本削除しました。元に戻す場合は Ctrl+Z です。");
            }
        }

        private void PickAdapter()
        {
            Apply();
            if (ShownDevice == null) return;
            var candidates = new HashSet<CatalogItem>(AdapterAdvisor.Candidates(_catalog(), ShownDevice));
            using (var dialog = new CatalogPickDialog(_catalog(), candidates.Contains, ShownDevice.Tag + " の M8-M12 変換を選択"))
                if (dialog.ShowDialog(this) == DialogResult.OK) SetAdapter(dialog.Result);
        }

        private void SetAdapter(CatalogItem adapter)
        {
            Apply();
            if (ShownDevice == null) return;
            AdapterAdvisor.Assign(_document.Project, ShownDevice, adapter);
            _document.Commit();
        }

        public void AddRelayFromCatalog()
        {
            Apply();
            var wire = ShownWire;
            if (wire == null) return;
            using (var dialog = new CatalogPickDialog(_catalog(), i => i.IsRelay, "中継部品を選択"))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                ConnectionChecker.InsertRelay(_document.Project, wire, dialog.Result);
                _document.Commit();
            }
        }

        private void AddRelayManually()
        {
            Apply();
            var wire = ShownWire;
            if (wire == null) return;
            var item = new CatalogItem { Category = PartCategory.RelayCable };
            item.Ports.Add(new Port { Name = "A端", Side = PortSide.Left, End = Termination.Loose(4) });
            item.Ports.Add(new Port { Name = "B端", Side = PortSide.Right, End = Termination.Loose(4) });
            using (var dialog = new CatalogItemDialog(item, "中継部品の手入力", true, _images))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                ConnectionChecker.InsertRelay(_document.Project, wire, dialog.Result);
                _document.Commit();
            }
        }

        private void EditRelay()
        {
            Apply();
            var relay = SelectedRelay();
            if (relay == null) return;
            using (var dialog = new CatalogItemDialog(relay.Spec, "中継部品の編集（この配線だけに反映）", true, _images))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                relay.Spec = dialog.Result;
                _document.Commit();
            }
        }

        private void MoveRelay(int step)
        {
            Apply();
            var relay = SelectedRelay();
            if (relay == null) return;
            var index = ShownWire.Relays.IndexOf(relay);
            var target = index + step;
            if (target < 0 || ShownWire.Relays.Count <= target) return;
            ShownWire.Relays.RemoveAt(index);
            ShownWire.Relays.Insert(target, relay);
            _document.Commit();
            _relays.SelectedIndex = target;
        }

        private void FlipRelay()
        {
            Apply();
            var relay = SelectedRelay();
            if (relay == null) return;
            var index = _relays.SelectedIndex;
            relay.Reversed = !relay.Reversed;
            _document.Commit();
            _relays.SelectedIndex = index;
        }

        private void RemoveRelay()
        {
            Apply();
            var relay = SelectedRelay();
            if (relay == null) return;
            ShownWire.Relays.Remove(relay);
            _document.Commit();
        }

        private RelayPart SelectedRelay()
        {
            var index = _relays.SelectedIndex;
            if (ShownWire == null || index < 0 || ShownWire.Relays.Count <= index) return null;
            return ShownWire.Relays[index];
        }

        private void ShowSelection()
        {
            // 編集途中で別の対象を選んだ場合に入力を失わないよう、切り替え前に反映する。
            var device = _canvas.SelectedDevice;
            var wire = _canvas.SelectedConnection;
            if (!_loading && (ShownDevice != null && _document.Project.Devices.Contains(ShownDevice) && ShownDevice != device ||
                              ShownWire != null && _document.Project.Connections.Contains(ShownWire) && ShownWire != wire))
            {
                Apply();
            }
            _loading = true;
            try
            {
                ShownDevice = device;
                ShownWire = wire;
                _devicePanel.Visible = device != null;
                _wirePanel.Visible = wire != null;
                _empty.Visible = device == null && wire == null;
                _empty.Text = "機器または配線を 1 つ選択すると、内容を編集できます。\n\n" +
                              "配線：接続口（端末の絵）から接続口へドラッグ\n中継：カタログの中継部品を配線の上へドロップ\n" +
                              "移動：機器をドラッグ / 矢印キー\n画面移動：右または中ボタンでドラッグ\n拡大縮小：ホイール";
                if (device != null) LoadDevice(device);
                if (wire != null) LoadWire(wire);
            }
            finally
            {
                _loading = false;
            }
        }

        private void LoadDevice(Device device)
        {
            _tag.Text = device.Tag;
            _location.Text = device.Location;
            _deviceNote.Text = ToBox(device.Note);
            _mirrored.Checked = device.Mirrored;
            _spec.Text = "区分　　" + EnumText.Of(device.Spec.Category) + "\nメーカー　" + device.Spec.Maker + "\n型式　　" + device.Spec.Model +
                         "\n品名　　" + device.Spec.Name + "\n\n接続口\n" +
                         string.Join("\n", device.Spec.Ports.Select(p => "・" + p.Name + "：" + p.End.Summary + "　接続 " +
                             _document.Project.CountConnections(device.Id, p.Id) +
                             (p.HasPower ? "\n　　消費 " + PowerSpec.Text(p) : "") +
                             string.Concat(PowerReport.System(_document.Project, device, p).Select(SystemText)) +
                             string.Concat(p.End.PinMap.Select(pin => "\n　　" + pin.Text))));
            var traces = device.Spec.Category == PartCategory.Branch ? "" : string.Concat(device.Spec.Ports.Select(p => TraceText(device, p)));
            _adapter.Visible = _adapterBar.Visible = 0 < AdapterAdvisor.Targets(device).Count;
            _adapter.Text = "M8-M12 変換　" + (device.Adapter == null ? "なし" : device.Adapter.Title + "  " + device.Adapter.LengthText + "\n（配線したときに自動で入ります）");
            _clearAdapter.Enabled = device.Adapter != null;
            if (traces != "") _spec.Text += "\n\n信号の行き先" + traces;
        }

        private static string SystemText(PowerRow row)
        {
            return (row.Supply == "" ? "" : "\n　　系統の負荷 " + row.Supply + " " + PowerSpec.CurrentText(row.CurrentMa) + " " + PowerSpec.PowerText(row.PowerW)) +
                   (row.Missing.Count == 0 ? "" : "\n　　合計に含まず：" + string.Join(", ", row.Missing));
        }

        private string TraceText(Device device, Port port)
        {
            var paths = SignalTrace.Trace(_document.Project, device, port);
            if (paths.Count == 0 && _document.Project.CountConnections(device.Id, port.Id) == 0) return "";
            return "\n・" + device.Tag + " / " + port.Name +
                   (paths.Count == 0 ? "\n　　不明（ピン配置が未登録）" : string.Concat(paths.Select(p => "\n　　" + p.Text)));
        }

        private void LoadWire(Connection wire)
        {
            _wireNo.Text = wire.WireNo;
            _wireNote.Text = ToBox(wire.Note);
            var row = WiringList.Row(_document.Project, wire);
            _ends.Text = "接続元　" + row[1] + " / " + row[2] + "（" + row[3] + "）\n接続先　" + row[5] + " / " + row[6] + "（" + row[7] + "）";
            var selected = _relays.SelectedIndex;
            _relays.Items.Clear();
            for (var i = 0; i < wire.Relays.Count; i++)
            {
                var r = wire.Relays[i];
                _relays.Items.Add((i + 1) + ". " + r.Spec.Title + "  [" + r.FromEnd.Summary + " → " + r.ToEnd.Summary + "]");
            }
            if (0 < _relays.Items.Count) _relays.SelectedIndex = Math.Max(0, Math.Min(selected, _relays.Items.Count - 1));
            var issues = ConnectionChecker.Check(_document.Project, wire);
            _result.Text = issues.Count == 0
                ? "OK（形状・オスメス・極数・コーディングと、登録済みピン配置の範囲で不一致なし）"
                : string.Join("\n", issues.Select(i => "[" + EnumText.Of(i.Level) + "] " + i.Text));
            _result.ForeColor = issues.Count == 0 ? Color.SeaGreen : Drawing.DiagramRenderer.LevelColor(ConnectionChecker.Worst(issues));

            var project = _document.Project;
            var ends = new[] { Tuple.Create(wire.FromDevice, wire.FromPort), Tuple.Create(wire.ToDevice, wire.ToPort) };
            var traces = string.Concat(ends.Select(e => Tuple.Create(project.FindDevice(e.Item1), e.Item2))
                .Where(e => e.Item1 != null && e.Item1.Spec.Category != PartCategory.Branch && e.Item1.FindPort(e.Item2) != null)
                .Select(e => TraceText(e.Item1, e.Item1.FindPort(e.Item2))));
            _trace.Text = traces == "" ? "ピン配置が未登録のため追跡できません" : traces.TrimStart('\n');
        }

        private static bool SameText(string a, string b)
        {
            return ToBox(a) == ToBox(b);
        }

        private static string ToBox(string text)
        {
            return (text ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }

        private static TableLayoutPanel NewTable()
        {
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(6)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return table;
        }

        private static TextBox NewText(bool multiline = false)
        {
            var box = new TextBox { Dock = DockStyle.Fill, Multiline = multiline };
            if (multiline) box.Height = 46;
            return box;
        }

        private static Label NewInfo()
        {
            return new Label { AutoSize = true, MaximumSize = new Size(300, 0), Margin = new Padding(3, 6, 3, 6) };
        }

        private static FlowLayoutPanel Flow(params Control[] controls)
        {
            var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            flow.Controls.AddRange(controls);
            return flow;
        }

        private static void AddRow(TableLayoutPanel table, string caption, Control control)
        {
            var row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(Ui.Label(caption), 0, row);
            table.Controls.Add(control, 1, row);
        }

        private static void AddWide(TableLayoutPanel table, Control control)
        {
            var row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
        }
    }
}
