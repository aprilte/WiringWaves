using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Dialogs
{
    /// <summary>接続口 1 つ分のピン配置（番号・線色・信号）を編集する。</summary>
    internal class PinMapDialog : Form
    {
        private readonly DataGridView _grid = Ui.Grid(false);

        public PinMapDialog(IEnumerable<PinInfo> pins, string title)
        {
            Text = title;
            Font = Ui.Font;
            ClientSize = new Size(480, 360);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            _grid.AllowUserToAddRows = true;
            _grid.AllowUserToDeleteRows = true;
            _grid.Columns.Add(Ui.Column("no", "ピン番号", 80));
            _grid.Columns.Add(Ui.Column("wire", "線色", 100));
            _grid.Columns.Add(Ui.Column("signal", "信号・接続先", 260));
            foreach (var pin in pins) _grid.Rows.Add(pin.No, pin.Wire, pin.Signal);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(4) };
            var cancel = Ui.Button("キャンセル", () => { });
            cancel.DialogResult = DialogResult.Cancel;
            bar.Controls.Add(cancel);
            bar.Controls.Add(Ui.Button("OK", Accept));
            Controls.Add(_grid);
            Controls.Add(bar);
            CancelButton = cancel;
        }

        public List<PinInfo> Result { get; private set; }

        private void Accept()
        {
            _grid.EndEdit();
            Result = _grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow)
                .Select(r => new PinInfo { No = Cell(r, "no"), Wire = Cell(r, "wire"), Signal = Cell(r, "signal") })
                .Where(p => p.Text != "").ToList();
            DialogResult = DialogResult.OK;
        }

        private static string Cell(DataGridViewRow row, string name)
        {
            return Convert.ToString(row.Cells[name].Value).Trim();
        }
    }
}
