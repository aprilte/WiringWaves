using System;
using System.Collections.Generic;
using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>カタログ一覧の段と、その並び順。種類と出力形式は、入力済みの品目があるときだけ段になる。</summary>
    public static class CatalogClass
    {
        /// <summary>種類の候補（表示順）。</summary>
        public static readonly string[] Kinds =
        {
            "光電センサ（透過型）", "光電センサ（回帰反射型）", "光電センサ（反射型）", "光電センサ（アンプ分離型）", "レーザセンサ", "ファイバセンサ",
            "近接センサ", "シリンダセンサ", "画像センサ（カメラ）", "圧力センサ", "流量センサ", "レベルセンサ", "セーフティドアセンサ", "ライトカーテン"
        };

        /// <summary>出力形式の候補（表示順）。</summary>
        public static readonly string[] Outputs = { "NPN", "PNP", "NPN/PNP切換", "NPN+PNP", "直流2線式", "フォトMOSリレー" };

        /// <summary>種類、出力形式の順の段。</summary>
        public static readonly Level[] Levels =
        {
            new Level(i => i.Kind, Kinds),
            new Level(i => i.Output, Outputs)
        };

        public class Level
        {
            private readonly Func<CatalogItem, string> _key;
            private readonly string[] _order;

            internal Level(Func<CatalogItem, string> key, string[] order)
            {
                _key = key;
                _order = order;
            }

            /// <summary>表示名と品目の組。候補順、候補外の名前順に並べる。空の品目は unclassified に返す。</summary>
            public List<KeyValuePair<string, List<CatalogItem>>> Split(IEnumerable<CatalogItem> items, out List<CatalogItem> unclassified)
            {
                var groups = items.GroupBy(i => (_key(i) ?? "").Trim()).ToList();
                unclassified = groups.Where(g => g.Key == "").SelectMany(g => g).ToList();
                return groups.Where(g => g.Key != "").OrderBy(g => Rank(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new KeyValuePair<string, List<CatalogItem>>(g.Key, g.ToList())).ToList();
            }

            private int Rank(string key)
            {
                var index = Array.IndexOf(_order, key);
                return index < 0 ? _order.Length : index;
            }
        }
    }
}
