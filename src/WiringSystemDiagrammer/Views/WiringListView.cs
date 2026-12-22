using System;
using System.Drawing;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>配線一覧。行のダブルクリックで系統図の該当配線へ移る。</summary>
    internal class WiringListView : UserControl
    {
        private static readonly int[] Widths = { 60, 70, 90, 140, 330, 70, 90, 140, 50, 320, 160 };
        private readonly ProjectDocument _document;
        private readonly DataGridView _grid = Ui.Grid(true);

        public WiringListView(ProjectDocument document)
        {
            _document = document;
            for (var i = 0; i < WiringList.Headers.Length; i++)
                _grid.Columns.Add(Ui.Column("c" + i, WiringList.Headers[i], Widths[i], true));
            _grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var handler = WireActivated;
                if (handler != null) handler((string)_grid.Rows[e.RowIndex].Tag);
            };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
            bar.Controls.Add(Ui.Button("CSV 出力...", () => Ui.SaveCsv(this, "配線一覧.csv", WiringList.ToCsv(_document.Project))));
            bar.Controls.Add(Ui.Label("行をダブルクリックすると系統図の配線を表示します。"));
            Controls.Add(_grid);
            Controls.Add(bar);
        }

        public event Action<string> WireActivated;

        public void Reload()
        {
            _grid.Rows.Clear();
            foreach (var c in _document.Project.Connections)
            {
                var row = _grid.Rows[_grid.Rows.Add(WiringList.Row(_document.Project, c))];
                row.Tag = c.Id;
                var level = ConnectionChecker.Worst(ConnectionChecker.Check(_document.Project, c));
                row.Cells[8].Style.ForeColor = level == IssueLevel.Ok ? Color.SeaGreen : DiagramRenderer.LevelColor(level);
            }
        }
    }
}
