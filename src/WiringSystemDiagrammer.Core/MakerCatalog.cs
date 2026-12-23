using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>
    /// 同梱のメーカーカタログ（Catalogs/*.xml、埋め込みリソース）。
    /// 型式・端末・ピン配置だけを持ち、製品画像は持たない（権利上、画像は利用者が登録する）。
    /// </summary>
    public static class MakerCatalog
    {
        private const string Prefix = "WiringSystemDiagrammer.Core.Catalogs.";

        public static List<string> ResourceNames
        {
            get
            {
                return typeof(MakerCatalog).Assembly.GetManifestResourceNames()
                    .Where(n => n.StartsWith(Prefix, System.StringComparison.Ordinal)).OrderBy(n => n, System.StringComparer.Ordinal).ToList();
            }
        }

        /// <summary>全メーカー分を 1 つのカタログにまとめて返す。</summary>
        public static Catalog LoadAll()
        {
            var result = new Catalog();
            foreach (var name in ResourceNames)
            {
                using (var stream = typeof(MakerCatalog).Assembly.GetManifestResourceStream(name))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    result.Merge(XmlStore.FromXml<Catalog>(reader.ReadToEnd()));
            }
            return result;
        }
    }
}
