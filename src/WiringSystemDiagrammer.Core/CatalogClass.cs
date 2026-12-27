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
            new Level("（種類なし）", i => i.Kind, Kinds),
            new Level("（出力形式なし）", i => i.Output, Outputs)
        };

        public class Level
        {
            private readonly string _empty;
            private readonly Func<CatalogItem, string> _key;
            private readonly string[] _order;

            internal Level(string empty, Func<CatalogItem, string> key, string[] order)
            {
                _empty = empty;
                _key = key;
                _order = order;
            }

            /// <summary>表示名と品目の組。候補順、候補外の名前順、空の順に並べる。どの品目も空なら 0 件を返す。</summary>
            public List<KeyValuePair<string, List<CatalogItem>>> Split(IEnumerable<CatalogItem> items)
            {
                var groups = items.GroupBy(i => (_key(i) ?? "").Trim()).ToList();
                if (groups.All(g => g.Key == "")) return new List<KeyValuePair<string, List<CatalogItem>>>();
                return groups.OrderBy(g => g.Key == "" ? _order.Length + 1 : Rank(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new KeyValuePair<string, List<CatalogItem>>(g.Key == "" ? _empty : g.Key, g.ToList())).ToList();
            }

            private int Rank(string key)
            {
                var index = Array.IndexOf(_order, key);
                return index < 0 ? _order.Length : index;
            }
        }
    }
}
