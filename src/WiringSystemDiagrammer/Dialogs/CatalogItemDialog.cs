using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Dialogs
{
    /// <summary>カタログ品目・配置機器・手入力中継部品の共通編集画面。</summary>
    internal class CatalogItemDialog : Form
    {
        private const string AutoImage = "（自動）";
        private const string MissingImage = "（指定画像が見つかりません）";
        private readonly ConnectorImageStore _images;
        private readonly Dictionary<string, string> _imageNames = new Dictionary<string, string>();
        private readonly CatalogItem _source;
        private readonly bool _relayOnly;
        private readonly ComboBox _category = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        private readonly TextBox _maker = new TextBox { Dock = DockStyle.Fill };
        private readonly TextBox _model = new TextBox { Dock = DockStyle.Fill };
        private readonly TextBox _name = new TextBox { Dock = DockStyle.Fill };
        private readonly ComboBox _kind = new ComboBox { Dock = DockStyle.Fill };
        private readonly ComboBox _output = new ComboBox { Dock = DockStyle.Fill };
        private readonly TextBox _prefix = new TextBox { Dock = DockStyle.Fill };
        private readonly NumericUpDown _length = new NumericUpDown { DecimalPlaces = 2, Maximum = 10000, Dock = DockStyle.Fill };
        private readonly NumericUpDown _lead = new NumericUpDown { Maximum = 3650, Dock = DockStyle.Fill };
        private readonly CheckBox _include = new CheckBox { Text = "部品図・手配一覧に計上する", AutoSize = true };
        private readonly TextBox _note = new TextBox { Dock = DockStyle.Fill };
        private readonly DataGridView _ports = Ui.Grid(false);
        private readonly Panel _preview = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly FlowLayoutPanel _portBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };

        public CatalogItemDialog(CatalogItem source, string title, bool relayOnly, ConnectorImageStore images)
        {
            _images = images;
            _source = source;
            _relayOnly = relayOnly;
            Text = title;
            Font = Ui.Font;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1160, 580);
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;

            var categories = EnumText.Values<PartCategory>().Where(c => relayOnly == IsRelayCategory(c) || IsCatalogEdit);
            _category.Items.AddRange(categories.Select(c => (object)EnumText.Of(c)).ToArray());
            _kind.Items.AddRange(CatalogClass.Kinds);
            _output.Items.AddRange(CatalogClass.Outputs);
            BuildPortColumns();
            BuildLayout();
            LoadItem();

            _category.SelectedIndexChanged += (s, e) => CategoryChanged();
            _ports.CellValueChanged += (s, e) => _preview.Invalidate();
            _ports.CellEndEdit += (s, e) => _preview.Invalidate();
            _ports.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_ports.IsCurrentCellDirty && _ports.CurrentCell is DataGridViewComboBoxCell)
                    _ports.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _ports.DataError += (s, e) => e.ThrowException = false;
            _preview.Paint += PaintPreview;
            _preview.Resize += (s, e) => _preview.Invalidate();
        }

        public CatalogItem Result { get; private set; }

        /// <summary>カタログ登録時だけ、全区分から選べるようにする。</summary>
        private bool IsCatalogEdit { get { return !_relayOnly && _source.CatalogId == ""; } }

        private PartCategory Category { get { return EnumText.Parse<PartCategory>(Convert.ToString(_category.SelectedItem)); } }

        private static bool IsRelayCategory(PartCategory c)
        {
            return c == PartCategory.RelayCable || c == PartCategory.RelayConnector;
        }

        /// <summary>分岐コネクタにはケーブル付きの品がある。</summary>
        private static bool HasLength(PartCategory c)
        {
            return c == PartCategory.RelayCable || c == PartCategory.Branch;
        }

        /// <summary>中継部品・中継盤・分岐は結線だけなので、消費電力を持たない。</summary>
        private static bool HasPower(PartCategory c)
        {
            return !IsRelayCategory(c) && c != PartCategory.RelayBox && c != PartCategory.Branch;
        }

        private void BuildPortColumns()
        {
            _ports.Columns.Add(Ui.Column("name", "接続口名", 120));
            _ports.Columns.Add(Combo("side", "左右", 60, EnumText.Texts<PortSide>()));
            _ports.Columns.Add(Combo("kind", "端末", 90, EnumText.Texts<TerminationKind>()));
            _ports.Columns.Add(Combo("shape", "コネクタ形状", 110, EnumText.Texts<ConnectorShape>()));
            _ports.Columns.Add(Combo("gender", "オス/メス", 80, EnumText.Texts<ConnectorGender>()));
            _ports.Columns.Add(Ui.Column("pins", "極数/芯数", 80));
            _ports.Columns.Add(Ui.Column("coding", "コード", 60));
            // 表示名 → 画像 ID。同名の画像は番号を付けて区別する。
            _imageNames[AutoImage] = "";
            foreach (var image in _images.All)
            {
                if (_imageNames.ContainsValue(image.Id)) continue;
                var name = image.Name;
                for (var n = 2; _imageNames.ContainsKey(name); n++) name = image.Name + " (" + n + ")";
                _imageNames[name] = image.Id;
            }
            foreach (var id in _source.Ports.Select(p => p.End.ImageId ?? "").Distinct().Where(id => !_imageNames.ContainsValue(id)).ToList())
                _imageNames[MissingImage + id] = id;
            _ports.Columns.Add(Combo("image", "外観画像", 170, _imageNames.Keys));
            _ports.Columns.Add(new DataGridViewButtonColumn { Name = "map", HeaderText = "ピン配置", Width = 80 });
            _ports.Columns.Add(Ui.Column("supply", "電源電圧", 80));
            _ports.Columns.Add(Ui.Column("current", "消費電流 [mA]", 95));
            _ports.Columns.Add(Ui.Column("power", "消費電力 [W]", 95));
            _ports.CellContentClick += (s, e) =>
            {
                if (0 <= e.RowIndex && 0 <= e.ColumnIndex && _ports.Columns[e.ColumnIndex].Name == "map") EditPinMap(_ports.Rows[e.RowIndex]);
            };
        }

        private void BuildLayout()
        {
            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4 };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var cells = new[]
            {
                Tuple.Create("区分", (Control)_category), Tuple.Create("メーカー", (Control)_maker),
                Tuple.Create("型式", (Control)_model), Tuple.Create("品名", (Control)_name),
                Tuple.Create("種類（一覧の分類）", (Control)_kind), Tuple.Create("出力形式", (Control)_output),
                Tuple.Create("ケーブル長 [m]", (Control)_length), Tuple.Create("標準リードタイム [日]", (Control)_lead),
                Tuple.Create("タグ接頭辞", (Control)_prefix), Tuple.Create("備考", (Control)_note)
            };
            for (var i = 0; i < cells.Length; i++)
            {
                fields.Controls.Add(Ui.Label(cells[i].Item1), i % 2 * 2, i / 2);
                fields.Controls.Add(cells[i].Item2, i % 2 * 2 + 1, i / 2);
            }
            fields.Controls.Add(_include, 1, 5);

            _portBar.Controls.Add(Ui.Button("接続口を追加", AddPort));
            _portBar.Controls.Add(Ui.Button("選択行を複製", DuplicatePort));
            _portBar.Controls.Add(Ui.Button("選択行を削除", RemovePort));

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            var cancel = Ui.Button("キャンセル", () => { });
            cancel.DialogResult = DialogResult.Cancel;
            var ok = Ui.Button("OK", Accept);
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = cancel;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(8) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(fields, 0, 0);
            root.Controls.Add(_portBar, 0, 1);
            root.Controls.Add(_ports, 0, 2);
            root.Controls.Add(Ui.Label("形状プレビュー（オス＝塗りピン、メス＝白抜きピン。ピン配置は略図）と外観画像"), 0, 3);
            root.Controls.Add(_preview, 0, 4);
            root.Controls.Add(buttons, 0, 5);
            Controls.Add(root);
        }

        /// <summary>中継盤は、直結になる左右の口を 1 組ずつ追加する。</summary>
        private void AddPort()
        {
            if (Category == PartCategory.RelayBox)
            {
                var no = _ports.Rows.Cast<DataGridViewRow>().Count(r => Cell(r, "side") == EnumText.Of(PortSide.Left)) + 1;
                AddPortRow(new Port { Name = "L" + no, Side = PortSide.Left, End = Termination.Terminal(4) });
                AddPortRow(new Port { Name = "R" + no, Side = PortSide.Right, End = Termination.Terminal(4) });
                return;
            }
            AddPortRow(new Port
            {
                Name = "P" + (_ports.Rows.Count + 1), Side = Category == PartCategory.Panel ? PortSide.Right : PortSide.Left,
                End = Termination.Terminal(0)
            });
        }

        private void LoadItem()
        {
            _category.SelectedItem = EnumText.Of(_source.Category);
            _maker.Text = _source.Maker;
            _model.Text = _source.Model;
            _name.Text = _source.Name;
            _kind.Text = _source.Kind;
            _output.Text = _source.Output;
            _prefix.Text = _source.TagPrefix;
            _length.Value = Math.Max(0, Math.Min(_length.Maximum, _source.LengthM));
            _lead.Value = Math.Max(0, Math.Min(_lead.Maximum, _source.LeadTimeDays));
            _include.Checked = _source.IncludeInParts;
            _note.Text = _source.Note;
            foreach (var port in _source.Ports) AddPortRow(port);
            CategoryChanged();
        }

        private void CategoryChanged()
        {
            var relay = IsRelayCategory(Category);
            _length.Enabled = HasLength(Category);
            _prefix.Enabled = !relay;
            _portBar.Visible = !relay;
            _ports.Columns["side"].Visible = !relay;
            foreach (var name in new[] { "supply", "current", "power" }) _ports.Columns[name].Visible = HasPower(Category);
            if (relay)
            {
                while (2 < _ports.Rows.Count) _ports.Rows.RemoveAt(_ports.Rows.Count - 1);
                while (_ports.Rows.Count < 2) AddPortRow(new Port { End = Termination.Loose(4) });
                _ports.Rows[0].Cells["name"].Value = "A端";
                _ports.Rows[0].Cells["side"].Value = EnumText.Of(PortSide.Left);
                _ports.Rows[1].Cells["name"].Value = "B端";
                _ports.Rows[1].Cells["side"].Value = EnumText.Of(PortSide.Right);
            }
            _preview.Invalidate();
        }

        private void AddPortRow(Port port)
        {
            var end = port.End;
            var index = _ports.Rows.Add(port.Name, EnumText.Of(port.Side), EnumText.Of(end.Kind), EnumText.Of(end.Shape),
                EnumText.Of(end.Gender), end.Pins.ToString(), end.Coding,
                _imageNames.First(x => x.Value == (end.ImageId ?? "")).Key);
            _ports.Rows[index].Tag = port.Id;
            SetPinMap(_ports.Rows[index], end.PinMap);
            _ports.Rows[index].Cells["supply"].Value = port.Supply;
            _ports.Rows[index].Cells["current"].Value = NumberText(port.CurrentMa);
            _ports.Rows[index].Cells["power"].Value = NumberText(port.PowerW);
            _preview.Invalidate();
        }

        private static string NumberText(decimal value)
        {
            return value == 0 ? "" : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>空は 0。負の数や数値以外は false。</summary>
        private static bool TryNumber(string text, out decimal value)
        {
            value = 0;
            return text == "" || (decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture, out value) && 0 <= value);
        }

        private static void SetPinMap(DataGridViewRow row, List<PinInfo> map)
        {
            row.Cells["map"].Tag = map;
            row.Cells["map"].Value = map.Count == 0 ? "登録..." : map.Count + " 件...";
        }

        private void EditPinMap(DataGridViewRow row)
        {
            _ports.EndEdit();
            using (var dialog = new PinMapDialog((List<PinInfo>)row.Cells["map"].Tag, Cell(row, "name") + " のピン配置"))
                if (dialog.ShowDialog(this) == DialogResult.OK) SetPinMap(row, dialog.Result);
        }

        private void DuplicatePort()
        {
            _ports.EndEdit();
            if (_ports.CurrentRow == null) return;
            var copy = ReadPort(_ports.CurrentRow);
            copy.Id = NewId.Create();
            copy.Name = "P" + (_ports.Rows.Count + 1);
            AddPortRow(copy);
        }

        private void RemovePort()
        {
            foreach (var row in _ports.SelectedRows.Cast<DataGridViewRow>().ToList()) _ports.Rows.Remove(row);
            _preview.Invalidate();
        }

        private Port ReadPort(DataGridViewRow row)
        {
            int pins;
            int.TryParse(Cell(row, "pins"), out pins);
            decimal current, power;
            TryNumber(Cell(row, "current"), out current);
            TryNumber(Cell(row, "power"), out power);
            var supply = HasPower(Category) ? PowerSpec.Normalize(Cell(row, "supply")) ?? "" : "";
            var kind = EnumText.Parse<TerminationKind>(Cell(row, "kind"));
            var connector = kind == TerminationKind.Connector;
            return new Port
            {
                Id = (string)row.Tag, Name = Cell(row, "name"), Side = EnumText.Parse<PortSide>(Cell(row, "side")),
                Supply = supply, CurrentMa = supply == "" ? 0 : current, PowerW = supply == "" ? 0 : power,
                End = new Termination
                {
                    Kind = kind, Pins = Math.Max(0, pins),
                    Shape = connector ? EnumText.Parse<ConnectorShape>(Cell(row, "shape")) : ConnectorShape.None,
                    Gender = connector ? EnumText.Parse<ConnectorGender>(Cell(row, "gender")) : ConnectorGender.None,
                    Coding = connector ? Cell(row, "coding") : "",
                    ImageId = connector ? ImageIdOf(row) : "",
                    PinMap = ((List<PinInfo>)row.Cells["map"].Tag).ToList()
                }
            };
        }

        private void Accept()
        {
            _ports.EndEdit();
            if (_model.Text.Trim() == "" && _name.Text.Trim() == "")
            {
                Ui.Info(this, "型式または品名を入力してください。");
                return;
            }
            foreach (DataGridViewRow row in _ports.Rows)
            {
                int pins;
                var text = Cell(row, "pins");
                if (text == "" || (int.TryParse(text, out pins) && 0 <= pins)) continue;
                Ui.Info(this, "極数/芯数は 0 以上の整数で入力してください（" + Cell(row, "name") + "）。");
                return;
            }
            foreach (DataGridViewRow row in _ports.Rows)
            {
                if (!HasPower(Category)) break;
                decimal current, power;
                var name = "（" + Cell(row, "name") + "）。";
                var supply = PowerSpec.Normalize(Cell(row, "supply"));
                if (!TryNumber(Cell(row, "current"), out current) || !TryNumber(Cell(row, "power"), out power))
                    Ui.Info(this, "消費電流・消費電力は 0 以上の数値で入力してください" + name);
                else if (supply == null) Ui.Info(this, "電源電圧は DC24V、AC200V のように入力してください" + name);
                else if (supply == "" && (0 < current || 0 < power)) Ui.Info(this, "消費電流・消費電力には、電源電圧も入力してください" + name);
                else continue;
                return;
            }
            var minPorts = CatalogItem.MinPorts(Category);
            if (_ports.Rows.Count < minPorts)
            {
                Ui.Info(this, EnumText.Of(Category) + "は、接続口を " + minPorts + " つ以上登録してください。");
                return;
            }
            var item = _source.Clone();
            item.Category = Category;
            item.Maker = _maker.Text.Trim();
            item.Model = _model.Text.Trim();
            item.Name = _name.Text.Trim();
            item.Kind = _kind.Text.Trim();
            item.Output = _output.Text.Trim();
            item.TagPrefix = _prefix.Text.Trim();
            item.LengthM = HasLength(Category) ? _length.Value : 0;
            item.LeadTimeDays = (int)_lead.Value;
            item.IncludeInParts = _include.Checked;
            item.Note = _note.Text;
            item.Ports = _ports.Rows.Cast<DataGridViewRow>().Select(ReadPort).ToList();
            Result = item;
            DialogResult = DialogResult.OK;
        }

        private void PaintPreview(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            DeviceSymbol.Draw(g, Category, new RectangleF(10, 16, 56, 56));
            var ports = _ports.Rows.Cast<DataGridViewRow>().Select(ReadPort).ToList();
            var x = 84f;
            using (var format = new StringFormat { Alignment = StringAlignment.Center })
            {
                foreach (var port in ports)
                {
                    if (_preview.Width < x + 150)
                    {
                        g.DrawString("…他 " + (ports.Count - ports.IndexOf(port)), Font, Brushes.DimGray, x, 36);
                        break;
                    }
                    var direction = port.Side == PortSide.Left ? -1 : 1;
                    ShapeGlyph.Draw(g, port.End, new RectangleF(x + 14, 6, 52, 52), direction);
                    if (port.End.Kind == TerminationKind.Connector)
                        ConnectorPicture.Draw(g, _images, port.End, new RectangleF(x + 76, 8, 62, 48), direction);
                    g.DrawString(port.Name + "\n" + port.End.Summary, Font, Brushes.Black, new RectangleF(x, 62, 150, 40), format);
                    x += 154;
                }
            }
        }

        private string ImageIdOf(DataGridViewRow row)
        {
            string id;
            return _imageNames.TryGetValue(Cell(row, "image"), out id) ? id : "";
        }

        private static string Cell(DataGridViewRow row, string name)
        {
            return Convert.ToString(row.Cells[name].Value).Trim();
        }

        private static DataGridViewComboBoxColumn Combo(string name, string header, int width, IEnumerable<string> items)
        {
            var column = new DataGridViewComboBoxColumn { Name = name, HeaderText = header, Width = width, FlatStyle = FlatStyle.Flat };
            column.Items.AddRange(items.Cast<object>().ToArray());
            return column;
        }
    }
}
