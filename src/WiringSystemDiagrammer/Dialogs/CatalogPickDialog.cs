using System;
using System.Drawing;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Views;

namespace WiringSystemDiagrammer.Dialogs
{
    /// <summary>カタログから 1 件選ぶ。</summary>
    internal class CatalogPickDialog : Form
    {
        private readonly CatalogTree _tree = new CatalogTree { Dock = DockStyle.Fill };

        public CatalogPickDialog(Catalog catalog, Func<CatalogItem, bool> filter, string title)
        {
            Text = title;
            Font = Ui.Font;
            ClientSize = new Size(460, 480);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(4) };
            var cancel = Ui.Button("キャンセル", () => { });
            cancel.DialogResult = DialogResult.Cancel;
            var ok = Ui.Button("選択", Accept);
            bar.Controls.Add(cancel);
            bar.Controls.Add(ok);
            Controls.Add(_tree);
            Controls.Add(bar);
            AcceptButton = ok;
            CancelButton = cancel;
            _tree.Filter = filter;
            _tree.ItemSelected += (s, e) => ok.Enabled = _tree.SelectedItem != null;
            _tree.ItemActivated += (s, e) => Accept();
            _tree.Show(catalog);
        }

        public CatalogItem Result { get; private set; }

        private void Accept()
        {
            if (_tree.SelectedItem == null) return;
            Result = _tree.SelectedItem;
            DialogResult = DialogResult.OK;
        }
    }
}
