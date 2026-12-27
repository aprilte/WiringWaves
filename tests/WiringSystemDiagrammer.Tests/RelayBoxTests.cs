using System.Linq;
using NUnit.Framework;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Tests
{
    /// <summary>制御盤 - ケーブル - 中継盤 - ケーブル - センサー。</summary>
    public class RelayBoxTests
    {
        private static readonly Catalog All = MakerCatalog.LoadAll();
        private Project _project;
        private Device _panel;
        private Device _box;

        [SetUp]
        public void SetUp()
        {
            _project = new Project();
            var spec = new CatalogItem { Category = PartCategory.Panel };
            for (var i = 1; i <= 2; i++) spec.Ports.Add(new Port { Name = "TB" + i, Side = PortSide.Right, End = Termination.Terminal(4) });
            _panel = _project.AddDevice(spec, 0, 0);
            _box = _project.AddDevice(All.Find("COMMON:中継盤-4回路"), 300, 0);
        }

        private static Termination Wires(string colors)
        {
            var end = Termination.Loose(colors.Length);
            end.PinMap.AddRange(colors.Select(c => new PinInfo { Wire = c.ToString() }));
            return end;
        }

        private Device Sensor(decimal current)
        {
            var end = Wires("茶青黒");
            end.PinMap[0].Signal = "電源 +V";
            end.PinMap[1].Signal = "0V";
            end.PinMap[2].Signal = "出力";
            var spec = new CatalogItem { Category = PartCategory.Sensor };
            spec.Ports.Add(new Port { Name = "線", End = end, Supply = "DC24V", CurrentMa = current });
            return _project.AddDevice(spec, 600, 0);
        }

        /// <summary>盤の TBn から中継盤の Ln へ、両端バラ線のケーブルを引く。</summary>
        private Connection Trunk(int panelPort, int left, string colors)
        {
            var wire = Wire(_panel, "TB" + panelPort, _box, "L" + left);
            var cable = new CatalogItem { Category = PartCategory.RelayCable, Model = "CB", LengthM = 1 };
            cable.Ports.Add(new Port { End = Wires(colors) });
            cable.Ports.Add(new Port { End = Wires(colors) });
            ConnectionChecker.InsertRelay(_project, wire, cable);
            return wire;
        }

        private Connection Wire(Device a, string portA, Device b, string portB)
        {
            return _project.Connect(a, a.Spec.Ports.Single(p => p.Name == portA), b, b.Spec.Ports.Single(p => p.Name == portB));
        }

        private string Ends(Device device)
        {
            return string.Join(" | ", SignalTrace.Trace(_project, device, device.Spec.Ports[0]).Select(p => p.Text));
        }

        private string Issues(Connection wire)
        {
            return string.Join("\n", ConnectionChecker.Check(_project, wire).Select(i => i.Text));
        }

        [Test]
        public void SignalPassesThroughOppositeTerminals()
        {
            var sensor = Sensor(10);
            var branch = Wire(sensor, "線", _box, "R2");
            Assert.That(branch.FromDevice, Is.EqualTo(_box.Id), "中継盤が接続元");
            Assert.That(Issues(branch), Does.Contain("L2 が未接続"));
            var trunk = Trunk(1, 2, "茶青黒");
            Assert.That(trunk.FromDevice, Is.EqualTo(_panel.Id));
            Assert.That(Issues(branch) + Issues(trunk), Is.Empty);
            Assert.That(Ends(sensor), Is.EqualTo("茶 電源 +V → CP1 / TB1（茶） | 青 0V → CP1 / TB1（青） | 黒 出力 → CP1 / TB1（黒）"));
        }

        [Test]
        public void MissingColorAndSharedPortAreUnknown()
        {
            var sensor = Sensor(10);
            Wire(sensor, "線", _box, "R1");
            Trunk(1, 1, "赤青黒");
            Assert.That(Ends(sensor), Does.StartWith("茶 電源 +V → W002 CB（現地結線のため不明）"));
            Trunk(2, 1, "茶青黒");
            Assert.That(Ends(sensor), Does.Contain("JB1 / R1（黒）（入る端子を決められない）").And.Not.Contain("TB2"));
        }

        [Test]
        public void PowerGoesOnlyThroughConnectedCircuits()
        {
            Wire(Sensor(10), "線", _box, "R1");
            Wire(Sensor(20), "線", _box, "R2");
            Wire(Sensor(40), "線", _box, "R3");
            Trunk(1, 1, "茶青黒");
            Trunk(2, 2, "茶青黒");
            var rows = PowerReport.Build(_project);
            Assert.That(rows.Select(r => r.Name + " " + r.CurrentMa.ToString("0")),
                Is.EqualTo(new[] { "CP1 / TB1 10", "CP1 / TB2 20", "系統外（盤・リモート機器から受電していない） 40", "全体 70" }));
            Assert.That(rows.SelectMany(r => r.Missing), Is.Empty, "中継盤は負荷に数えない");
        }

        [Test]
        public void NumbersPassStraightAndRegisteredWiringWins()
        {
            var spec = new CatalogItem { Category = PartCategory.RelayBox };
            foreach (var side in new[] { PortSide.Left, PortSide.Right })
                foreach (var no in new[] { 1, 2 })
                    spec.Ports.Add(new Port
                    {
                        Name = (side == PortSide.Left ? "L" : "R") + no, Side = side,
                        End = Termination.Connector(ConnectorShape.M12, side == PortSide.Left ? ConnectorGender.Male : ConnectorGender.Female, 4, "A")
                    });
            var signals = new[] { "", "R2-4", "未接続", "" };
            for (var i = 0; i < 4; i++)
            {
                spec.Ports[0].End.PinMap.Add(new PinInfo { No = (i + 1).ToString(), Signal = signals[i] });
                spec.Ports[3].End.PinMap.Add(new PinInfo { No = (i + 1).ToString() });
            }
            var box = _project.AddDevice(spec, 0, 0);
            var remoteSpec = new CatalogItem { Category = PartCategory.Remote };
            remoteSpec.Ports.Add(new Port { Name = "X0", End = Termination.Connector(ConnectorShape.M12, ConnectorGender.Female, 4, "A") });
            var remote = _project.AddDevice(remoteSpec, 0, 0);
            Wire(remote, "X0", box, "L1");
            foreach (var no in new[] { 1, 2 })
            {
                var sensor = new CatalogItem { Category = PartCategory.Sensor };
                sensor.Ports.Add(new Port { Name = "CN", End = Termination.Connector(ConnectorShape.M12, ConnectorGender.Male, 4, "A") });
                Wire(box, "R" + no, _project.AddDevice(sensor, 0, 0), "CN");
            }
            Assert.That(Ends(remote), Is.EqualTo(
                "1 → S1 / CN 1番 | 2 → S2 / CN 4番 | 3 → " + box.Tag + " / L1 3番（内部で未接続） | 4 → S1 / CN 4番"));
            Assert.That(SignalTrace.Trace(_project, _project.Devices.Last(), _project.Devices.Last().Spec.Ports[0]).Last().Text,
                Is.EqualTo("4 → RIO1 / X0 2番"), "逆向きも同じ結線");
        }
    }
}
