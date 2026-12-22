using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>
    /// 初回起動時の見本カタログ。型式はすべて架空（SAMPLE-）で、実在品の仕様・納期を示すものではない。
    /// </summary>
    public static class SampleCatalog
    {
        private const ConnectorGender Male = ConnectorGender.Male;
        private const ConnectorGender Female = ConnectorGender.Female;

        public static Catalog Create()
        {
            var catalog = new Catalog();
            var panel = Add(catalog, PartCategory.Panel, "CP-A", "制御盤（端子台8・LAN2）");
            for (var i = 1; i <= 8; i++) AddPort(panel, "TB" + i, PortSide.Right, Termination.Terminal(4));
            for (var i = 1; i <= 2; i++)
                AddPort(panel, "LAN" + i, PortSide.Right, Termination.Connector(ConnectorShape.Rj45, Female, 8));

            var remote = Add(catalog, PartCategory.Remote, "RIO-8M12", "リモートI/O 8点 M12");
            AddPort(remote, "LINK IN", PortSide.Left, Termination.Connector(ConnectorShape.M12, Female, 4, "D"));
            AddPort(remote, "PWR IN", PortSide.Left, Termination.Terminal(2));
            for (var i = 0; i <= 7; i++)
                AddPort(remote, "X" + i, PortSide.Right, Termination.Connector(ConnectorShape.M12, Female, 4, "A"));

            var remoteTb = Add(catalog, PartCategory.Remote, "RIO-8TB", "リモートI/O 8点 端子台");
            AddPort(remoteTb, "LINK IN", PortSide.Left, Termination.Connector(ConnectorShape.Rj45, Female, 8));
            AddPort(remoteTb, "PWR IN", PortSide.Left, Termination.Terminal(2));
            for (var i = 0; i <= 7; i++) AddPort(remoteTb, "Y" + i, PortSide.Right, Termination.Terminal(3));

            Single(catalog, PartCategory.Sensor, "PX-M12", "近接センサー M12コネクタ", Termination.Connector(ConnectorShape.M12, Male, 4, "A"));
            Single(catalog, PartCategory.Sensor, "PE-M8", "光電センサー M8コネクタ", Termination.Connector(ConnectorShape.M8, Male, 4));
            Single(catalog, PartCategory.Sensor, "PE-W3", "光電センサー バラ線", Termination.Loose(3));
            var motor = Add(catalog, PartCategory.Motor, "SV-400", "サーボモーター 400W");
            AddPort(motor, "動力", PortSide.Left, Termination.Connector(ConnectorShape.MetalCircular, Male, 4));
            AddPort(motor, "エンコーダ", PortSide.Left, Termination.Connector(ConnectorShape.MetalCircular, Male, 10));
            Single(catalog, PartCategory.Motor, "IM-200", "三相モーター 端子箱", Termination.Terminal(4));
            Single(catalog, PartCategory.Actuator, "VALVE-DIN", "電磁弁 DINコネクタ", Termination.Connector(ConnectorShape.DinValve, Male, 3));
            Single(catalog, PartCategory.Actuator, "CYL-W2", "電動シリンダ バラ線", Termination.Loose(2));
            Single(catalog, PartCategory.DoorSwitch, "DSW-M12", "安全ドアスイッチ", Termination.Connector(ConnectorShape.M12, Male, 8, "A"));
            Single(catalog, PartCategory.DoorLock, "LOCK-W8", "電磁ロック バラ線", Termination.Loose(8));
            var curtain = Add(catalog, PartCategory.LightCurtain, "LC-600", "ライトカーテン 600mm");
            AddPort(curtain, "投光器", PortSide.Left, Termination.Connector(ConnectorShape.M12, Male, 5, "A"));
            AddPort(curtain, "受光器", PortSide.Left, Termination.Connector(ConnectorShape.M12, Male, 8, "A"));
            Single(catalog, PartCategory.SignalLight, "TWR-3", "積層表示灯 3段", Termination.Loose(5));
            Single(catalog, PartCategory.Buzzer, "BZ-24", "ブザー DC24V", Termination.Loose(2));

            Relay(catalog, PartCategory.RelayConnector, "CN-M12F-TB", "M12 現地組立コネクタ メス", 0m,
                Termination.Terminal(4), Termination.Connector(ConnectorShape.M12, Female, 4, "A"));
            Relay(catalog, PartCategory.RelayConnector, "CN-DINF-TB", "DIN バルブコネクタ メス", 0m,
                Termination.Terminal(3), Termination.Connector(ConnectorShape.DinValve, Female, 3));
            Relay(catalog, PartCategory.RelayConnector, "JB-TB4", "中継端子台 4点", 0m,
                Termination.Terminal(4), Termination.Terminal(4));
            foreach (var length in new[] { 2m, 5m })
            {
                Relay(catalog, PartCategory.RelayCable, "CB-M12F-W4-" + length + "M", "M12メス - バラ線", length,
                    Termination.Loose(4), Termination.Connector(ConnectorShape.M12, Female, 4, "A"));
                Relay(catalog, PartCategory.RelayCable, "CB-M12M-M12F-" + length + "M", "M12オス - M12メス", length,
                    Termination.Connector(ConnectorShape.M12, Male, 4, "A"), Termination.Connector(ConnectorShape.M12, Female, 4, "A"));
            }
            Relay(catalog, PartCategory.RelayCable, "CB-M12F8-W8-5M", "M12 8Pメス - バラ線", 5m,
                Termination.Loose(8), Termination.Connector(ConnectorShape.M12, Female, 8, "A"));
            Relay(catalog, PartCategory.RelayCable, "CB-M12F5-W5-5M", "M12 5Pメス - バラ線", 5m,
                Termination.Loose(5), Termination.Connector(ConnectorShape.M12, Female, 5, "A"));
            Relay(catalog, PartCategory.RelayCable, "CB-RJ45-M12D-10M", "RJ45 - M12 Dコード", 10m,
                Termination.Connector(ConnectorShape.Rj45, Male, 8), Termination.Connector(ConnectorShape.M12, Male, 4, "D"));
            Relay(catalog, PartCategory.RelayCable, "CB-RJ45-RJ45-10M", "LANケーブル", 10m,
                Termination.Connector(ConnectorShape.Rj45, Male, 8), Termination.Connector(ConnectorShape.Rj45, Male, 8));
            Relay(catalog, PartCategory.RelayCable, "CB-PWR4-5M", "サーボ動力ケーブル", 5m,
                Termination.Loose(4), Termination.Connector(ConnectorShape.MetalCircular, Female, 4));
            Relay(catalog, PartCategory.RelayCable, "CB-W4-10M", "多芯ケーブル 4芯 両端バラ", 10m,
                Termination.Loose(4), Termination.Loose(4));
            return catalog;
        }

        /// <summary>操作確認用のサンプル図面。</summary>
        public static Project CreateProject(Catalog catalog)
        {
            var p = new Project { Title = "サンプル配線系統図", DrawingNo = "SAMPLE-001" };
            var cp1 = Place(p, catalog, "CP-A", 40, 40);
            var cp2 = Place(p, catalog, "CP-A", 40, 500);
            var rio = Place(p, catalog, "RIO-8M12", 760, 360);
            var tower = Place(p, catalog, "TWR-3", 760, 40);
            var buzzer = Place(p, catalog, "BZ-24", 760, 140);
            var curtain = Place(p, catalog, "LC-600", 760, 240);
            var s1 = Place(p, catalog, "PX-M12", 1360, 280);
            var s2 = Place(p, catalog, "PX-M12", 1360, 380);
            var s3 = Place(p, catalog, "PE-M8", 1360, 480);
            var door = Place(p, catalog, "DSW-M12", 760, 670);
            var locker = Place(p, catalog, "LOCK-W8", 760, 770);
            var valve = Place(p, catalog, "VALVE-DIN", 760, 870);

            Wire(p, catalog, cp1, 0, tower, 0);
            Wire(p, catalog, cp1, 1, buzzer, 0);
            Wire(p, catalog, cp1, 2, curtain, 0, "CB-M12F5-W5-5M");
            Wire(p, catalog, cp1, 3, curtain, 1, "CB-M12F8-W8-5M");
            Wire(p, catalog, cp1, 8, rio, 0, "CB-RJ45-M12D-10M");
            Wire(p, catalog, cp1, 7, rio, 1, "CB-W4-10M");
            Wire(p, catalog, rio, 2, s1, 0, "CB-M12M-M12F-2M");
            Wire(p, catalog, rio, 3, s2, 0, "CB-M12M-M12F-5M");
            Wire(p, catalog, rio, 4, s3, 0, "CB-M12M-M12F-2M");
            Wire(p, catalog, cp2, 0, door, 0, "CB-M12F8-W8-5M");
            Wire(p, catalog, cp2, 1, locker, 0);
            Wire(p, catalog, cp2, 2, valve, 0, "CB-W4-10M", "CN-DINF-TB");
            return p;
        }

        private static Device Place(Project p, Catalog c, string model, float x, float y)
        {
            return p.AddDevice(ByModel(c, model), x, y);
        }

        private static void Wire(Project p, Catalog c, Device a, int portA, Device b, int portB, params string[] relays)
        {
            var connection = p.Connect(a, a.Spec.Ports[portA], b, b.Spec.Ports[portB]);
            foreach (var relay in relays) ConnectionChecker.InsertRelay(p, connection, ByModel(c, relay));
        }

        private static CatalogItem ByModel(Catalog c, string model)
        {
            return c.Items.First(i => i.Model == "SAMPLE-" + model);
        }

        private static CatalogItem Add(Catalog catalog, PartCategory category, string model, string name)
        {
            var item = new CatalogItem
            {
                CatalogId = NewId.Create(), Category = category, Maker = "（見本）", Model = "SAMPLE-" + model, Name = name,
                TagPrefix = category == PartCategory.RelayCable || category == PartCategory.RelayConnector
                    ? "" : CatalogItem.DefaultTagPrefix(category)
            };
            catalog.Items.Add(item);
            return item;
        }

        private static void AddPort(CatalogItem item, string name, PortSide side, Termination end)
        {
            item.Ports.Add(new Port { Name = name, Side = side, End = end });
        }

        private static void Single(Catalog catalog, PartCategory category, string model, string name, Termination end)
        {
            AddPort(Add(catalog, category, model, name), "接続口", PortSide.Left, end);
        }

        private static void Relay(Catalog catalog, PartCategory category, string model, string name, decimal length,
            Termination a, Termination b)
        {
            var item = Add(catalog, category, model, name);
            item.LengthM = length;
            AddPort(item, "A端", PortSide.Left, a);
            AddPort(item, "B端", PortSide.Right, b);
        }
    }
}
