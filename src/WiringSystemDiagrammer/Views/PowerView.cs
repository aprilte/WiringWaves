using System;
using System.Drawing;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>系統ごとと全体の消費電力・電流。行のダブルクリックで系統図の供給元の機器へ移る。</summary>
    internal class PowerView : UserControl
    {
        private static readonly int[] Widths = { 270, 90, 70, 90, 90, 360, 330 };
        private readonly ProjectDocument _document;
        private readonly DataGridView _grid = Ui.Grid(true);

        public PowerView(ProjectDocument document, Action fillFromCatalog)
        {
            _document = document;
            for (var i = 0; i < PowerReport.Headers.Length; i++)
            {
                var column = Ui.Column("c" + i, PowerReport.Headers[i], Widths[i], true);
                if (2 <= i && i <= 4) column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                // 全体の行を常に最後に置く。
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
                _grid.Columns.Add(column);
            }
            _grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var id = (string)_grid.Rows[e.RowIndex].Tag;
                var handler = DeviceActivated;
                if (id != "" && handler != null) handler(id);
            };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
            bar.Controls.Add(Ui.Button("CSV 出力...", () => Ui.SaveCsv(this, "消費電力.csv", PowerReport.ToCsv(_document.Project))));
            bar.Controls.Add(Ui.Button("未登録の電源をカタログから補完", fillFromCatalog));
            bar.Controls.Add(Ui.Label("盤・リモート機器の接続口 1 つが 1 系統です。上位の系統は下位の系統を含むため、各行の和は全体と一致しないことがあります。"));
            Controls.Add(_grid);
            Controls.Add(bar);
        }

        public event Action<string> DeviceActivated;

        public void Reload()
        {
            _grid.Rows.Clear();
            foreach (var item in PowerReport.Build(_document.Project))
            {
                var row = _grid.Rows[_grid.Rows.Add(PowerReport.Cells(item))];
                row.Tag = item.DeviceId;
                row.Cells[6].Style.ForeColor = DiagramRenderer.LevelColor(IssueLevel.Warning);
                if (item.IsTotal) row.DefaultCellStyle.BackColor = Color.FromArgb(232, 240, 250);
            }
        }
    }
}
