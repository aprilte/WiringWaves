using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Xml.Serialization;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>系統図の表示モード。</summary>
    public enum DiagramViewMode
    {
        [Description("接続概念図")] Concept,
        [Description("コネクタ外観")] Appearance
    }

    /// <summary>登録画像の中で、嵌合する側（相手コネクタが付く側）が向いている方向。</summary>
    public enum ImageFacing
    {
        [Description("右")] Right,
        [Description("左")] Left,
        [Description("正面（反転しない）")] Front
    }

    /// <summary>コネクタ外観画像。カタログとは別に登録し、端末仕様で照合する。</summary>
    public class ConnectorImage
    {
        [XmlAttribute] public string Id { get; set; } = NewId.Create();
        [XmlAttribute] public string Name { get; set; } = "";
        [XmlAttribute] public ConnectorShape Shape { get; set; }

        /// <summary>None はオス・メス共通。</summary>
        [XmlAttribute] public ConnectorGender Gender { get; set; }

        /// <summary>0 は極数共通。</summary>
        [XmlAttribute] public int Pins { get; set; }

        /// <summary>空はコード共通。</summary>
        [XmlAttribute] public string Coding { get; set; } = "";
        [XmlAttribute] public ImageFacing Facing { get; set; }

        /// <summary>PNG 形式の画像データ。</summary>
        public byte[] Data { get; set; }

        [XmlIgnore]
        public string Target
        {
            get
            {
                return EnumText.Of(Shape) +
                       " / " + (string.IsNullOrEmpty(Coding) ? "コード共通" : Coding + "コード") +
                       " / " + (0 < Pins ? Pins + "P" : "極数共通") +
                       " / " + (Gender == ConnectorGender.None ? "オスメス共通" : EnumText.Of(Gender));
            }
        }

        /// <summary>端末仕様との一致度。-1 は対象外、それ以外は一致した指定項目の数。</summary>
        public int Score(Termination end)
        {
            if (end.Kind != TerminationKind.Connector || Shape == ConnectorShape.None || Shape != end.Shape) return -1;
            var score = 0;
            if (Gender != ConnectorGender.None)
            {
                if (Gender != end.Gender) return -1;
                score++;
            }
            if (0 < Pins)
            {
                if (Pins != end.Pins) return -1;
                score++;
            }
            var coding = (Coding ?? "").Trim();
            if (coding != "")
            {
                if (!string.Equals(coding, (end.Coding ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return -1;
                score++;
            }
            return score;
        }

        /// <summary>
        /// 端末に使う画像を選ぶ。個別指定があればそれを、無ければ一致する項目が最も多い画像を使う。
        /// 同点なら先に並んでいるものを優先する。該当が無ければ null。
        /// </summary>
        public static ConnectorImage Match(IEnumerable<ConnectorImage> images, Termination end)
        {
            if (end.Kind != TerminationKind.Connector) return null;
            ConnectorImage best = null;
            var bestScore = -1;
            foreach (var image in images)
            {
                if (!string.IsNullOrEmpty(end.ImageId) && image.Id == end.ImageId) return image;
                var score = image.Score(end);
                if (bestScore < score)
                {
                    bestScore = score;
                    best = image;
                }
            }
            return best;
        }
    }

    public class ConnectorImageLibrary
    {
        [XmlAttribute] public int FormatVersion { get; set; } = 1;
        public List<ConnectorImage> Items { get; set; } = new List<ConnectorImage>();
    }
}
