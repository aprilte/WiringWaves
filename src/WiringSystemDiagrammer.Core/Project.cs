using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>図面に配置した機器。</summary>
    public class Device
    {
        [XmlAttribute] public string Id { get; set; } = NewId.Create();
        [XmlAttribute] public string Tag { get; set; } = "";
        [XmlAttribute] public float X { get; set; }
        [XmlAttribute] public float Y { get; set; }

        /// <summary>true のとき接続口の左右を入れ替えて表示する。</summary>
        [XmlAttribute] public bool Mirrored { get; set; }
        public string Location { get; set; } = "";
        public string Note { get; set; } = "";
        public CatalogItem Spec { get; set; } = new CatalogItem();

        /// <summary>配線時に自動で入れる M8-M12 変換。null は指定なし。</summary>
        public CatalogItem Adapter { get; set; }

        public Port FindPort(string portId)
        {
            return Spec.Ports.FirstOrDefault(p => p.Id == portId);
        }

        public PortSide SideOf(Port port)
        {
            if (!Mirrored) return port.Side;
            return port.Side == PortSide.Left ? PortSide.Right : PortSide.Left;
        }
    }

    /// <summary>配線の途中に入る中継コネクタ・中継ケーブル。</summary>
    public class RelayPart
    {
        [XmlAttribute] public string Id { get; set; } = NewId.Create();

        /// <summary>true のとき端末 [1] を接続元側へ向ける。</summary>
        [XmlAttribute] public bool Reversed { get; set; }
        public CatalogItem Spec { get; set; } = new CatalogItem();

        [XmlIgnore] public Termination FromEnd { get { return End(Reversed ? 1 : 0); } }
        [XmlIgnore] public Termination ToEnd { get { return End(Reversed ? 0 : 1); } }

        private Termination End(int index)
        {
            return index < Spec.Ports.Count ? Spec.Ports[index].End : new Termination();
        }
    }

    /// <summary>接続元から接続先への配線 1 系統。</summary>
    public class Connection
    {
        [XmlAttribute] public string Id { get; set; } = NewId.Create();
        [XmlAttribute] public string WireNo { get; set; } = "";
        [XmlAttribute] public string FromDevice { get; set; } = "";
        [XmlAttribute] public string FromPort { get; set; } = "";
        [XmlAttribute] public string ToDevice { get; set; } = "";
        [XmlAttribute] public string ToPort { get; set; } = "";

        /// <summary>経路の折れ位置の手動調整量。</summary>
        [XmlAttribute] public float RouteOffset { get; set; }
        public string Note { get; set; } = "";
        public List<RelayPart> Relays { get; set; } = new List<RelayPart>();

        public bool Uses(string deviceId)
        {
            return FromDevice == deviceId || ToDevice == deviceId;
        }
    }

    /// <summary>部品 1 行分の手配情報。Key で部品と対応付ける。</summary>
    public class ProcurementRecord
    {
        private DateTime? _orderDate;
        private DateTime? _dueDate;

        [XmlAttribute] public string Key { get; set; } = "";
        [XmlAttribute] public ProcurementStatus Status { get; set; }
        public int OrderedQty { get; set; }
        public int ReceivedQty { get; set; }
        public DateTime? OrderDate { get { return _orderDate; } set { _orderDate = DateOnly(value); } }
        public DateTime? DueDate { get { return _dueDate; } set { _dueDate = DateOnly(value); } }
        public string Supplier { get; set; } = "";
        public string OrderNo { get; set; } = "";
        public string Note { get; set; } = "";

        /// <summary>図面から部品が消えた後も手配済み品を表示するための控え。</summary>
        public CatalogItem Part { get; set; }

        /// <summary>時刻とタイムゾーンを落とす。残すと時差のある PC で開いたときに日付がずれる。</summary>
        private static DateTime? DateOnly(DateTime? value)
        {
            return value == null ? (DateTime?)null : DateTime.SpecifyKind(value.Value.Date, DateTimeKind.Unspecified);
        }
    }

    public class Project
    {
        /// <summary>読み込める最新の形式。2 で、機器に記録した変換と中継盤を追加した。</summary>
        public const int CurrentFormatVersion = 2;

        /// <summary>この図面を正しく扱うのに必要な形式。新しい要素が無ければ 1 とし、以前の版でも開けるようにする。</summary>
        [XmlIgnore]
        public int RequiredFormatVersion
        {
            get { return Devices.Any(d => d.Adapter != null || d.Spec.Category == PartCategory.RelayBox) ? 2 : 1; }
        }

        [XmlAttribute] public int FormatVersion { get; set; } = 1;
        public string Title { get; set; } = "";
        public string DrawingNo { get; set; } = "";
        public string Author { get; set; } = "";
        public List<Device> Devices { get; set; } = new List<Device>();
        public List<Connection> Connections { get; set; } = new List<Connection>();
        public List<ProcurementRecord> Procurements { get; set; } = new List<ProcurementRecord>();

        /// <summary>
        /// 使用中のコネクタ画像。ファイル保存時だけ値を持つ（編集中に持つと Undo 履歴へ毎回複製されるため、
        /// 編集中は ProjectDocument.EmbeddedImages に置く）。
        /// </summary>
        public List<ConnectorImage> Images { get; set; }

        public bool ShouldSerializeImages()
        {
            return Images != null && 0 < Images.Count;
        }

        /// <summary>機器と中継部品のすべての端末。</summary>
        public IEnumerable<Termination> AllTerminations()
        {
            return Devices.Select(d => d.Spec).Concat(Connections.SelectMany(c => c.Relays).Select(r => r.Spec))
                .SelectMany(s => s.Ports).Select(p => p.End);
        }

        public Device FindDevice(string id)
        {
            return Devices.FirstOrDefault(d => d.Id == id);
        }

        public Connection FindConnection(string id)
        {
            return Connections.FirstOrDefault(c => c.Id == id);
        }

        /// <summary>カタログ品目を複製して配置し、タグを採番する。</summary>
        public Device AddDevice(CatalogItem item, float x, float y)
        {
            if (item.IsRelay) throw new InvalidOperationException("中継部品は配線の上に配置してください。");
            var device = new Device { Spec = item.Clone(), X = x, Y = y };
            device.Tag = NextTag(string.IsNullOrWhiteSpace(item.TagPrefix)
                ? CatalogItem.DefaultTagPrefix(item.Category)
                : item.TagPrefix.Trim());
            Devices.Add(device);
            return device;
        }

        public string NextTag(string prefix)
        {
            var used = new HashSet<string>(Devices.Select(d => d.Tag), StringComparer.OrdinalIgnoreCase);
            var n = 1;
            while (used.Contains(prefix + n)) n++;
            return prefix + n;
        }

        public string NextWireNo()
        {
            var used = new HashSet<string>(Connections.Select(c => c.WireNo), StringComparer.OrdinalIgnoreCase);
            var n = 1;
            while (used.Contains("W" + n.ToString("000"))) n++;
            return "W" + n.ToString("000");
        }

        /// <summary>接続できない理由を返す。接続できるときは null。</summary>
        public string WhyCannotConnect(Device a, Port portA, Device b, Port portB)
        {
            if (a.Id == b.Id) return "同じ機器どうしは接続できません。";
            foreach (var end in new[] { Tuple.Create(a, portA), Tuple.Create(b, portB) })
            {
                // コネクタは 1 口 1 接続。端子台とバラ線は渡り配線があるため制限しない。
                if (end.Item2.End.Kind == TerminationKind.Connector && 0 < CountConnections(end.Item1.Id, end.Item2.Id))
                    return end.Item1.Tag + " / " + end.Item2.Name + " のコネクタは使用済みです。";
            }
            if (Connections.Any(c =>
                (c.FromDevice == a.Id && c.FromPort == portA.Id && c.ToDevice == b.Id && c.ToPort == portB.Id) ||
                (c.FromDevice == b.Id && c.FromPort == portB.Id && c.ToDevice == a.Id && c.ToPort == portA.Id)))
                return "この 2 点は接続済みです。";
            return null;
        }

        /// <summary>配線を追加する。盤・リモート・分岐の順に接続元になるよう向きをそろえる。</summary>
        public Connection Connect(Device a, Port portA, Device b, Port portB)
        {
            var reason = WhyCannotConnect(a, portA, b, portB);
            if (reason != null) throw new InvalidOperationException(reason);
            if (HostRank(a) < HostRank(b))
            {
                var d = a; a = b; b = d;
                var p = portA; portA = portB; portB = p;
            }
            var connection = new Connection
            {
                WireNo = NextWireNo(), FromDevice = a.Id, FromPort = portA.Id, ToDevice = b.Id, ToPort = portB.Id
            };
            Connections.Add(connection);
            foreach (var device in new[] { a, b }) AdapterAdvisor.Apply(this, connection, device);
            return connection;
        }

        public int CountConnections(string deviceId, string portId)
        {
            return Connections.Count(c =>
                (c.FromDevice == deviceId && c.FromPort == portId) || (c.ToDevice == deviceId && c.ToPort == portId));
        }

        public void RemoveDevice(string deviceId)
        {
            Connections.RemoveAll(c => c.Uses(deviceId));
            Devices.RemoveAll(d => d.Id == deviceId);
        }

        /// <summary>機器仕様を差し替える。無くなった接続口につながる配線は削除し、その本数を返す。</summary>
        public int ReplaceSpec(Device device, CatalogItem spec)
        {
            device.Spec = spec;
            return Connections.RemoveAll(c =>
                (c.FromDevice == device.Id && device.FindPort(c.FromPort) == null) ||
                (c.ToDevice == device.Id && device.FindPort(c.ToPort) == null));
        }

        /// <summary>配置済みの機器のうち、電源仕様が空のものをカタログから補い、件数を返す。</summary>
        public int FillPower(Catalog catalog)
        {
            return Devices.Count(d => !string.IsNullOrEmpty(d.Spec.CatalogId) && d.Spec.FillPower(catalog.Find(d.Spec.CatalogId)));
        }

        /// <summary>選択機器と、その間の配線を複製する。</summary>
        public List<Device> Duplicate(ICollection<string> deviceIds, float dx, float dy)
        {
            var map = new Dictionary<string, Device>();
            foreach (var source in Devices.Where(d => deviceIds.Contains(d.Id)).ToList())
            {
                var copy = AddDevice(source.Spec, source.X + dx, source.Y + dy);
                copy.Mirrored = source.Mirrored;
                copy.Location = source.Location;
                copy.Note = source.Note;
                copy.Adapter = source.Adapter == null ? null : source.Adapter.Clone();
                map[source.Id] = copy;
            }
            foreach (var source in Connections.Where(c => map.ContainsKey(c.FromDevice) && map.ContainsKey(c.ToDevice)).ToList())
            {
                var copy = XmlStore.Clone(source);
                copy.Id = NewId.Create();
                copy.WireNo = NextWireNo();
                copy.FromDevice = map[source.FromDevice].Id;
                copy.ToDevice = map[source.ToDevice].Id;
                foreach (var relay in copy.Relays) relay.Id = NewId.Create();
                Connections.Add(copy);
            }
            return map.Values.ToList();
        }

        private static int HostRank(Device device)
        {
            switch (device.Spec.Category)
            {
                case PartCategory.Panel: return 3;
                case PartCategory.RelayBox: // リモート機器とは上下が決まらないため、同じ順位にして配線した向きを残す。
                case PartCategory.Remote: return 2;
                case PartCategory.Branch: return 1;
                default: return 0;
            }
        }
    }
}
