using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Serialization;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>端末仕様（コネクタ・バラ線・端子台）。</summary>
    public class Termination
    {
        [XmlAttribute] public TerminationKind Kind { get; set; }
        [XmlAttribute] public ConnectorShape Shape { get; set; }
        [XmlAttribute] public ConnectorGender Gender { get; set; }

        /// <summary>極数。バラ線では芯数、端子台では端子数。0 は未指定。</summary>
        [XmlAttribute] public int Pins { get; set; }

        /// <summary>M12 の A / B / D / X など。空は未指定。</summary>
        [XmlAttribute] public string Coding { get; set; } = "";

        /// <summary>外観画像の個別指定。空は端末仕様による自動選択。</summary>
        [XmlAttribute] public string ImageId { get; set; } = "";

        public static Termination Connector(ConnectorShape shape, ConnectorGender gender, int pins, string coding = "")
        {
            return new Termination
            {
                Kind = TerminationKind.Connector, Shape = shape, Gender = gender, Pins = pins, Coding = coding
            };
        }

        public static Termination Loose(int cores)
        {
            return new Termination { Kind = TerminationKind.LooseWire, Pins = cores };
        }

        public static Termination Terminal(int points)
        {
            return new Termination { Kind = TerminationKind.Terminal, Pins = points };
        }

        public string Summary
        {
            get
            {
                var parts = new List<string>();
                switch (Kind)
                {
                    case TerminationKind.LooseWire:
                        parts.Add("バラ線");
                        if (0 < Pins) parts.Add(Pins + "芯");
                        break;
                    case TerminationKind.Terminal:
                        parts.Add("端子台");
                        if (0 < Pins) parts.Add(Pins + "点");
                        break;
                    default:
                        parts.Add(Shape == ConnectorShape.None ? "コネクタ" : EnumText.Of(Shape));
                        if (!string.IsNullOrEmpty(Coding)) parts.Add(Coding + "コード");
                        if (0 < Pins) parts.Add(Pins + "P");
                        if (Gender != ConnectorGender.None) parts.Add(EnumText.Of(Gender));
                        break;
                }
                return string.Join(" ", parts);
            }
        }
    }

    /// <summary>機器の接続口。中継部品では [0] が接続元側、[1] が接続先側の端末。</summary>
    public class Port
    {
        [XmlAttribute] public string Id { get; set; } = NewId.Create();
        [XmlAttribute] public string Name { get; set; } = "";
        [XmlAttribute] public PortSide Side { get; set; }
        public Termination End { get; set; } = new Termination();
    }

    /// <summary>カタログ品目。図面へ配置するときは複製して埋め込む（図面ファイル単体で完結させるため）。</summary>
    public class CatalogItem
    {
        /// <summary>カタログ登録番号。手入力品は空。</summary>
        [XmlAttribute] public string CatalogId { get; set; } = "";
        [XmlAttribute] public PartCategory Category { get; set; } = PartCategory.Other;
        public string Maker { get; set; } = "";
        public string Model { get; set; } = "";
        public string Name { get; set; } = "";
        public string TagPrefix { get; set; } = "";

        /// <summary>ケーブル長 [m]。ケーブル以外は 0。</summary>
        public decimal LengthM { get; set; }

        /// <summary>標準リードタイム [日]。0 は未登録。</summary>
        public int LeadTimeDays { get; set; }

        /// <summary>部品図・手配一覧へ計上するか。</summary>
        public bool IncludeInParts { get; set; } = true;
        public string Note { get; set; } = "";
        public List<Port> Ports { get; set; } = new List<Port>();

        [XmlIgnore]
        public bool IsRelay
        {
            get { return Category == PartCategory.RelayConnector || Category == PartCategory.RelayCable; }
        }

        /// <summary>盤・リモート機器のように、他の機器を接続される側か。</summary>
        [XmlIgnore]
        public bool IsHost
        {
            get { return Category == PartCategory.Panel || Category == PartCategory.Remote; }
        }

        [XmlIgnore]
        public string Title
        {
            get
            {
                var model = string.IsNullOrWhiteSpace(Model) ? "(型式未入力)" : Model;
                return string.IsNullOrWhiteSpace(Name) ? model : model + "  " + Name;
            }
        }

        [XmlIgnore]
        public string LengthText
        {
            get { return 0 < LengthM ? LengthM.ToString("0.###", CultureInfo.InvariantCulture) + "m" : ""; }
        }

        [XmlIgnore]
        public string EndsSummary
        {
            get { return string.Join(" / ", Ports.Select(p => p.End.Summary).Distinct()); }
        }

        public CatalogItem Clone()
        {
            return XmlStore.Clone(this);
        }

        public static string DefaultTagPrefix(PartCategory category)
        {
            switch (category)
            {
                case PartCategory.Panel: return "CP";
                case PartCategory.Remote: return "RIO";
                case PartCategory.Sensor: return "S";
                case PartCategory.Motor: return "M";
                case PartCategory.Actuator: return "ACT";
                case PartCategory.DoorSwitch: return "DS";
                case PartCategory.DoorLock: return "DL";
                case PartCategory.LightCurtain: return "LC";
                case PartCategory.SignalLight: return "PL";
                case PartCategory.Buzzer: return "BZ";
                default: return "X";
            }
        }
    }

    public class Catalog
    {
        [XmlAttribute] public int FormatVersion { get; set; } = 1;
        public List<CatalogItem> Items { get; set; } = new List<CatalogItem>();

        public CatalogItem Find(string catalogId)
        {
            return Items.FirstOrDefault(i => i.CatalogId == catalogId);
        }
    }

    public static class NewId
    {
        public static string Create()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 12);
        }
    }
}
