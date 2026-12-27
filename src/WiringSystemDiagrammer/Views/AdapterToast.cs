using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Views
{
    /// <summary>M8 コネクタのセンサーを配置した直後に、M8-M12 変換を提案する通知。操作を止めず、放置すると消える。</summary>
    internal class AdapterToast : Panel
    {
        private const int VisibleSeconds = 20;
        private readonly ProjectDocument _document;
        private readonly Func<Catalog> _catalog;
        private readonly Label _message = new Label { AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3) };
        private readonly ComboBox _choices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 430, DropDownWidth = 520, MaxDropDownItems = 16 };
        private readonly Button _accept;
        private readonly Timer _timer = new Timer { Interval = 1000 };
        private List<CatalogItem> _candidates = new List<CatalogItem>();
        private string _deviceId;
        private int _left;

        public AdapterToast(ProjectDocument document, Func<Catalog> catalog)
        {
            _document = document;
            _catalog = catalog;
            Visible = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Color.FromArgb(255, 250, 225);
            BorderStyle = BorderStyle.FixedSingle;
            Cursor = Cursors.Default;
            _accept = Ui.Button("変換を付ける", Accept);
            var bar = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            bar.Controls.Add(_accept);
            bar.Controls.Add(Ui.Button("付けない", Hide));
            var body = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(6) };
            body.Controls.Add(_message);
            body.Controls.Add(_choices);
            body.Controls.Add(bar);
            Controls.Add(body);
            _timer.Tick += (s, e) =>
            {
                // 選んでいる間は消さない。
                if (_choices.DroppedDown || ClientRectangle.Contains(PointToClient(MousePosition))) _left = VisibleSeconds;
                else if (--_left <= 0) Hide();
            };
            _document.Changed += (s, e) =>
            {
                if (Visible && _document.Project.FindDevice(_deviceId) == null) Hide();
            };
        }

        public event Action<string> Status;

        /// <summary>対象の機器なら提案を表示する。対象外なら、前の提案をそのまま残す。</summary>
        public void Suggest(Device device)
        {
            if (AdapterAdvisor.Targets(device).Count == 0) return;
            var candidates = AdapterAdvisor.Candidates(_catalog(), device);
            var found = 0 < candidates.Count;
            _deviceId = device.Id;
            _message.Text = device.Tag + "（" + device.Spec.Model + "）は M8 コネクタです。" + (found
                ? "M8-M12 変換を付けますか？\n配線したときに自動で入ります。（候補 " + candidates.Count + " 件）"
                : "\n合う M8-M12 変換がカタログにありません。［カタログ］→［同梱メーカーカタログを追加］で追加できます。");
            _choices.Items.Clear();
            _choices.Items.AddRange(candidates.Select(c => (object)(c.Maker + " " + c.Model + "  " + c.LengthText + "  " + c.Name)).ToArray());
            _choices.SelectedIndex = found ? 0 : -1;
            _candidates = candidates;
            _choices.Visible = _accept.Visible = found;
            _left = VisibleSeconds;
            Show();
            Place();
            BringToFront();
            _timer.Start();
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null) Parent.Resize += (s, a) => Place();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) _timer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        private void Place()
        {
            if (Parent != null) Location = new Point(Math.Max(0, Parent.ClientSize.Width - Width - 12), Math.Max(0, Parent.ClientSize.Height - Height - 12));
        }

        private void Accept()
        {
            var device = _document.Project.FindDevice(_deviceId);
            var adapter = 0 <= _choices.SelectedIndex ? _candidates[_choices.SelectedIndex] : null;
            Hide();
            if (device == null || adapter == null) return;
            var inserted = AdapterAdvisor.Assign(_document.Project, device, adapter);
            _document.Commit();
            if (Status != null)
                Status(device.Tag + "：" + adapter.Model + (0 < inserted ? " を配線に入れました。" : " を記録しました。配線したときに入ります。"));
        }
    }
}
