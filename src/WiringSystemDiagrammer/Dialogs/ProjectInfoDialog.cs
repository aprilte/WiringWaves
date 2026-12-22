using System.Drawing;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Dialogs
{
    /// <summary>図面名・図番・作成者。</summary>
    internal class ProjectInfoDialog : Form
    {
        public ProjectInfoDialog(Project project)
        {
            Text = "図面情報";
            Font = Ui.Font;
            ClientSize = new Size(400, 150);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            var title = new TextBox { Dock = DockStyle.Fill, Text = project.Title };
            var number = new TextBox { Dock = DockStyle.Fill, Text = project.DrawingNo };
            var author = new TextBox { Dock = DockStyle.Fill, Text = project.Author };
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.Controls.Add(Ui.Label("図面名"), 0, 0);
            table.Controls.Add(title, 1, 0);
            table.Controls.Add(Ui.Label("図番"), 0, 1);
            table.Controls.Add(number, 1, 1);
            table.Controls.Add(Ui.Label("作成者"), 0, 2);
            table.Controls.Add(author, 1, 2);
            var ok = Ui.Button("OK", () =>
            {
                project.Title = title.Text.Trim();
                project.DrawingNo = number.Text.Trim();
                project.Author = author.Text.Trim();
                DialogResult = DialogResult.OK;
            });
            var cancel = Ui.Button("キャンセル", () => { });
            cancel.DialogResult = DialogResult.Cancel;
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            bar.Controls.Add(cancel);
            bar.Controls.Add(ok);
            table.Controls.Add(bar, 1, 3);
            Controls.Add(table);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
