using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>区分別・検索付きのカタログ一覧。</summary>
    internal class CatalogTree : UserControl
    {
        private readonly TextBox _search = new TextBox { Dock = DockStyle.Top };
        private readonly TreeView _tree = new TreeView
        {
            Dock = DockStyle.Fill, HideSelection = false, ShowNodeToolTips = true, BorderStyle = BorderStyle.None, ItemHeight = 22
        };
        private Catalog _catalog = new Catalog();

        public CatalogTree()
        {
            var images = new ImageList { ImageSize = new Size(18, 18), ColorDepth = ColorDepth.Depth32Bit };
            foreach (var category in EnumText.Values<PartCategory>())
            {
                var bitmap = new Bitmap(18, 18);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    DeviceSymbol.Draw(g, category, new RectangleF(1, 1, 16, 16));
                }
                images.Images.Add(category.ToString(), bitmap);
            }
            _tree.ImageList = images;
            var hint = new Label { Text = "検索（型式・品名・メーカー・形状）", Dock = DockStyle.Top, AutoSize = false, Height = 20, ForeColor = Color.DimGray };
            Controls.Add(_tree);
            Controls.Add(_search);
            Controls.Add(hint);
            _search.TextChanged += (s, e) => Reload();
            _tree.AfterSelect += (s, e) => Raise(ItemSelected);
            _tree.NodeMouseDoubleClick += (s, e) =>
            {
                if (e.Node.Tag is CatalogItem) Raise(ItemActivated);
            };
            // ドラッグ対象は、移動中に通過した行ではなくボタンを押した行とする。
            CatalogItem pressed = null;
            _tree.MouseDown += (s, e) =>
            {
                var node = _tree.GetNodeAt(e.Location);
                pressed = node == null ? null : node.Tag as CatalogItem;
            };
            _tree.ItemDrag += (s, e) =>
            {
                var item = pressed;
                if (item == null || !AllowItemDrag) return;
                _tree.DoDragDrop(new DataObject(DiagramCanvas.DragFormat, item.CatalogId), DragDropEffects.Copy);
            };
        }

        /// <summary>表示対象の絞り込み。null は全件。</summary>
        public Func<CatalogItem, bool> Filter { get; set; }
        public bool AllowItemDrag { get; set; }
        public event EventHandler ItemSelected;
        public event EventHandler ItemActivated;

        public CatalogItem SelectedItem
        {
            get { return _tree.SelectedNode == null ? null : _tree.SelectedNode.Tag as CatalogItem; }
        }

        public void Show(Catalog catalog)
        {
            _catalog = catalog;
            Reload();
        }

        public void SelectItem(string catalogId)
        {
            foreach (TreeNode group in _tree.Nodes)
                foreach (TreeNode node in group.Nodes)
                    if (((CatalogItem)node.Tag).CatalogId == catalogId)
                    {
                        _tree.SelectedNode = node;
                        node.EnsureVisible();
                    }
        }

        private void Reload()
        {
            var words = _search.Text.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            var items = _catalog.Items.Where(i => (Filter == null || Filter(i)) && words.All(w => Matches(i, w)));
            _tree.BeginUpdate();
            _tree.Nodes.Clear();
            foreach (var group in items.GroupBy(i => i.Category).OrderBy(x => (int)x.Key))
            {
                var key = group.Key.ToString();
                var parent = new TreeNode(EnumText.Of(group.Key) + " (" + group.Count() + ")") { ImageKey = key, SelectedImageKey = key };
                foreach (var item in group.OrderBy(i => i.Model, StringComparer.Ordinal))
                    parent.Nodes.Add(new TreeNode(string.IsNullOrWhiteSpace(item.Name) ? item.Model : item.Name + "  " + item.LengthText)
                    {
                        Tag = item, ImageKey = key, SelectedImageKey = key,
                        ToolTipText = item.Maker + " " + item.Model + "\n" + item.EndsSummary
                    });
                _tree.Nodes.Add(parent);
            }
            _tree.ExpandAll();
            if (0 < _tree.Nodes.Count) _tree.Nodes[0].EnsureVisible();
            _tree.EndUpdate();
            Raise(ItemSelected);
        }

        private static bool Matches(CatalogItem item, string word)
        {
            var text = string.Join("\n", new List<string> { item.Maker, item.Model, item.Name, item.EndsSummary, EnumText.Of(item.Category) });
            return 0 <= text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
