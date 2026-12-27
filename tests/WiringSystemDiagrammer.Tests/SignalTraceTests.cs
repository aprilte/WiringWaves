using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Tests
{
    public class SignalTraceTests
    {
        private static readonly Catalog All = MakerCatalog.LoadAll();
        private Project _project;
        private Device _remote;

        [SetUp]
        public void SetUp()
        {
            _project = new Project();
            var spec = new CatalogItem { Category = PartCategory.Remote };
            spec.Ports.Add(new Port { Name = "X0", End = Termination.Connector(ConnectorShape.M12, ConnectorGender.Female, 4, "A") });
            spec.Ports.Add(new Port { Name = "X1", End = Termination.Connector(ConnectorShape.M12, ConnectorGender.Female, 4, "A") });
            _remote = _project.AddDevice(spec, 0, 0);
        }

        private static CatalogItem Find(string id)
        {
            return All.Items.Single(i => i.CatalogId == id);
        }

        private Device Sensor(params string[] signals)
        {
            var end = Termination.Connector(ConnectorShape.M12, ConnectorGender.Male, 4, "A");
            for (var i = 0; i < signals.Length; i++) end.PinMap.Add(new PinInfo { No = (i + 1).ToString(), Signal = signals[i] });
            var spec = new CatalogItem { Category = PartCategory.Sensor };
            spec.Ports.Add(new Port { Name = "CN", End = end });
            return _project.AddDevice(spec, 0, 0);
        }

        private Connection Wire(Device a, int portA, Device b, int portB)
        {
            return _project.Connect(a, a.Spec.Ports[portA], b, b.Spec.Ports[portB]);
        }

        private string Hosts(Device device, string no)
        {
            var path = SignalTrace.Trace(_project, device, device.Spec.Ports[0]).Single(p => p.Pin.No == no);
            return string.Join(",", path.Ends.Where(e => e.IsHost).Select(e => e.Text));
        }

        private string Issues(Connection wire)
        {
            return string.Join("\n", ConnectionChecker.Check(_project, wire).Select(i => i.Text));
        }

        /// <summary>キーエンスの M8-M12 変換は、同じ番号どうしの直結として登録している。</summary>
        [TestCase("OP-80282")]
        [TestCase("OP-88456")]
        [TestCase("OP-88071")]
        public void KeyenceAdapterIsStraight(string model)
        {
            var sensor = _project.AddDevice(Find("KEYENCE:PR-G61CP"), 0, 0);
            AdapterAdvisor.Assign(_project, sensor, Find("KEYENCE:" + model));
            var wire = Wire(_remote, 0, sensor, 0);
            Assert.That(wire.Relays.Single().Spec.Model, Is.EqualTo(model));
            foreach (var no in new[] { "1", "2", "3", "4" })
                Assert.That(Hosts(sensor, no), Is.EqualTo("RIO1 / X0 " + no + "番"));
        }

        [Test]
        public void YBranchCarriesEachLegToItsOwnTrunkPin()
        {
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-1"), 0, 0);
            var s1 = Sensor("+V", "", "0V", "出力");
            var s2 = Sensor("+V", "", "0V", "出力");
            var trunk = Wire(_remote, 0, branch, 0);
            var leg1 = Wire(branch, 1, s1, 0);
            var leg2 = Wire(branch, 2, s2, 0);
            foreach (var wire in new[] { trunk, leg1, leg2 }) ConnectionChecker.InsertRelay(_project, wire, Find("OMRON:XS5W-D421-D81-F"));

            Assert.That(Hosts(s1, "4"), Is.EqualTo("RIO1 / X0 2番"));
            Assert.That(Hosts(s2, "4"), Is.EqualTo("RIO1 / X0 4番"));
            Assert.That(Hosts(s1, "1"), Is.EqualTo("RIO1 / X0 1番"));
            Assert.That(Issues(leg1) + Issues(leg2) + Issues(trunk), Is.Empty);

            // リモート側からは、共通線が両方のセンサーへ、信号線が片方だけへ届く。
            var fromHost = SignalTrace.Trace(_project, _remote, _remote.Spec.Ports[0]);
            Assert.That(fromHost.Single(p => p.Pin.No == "1").Ends.Count(e => e.Kind == TraceEndKind.Reached), Is.EqualTo(2));
            Assert.That(fromHost.Single(p => p.Pin.No == "2").Ends.Single().Device, Is.SameAs(s1));
        }

        [Test]
        public void UnconnectedPinAndOpenTrunkAreWarned()
        {
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-1"), 0, 0);
            var sensor = Sensor("+V", "出力2", "0V", "出力1");
            var leg = Wire(branch, 1, sensor, 0);
            Assert.That(Issues(leg), Does.Contain(branch.Tag + " / CN0 が未接続").And.Not.Contain("CN2"));

            Wire(_remote, 0, branch, 0);
            Assert.That(Issues(leg), Does.Contain("出力2").And.Contain("内部で未接続").And.Not.Contain("出力1"));
        }

        [Test]
        public void InternalShortAndCascadedBranchesAreFollowed()
        {
            var smc = _project.AddDevice(Find("SMC:PCA-1557785"), 0, 0);
            var parallel = _project.AddDevice(Find("OMRON:XS5R-D426-5"), 0, 0);
            var sensor = Sensor("", "診断", "", "");
            Wire(_remote, 0, parallel, 0);
            Wire(parallel, 1, smc, 0);
            Wire(smc, 1, sensor, 0);
            // ①の 2 番は 4 番と短絡し、幹線の 4 番へ出る。
            Assert.That(Hosts(sensor, "2"), Is.EqualTo("RIO1 / X0 4番"));
        }

        [Test]
        public void ParallelLoopTerminates()
        {
            var a = _project.AddDevice(Find("OMRON:XS5R-D426-5"), 0, 0);
            var b = _project.AddDevice(Find("OMRON:XS5R-D426-5"), 0, 0);
            Wire(a, 0, b, 1);
            Wire(b, 0, a, 1);
            var sensor = Sensor("", "", "", "出力");
            Wire(a, 2, sensor, 0);
            Assert.That(SignalTrace.Trace(_project, sensor, sensor.Spec.Ports[0]), Is.Not.Empty);
        }

        [Test]
        public void MissingCoreIsWarnedButUnknownPinMapIsNot()
        {
            var sensor = Sensor("+V", "出力2", "0V", "出力1");
            var wire = Wire(_remote, 0, sensor, 0);
            var cable = new CatalogItem { Category = PartCategory.RelayCable, Model = "3C" };
            foreach (var gender in new[] { ConnectorGender.Male, ConnectorGender.Female })
                cable.Ports.Add(new Port { End = Termination.Connector(ConnectorShape.M12, gender, 4, "A") });
            ConnectionChecker.InsertRelay(_project, wire, cable);
            Assert.That(Issues(wire), Is.Empty);
            foreach (var port in wire.Relays[0].Spec.Ports)
                port.End.PinMap.AddRange(new[] { "1", "3", "4" }.Select(n => new PinInfo { No = n }));
            Assert.That(Issues(wire), Does.Contain("出力2").And.Not.Contain("出力1"));
            Assert.That(Hosts(sensor, "4"), Is.EqualTo("RIO1 / X0 4番"));
        }

        [Test]
        public void ThreePoleM8UsesPins134()
        {
            var specs = new[] { ConnectorGender.Female, ConnectorGender.Male }.Select(g =>
            {
                var spec = new CatalogItem { Category = g == ConnectorGender.Female ? PartCategory.Remote : PartCategory.Sensor };
                spec.Ports.Add(new Port { Name = "CN", End = Termination.Connector(ConnectorShape.M8, g, 3) });
                return spec;
            }).ToList();
            specs[1].Ports[0].End.PinMap.Add(new PinInfo { No = "4", Signal = "出力" });
            var remote = _project.AddDevice(specs[0], 0, 0);
            var sensor = _project.AddDevice(specs[1], 0, 0);
            Assert.That(Issues(Wire(remote, 0, sensor, 0)), Is.Empty);
            Assert.That(Hosts(sensor, "4"), Does.EndWith(" 4番"));
            Assert.That(SignalTrace.Trace(_project, remote, remote.Spec.Ports[0]).Select(p => p.Pin.No), Is.EqualTo(new[] { "1", "3", "4" }));
        }

        /// <summary>別のピンが盤へ届いていても、未接続の口へ出る信号は注意にする。</summary>
        [Test]
        public void OpenSignalIsWarnedEvenWhenAnotherPinReachesHost()
        {
            var branch = _project.AddDevice(Find("OMRON:XS2R-D423-1"), 0, 0);
            var sensor = Sensor("+V", "出力2", "0V", "出力1");
            Wire(_remote, 0, branch, 0);
            var leg = Wire(branch, 2, sensor, 0);
            Assert.That(Issues(leg), Does.Contain("出力1").And.Contain(branch.Tag + " / B").And.Not.Contain("出力2"));
        }

        [Test]
        public void DuplicatePinNumberIsUnknown()
        {
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-1"), 0, 0);
            branch.Spec.Ports[1].End.PinMap.Add(new PinInfo { No = "4", Signal = "未接続" });
            var sensor = Sensor("+V", "", "0V", "出力");
            Wire(_remote, 0, branch, 0);
            var leg = Wire(branch, 1, sensor, 0);
            var path = SignalTrace.Trace(_project, sensor, sensor.Spec.Ports[0]).Single(p => p.Pin.No == "4");
            Assert.That(path.Ends.Single().Kind, Is.EqualTo(TraceEndKind.Unknown));
            Assert.That(Issues(leg), Is.Empty);
        }

        /// <summary>端子台の口を持つ分岐: どの端子につなぐかは現地で決まるため、途切れとは断定しない。</summary>
        [Test]
        public void PinMissingFromBranchMapIsUnknown()
        {
            var spec = Find("OMRON:XS5R-D426-1").Clone();
            spec.Ports[1].End.Kind = TerminationKind.Terminal;
            var branch = _project.AddDevice(spec, 0, 0);
            var sensorSpec = new CatalogItem { Category = PartCategory.Sensor };
            sensorSpec.Ports.Add(new Port { End = Termination.Loose(3) });
            sensorSpec.Ports[0].End.PinMap.Add(new PinInfo { Wire = "黒", Signal = "出力" });
            var sensor = _project.AddDevice(sensorSpec, 0, 0);
            Wire(_remote, 0, branch, 0);
            var leg = Wire(branch, 1, sensor, 0);
            Assert.That(SignalTrace.Trace(_project, sensor, sensor.Spec.Ports[0]).Single().Ends.Single().Kind, Is.EqualTo(TraceEndKind.Unknown));
            Assert.That(Issues(leg), Is.Empty);
        }

        [Test]
        public void PartialPinMapOfDeviceIsUnknownNotBroken()
        {
            var sensor = Sensor("+V", "出力2", "0V", "出力1");
            _remote.Spec.Ports[0].End.PinMap.Add(new PinInfo { No = "1", Signal = "+V" });
            _remote.Spec.Ports[0].End.PinMap.Add(new PinInfo { No = "2", Signal = "未接続" });
            var wire = Wire(_remote, 0, sensor, 0);
            var paths = SignalTrace.Trace(_project, sensor, sensor.Spec.Ports[0]);
            Assert.That(paths.Select(p => p.Ends.Single().Kind).ToArray(), Is.EqualTo(new[]
            {
                TraceEndKind.Reached, TraceEndKind.Broken, TraceEndKind.Unknown, TraceEndKind.Unknown
            }));
            Assert.That(Issues(wire), Does.Contain("出力2").And.Not.Contain("出力1"));
        }

        /// <summary>隣の枝の結線先が不明でも、幹線側の未接続は見逃さない。</summary>
        [Test]
        public void UnknownSiblingDoesNotHideOpenTrunk()
        {
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-1"), 0, 0);
            var sensor = Sensor("+V", "", "0V", "出力");
            var sibling = Sensor("+V", "", "0V", "出力");
            sibling.Spec.Ports[0].End.PinMap.RemoveAll(p => p.No == "1");
            var leg = Wire(branch, 1, sensor, 0);
            Wire(branch, 2, sibling, 0);
            Assert.That(Issues(leg), Does.Contain(branch.Tag + " / CN0"));
        }

        /// <summary>幹線側のケーブルが不明なときは、空いている枝があっても「届いていない」とは言わない。</summary>
        [Test]
        public void UnknownTrunkIsNotWarnedAsOpen()
        {
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-1"), 0, 0);
            var sensor = Sensor("+V", "", "0V", "出力");
            var trunk = Wire(_remote, 0, branch, 0);
            var leg = Wire(branch, 1, sensor, 0);
            var cable = new CatalogItem { Category = PartCategory.RelayCable };
            foreach (var gender in new[] { ConnectorGender.Male, ConnectorGender.Female })
                cable.Ports.Add(new Port { End = Termination.Connector(ConnectorShape.M12, gender, 4, "A") });
            ConnectionChecker.InsertRelay(_project, trunk, cable);
            Assert.That(Issues(leg), Is.Empty);
        }

        [Test]
        public void WireColorIsKeptAtTerminalBlock()
        {
            var panelSpec = new CatalogItem { Category = PartCategory.Panel };
            panelSpec.Ports.Add(new Port { Name = "TB1", End = Termination.Terminal(8) });
            var panel = _project.AddDevice(panelSpec, 0, 0);
            var branch = _project.AddDevice(Find("OMRON:XS5R-D426-D10-F"), 0, 0);
            var sensor = Sensor("", "", "", "出力");
            Wire(panel, 0, branch, 0);
            Wire(branch, 1, sensor, 0);
            Assert.That(Hosts(sensor, "4"), Does.EndWith("/ TB1（白）"));
        }

        /// <summary>同梱の全分岐: 書かれた内部結線の相手が必ず実在し、幹線から枝へ抜けられる。</summary>
        [Test]
        public void EveryBundledBranchHasResolvableLinks()
        {
            foreach (var item in All.Items.Where(i => i.Category == PartCategory.Branch))
            {
                foreach (var port in item.Ports)
                {
                    foreach (var pin in port.End.PinMap.Where(p => p.Signal != "" && p.Signal != SignalTrace.NotConnected))
                        Assert.That(SignalTrace.Linked(item, port, pin).Any(l => l.Item1 != port), Is.True, item.Model + " " + port.Name + " " + pin.Text);
                }
            }
        }

        /// <summary>同梱の両端コネクタケーブル: どのピンも反対側へ抜ける。</summary>
        [Test]
        public void EveryBundledCableCarriesItsPins()
        {
            var failed = new List<string>();
            foreach (var item in All.Items.Where(i => i.Category == PartCategory.RelayCable && i.Ports.All(p => p.End.Kind == TerminationKind.Connector)))
            {
                var project = new Project();
                var ends = item.Ports.Select(p =>
                {
                    var opposite = p.End.Gender == ConnectorGender.Male ? ConnectorGender.Female : ConnectorGender.Male;
                    // 極数が未登録の端末は、ピン配置の本数を相手の極数とする。
                    var pins = p.End.Pins == 0 ? p.End.PinMap.Count : p.End.Pins;
                    var spec = new CatalogItem { Category = PartCategory.Remote };
                    spec.Ports.Add(new Port { End = Termination.Connector(p.End.Shape, opposite, pins, p.End.Coding) });
                    return project.AddDevice(spec, 0, 0);
                }).ToList();
                var wire = project.Connect(ends[0], ends[0].Spec.Ports[0], ends[1], ends[1].Spec.Ports[0]);
                wire.Relays.Add(new RelayPart { Spec = item.Clone() });
                var paths = SignalTrace.Trace(project, ends[0], ends[0].Spec.Ports[0]);
                foreach (var pin in item.Ports[0].End.PinMap)
                {
                    var end = paths.Where(p => p.Pin.No == pin.No).SelectMany(p => p.Ends).ToList();
                    var expected = pin.Signal == SignalTrace.NotConnected ? TraceEndKind.Broken : TraceEndKind.Reached;
                    if (end.Count != 1 || end[0].Kind != expected)
                        failed.Add(item.Model + " " + pin.Text + " → " + string.Join("、", end.Select(e => e.Text)));
                }
            }
            Assert.That(failed, Is.Empty);
        }
    }
}
