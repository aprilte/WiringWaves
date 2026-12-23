using System.Linq;
using NUnit.Framework;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Tests
{
    public class PowerReportTests
    {
        private static readonly Catalog All = MakerCatalog.LoadAll();
        private Project _project;

        [SetUp]
        public void SetUp()
        {
            _project = new Project();
        }

        private static CatalogItem Find(string id)
        {
            return All.Items.Single(i => i.CatalogId == id);
        }

        private static Port Pin(string name, ConnectorGender gender, string supply = "", decimal current = 0, decimal power = 0)
        {
            return new Port
            {
                Name = name, End = Termination.Connector(ConnectorShape.M12, gender, 4, "A"), Supply = supply, CurrentMa = current, PowerW = power
            };
        }

        private Device Add(PartCategory category, params Port[] ports)
        {
            var spec = new CatalogItem { Category = category };
            spec.Ports.AddRange(ports);
            return _project.AddDevice(spec, 0, 0);
        }

        private void Wire(Device a, int portA, Device b, int portB)
        {
            _project.Connect(a, a.Spec.Ports[portA], b, b.Spec.Ports[portB]);
        }

        private string Rows()
        {
            return string.Join("\n", PowerReport.Build(_project).Select(r =>
                r.Name + "|" + r.Supply + "|" + r.CurrentMa.ToString("0.##") + "|" + r.PowerW.ToString("0.###") + "|" + string.Join(",", r.Missing)));
        }

        [Test]
        public void SystemsAreSummedThroughBranchesAndRemote()
        {
            var panel = Add(PartCategory.Panel, Pin("P1", ConnectorGender.Female));
            var remote = Add(PartCategory.Remote, Pin("PWR", ConnectorGender.Male, "DC24V", 100), Pin("X0", ConnectorGender.Female), Pin("X1", ConnectorGender.Female));
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-1"), 0, 0);
            var s1 = _project.AddDevice(Find("KEYENCE:LR-W500C"), 0, 0);
            var s2 = _project.AddDevice(Find("KEYENCE:LR-W70C"), 0, 0);
            var s3 = _project.AddDevice(Find("KEYENCE:LR-W500C"), 0, 0);
            Wire(panel, 0, remote, 0);
            Wire(remote, 1, branch, 0);
            Wire(branch, 1, s1, 0);
            Wire(branch, 2, s2, 0);
            Wire(remote, 2, s3, 0);
            Assert.That(Rows(), Is.EqualTo(
                "CP1 / P1|DC24V|290|6.96|\n" +
                "RIO1 / X0|DC24V|125|3|\n" +
                "RIO1 / X1|DC24V|65|1.56|\n" +
                "全体|DC24V|290|6.96|"));
        }

        [Test]
        public void DifferentSuppliesAreNotMixedAndUnknownValuesAreListed()
        {
            var panel = Add(PartCategory.Panel, Pin("P1", ConnectorGender.Female), Pin("P2", ConnectorGender.Female), Pin("P3", ConnectorGender.Female));
            var motor = Add(PartCategory.Motor, Pin("動力", ConnectorGender.Male, "AC200V", 2300), Pin("制御", ConnectorGender.Male, "DC24V", 0, 12));
            var lamp = Add(PartCategory.SignalLight, Pin("CN", ConnectorGender.Male));
            Wire(panel, 0, motor, 0);
            Wire(panel, 1, motor, 1);
            Wire(panel, 2, lamp, 0);
            Assert.That(Rows(), Is.EqualTo(
                "CP1 / P1|AC200V|2300|0|M1 / 動力 電力\n" +
                "CP1 / P2|DC24V|500|12|\n" +
                "CP1 / P3||0|0|PL1 電源未登録\n" +
                "全体|AC200V|2300|0|M1 / 動力 電力,PL1 電源未登録\n" +
                "全体|DC24V|500|12|"));
            Assert.That(PowerReport.TotalText(_project), Is.EqualTo("消費電力 12 W（未登録あり）"));
        }

        [Test]
        public void TwinSensorCountsBothUnitsAndUnconnectedLoadIsKeptInTotal()
        {
            var remote = Add(PartCategory.Remote, new Port { Name = "X0", End = Termination.Connector(ConnectorShape.M8, ConnectorGender.Female, 4) });
            remote.Spec.Ports.Add(new Port { Name = "PWR", Supply = "DC24V", PowerW = 0 });
            var sensor = _project.AddDevice(Find("KEYENCE:PR-G51CN"), 0, 0);
            Wire(remote, 0, sensor, 1);
            var rows = PowerReport.Build(_project);
            Assert.That(rows[0].Loads, Is.EqualTo(new[] { "S1 / 受光器" }));
            Assert.That(rows[0].CurrentMa, Is.EqualTo(12m));
            Assert.That(rows[1].Loads, Does.Contain("S1 / 投光器"));
            Assert.That(rows.Single(r => r.IsTotal).CurrentMa, Is.EqualTo(27m));
        }

        /// <summary>電源線が分岐やケーブルの中で途切れる負荷は、その系統の合計に入れない。全体には残す。</summary>
        [Test]
        public void LoadWithBrokenSupplyLineIsExcludedFromSystem()
        {
            var remote = Add(PartCategory.Remote, Pin("X0", ConnectorGender.Female), Pin("X1", ConnectorGender.Female), Pin("PWR", ConnectorGender.Male, "DC24V"));
            var branch = _project.AddDevice(Find("OMRON:XS2R-D424-1"), 0, 0);
            var s1 = _project.AddDevice(Find("KEYENCE:LR-W500C"), 0, 0);
            var s2 = _project.AddDevice(Find("KEYENCE:LR-W500C"), 0, 0);
            Wire(remote, 0, branch, 0);
            Wire(branch, 1, s1, 0);
            Wire(remote, 1, s2, 0);
            var cable = new CatalogItem { Category = PartCategory.RelayCable, Model = "2C" };
            foreach (var gender in new[] { ConnectorGender.Male, ConnectorGender.Female })
            {
                var port = Pin("", gender);
                port.End.PinMap.AddRange(new[] { "3", "4" }.Select(n => new PinInfo { No = n }));
                cable.Ports.Add(port);
            }
            ConnectionChecker.InsertRelay(_project, _project.Connections.Last(), cable);
            var rows = PowerReport.Build(_project);
            foreach (var name in new[] { "RIO1 / X0", "RIO1 / X1" })
            {
                var row = rows.Single(r => r.Name == name);
                Assert.That(row.CurrentMa, Is.EqualTo(0m), name);
                Assert.That(string.Join(",", row.Missing), Does.Contain("電源線"), name);
            }
            Assert.That(rows.Single(r => r.IsTotal).CurrentMa, Is.EqualTo(130m));
        }

        /// <summary>電源線が未接続の口へ出るだけの負荷は除く。途中が不明なら合計に残す。</summary>
        [Test]
        public void SupplyEndingAtOpenPortIsExcludedButUnknownIsKept()
        {
            var remote = Add(PartCategory.Remote, Pin("X0", ConnectorGender.Female), Pin("PWR", ConnectorGender.Male, "DC24V"));
            var spec = Find("OMRON:XS5R-D426-1").Clone();
            foreach (var port in spec.Ports) port.End.PinMap[0].Signal = port.Name == "CN1" ? "CN2-1" : "";
            var branch = _project.AddDevice(spec, 0, 0);
            Wire(remote, 0, branch, 0);
            Wire(branch, 1, _project.AddDevice(Find("KEYENCE:LR-W500C"), 0, 0), 0);
            Assert.That(PowerReport.Build(_project)[0].CurrentMa, Is.EqualTo(0m));

            foreach (var port in branch.Spec.Ports) port.End.PinMap[0].Signal = "共通";
            var cable = new CatalogItem { Category = PartCategory.RelayCable };
            cable.Ports.Add(Pin("", ConnectorGender.Male));
            cable.Ports.Add(Pin("", ConnectorGender.Female));
            ConnectionChecker.InsertRelay(_project, _project.Connections[0], cable);
            Assert.That(PowerReport.Build(_project)[0].CurrentMa, Is.EqualTo(65m));
        }

        [Test]
        public void LoopOfBranchesIsCountedOnce()
        {
            var remote = Add(PartCategory.Remote, Pin("X0", ConnectorGender.Female), Pin("PWR", ConnectorGender.Male, "DC24V"));
            var a = _project.AddDevice(Find("OMRON:XS5R-D426-5"), 0, 0);
            var b = _project.AddDevice(Find("OMRON:XS5R-D426-5"), 0, 0);
            a.Spec.Ports.Add(Pin("CN3", ConnectorGender.Female));
            var sensor = _project.AddDevice(Find("KEYENCE:LR-W500C"), 0, 0);
            Wire(remote, 0, a, 0);
            Wire(a, 1, b, 0);
            Wire(b, 1, a, 2);
            Wire(b, 2, sensor, 0);
            Assert.That(PowerReport.Build(_project)[0].CurrentMa, Is.EqualTo(65m));
        }

        [Test]
        public void FillPowerKeepsRegisteredValues()
        {
            var old = new Catalog();
            foreach (var id in new[] { "KEYENCE:LR-W500C", "KEYENCE:PR-G51CN" })
            {
                var item = Find(id).Clone();
                foreach (var port in item.Ports) port.Supply = "";
                foreach (var port in item.Ports) port.CurrentMa = 0;
                old.Items.Add(item);
            }
            old.Items[1].Ports[0].Supply = "DC12V";
            Assert.That(old.FillPower(All), Is.EqualTo(1));
            Assert.That(old.Items[0].Ports[0].CurrentMa, Is.EqualTo(65m));
            Assert.That(old.Items[1].Ports[0].Supply, Is.EqualTo("DC12V"));
            Assert.That(old.Items[1].Ports[1].HasPower, Is.False);
        }

        [TestCase("24", ExpectedResult = "DC24V")]
        [TestCase("DC24.0V", ExpectedResult = "DC24V")]
        [TestCase("AC100.50V", ExpectedResult = "AC100.5V")]
        [TestCase("100", ExpectedResult = "DC100V")]
        [TestCase("dc 24v", ExpectedResult = "DC24V")]
        [TestCase("AC200V 三相", ExpectedResult = "AC200V 三相")]
        [TestCase("", ExpectedResult = "")]
        [TestCase("不明", ExpectedResult = null)]
        public string SupplyIsNormalized(string text)
        {
            return PowerSpec.Normalize(text);
        }

        /// <summary>同梱センサー: 値の無い品は、資料に 24V 時の記載が無い AI・EV-F・FL だけ。</summary>
        [Test]
        public void BundledSensorsHavePower()
        {
            var sensors = All.Items.Where(i => i.Maker == "キーエンス" && !i.IsRelay).ToList();
            var none = sensors.Where(i => !i.Ports.Any(p => p.HasPower)).Select(i => i.Model);
            Assert.That(none, Is.EquivalentTo(new[] { "AI-1000", "AI-1000C", "EV-112F", "EV-118F", "EV-130F", "FL-001", "FL-S001", "FL-C001" }));
            Assert.That(sensors.SelectMany(i => i.Ports).Where(p => p.HasPower).All(p => 0 < PowerSpec.Current(p) && PowerSpec.Normalize(p.Supply) == p.Supply), Is.True);
        }
    }
}
