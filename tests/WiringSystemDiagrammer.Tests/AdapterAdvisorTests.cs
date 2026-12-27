using System.IO;
using System.Linq;
using NUnit.Framework;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Tests
{
    public class AdapterAdvisorTests
    {
        private static readonly Catalog All = MakerCatalog.LoadAll();
        private Project _project;

        [SetUp]
        public void SetUp()
        {
            _project = new Project();
        }

        private Device Place(string id)
        {
            return _project.AddDevice(All.Find(id), 0, 0);
        }

        private Device Remote(ConnectorShape shape, int ports = 2)
        {
            var spec = new CatalogItem { Category = PartCategory.Remote };
            for (var i = 0; i < ports; i++)
                spec.Ports.Add(new Port { Name = "X" + i, End = Termination.Connector(shape, ConnectorGender.Female, 4, shape == ConnectorShape.M12 ? "A" : "") });
            return _project.AddDevice(spec, 0, 0);
        }

        /// <summary>同梱カタログの M8 センサーには、必ず極数の合う変換がある。</summary>
        [Test]
        public void EveryBundledM8SensorHasCandidates()
        {
            var sensors = All.Items.Where(i => i.Category == PartCategory.Sensor && i.Ports.Any(p => p.End.Shape == ConnectorShape.M8)).ToList();
            Assert.That(sensors.Count, Is.Not.EqualTo(0));
            foreach (var item in sensors)
            {
                var device = new Project().AddDevice(item, 0, 0);
                var candidates = AdapterAdvisor.Candidates(All, device);
                Assert.That(candidates, Is.Not.Empty, item.Model);
                Assert.That(candidates[0].Model, Is.EqualTo(item.Ports[0].End.Pins == 4 ? "OP-80282" : "BCC03F4"), item.Model);
                Assert.That(candidates[0].LengthM, Is.EqualTo(0.3m));
                Assert.That(candidates[0].Name, Does.Not.Contain("L字").And.Not.Contain("LED"));
                Assert.That(candidates.SelectMany(c => c.Ports).Where(p => p.End.Shape == ConnectorShape.M8).All(p => p.End.Pins == item.Ports[0].End.Pins), Is.True, item.Model);
            }
        }

        [TestCase("KEYENCE:LR-W500C")]
        [TestCase("KEYENCE:PR-G51N")]
        [TestCase("OMRON:XS5R-D426-1")]
        public void OtherDevicesAreNotTargets(string id)
        {
            var device = Place(id);
            Assert.That(AdapterAdvisor.Targets(device), Is.Empty);
            Assert.That(AdapterAdvisor.Candidates(All, device), Is.Empty);
        }

        [Test]
        public void AdapterIsInsertedWhenWiredAndSignalReachesHost()
        {
            var remote = Remote(ConnectorShape.M12);
            var sensor = Place("KEYENCE:PR-G51CN");
            Assert.That(AdapterAdvisor.Assign(_project, sensor, All.Find("BALLUFF:BCC03JP")), Is.EqualTo(0));
            for (var i = 0; i < 2; i++)
            {
                var wire = i == 0 ? _project.Connect(sensor, sensor.Spec.Ports[i], remote, remote.Spec.Ports[i])
                    : _project.Connect(remote, remote.Spec.Ports[i], sensor, sensor.Spec.Ports[i]);
                Assert.That(wire.Relays.Count, Is.EqualTo(1));
                Assert.That(ConnectionChecker.Check(_project, wire), Is.Empty);
            }
            Assert.That(SignalTrace.Trace(_project, sensor, sensor.Spec.Ports[1]).All(p => p.Ends.Single().IsHost), Is.True);
        }

        [Test]
        public void AdapterIsNotInsertedIntoM8PortAndNotTwice()
        {
            var sensor = Place("KEYENCE:PR-G61CP");
            var adapter = AdapterAdvisor.Candidates(All, sensor)[0];
            var m12 = Remote(ConnectorShape.M12);
            var wire = _project.Connect(m12, m12.Spec.Ports[0], sensor, sensor.Spec.Ports[0]);
            Assert.That(wire.Relays, Is.Empty);
            Assert.That(AdapterAdvisor.Assign(_project, sensor, adapter), Is.EqualTo(1));
            Assert.That(AdapterAdvisor.Assign(_project, sensor, adapter), Is.EqualTo(0));
            _project.Connections.Clear();
            var m8 = Remote(ConnectorShape.M8);
            Assert.That(_project.Connect(m8, m8.Spec.Ports[0], sensor, sensor.Spec.Ports[0]).Relays, Is.Empty);
            _project.Connections.Clear();
            AdapterAdvisor.Assign(_project, sensor, null);
            Assert.That(_project.Connect(m12, m12.Spec.Ports[0], sensor, sensor.Spec.Ports[0]).Relays, Is.Empty);
        }

        /// <summary>選び直しと解除は、配線済みの変換にも反映する。主ケーブルなど他の中継部品には触れない。</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void ChangingChoiceReplacesWiredAdapter(bool sensorIsFrom)
        {
            var sensor = Place("KEYENCE:PR-G61CP");
            var remote = Remote(ConnectorShape.M12);
            var wire = _project.Connect(remote, remote.Spec.Ports[0], sensor, sensor.Spec.Ports[0]);
            if (sensorIsFrom)
            {
                wire.FromDevice = sensor.Id; wire.FromPort = sensor.Spec.Ports[0].Id;
                wire.ToDevice = remote.Id; wire.ToPort = remote.Spec.Ports[0].Id;
            }
            AdapterAdvisor.Assign(_project, sensor, All.Find("KEYENCE:OP-80282"));
            ConnectionChecker.InsertRelay(_project, wire, All.Find("OMRON:XS5W-D421-D81-F"));
            Assert.That(AdapterAdvisor.Assign(_project, sensor, All.Find("KEYENCE:OP-88456")), Is.EqualTo(1));
            var models = wire.Relays.Select(r => r.Spec.Model).ToList();
            if (!sensorIsFrom) models.Reverse();
            Assert.That(models, Is.EqualTo(new[] { "OP-88456", "XS5W-D421-D81-F" }));
            Assert.That(ConnectionChecker.Check(_project, wire), Is.Empty);
            AdapterAdvisor.Assign(_project, sensor, null);
            Assert.That(wire.Relays.Select(r => r.Spec.Model), Is.EqualTo(new[] { "XS5W-D421-D81-F" }));
        }

        /// <summary>以前の版が読み飛ばす要素を含む図面だけ、形式番号を上げる。</summary>
        [Test]
        public void FormatVersionIsRaisedOnlyWhenNeeded()
        {
            var path = Path.Combine(Path.GetTempPath(), "wsd-" + System.Guid.NewGuid().ToString("N") + ".wsdx");
            try
            {
                var document = new ProjectDocument();
                var sensor = document.Project.AddDevice(All.Find("KEYENCE:PR-G61CP"), 0, 0);
                System.Func<int> saved = () =>
                {
                    document.Save(path, new ConnectorImage[0]);
                    return XmlStore.LoadProject(path).FormatVersion;
                };
                Assert.That(saved(), Is.EqualTo(1));
                AdapterAdvisor.Assign(document.Project, sensor, All.Find("KEYENCE:OP-80282"));
                Assert.That(saved(), Is.EqualTo(2));
                AdapterAdvisor.Assign(document.Project, sensor, null);
                Assert.That(saved(), Is.EqualTo(1));
                document.Project.AddDevice(All.Find("COMMON:中継盤-4回路"), 0, 0);
                Assert.That(saved(), Is.EqualTo(2));
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
        }

        [Test]
        public void ChoiceIsSavedAndCopied()
        {
            var sensor = Place("KEYENCE:PR-G61CP");
            var candidates = AdapterAdvisor.Candidates(All, sensor);
            AdapterAdvisor.Assign(_project, sensor, candidates[5]);
            var copy = _project.Duplicate(new[] { sensor.Id }, 10, 10).Single();
            Assert.That(copy.Adapter.CatalogId, Is.EqualTo(candidates[5].CatalogId));
            Assert.That(XmlStore.Clone(_project).Devices[0].Adapter.CatalogId, Is.EqualTo(candidates[5].CatalogId));
        }
    }
}
