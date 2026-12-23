using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer
{
    /// <summary>
    /// コネクタ外観画像の台帳（%AppData%\WiringSystemDiagrammer\connector-images.xml）。
    /// この PC の登録画像を優先し、無いものは図面ファイルに埋め込まれた画像で補う。
    /// </summary>
    internal class ConnectorImageStore
    {
        public static readonly string FilePath = Path.Combine(Path.GetDirectoryName(CatalogRepository.FilePath), "connector-images.xml");

        private readonly Func<IEnumerable<ConnectorImage>> _embedded;
        private readonly Dictionary<byte[], Image> _decoded = new Dictionary<byte[], Image>();
        private ConnectorImageLibrary _library = new ConnectorImageLibrary();

        public ConnectorImageStore(Func<IEnumerable<ConnectorImage>> embedded)
        {
            _embedded = embedded;
        }

        public event EventHandler Changed;

        /// <summary>この PC に登録した画像。</summary>
        public IList<ConnectorImage> Registered { get { return _library.Items; } }

        /// <summary>登録画像と図面埋め込み画像。前にあるものを優先する。</summary>
        public IEnumerable<ConnectorImage> All
        {
            get
            {
                var ids = new HashSet<string>(_library.Items.Select(i => i.Id));
                return _library.Items.Concat(_embedded().Where(i => !ids.Contains(i.Id)));
            }
        }

        public void Load()
        {
            if (File.Exists(FilePath)) _library = XmlStore.Load<ConnectorImageLibrary>(FilePath);
            Raise();
        }

        /// <summary>複製に対して変更し、保存に成功したときだけ反映する。</summary>
        public void Edit(Action<List<ConnectorImage>> change)
        {
            var copy = new ConnectorImageLibrary { Items = _library.Items.ToList() };
            change(copy.Items);
            XmlStore.Save(FilePath, copy);
            _library = copy;
            Raise();
        }

        /// <summary>端末に使う画像と、その嵌合側の向き。画像が無い、または壊れているときは null。</summary>
        public Image Find(Termination end, out ImageFacing facing)
        {
            var match = ConnectorImage.Match(All, end);
            facing = match == null ? ImageFacing.Front : match.Facing;
            return match == null ? null : Decode(match.Data);
        }

        public Image Decode(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            Image image;
            if (_decoded.TryGetValue(data, out image)) return image;
            try
            {
                using (var stream = new MemoryStream(data))
                using (var source = Image.FromStream(stream)) image = new Bitmap(source);
            }
            catch (ArgumentException)
            {
                image = null;
            }
            _decoded[data] = image;
            return image;
        }

        private void Raise()
        {
            var handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
