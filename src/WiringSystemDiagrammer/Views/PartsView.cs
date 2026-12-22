using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>部品図・手配一覧。</summary>
    internal class PartsView : UserControl
    {
        private const string All = "（すべて）";
        private const string NeedsAction = "要対応のみ";
        private readonly ProjectDocument _document;
        private readonly DataGridView _grid = Ui.Grid(false);
        private readonly ComboBox _filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        private readonly DateTimePicker _due = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy/MM/dd", Width = 120 };
        private readonly Label _summary = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };
        private List<PartsLine> _lines = new List<PartsLine>();
        private bool _loading;

        public PartsView(ProjectDocument document)
        {
            _document = document;
            _grid.RowTemplate.Height = 34;
            _grid.Columns.Add(new DataGridViewImageColumn { Name = "shape", HeaderText = "形状", Width = 96, ReadOnly = true });
            _grid.Columns.Add(Ui.Column("category", "区分", 90, true));
            _grid.Columns.Add(Ui.Column("maker", "メーカー", 80, true));
            _grid.Columns.Add(Ui.Column("model", "型式", 170, true));
            _grid.Columns.Add(Ui.Column("name", "品名", 170, true));
            _grid.Columns.Add(Ui.Column("length", "長さ", 45, true));
            _grid.Columns.Add(Ui.Column("required", "必要数", 50, true));
            _grid.Columns.Add(Ui.Column("used", "使用箇所", 100, true));
            var status = new DataGridViewComboBoxColumn { Name = "status", HeaderText = "状態", Width = 90, FlatStyle = FlatStyle.Flat };
            status.Items.AddRange(EnumText.Texts<ProcurementStatus>().Cast<object>().ToArray());
            _grid.Columns.Add(status);
            _grid.Columns.Add(Ui.Column("ordered", "手配数", 50));
            _grid.Columns.Add(Ui.Column("received", "入荷数", 50));
            _grid.Columns.Add(Ui.Column("orderDate", "手配日", 80));
            _grid.Columns.Add(Ui.Column("due", "納期", 80));
            _grid.Columns.Add(Ui.Column("judge", "判定", 150, true));
            _grid.Columns.Add(Ui.Column("lead", "標準LT[日]", 65, true));
            _grid.Columns.Add(Ui.Column("supplier", "手配先", 90));
            _grid.Columns.Add(Ui.Column("orderNo", "注文番号", 90));
            _grid.Columns.Add(Ui.Column("note", "備考", 140));
            _grid.Columns["model"].Frozen = true;
            foreach (var name in new[] { "length", "required", "ordered", "received", "lead" })
                _grid.Columns[name].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            foreach (DataGridViewColumn column in _grid.Columns)
                if (column.ReadOnly) column.DefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);

            _filter.Items.Add(All);
            _filter.Items.Add(NeedsAction);
            _filter.Items.AddRange(EnumText.Texts<ProcurementStatus>().Cast<object>().ToArray());
            _filter.SelectedIndex = 0;
            _filter.SelectedIndexChanged += (s, e) => Reload();

            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
            bar.Controls.Add(Ui.Label("表示"));
            bar.Controls.Add(_filter);
            bar.Controls.Add(Ui.Label("　選択行を"));
            bar.Controls.Add(Ui.Button("手配済にする", () => SetStatus(ProcurementStatus.Ordered)));
            bar.Controls.Add(Ui.Button("入荷済にする", () => SetStatus(ProcurementStatus.Received)));
            bar.Controls.Add(_due);
            bar.Controls.Add(Ui.Button("納期に設定", () => EditSelected((r, l) => r.DueDate = _due.Value.Date)));
            bar.Controls.Add(Ui.Label("　"));
            bar.Controls.Add(Ui.Button("CSV 出力...", () => Ui.SaveCsv(this, "部品手配一覧.csv", PartsList.ToCsv(VisibleLines(), DateTime.Today))));
            bar.Controls.Add(Ui.Button("部品図 PNG...", ExportPng));
            bar.Controls.Add(Ui.Button("部品図 印刷...", Print));
            Controls.Add(_grid);
            Controls.Add(bar);
            Controls.Add(_summary);

            _grid.CellValidating += ValidateCell;
            _grid.CellValueChanged += (s, e) =>
            {
                if (!_loading && 0 <= e.RowIndex) ApplyCell(e.RowIndex, _grid.Columns[e.ColumnIndex].Name);
            };
            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewComboBoxCell)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellEndEdit += (s, e) =>
            {
                _grid.Rows[e.RowIndex].ErrorText = "";
                ShowSummary(_lines);
            };
            _grid.SelectionChanged += (s, e) =>
            {
                if (!_loading) ShowSummary(_lines);
            };
            _grid.DataError += (s, e) => e.ThrowException = false;
        }

        /// <summary>入力途中のセルを確定する。</summary>
        public void Apply()
        {
            _grid.EndEdit();
        }

        public void Reload()
        {
            _loading = true;
            try
            {
                var keys = new HashSet<string>(_grid.SelectedRows.Cast<DataGridViewRow>().Select(r => ((PartsLine)r.Tag).Key));
                var scroll = _grid.FirstDisplayedScrollingRowIndex;
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    var image = row.Cells["shape"].Value as Image;
                    if (image != null) image.Dispose();
                }
                _grid.Rows.Clear();
                _lines = PartsList.Build(_document.Project);
                foreach (var line in _lines.Where(IsVisible))
                {
                    var row = _grid.Rows[_grid.Rows.Add()];
                    row.Tag = line;
                    row.Cells["shape"].Value = ShapeImage(line.Part);
                    Fill(row);
                    row.Selected = keys.Contains(line.Key);
                }
                if (0 <= scroll && scroll < _grid.Rows.Count) _grid.FirstDisplayedScrollingRowIndex = scroll;
                ShowSummary(_lines);
            }
            finally
            {
                _loading = false;
            }
        }

        private void Fill(DataGridViewRow row)
        {
            var line = (PartsLine)row.Tag;
            var part = line.Part;
            var r = line.Record;
            Set(row, "category", EnumText.Of(part.Category));
            Set(row, "maker", part.Maker);
            Set(row, "model", part.Model);
            Set(row, "name", part.Name);
            Set(row, "length", part.LengthText);
            Set(row, "required", line.RequiredQty.ToString());
            Set(row, "used", line.UsedAtText);
            Set(row, "status", EnumText.Of(r.Status));
            Set(row, "ordered", r.OrderedQty.ToString());
            Set(row, "received", r.ReceivedQty.ToString());
            Set(row, "orderDate", DateText.Format(r.OrderDate));
            Set(row, "due", DateText.Format(r.DueDate));
            Set(row, "lead", 0 < part.LeadTimeDays ? part.LeadTimeDays.ToString() : "");
            Set(row, "supplier", r.Supplier);
            Set(row, "orderNo", r.OrderNo);
            Set(row, "note", r.Note);
            Set(row, "judge", PartsList.JudgementText(line, DateTime.Today));
            var level = ConnectionChecker.Worst(line.Evaluate(DateTime.Today));
            row.Cells["judge"].Style.ForeColor = level == IssueLevel.Ok ? Color.SeaGreen : DiagramRenderer.LevelColor(level);
            row.Cells["status"].Style.ForeColor = DiagramRenderer.StatusColor(r.Status);
        }

        private void ValidateCell(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (_loading || !_grid.IsCurrentCellInEditMode) return;
            var name = _grid.Columns[e.ColumnIndex].Name;
            var text = Convert.ToString(e.FormattedValue).Trim();
            string error = null;
            if (name == "ordered" || name == "received")
            {
                int value;
                if (text != "" && (!int.TryParse(text, out value) || value < 0)) error = "0 以上の整数を入力してください。";
            }
            else if (name == "orderDate" || name == "due")
            {
                DateTime? date;
                if (!DateText.TryParse(text, DateTime.Today.Year, out date)) error = "日付は 2026/4/1 の形式で入力してください。";
            }
            if (error == null) return;
            e.Cancel = true;
            _grid.Rows[e.RowIndex].ErrorText = error;
            _summary.Text = error + "（Esc で取り消し）";
            _summary.ForeColor = DiagramRenderer.LevelColor(IssueLevel.Error);
        }

        private void ApplyCell(int rowIndex, string name)
        {
            var row = _grid.Rows[rowIndex];
            var line = (PartsLine)row.Tag;
            var record = PartsList.Ensure(_document.Project, line);
            var text = Convert.ToString(row.Cells[name].Value).Trim();
            int number;
            DateTime? date;
            switch (name)
            {
                case "status":
                    PartsList.ApplyStatus(record, EnumText.Parse<ProcurementStatus>(text), line.RequiredQty, DateTime.Today);
                    break;
                case "ordered":
                    record.OrderedQty = int.TryParse(text, out number) ? number : 0;
                    break;
                case "received":
                    record.ReceivedQty = int.TryParse(text, out number) ? number : 0;
                    break;
                case "orderDate":
                    if (DateText.TryParse(text, DateTime.Today.Year, out date)) record.OrderDate = date;
                    break;
                case "due":
                    if (DateText.TryParse(text, DateTime.Today.Year, out date)) record.DueDate = date;
                    break;
                case "supplier": record.Supplier = text; break;
                case "orderNo": record.OrderNo = text; break;
                case "note": record.Note = text; break;
                default: return;
            }
            CommitLater();
        }

        /// <summary>セル確定イベントの最中に行を作り直すと DataGridView が例外を出すため、イベント後に反映する。</summary>
        private void CommitLater()
        {
            if (IsHandleCreated) BeginInvoke(new Action(() => _document.Commit()));
            else _document.Commit();
        }

        private void SetStatus(ProcurementStatus status)
        {
            EditSelected((r, l) => PartsList.ApplyStatus(r, status, l.RequiredQty, DateTime.Today));
        }

        private void EditSelected(Action<ProcurementRecord, PartsLine> edit)
        {
            _grid.EndEdit();
            var lines = _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => (PartsLine)r.Tag).ToList();
            if (lines.Count == 0) return;
            foreach (var line in lines) edit(PartsList.Ensure(_document.Project, line), line);
            _document.Commit();
        }

        private bool IsVisible(PartsLine line)
        {
            var filter = (string)_filter.SelectedItem;
            if (filter == All) return true;
            if (filter == NeedsAction) return 0 < line.Evaluate(DateTime.Today).Count;
            return EnumText.Of(line.Record.Status) == filter;
        }

        private List<PartsLine> VisibleLines()
        {
            return PartsList.Build(_document.Project).Where(IsVisible).ToList();
        }

        private void ShowSummary(List<PartsLine> lines)
        {
            var levels = lines.Select(l => ConnectionChecker.Worst(l.Evaluate(DateTime.Today))).ToList();
            _summary.ForeColor = SystemColors.ControlText;
            _summary.Text = "品目 " + lines.Count + "　必要総数 " + lines.Sum(l => l.RequiredQty) + "　｜　" +
                            string.Join("　", EnumText.Values<ProcurementStatus>().Select(s =>
                                EnumText.Of(s) + " " + lines.Count(l => l.Record.Status == s))) +
                            "　｜　NG " + levels.Count(l => l == IssueLevel.Error) + "　注意 " + levels.Count(l => l == IssueLevel.Warning);
        }

        private void ExportPng()
        {
            using (var dialog = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = "部品図.png" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    SheetOutput.SavePartsPng(_document.Project, VisibleLines(), dialog.FileName);
                }
                catch (Exception ex)
                {
                    Ui.Error(this, "PNG を保存できませんでした。", ex);
                }
            }
        }

        private void Print()
        {
            try
            {
                SheetOutput.PreviewParts(this, _document.Project, VisibleLines());
            }
            catch (Exception ex)
            {
                Ui.Error(this, "印刷プレビューを表示できませんでした。", ex);
            }
        }

        private static Image ShapeImage(CatalogItem part)
        {
            var bitmap = new Bitmap(90, 30);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                PartsSheet.DrawShape(g, part, new RectangleF(0, 0, 90, 30));
            }
            return bitmap;
        }

        private static void Set(DataGridViewRow row, string column, string value)
        {
            row.Cells[column].Value = value;
        }
    }
}
