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
        /// <summary>メーカーの直下がこの行数を超えるときは畳んで表示する。</summary>
        private const int ExpandLimit = 30;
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
            var hint = new Label { Text = "検索（型式・品名・種類・NPN/PNP・形状）", Dock = DockStyle.Top, AutoSize = false, Height = 20, ForeColor = Color.DimGray };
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
            var node = Leaves(_tree.Nodes).FirstOrDefault(n => ((CatalogItem)n.Tag).CatalogId == catalogId);
            if (node == null) return;
            _tree.SelectedNode = node;
            node.EnsureVisible();
        }

        private static IEnumerable<TreeNode> Leaves(TreeNodeCollection nodes)
        {
            return nodes.Cast<TreeNode>().SelectMany(n => n.Tag is CatalogItem ? new[] { n } : Leaves(n.Nodes));
        }

        private void Reload()
        {
            var words = _search.Text.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            var items = _catalog.Items.Where(i => (Filter == null || Filter(i)) && words.All(w => Matches(i, w)));
            var shown = 0;
            _tree.BeginUpdate();
            _tree.Nodes.Clear();
            foreach (var group in items.GroupBy(i => i.Category).OrderBy(x => (int)x.Key))
            {
                var key = group.Key.ToString();
                var parent = AddGroup(_tree.Nodes, EnumText.Of(group.Key), group.Count(), key);
                foreach (var makerGroup in group.GroupBy(i => (i.Maker ?? "").Trim()).OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    var maker = AddGroup(parent.Nodes, makerGroup.Key == "" ? "（メーカー未入力）" : makerGroup.Key, makerGroup.Count(), key);
                    AddItems(maker, makerGroup.ToList(), key, 0);
                    if (maker.Nodes.Count <= ExpandLimit) maker.Expand();
                    shown += makerGroup.Count();
                }
                parent.Expand();
            }
            if (shown <= ExpandLimit * 4) _tree.ExpandAll();
            if (0 < _tree.Nodes.Count) _tree.Nodes[0].EnsureVisible();
            _tree.EndUpdate();
            Raise(ItemSelected);
        }

        /// <summary>種類・出力形式の段を順に作り、最後に品目を並べる。分類の無い品目は、段を作らず同じ場所に並べる。</summary>
        private static void AddItems(TreeNode parent, List<CatalogItem> items, string key, int depth)
        {
            if (depth < CatalogClass.Levels.Length)
            {
                List<CatalogItem> unclassified;
                foreach (var group in CatalogClass.Levels[depth].Split(items, out unclassified))
                    AddItems(AddGroup(parent.Nodes, group.Key, group.Value.Count, key), group.Value, key, depth + 1);
                AddItems(parent, unclassified, key, depth + 1);
                return;
            }
            foreach (var item in items.OrderBy(i => i.Model, StringComparer.Ordinal).ThenBy(i => i.LengthM))
                parent.Nodes.Add(new TreeNode((item.Title + "  " + item.LengthText).Trim())
                {
                    Tag = item, ImageKey = key, SelectedImageKey = key, ToolTipText = ToolTipOf(item)
                });
        }

        private static TreeNode AddGroup(TreeNodeCollection nodes, string name, int count, string key)
        {
            var node = new TreeNode(name + " (" + count + ")") { ImageKey = key, SelectedImageKey = key };
            nodes.Add(node);
            return node;
        }

        private static string ToolTipOf(CatalogItem item)
        {
            var lines = new List<string> { item.Maker + " " + item.Model, (item.Kind + "  " + item.Output).Trim(), item.EndsSummary };
            lines.RemoveAll(string.IsNullOrWhiteSpace);
            lines.AddRange(item.Ports.Where(p => 0 < p.End.PinMap.Count)
                .Select(p => p.Name + "： " + string.Join(" / ", p.End.PinMap.Select(pin => pin.Text))));
            if (!string.IsNullOrWhiteSpace(item.Note)) lines.Add(item.Note);
            return string.Join("\n", lines);
        }

        private static bool Matches(CatalogItem item, string word)
        {
            var text = string.Join("\n", new List<string> { item.Maker, item.Model, item.Name, item.EndsSummary, EnumText.Of(item.Category), item.Kind, item.Output });
            return 0 <= text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
