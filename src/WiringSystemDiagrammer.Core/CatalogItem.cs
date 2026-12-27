using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Xml.Serialization;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>
    /// ピン 1 本の割り付け。ケーブルの両端は番号・線色・信号で対応付ける（番号が両端で異なる品は信号欄に相手先を書く）。
    /// </summary>
    public class PinInfo
    {
        [XmlAttribute] public string No { get; set; } = "";

        /// <summary>芯線の色。空は未確認または電線なし。</summary>
        [XmlAttribute] public string Wire { get; set; } = "";
        [XmlAttribute] public string Signal { get; set; } = "";

        [XmlIgnore]
        public string Text
        {
            get { return string.Join(" ", new[] { No, Wire, Signal }.Where(t => !string.IsNullOrWhiteSpace(t))); }
        }
    }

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

        /// <summary>ピン配置。空は未登録。信号の追跡（SignalTrace）に使う。</summary>
        [XmlElement("Pin")] public List<PinInfo> PinMap { get; set; } = new List<PinInfo>();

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

        /// <summary>この口で受電する電源の電圧（DC24V など）。空は、受電しない口または未登録。</summary>
        [XmlAttribute, DefaultValue("")] public string Supply { get; set; } = "";

        /// <summary>消費電流 [mA]。0 は未登録（電力から換算）。</summary>
        [XmlAttribute, DefaultValue(typeof(decimal), "0")] public decimal CurrentMa { get; set; }

        /// <summary>消費電力 [W]。0 は未登録（電流から換算）。</summary>
        [XmlAttribute, DefaultValue(typeof(decimal), "0")] public decimal PowerW { get; set; }
        public Termination End { get; set; } = new Termination();

        [XmlIgnore]
        public bool HasPower
        {
            get { return !string.IsNullOrEmpty(Supply); }
        }
    }

    /// <summary>カタログ品目。図面へ配置するときは複製して埋め込む（図面ファイル単体で完結させるため）。</summary>
    public class CatalogItem
    {
        /// <summary>カタログ登録番号。手入力品は空。</summary>
        [XmlAttribute] public string CatalogId { get; set; } = "";
        [XmlAttribute] public PartCategory Category { get; set; } = PartCategory.Other;

        /// <summary>カタログ一覧での種類（光電センサ・近接センサなど）。候補は CatalogClass、自由入力も可。空は分類なし。</summary>
        [XmlAttribute, DefaultValue("")] public string Kind { get; set; } = "";

        /// <summary>カタログ一覧での出力形式（NPN / PNP など）。空は分類なし。</summary>
        [XmlAttribute, DefaultValue("")] public string Output { get; set; } = "";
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

        /// <summary>盤・リモート機器・中継盤・分岐コネクタのように、他の機器を接続される側か。</summary>
        [XmlIgnore]
        public bool IsHost
        {
            get { return Category == PartCategory.Panel || Category == PartCategory.Remote || IsJunction; }
        }

        /// <summary>中継盤・分岐コネクタのように、信号を内部で通り抜けさせる機器か。</summary>
        [XmlIgnore]
        public bool IsJunction
        {
            get { return Category == PartCategory.RelayBox || Category == PartCategory.Branch; }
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

        /// <summary>電源仕様がどの口にも無いときだけ、同じ品目の電源仕様を写す。写したら true。</summary>
        public bool FillPower(CatalogItem source)
        {
            if (source == null || Ports.Any(p => p.HasPower)) return false;
            foreach (var port in Ports)
            {
                var from = source.Ports.FirstOrDefault(p => p.Id == port.Id);
                if (from == null) continue;
                port.Supply = from.Supply;
                port.CurrentMa = from.CurrentMa;
                port.PowerW = from.PowerW;
            }
            return Ports.Any(p => p.HasPower);
        }

        /// <summary>空の分類（種類・出力形式）だけを、同じ品目から写す。写したら true。</summary>
        public bool FillClass(CatalogItem source)
        {
            if (source == null) return false;
            var before = Kind + "\n" + Output;
            if (string.IsNullOrEmpty(Kind)) Kind = source.Kind;
            if (string.IsNullOrEmpty(Output)) Output = source.Output;
            return before != Kind + "\n" + Output;
        }

        public CatalogItem Clone()
        {
            return XmlStore.Clone(this);
        }

        /// <summary>登録に必要な接続口の数。中継盤は左右の 2 口、分岐コネクタは幹線 1 + 枝 2 の 3 口（それ以上もある）。</summary>
        public static int MinPorts(PartCategory category)
        {
            return category == PartCategory.Branch ? 3 : category == PartCategory.RelayBox ? 2 : 1;
        }

        public static string DefaultTagPrefix(PartCategory category)
        {
            switch (category)
            {
                case PartCategory.Panel: return "CP";
                case PartCategory.RelayBox: return "JB";
                case PartCategory.Remote: return "RIO";
                case PartCategory.Sensor: return "S";
                case PartCategory.Motor: return "M";
                case PartCategory.Actuator: return "ACT";
                case PartCategory.DoorSwitch: return "DS";
                case PartCategory.DoorLock: return "DL";
                case PartCategory.LightCurtain: return "LC";
                case PartCategory.SignalLight: return "PL";
                case PartCategory.Buzzer: return "BZ";
                case PartCategory.Branch: return "BR";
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

        /// <summary>登録済みの品目のうち、電源仕様が空のものだけを補い、件数を返す。</summary>
        public int FillPower(Catalog source)
        {
            return Fill(source, (item, from) => item.FillPower(from));
        }

        /// <summary>登録済みの品目のうち、分類が空のものだけを補い、件数を返す。</summary>
        public int FillClass(Catalog source)
        {
            return Fill(source, (item, from) => item.FillClass(from));
        }

        private int Fill(Catalog source, Func<CatalogItem, CatalogItem, bool> fill)
        {
            var known = source.Items.Where(i => !string.IsNullOrEmpty(i.CatalogId)).ToDictionary(i => i.CatalogId);
            CatalogItem from;
            return Items.Count(i => known.TryGetValue(i.CatalogId ?? "", out from) && fill(i, from));
        }

        /// <summary>登録番号が未登録の品目だけを追加し、件数を返す。既存の品目は変更しない。</summary>
        public int Merge(Catalog other)
        {
            var known = new HashSet<string>(Items.Select(i => i.CatalogId));
            var added = 0;
            foreach (var item in other.Items)
            {
                if (string.IsNullOrEmpty(item.CatalogId)) item.CatalogId = NewId.Create();
                if (!known.Add(item.CatalogId)) continue;
                Items.Add(item);
                added++;
            }
            return added;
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
