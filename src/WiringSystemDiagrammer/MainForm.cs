using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;
using WiringSystemDiagrammer.Dialogs;
using WiringSystemDiagrammer.Drawing;
using WiringSystemDiagrammer.Views;

namespace WiringSystemDiagrammer
{
    internal class MainForm : Form
    {
        private const string ProjectFilter = "配線系統図 (*.wsdx)|*.wsdx";
        private const string CatalogFilter = "カタログ (*.xml)|*.xml";
        private readonly ProjectDocument _document = new ProjectDocument();
        private readonly CatalogRepository _repository = new CatalogRepository();
        private readonly ConnectorImageStore _images;
        private readonly RadioButton _conceptButton = ModeButton(DiagramViewMode.Concept);
        private readonly RadioButton _appearanceButton = ModeButton(DiagramViewMode.Appearance);
        private readonly DiagramCanvas _canvas;
        private readonly CatalogTree _palette = new CatalogTree { Dock = DockStyle.Fill, AllowItemDrag = true };
        private readonly InspectorPanel _inspector;
        private readonly WiringListView _wiringList;
        private readonly PartsView _parts;
        private readonly PowerView _power;
        private readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly SplitContainer _left = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        private readonly SplitContainer _right = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
        private readonly ToolStripStatusLabel _status = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripStatusLabel _counts = new ToolStripStatusLabel();
        private readonly List<Action> _refreshCommands = new List<Action>();
        private readonly string _startupFile;

        public MainForm(string startupFile)
        {
            _startupFile = startupFile;
            Font = Ui.Font;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1400, 860);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            _images = new ConnectorImageStore(() => _document.EmbeddedImages);
            _canvas = new DiagramCanvas(_document, _images) { Dock = DockStyle.Fill, FindCatalogItem = id => _repository.Catalog.Find(id) };
            _inspector = new InspectorPanel(_document, _canvas, () => _repository.Catalog, _images) { Dock = DockStyle.Fill };
            _wiringList = new WiringListView(_document) { Dock = DockStyle.Fill };
            _parts = new PartsView(_document) { Dock = DockStyle.Fill };
            _power = new PowerView(_document, FillPower) { Dock = DockStyle.Fill };

            BuildPages();
            BuildMenu();
            var toast = new AdapterToast(_document, () => _repository.Catalog);
            _canvas.Controls.Add(toast);
            _canvas.DevicePlaced += toast.Suggest;
            toast.Status += text => _status.Text = text;
            _canvas.Status += text => _status.Text = text;
            _canvas.ItemActivated += (s, e) =>
            {
                if (_canvas.SelectedDevice != null) _inspector.EditDevice();
                else if (_canvas.SelectedConnection != null) _inspector.AddRelayFromCatalog();
            };
            _palette.ItemActivated += (s, e) => _canvas.AddItem(_palette.SelectedItem, null);
            _wiringList.WireActivated += id =>
            {
                _tabs.SelectedIndex = 0;
                _canvas.Select(new[] { id });
            };
            _power.DeviceActivated += id =>
            {
                _tabs.SelectedIndex = 0;
                _canvas.Select(new[] { id });
            };
            _tabs.SelectedIndexChanged += (s, e) =>
            {
                _inspector.Apply();
                RefreshPage();
            };
            _document.Changed += (s, e) => RefreshAll();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _left.SplitterDistance = 280;
            _right.SplitterDistance = Math.Max(200, _right.Width - 330);
            try
            {
                _repository.Load();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "カタログを読み込めませんでした。空のカタログで起動します。\n" + CatalogRepository.FilePath, ex);
            }
            try
            {
                _images.Load();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "コネクタ画像を読み込めませんでした。仮アイコンで表示します。\n" + ConnectorImageStore.FilePath, ex);
            }
            _palette.Show(_repository.Catalog);
            RefreshAll();
            if (_startupFile != null) Open(_startupFile);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!ConfirmDiscard()) e.Cancel = true;
        }

        private void BuildPages()
        {
            var palettePanel = new Panel { Dock = DockStyle.Fill };
            var paletteBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(2) };
            paletteBar.Controls.Add(Ui.Button("新規登録...", NewCatalogItem));
            paletteBar.Controls.Add(Ui.Button("編集...", EditCatalogItem));
            paletteBar.Controls.Add(Ui.Button("複製...", CopyCatalogItem));
            paletteBar.Controls.Add(Ui.Button("削除", DeleteCatalogItem));
            palettePanel.Controls.Add(_palette);
            palettePanel.Controls.Add(paletteBar);
            _left.Panel1.Controls.Add(palettePanel);
            _left.Panel2.Controls.Add(_right);
            var modeBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(2) };
            modeBar.Controls.Add(Ui.Label("表示モード"));
            modeBar.Controls.Add(_conceptButton);
            modeBar.Controls.Add(_appearanceButton);
            modeBar.Controls.Add(Ui.Button("コネクタ画像の登録...", EditImages));
            _conceptButton.Checked = true;
            _appearanceButton.CheckedChanged += (s, e) =>
                _canvas.ViewMode = _appearanceButton.Checked ? DiagramViewMode.Appearance : DiagramViewMode.Concept;
            _right.Panel1.Controls.Add(_canvas);
            _right.Panel1.Controls.Add(modeBar);
            _right.Panel2.Controls.Add(_inspector);

            AddPage("系統図", _left);
            AddPage("配線一覧", _wiringList);
            AddPage("部品図・手配", _parts);
            AddPage("消費電力", _power);
            Controls.Add(_tabs);
            var status = new StatusStrip();
            status.Items.Add(_status);
            status.Items.Add(_counts);
            Controls.Add(status);
        }

        private static RadioButton ModeButton(DiagramViewMode mode)
        {
            return new RadioButton { Text = EnumText.Of(mode), Appearance = Appearance.Button, AutoSize = true, Padding = new Padding(4, 1, 4, 1) };
        }

        private void ToggleMode()
        {
            if (_appearanceButton.Checked) _conceptButton.Checked = true;
            else _appearanceButton.Checked = true;
        }

        private void EditImages()
        {
            _inspector.Apply();
            using (var dialog = new ConnectorImageListDialog(_images, _document.Project)) dialog.ShowDialog(this);
        }

        private void AddPage(string title, Control content)
        {
            var page = new TabPage(title);
            page.Controls.Add(content);
            _tabs.TabPages.Add(page);
        }

        private void BuildMenu()
        {
            var menu = new MenuStrip();
            var file = TopMenu(menu, "ファイル(&F)");
            Item(file, "新規(&N)", Keys.Control | Keys.N, () => { if (ConfirmDiscard()) { _document.New(); _canvas.ZoomToFit(); } });
            Item(file, "開く(&O)...", Keys.Control | Keys.O, OpenWithDialog);
            Item(file, "上書き保存(&S)", Keys.Control | Keys.S, () => Save(false));
            Item(file, "名前を付けて保存(&A)...", Keys.Control | Keys.Shift | Keys.S, () => Save(true));
            file.DropDownItems.Add(new ToolStripSeparator());
            Item(file, "図面情報(&I)...", Keys.None, EditProjectInfo);
            Item(file, "系統図を PNG 出力(&E)...", Keys.None, ExportPng, HasDevices);
            Item(file, "系統図を印刷(&P)...", Keys.Control | Keys.P, Print, HasDevices);
            file.DropDownItems.Add(new ToolStripSeparator());
            Item(file, "サンプル図面を開く", Keys.None, OpenSample);
            Item(file, "終了(&X)", Keys.None, Close);

            var edit = TopMenu(menu, "編集(&E)");
            Item(edit, "元に戻す(&U)", Keys.Control | Keys.Z, () => { _inspector.Apply(); _document.Undo(); }, () => _document.CanUndo);
            Item(edit, "やり直し(&R)", Keys.Control | Keys.Y, _document.Redo, () => _document.CanRedo);
            edit.DropDownItems.Add(new ToolStripSeparator());
            // Delete と Ctrl+A はテキスト入力と競合するため、キー操作はキャンバス側で処理する。
            Item(edit, "選択を削除", Keys.None, _canvas.DeleteSelection);
            Item(edit, "複製(&D)", Keys.Control | Keys.D, _canvas.DuplicateSelection);
            Item(edit, "左右反転(&M)", Keys.Control | Keys.M, _canvas.MirrorSelection);
            Item(edit, "すべて選択", Keys.None, _canvas.SelectAll);

            var view = TopMenu(menu, "表示(&V)");
            Item(view, "全体表示(&F)", Keys.F4, _canvas.ZoomToFit);
            Item(view, "拡大", Keys.F6, () => _canvas.ZoomAt(new Point(_canvas.Width / 2, _canvas.Height / 2), 1.25f));
            Item(view, "縮小", Keys.F5, () => _canvas.ZoomAt(new Point(_canvas.Width / 2, _canvas.Height / 2), 0.8f));
            Item(view, "接続概念図 / コネクタ外観の切り替え(&M)", Keys.F7, ToggleMode);
            var procurement = new ToolStripMenuItem("手配状態を系統図に表示(&P)") { CheckOnClick = true };
            procurement.CheckedChanged += (s, e) =>
            {
                _canvas.ShowProcurement = procurement.Checked;
                _status.Text = procurement.Checked ? "印の色：灰=未手配　黄=見積中　青=手配済　青緑=一部入荷　緑=入荷済・在庫" : "";
            };
            view.DropDownItems.Add(procurement);

            var catalog = TopMenu(menu, "カタログ(&C)");
            Item(catalog, "新規登録(&N)...", Keys.None, NewCatalogItem);
            Item(catalog, "選択品目を編集(&E)...", Keys.None, EditCatalogItem);
            Item(catalog, "選択品目を複製して登録(&C)...", Keys.None, CopyCatalogItem);
            Item(catalog, "選択品目を削除(&D)", Keys.None, DeleteCatalogItem);
            catalog.DropDownItems.Add(new ToolStripSeparator());
            Item(catalog, "同梱メーカーカタログを追加(&M)", Keys.None, AddMakerCatalogs);
            Item(catalog, "読み込み（追加）(&I)...", Keys.None, ImportCatalog);
            Item(catalog, "書き出し(&X)...", Keys.None, ExportCatalog);
            catalog.DropDownItems.Add(new ToolStripSeparator());
            Item(catalog, "コネクタ画像の登録(&G)...", Keys.None, EditImages);

            MainMenuStrip = menu;
            Controls.Add(menu);
        }

        private static ToolStripMenuItem TopMenu(MenuStrip menu, string text)
        {
            var item = new ToolStripMenuItem(text);
            menu.Items.Add(item);
            return item;
        }

        private void Item(ToolStripMenuItem parent, string text, Keys keys, Action action, Func<bool> enabled = null)
        {
            var item = new ToolStripMenuItem(text) { ShortcutKeys = keys };
            item.Click += (s, e) => action();
            parent.DropDownItems.Add(item);
            if (enabled != null) _refreshCommands.Add(() => item.Enabled = enabled());
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 文字入力中の Ctrl+Z / Ctrl+Y は入力欄自身の取り消しに任せる。
            var editing = ActiveTextBox(this) != null;
            if (editing && (keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y))) return false;
            if (_canvas.Focused && keyData == (Keys.Control | Keys.A))
            {
                _canvas.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static TextBoxBase ActiveTextBox(ContainerControl container)
        {
            var active = container.ActiveControl;
            while (active is ContainerControl) active = ((ContainerControl)active).ActiveControl;
            var grid = active as DataGridView;
            return grid == null ? active as TextBoxBase : grid.EditingControl as TextBoxBase;
        }

        private bool HasDevices()
        {
            return 0 < _document.Project.Devices.Count;
        }

        private void RefreshAll()
        {
            var p = _document.Project;
            var name = _document.FilePath == null ? "無題" : Path.GetFileName(_document.FilePath);
            Text = (_document.IsDirty ? "*" : "") + name + (p.Title == "" ? "" : "（" + p.Title + "）") + " - " + Ui.AppName;
            var levels = p.Connections.Select(c => ConnectionChecker.Worst(ConnectionChecker.Check(p, c))).ToList();
            _counts.Text = "機器 " + p.Devices.Count + "　配線 " + p.Connections.Count + "　接続NG " +
                           levels.Count(l => l == IssueLevel.Error) + "　注意 " + levels.Count(l => l == IssueLevel.Warning) + "　" + PowerReport.TotalText(p);
            foreach (var refresh in _refreshCommands) refresh();
            RefreshPage();
        }

        private void RefreshPage()
        {
            if (_tabs.SelectedIndex == 1) _wiringList.Reload();
            else if (_tabs.SelectedIndex == 2) _parts.Reload();
            else if (_tabs.SelectedIndex == 3) _power.Reload();
        }

        private void FillPower()
        {
            var filled = _document.Project.FillPower(_repository.Catalog);
            if (0 < filled) _document.Commit();
            Ui.Info(this, filled + " 台の電源仕様をカタログから補いました。登録済みの値は変更していません。");
        }

        private bool ConfirmDiscard()
        {
            ApplyPending();
            if (!_document.IsDirty) return true;
            var answer = MessageBox.Show(this, "変更を保存しますか？", Ui.AppName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return false;
            return answer == DialogResult.No || Save(false);
        }

        /// <summary>入力欄・一覧の編集途中の値を図面と履歴へ反映する。</summary>
        private void ApplyPending()
        {
            _inspector.Apply();
            _parts.Apply();
            _document.Commit();
        }

        private void OpenWithDialog()
        {
            if (!ConfirmDiscard()) return;
            using (var dialog = new OpenFileDialog { Filter = ProjectFilter })
                if (dialog.ShowDialog(this) == DialogResult.OK) Open(dialog.FileName);
        }

        private void Open(string path)
        {
            try
            {
                _document.Open(path);
                _canvas.ZoomToFit();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "図面を開けませんでした。\n" + path, ex);
            }
        }

        private bool Save(bool saveAs)
        {
            ApplyPending();
            var path = _document.FilePath;
            if (saveAs || path == null)
            {
                using (var dialog = new SaveFileDialog { Filter = ProjectFilter, FileName = path == null ? "配線系統図.wsdx" : Path.GetFileName(path) })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                    path = dialog.FileName;
                }
            }
            try
            {
                _document.Save(path, _images.All);
                _status.Text = "保存しました：" + path;
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "保存できませんでした。\n" + path, ex);
                return false;
            }
        }

        private void OpenSample()
        {
            if (!ConfirmDiscard()) return;
            _document.New();
            var sample = SampleCatalog.CreateProject(SampleCatalog.Create());
            var p = _document.Project;
            p.Title = sample.Title;
            p.DrawingNo = sample.DrawingNo;
            p.Devices = sample.Devices;
            p.Connections = sample.Connections;
            _document.Commit();
            _tabs.SelectedIndex = 0;
            _canvas.ZoomToFit();
        }

        private void EditProjectInfo()
        {
            _inspector.Apply();
            using (var dialog = new ProjectInfoDialog(_document.Project))
                if (dialog.ShowDialog(this) == DialogResult.OK) _document.Commit();
        }

        private void ExportPng()
        {
            using (var dialog = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = "配線系統図.png" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    SheetOutput.SaveDiagramPng(_document.Project, _images, _canvas.ViewMode, _canvas.ShowProcurement, dialog.FileName);
                    _status.Text = "出力しました：" + dialog.FileName;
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
                SheetOutput.PreviewDiagram(this, _document.Project, _images, _canvas.ViewMode, _canvas.ShowProcurement);
            }
            catch (Exception ex)
            {
                Ui.Error(this, "印刷プレビューを表示できませんでした。", ex);
            }
        }

        private void NewCatalogItem()
        {
            var item = new CatalogItem { Category = PartCategory.Sensor, TagPrefix = "" };
            item.Ports.Add(new Port { Name = "接続口", Side = PortSide.Left, End = Termination.Loose(3) });
            EditCatalog(item, "カタログ新規登録", true);
        }

        private void EditCatalogItem()
        {
            if (_palette.SelectedItem == null) _status.Text = "編集する品目をカタログから選択してください。";
            else EditCatalog(_palette.SelectedItem, "カタログ編集（配置済みの機器には反映されません）", false);
        }

        private void CopyCatalogItem()
        {
            if (_palette.SelectedItem == null)
            {
                _status.Text = "複製する品目をカタログから選択してください。";
                return;
            }
            var copy = _palette.SelectedItem.Clone();
            copy.CatalogId = "";
            foreach (var port in copy.Ports) port.Id = NewId.Create();
            EditCatalog(copy, "カタログ複製登録", true);
        }

        private void EditCatalog(CatalogItem source, string title, bool isNew)
        {
            using (var dialog = new CatalogItemDialog(source, title, !isNew && source.IsRelay, _images))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var item = dialog.Result;
                if (isNew) item.CatalogId = NewId.Create();
                ChangeCatalog(c =>
                {
                    var index = c.Items.FindIndex(i => i.CatalogId == item.CatalogId);
                    if (index < 0) c.Items.Add(item);
                    else c.Items[index] = item;
                });
                _palette.SelectItem(item.CatalogId);
            }
        }

        private void DeleteCatalogItem()
        {
            var item = _palette.SelectedItem;
            if (item == null) _status.Text = "削除する品目をカタログから選択してください。";
            else if (Ui.Confirm(this, item.Title + "\nをカタログから削除します。配置済みの機器は残ります。"))
                ChangeCatalog(c => c.Items.RemoveAll(i => i.CatalogId == item.CatalogId));
        }

        /// <summary>既存カタログへ後から追加する。登録済みの品目は利用者の編集を守るため変更せず、空の分類と電源仕様だけを補う。</summary>
        private void AddMakerCatalogs()
        {
            var added = 0;
            var filled = 0;
            var classed = 0;
            ChangeCatalog(c =>
            {
                var bundled = MakerCatalog.LoadAll();
                filled = c.FillPower(bundled);
                classed = c.FillClass(bundled);
                added = c.Merge(bundled);
            });
            Ui.Info(this, "同梱メーカーカタログから " + added + " 件を追加し、登録済みの品目に、分類 " + classed + " 件、電源仕様 " + filled +
                          " 件を補いました。登録済みの値は変更していません。");
        }

        private void ImportCatalog()
        {
            using (var dialog = new OpenFileDialog { Filter = CatalogFilter })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var imported = XmlStore.Load<Catalog>(dialog.FileName);
                    var added = 0;
                    ChangeCatalog(c => added = c.Merge(imported));
                    Ui.Info(this, added + " 件を追加しました。登録番号が既にある " + (imported.Items.Count - added) + " 件は変更していません。");
                }
                catch (Exception ex)
                {
                    Ui.Error(this, "カタログを読み込めませんでした。", ex);
                }
            }
        }

        private void ExportCatalog()
        {
            using (var dialog = new SaveFileDialog { Filter = CatalogFilter, FileName = "catalog.xml" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    XmlStore.Save(dialog.FileName, _repository.Catalog);
                }
                catch (Exception ex)
                {
                    Ui.Error(this, "カタログを書き出せませんでした。", ex);
                }
            }
        }

        private void ChangeCatalog(Action<Catalog> change)
        {
            try
            {
                _repository.Edit(change);
                _palette.Show(_repository.Catalog);
            }
            catch (Exception ex)
            {
                Ui.Error(this, "カタログを保存できませんでした。", ex);
            }
        }
    }
}
