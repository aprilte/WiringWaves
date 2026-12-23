using System;
using System.IO;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer
{
    /// <summary>利用者ごとのカタログ保存先（%AppData%\WiringSystemDiagrammer\catalog.xml）。</summary>
    internal class CatalogRepository
    {
        public static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Ui.AppName, "catalog.xml");

        public Catalog Catalog { get; private set; } = new Catalog();

        /// <summary>初回は見本と同梱メーカーカタログで作る。読み込みに失敗した場合は例外を返し、既存ファイルには触れない。</summary>
        public void Load()
        {
            if (File.Exists(FilePath)) Catalog = XmlStore.Load<Catalog>(FilePath);
            else
            {
                var first = SampleCatalog.Create();
                first.Merge(MakerCatalog.LoadAll());
                Replace(first);
            }
        }

        public void Replace(Catalog catalog)
        {
            XmlStore.Save(FilePath, catalog);
            Catalog = catalog;
        }

        /// <summary>複製に対して変更し、保存に成功したときだけ反映する。</summary>
        public void Edit(Action<Catalog> change)
        {
            var copy = XmlStore.Clone(Catalog);
            change(copy);
            Replace(copy);
        }
    }
}
