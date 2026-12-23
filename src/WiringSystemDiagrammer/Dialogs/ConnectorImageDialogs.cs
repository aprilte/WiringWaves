using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Drawing;

namespace WiringSystemDiagrammer.Dialogs
{
    /// <summary>コネクタ画像の台帳。登録済み画像と、この図面で画像が無いコネクタを表示する。</summary>
    internal class ConnectorImageListDialog : Form
    {
        private readonly ConnectorImageStore _store;
        private readonly Project _project;
        private readonly DataGridView _registered = Ui.Grid(true);
        private readonly DataGridView _missing = Ui.Grid(true);

        public ConnectorImageListDialog(ConnectorImageStore store, Project project)
        {
            _store = store;
            _project = project;
            Text = "コネクタ画像の登録";
            Font = Ui.Font;
            ClientSize = new Size(760, 600);
            MinimumSize = new Size(560, 420);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;

            _registered.RowTemplate.Height = 56;
            _registered.Columns.Add(new DataGridViewImageColumn { Name = "image", HeaderText = "画像", Width = 90 });
            _registered.Columns.Add(Ui.Column("name", "名称", 210));
            _registered.Columns.Add(Ui.Column("target", "対象コネクタ", 270));
            _registered.Columns.Add(Ui.Column("facing", "嵌合側の向き", 140));
            _registered.CellDoubleClick += (s, e) =>
            {
                if (0 <= e.RowIndex) EditSelected();
            };
            _missing.Columns.Add(Ui.Column("target", "コネクタ", 270));
            _missing.Columns.Add(Ui.Column("count", "図面内の数", 90));
            _missing.CellDoubleClick += (s, e) =>
            {
                if (0 <= e.RowIndex) RegisterMissing();
            };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            bar.Controls.Add(Ui.Button("新規登録...", () => Add(new ConnectorImage { Shape = ConnectorShape.M12 })));
            bar.Controls.Add(Ui.Button("編集...", EditSelected));
            bar.Controls.Add(Ui.Button("削除", DeleteSelected));
            var close = Ui.Button("閉じる", () => { });
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            bottom.Controls.Add(Ui.Button("選択したコネクタの画像を登録...", RegisterMissing));
            bottom.Controls.Add(close);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(8) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(Ui.Label("登録済みの画像（一致する項目が多いものを自動で使います）"), 0, 0);
            root.Controls.Add(_registered, 0, 1);
            root.Controls.Add(bar, 0, 2);
            root.Controls.Add(Ui.Label("この図面で画像が無いコネクタ（仮アイコンで表示中）"), 0, 3);
            root.Controls.Add(_missing, 0, 4);
            root.Controls.Add(bottom, 0, 5);
            Controls.Add(root);
            Reload();
        }

        private void Reload()
        {
            _registered.Rows.Clear();
            foreach (var item in _store.Registered)
            {
                var row = _registered.Rows[_registered.Rows.Add(Thumbnail(item), item.Name, item.Target, EnumText.Of(item.Facing))];
                row.Tag = item;
            }
            _missing.Rows.Clear();
            ImageFacing facing;
            foreach (var group in _project.AllTerminations()
                .Where(e => e.Kind == TerminationKind.Connector && _store.Find(e, out facing) == null)
                .GroupBy(e => e.Summary).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var row = _missing.Rows[_missing.Rows.Add(group.Key, group.Count().ToString())];
                row.Tag = group.First();
            }
        }

        private Image Thumbnail(ConnectorImage item)
        {
            var bitmap = new Bitmap(80, 50);
            var source = _store.Decode(item.Data);
            if (source == null) return bitmap;
            var scale = Math.Min(80f / source.Width, 50f / source.Height);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(source, (80 - source.Width * scale) / 2, (50 - source.Height * scale) / 2, source.Width * scale, source.Height * scale);
            }
            return bitmap;
        }

        private void Add(ConnectorImage seed)
        {
            using (var dialog = new ConnectorImageDialog(seed, _store))
                if (dialog.ShowDialog(this) == DialogResult.OK) Change(items => items.Add(dialog.Result));
        }

        private void RegisterMissing()
        {
            if (_missing.CurrentRow == null) return;
            var end = (Termination)_missing.CurrentRow.Tag;
            Add(new ConnectorImage { Name = end.Summary, Shape = end.Shape, Gender = end.Gender, Pins = end.Pins, Coding = end.Coding });
        }

        private void EditSelected()
        {
            if (_registered.CurrentRow == null) return;
            var item = (ConnectorImage)_registered.CurrentRow.Tag;
            using (var dialog = new ConnectorImageDialog(item, _store))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    Change(items => items[items.FindIndex(i => i.Id == item.Id)] = dialog.Result);
        }

        private void DeleteSelected()
        {
            if (_registered.CurrentRow == null) return;
            var item = (ConnectorImage)_registered.CurrentRow.Tag;
            if (Ui.Confirm(this, "「" + item.Name + "」の画像を削除します。")) Change(items => items.RemoveAll(i => i.Id == item.Id));
        }

        private void Change(Action<List<ConnectorImage>> change)
        {
            try
            {
                _store.Edit(change);
                Reload();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "コネクタ画像を保存できませんでした。", ex);
            }
        }
    }

    /// <summary>コネクタ画像 1 件の登録・編集。</summary>
    internal class ConnectorImageDialog : Form
    {
        private readonly ConnectorImage _source;
        private readonly ConnectorImageStore _store;
        private readonly TextBox _name = new TextBox { Dock = DockStyle.Fill };
        private readonly ComboBox _shape = Combo(EnumText.Values<ConnectorShape>().Where(s => s != ConnectorShape.None).Select(s => EnumText.Of(s)));
        private readonly ComboBox _gender = Combo(new[] { "共通" }.Concat(EnumText.Texts<ConnectorGender>().Skip(1)));
        private readonly NumericUpDown _pins = new NumericUpDown { Maximum = 999, Dock = DockStyle.Fill };
        private readonly TextBox _coding = new TextBox { Dock = DockStyle.Fill };
        private readonly ComboBox _facing = Combo(EnumText.Texts<ImageFacing>());
        private readonly PictureBox _picture = new PictureBox
        {
            Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle
        };
        private byte[] _data;

        public ConnectorImageDialog(ConnectorImage source, ConnectorImageStore store)
        {
            _source = source;
            _store = store;
            Text = "コネクタ画像";
            Font = Ui.Font;
            ClientSize = new Size(480, 460);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;

            _name.Text = source.Name;
            _shape.SelectedItem = EnumText.Of(source.Shape);
            _gender.SelectedIndex = (int)source.Gender;
            _pins.Value = Math.Max(0, Math.Min(_pins.Maximum, source.Pins));
            _coding.Text = source.Coding;
            _facing.SelectedItem = EnumText.Of(source.Facing);
            SetData(source.Data);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Row(table, "名称", _name);
            Row(table, "形状", _shape);
            Row(table, "オス/メス", _gender);
            Row(table, "極数（0 = 共通）", _pins);
            Row(table, "コード（空 = 共通）", _coding);
            Row(table, "画像内の嵌合側の向き", _facing);
            var load = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };
            load.Controls.Add(Ui.Button("ファイルから...", LoadFile));
            load.Controls.Add(Ui.Button("クリップボードから", LoadClipboard));
            Row(table, "画像", load);
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            table.Controls.Add(_picture, 0, 7);
            table.SetColumnSpan(_picture, 2);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            var cancel = Ui.Button("キャンセル", () => { });
            cancel.DialogResult = DialogResult.Cancel;
            var ok = Ui.Button("OK", Accept);
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(buttons, 0, 8);
            table.SetColumnSpan(buttons, 2);
            Controls.Add(table);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public ConnectorImage Result { get; private set; }

        private void LoadFile()
        {
            using (var dialog = new OpenFileDialog { Filter = "画像 (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var image = Image.FromFile(dialog.FileName)) SetData(ConnectorPicture.Normalize(image));
                    if (_name.Text.Trim() == "") _name.Text = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
                }
                catch (OutOfMemoryException)
                {
                    // Image.FromFile は、画像として読めない形式のときにもこの例外を返す。
                    Ui.Info(this, "画像として読み込めないファイルです。\n" + dialog.FileName);
                }
                catch (Exception ex)
                {
                    Ui.Error(this, "画像を読み込めませんでした。", ex);
                }
            }
        }

        private void LoadClipboard()
        {
            using (var image = Clipboard.GetImage())
            {
                if (image == null) Ui.Info(this, "クリップボードに画像がありません。");
                else SetData(ConnectorPicture.Normalize(image));
            }
        }

        private void SetData(byte[] data)
        {
            _data = data;
            _picture.Image = _store.Decode(data);
        }

        private void Accept()
        {
            if (_data == null || _picture.Image == null)
            {
                Ui.Info(this, "画像を指定してください。");
                return;
            }
            var result = new ConnectorImage
            {
                Id = _source.Id, Name = _name.Text.Trim(), Shape = EnumText.Parse<ConnectorShape>((string)_shape.SelectedItem),
                Gender = (ConnectorGender)_gender.SelectedIndex, Pins = (int)_pins.Value, Coding = _coding.Text.Trim(),
                Facing = EnumText.Parse<ImageFacing>((string)_facing.SelectedItem), Data = _data
            };
            if (result.Name == "") result.Name = result.Target;
            Result = result;
            DialogResult = DialogResult.OK;
        }

        private static ComboBox Combo(IEnumerable<string> items)
        {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            combo.Items.AddRange(items.Cast<object>().ToArray());
            combo.SelectedIndex = 0;
            return combo;
        }

        private static void Row(TableLayoutPanel table, string caption, Control control)
        {
            var row = table.RowStyles.Count;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(Ui.Label(caption), 0, row);
            table.Controls.Add(control, 1, row);
        }
    }
}
