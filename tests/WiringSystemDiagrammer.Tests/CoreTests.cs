using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Tests
{
    public class CoreTests
    {
        private static readonly DateTime Today = new DateTime(2026, 4, 1);
        private const ConnectorGender Male = ConnectorGender.Male;
        private const ConnectorGender Female = ConnectorGender.Female;

        private static CatalogItem Item(PartCategory category, string model, params Termination[] ends)
        {
            var item = new CatalogItem { Category = category, Maker = "MK", Model = model };
            foreach (var end in ends) item.Ports.Add(new Port { End = end });
            return item;
        }

        private static Termination M12(ConnectorGender gender, int pins = 4, string coding = "A")
        {
            return Termination.Connector(ConnectorShape.M12, gender, pins, coding);
        }

        private static Termination M8(ConnectorGender gender, int pins)
        {
            return Termination.Connector(ConnectorShape.M8, gender, pins);
        }

        private static IssueLevel Joint(Termination a, Termination b)
        {
            var forward = ConnectionChecker.Worst(ConnectionChecker.CheckJoint(a, b));
            Assert.That(ConnectionChecker.Worst(ConnectionChecker.CheckJoint(b, a)), Is.EqualTo(forward), "判定は向きに依存しない");
            return forward;
        }

        private static Project PanelAndSensor(out Connection wire)
        {
            var p = new Project();
            var panel = p.AddDevice(Item(PartCategory.Panel, "CP", Termination.Terminal(4)), 0, 0);
            var sensor = p.AddDevice(Item(PartCategory.Sensor, "PX", M12(Male)), 500, 0);
            wire = p.Connect(sensor, sensor.Spec.Ports[0], panel, panel.Spec.Ports[0]);
            return p;
        }

        private static CatalogItem Cable()
        {
            var cable = Item(PartCategory.RelayCable, "CB", M12(Female), Termination.Loose(4));
            cable.LengthM = 5;
            return cable;
        }

        [Test]
        public void BranchNeedsTrunkAndTwoLegs()
        {
            Assert.That(CatalogItem.MinPorts(PartCategory.Branch), Is.EqualTo(3));
            Assert.That(CatalogItem.MinPorts(PartCategory.Sensor), Is.EqualTo(1));
        }

        [Test]
        public void JointRules()
        {
            Assert.That(Joint(M12(Male), M12(Female)), Is.EqualTo(IssueLevel.Ok));
            Assert.That(Joint(M12(Male), M12(Male)), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(M12(Male), M12(Female, 5)), Is.EqualTo(IssueLevel.Ok));
            Assert.That(Joint(M12(Male, 5), M12(Female)), Is.EqualTo(IssueLevel.Warning));
            Assert.That(Joint(M12(Male, 4, "B"), M12(Female, 5, "B")), Is.EqualTo(IssueLevel.Warning));
            Assert.That(Joint(M12(Male, 3), M12(Female, 5)), Is.EqualTo(IssueLevel.Warning));
            Assert.That(Joint(M8(Male, 4), M8(Female, 4)), Is.EqualTo(IssueLevel.Ok));
            Assert.That(Joint(M8(Male, 3), M8(Female, 4)), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(M8(Male, 4), M8(Female, 3)), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(M12(Male), M12(Female, 4, "D")), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(M12(Male), Termination.Connector(ConnectorShape.M8, Female, 4)), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(M12(Male), Termination.Terminal(4)), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(M12(Male), Termination.Loose(4)), Is.EqualTo(IssueLevel.Error));
            Assert.That(Joint(Termination.Loose(4), Termination.Terminal(4)), Is.EqualTo(IssueLevel.Ok));
            Assert.That(Joint(Termination.Loose(4), Termination.Loose(4)), Is.EqualTo(IssueLevel.Warning));
            Assert.That(Joint(Termination.Terminal(4), Termination.Terminal(4)), Is.EqualTo(IssueLevel.Error));
        }

        [Test]
        public void PanelBecomesSourceAndRelayIsOrientedAutomatically()
        {
            Connection wire;
            var p = PanelAndSensor(out wire);
            Assert.That(p.FindDevice(wire.FromDevice).Spec.Category, Is.EqualTo(PartCategory.Panel));
            Assert.That(ConnectionChecker.Worst(ConnectionChecker.Check(p, wire)), Is.EqualTo(IssueLevel.Error));

            var relay = ConnectionChecker.InsertRelay(p, wire, Cable());
            Assert.That(relay.Reversed, Is.True, "バラ線側が端子台へ向く");
            Assert.That(ConnectionChecker.Check(p, wire), Is.Empty);
        }

        [Test]
        public void ConnectorAcceptsOneWireButTerminalAcceptsMany()
        {
            Connection wire;
            var p = PanelAndSensor(out wire);
            var panel = p.Devices[0];
            var sensor = p.Devices[1];
            var other = p.AddDevice(Item(PartCategory.Sensor, "PE", Termination.Loose(3)), 500, 200);
            Assert.That(p.WhyCannotConnect(panel, panel.Spec.Ports[0], other, other.Spec.Ports[0]), Is.Null);
            Assert.That(p.WhyCannotConnect(other, other.Spec.Ports[0], sensor, sensor.Spec.Ports[0]), Does.Contain("使用済み"));
            Assert.That(p.WhyCannotConnect(panel, panel.Spec.Ports[0], panel, panel.Spec.Ports[0]), Is.Not.Null);
        }

        [Test]
        public void ReplaceSpecDropsWiresOfRemovedPorts()
        {
            Connection wire;
            var p = PanelAndSensor(out wire);
            Assert.That(p.ReplaceSpec(p.Devices[1], p.Devices[1].Spec.Clone()), Is.EqualTo(0), "接続口 ID が同じなら配線を維持");
            Assert.That(p.ReplaceSpec(p.Devices[1], Item(PartCategory.Sensor, "NEW", Termination.Loose(3))), Is.EqualTo(1));
            Assert.That(p.Connections, Is.Empty);
        }

        [Test]
        public void DuplicateCopiesInnerWiresWithNewNumbers()
        {
            Connection wire;
            var p = PanelAndSensor(out wire);
            ConnectionChecker.InsertRelay(p, wire, Cable());
            p.Duplicate(p.Devices.Select(d => d.Id).ToList(), 10, 10);
            Assert.That(p.Devices.Select(d => d.Tag), Is.EqualTo(new[] { "CP1", "S1", "CP2", "S2" }));
            Assert.That(p.Connections.Select(c => c.WireNo), Is.EqualTo(new[] { "W001", "W002" }));
            Assert.That(p.Connections[1].Relays, Has.Count.EqualTo(1));
            Assert.That(p.Connections[1].Relays[0].Id, Is.Not.EqualTo(p.Connections[0].Relays[0].Id));
        }

        [Test]
        public void PartsAreGroupedAndCableLengthSeparates()
        {
            Connection wire;
            var p = PanelAndSensor(out wire);
            var sensor2 = p.AddDevice(p.Devices[1].Spec, 500, 200);
            var wire2 = p.Connect(p.Devices[0], p.Devices[0].Spec.Ports[0], sensor2, sensor2.Spec.Ports[0]);
            ConnectionChecker.InsertRelay(p, wire, Cable());
            var shorter = Cable();
            shorter.LengthM = 2;
            ConnectionChecker.InsertRelay(p, wire2, shorter);

            var lines = PartsList.Build(p);
            Assert.That(lines.Select(l => l.Part.Model + ":" + l.RequiredQty), Is.EqualTo(new[] { "CP:1", "PX:2", "CB:1", "CB:1" }));
            Assert.That(lines[1].UsedAtText, Is.EqualTo("S1, S2"));
        }

        [Test]
        public void ProcurementJudgement()
        {
            Connection wire;
            var p = PanelAndSensor(out wire);
            Func<PartsLine> line = () => PartsList.Build(p).Single(l => l.Part.Model == "PX");
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("未手配"));

            var record = PartsList.Ensure(p, line());
            PartsList.ApplyStatus(record, ProcurementStatus.Ordered, 1, Today);
            Assert.That(record.OrderedQty, Is.EqualTo(1));
            Assert.That(record.OrderDate, Is.EqualTo(Today));
            Assert.That(record.DueDate, Is.Null, "納期は推定しない");
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("納期未入力"));

            record.DueDate = Today.AddDays(-1);
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("納期超過 1日"));
            record.DueDate = Today;
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("納期まで 0日"));
            record.DueDate = Today.AddDays(7);
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("納期まで 7日"));
            record.DueDate = Today.AddDays(8);
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("OK"));

            // 手配後に図面で 1 台増えた場合
            p.AddDevice(p.Devices[1].Spec, 500, 300);
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("手配数不足 1"));

            // 手配後に図面から消えた場合も一覧に残る
            foreach (var d in p.Devices.Where(d => d.Spec.Model == "PX").ToList()) p.RemoveDevice(d.Id);
            Assert.That(PartsList.JudgementText(line(), Today), Is.EqualTo("図面に無い手配品"));
        }

        [Test]
        public void SaveLoadRoundTripKeepsEverything()
        {
            var p = SampleCatalog.CreateProject(SampleCatalog.Create());
            p.Devices[0].Note = "1行目\r\n2行目 <&>";
            var record = PartsList.Ensure(p, PartsList.Build(p)[0]);
            record.DueDate = Today;
            var directory = Path.Combine(Path.GetTempPath(), "wsd-" + Guid.NewGuid().ToString("N"));
            try
            {
                var path = Path.Combine(directory, "a.wsdx");
                XmlStore.Save(path, p);
                XmlStore.Save(path, p);
                var loaded = XmlStore.LoadProject(path);
                Assert.That(XmlStore.ToXml(loaded), Is.EqualTo(XmlStore.ToXml(p)));
                Assert.That(loaded.Devices[0].Note, Is.EqualTo(p.Devices[0].Note));
                Assert.That(File.Exists(path + ".bak"), Is.True);

                p.FormatVersion = Project.CurrentFormatVersion + 1;
                XmlStore.Save(path, p);
                Assert.Throws<InvalidDataException>(() => XmlStore.LoadProject(path));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void DatesAreSavedWithoutTimeZone()
        {
            var record = new ProcurementRecord { OrderDate = DateTime.Now, DueDate = DateTime.UtcNow };
            var xml = XmlStore.ToXml(record);
            Assert.That(xml, Does.Contain("T00:00:00</OrderDate>").And.Contain("T00:00:00</DueDate>"));
        }

        [Test]
        public void UndoRedoAndDirtyFlag()
        {
            var document = new ProjectDocument();
            document.Project.AddDevice(Item(PartCategory.Panel, "CP", Termination.Terminal(1)), 0, 0);
            document.Commit();
            document.Commit();
            Assert.That(document.IsDirty && document.CanUndo, Is.True);
            document.Undo();
            Assert.That(document.Project.Devices, Is.Empty);
            Assert.That(document.IsDirty || document.CanUndo, Is.False);
            document.Redo();
            Assert.That(document.Project.Devices, Has.Count.EqualTo(1));
            Assert.That(document.CanRedo, Is.False);
        }

        [Test]
        public void SampleProjectHasNoConnectionError()
        {
            var p = SampleCatalog.CreateProject(SampleCatalog.Create());
            var bad = p.Connections.Where(c => ConnectionChecker.Worst(ConnectionChecker.Check(p, c)) == IssueLevel.Error)
                .Select(c => string.Join("|", WiringList.Row(p, c)));
            // S3 は M8 センサーへ M12 ケーブルを接続した、NG 表示の見本。
            Assert.That(bad.Count(), Is.EqualTo(1), string.Join("\n", bad));
        }

        [Test]
        public void ConnectorImageUsesMostSpecificMatch()
        {
            var any = new ConnectorImage { Id = "any", Shape = ConnectorShape.M12 };
            var male = new ConnectorImage { Id = "male", Shape = ConnectorShape.M12, Gender = Male, Pins = 4 };
            var coded = new ConnectorImage { Id = "coded", Shape = ConnectorShape.M12, Gender = Male, Pins = 4, Coding = "a" };
            var all = new[] { any, male, coded };
            Func<Termination, string> match = end => ConnectorImage.Match(all, end)?.Id;
            Assert.That(match(M12(Male)), Is.EqualTo("coded"));
            Assert.That(match(M12(Male, 4, "D")), Is.EqualTo("male"));
            Assert.That(match(M12(Female)), Is.EqualTo("any"));
            Assert.That(match(Termination.Connector(ConnectorShape.M8, Male, 4)), Is.Null);
            Assert.That(match(Termination.Loose(4)), Is.Null);

            var chosen = M12(Male);
            chosen.ImageId = "any";
            Assert.That(match(chosen), Is.EqualTo("any"), "個別指定を優先");
            chosen.ImageId = "deleted";
            Assert.That(match(chosen), Is.EqualTo("coded"), "指定画像が無ければ自動選択");
        }

        [Test]
        public void OnlyUsedImagesAreEmbeddedInFileAndNotInHistory()
        {
            var used = new ConnectorImage { Shape = ConnectorShape.M12, Gender = Male, Data = new byte[] { 1, 2, 3 } };
            var unused = new ConnectorImage { Shape = ConnectorShape.DSub, Data = new byte[] { 9 } };
            var document = new ProjectDocument();
            document.Project.AddDevice(Item(PartCategory.Sensor, "PX", M12(Male)), 0, 0);
            document.Commit();
            var path = Path.Combine(Path.GetTempPath(), "wsd-" + Guid.NewGuid().ToString("N") + ".wsdx");
            try
            {
                document.Save(path, new[] { unused, used });
                Assert.That(document.IsDirty, Is.False);
                var opened = new ProjectDocument();
                opened.Open(path);
                Assert.That(opened.EmbeddedImages.Select(i => i.Id), Is.EqualTo(new[] { used.Id }));
                Assert.That(opened.EmbeddedImages[0].Data, Is.EqualTo(used.Data));
                Assert.That(opened.Project.Images, Is.Null);
                opened.Commit();
                Assert.That(opened.IsDirty || opened.CanUndo, Is.False);

                // Undo 後の再 Commit で、やり直し履歴が消えないこと
                opened.Project.Devices[0].X = 50;
                opened.Commit();
                opened.Undo();
                opened.Commit();
                Assert.That(opened.CanRedo, Is.True);
                Assert.That(opened.EmbeddedImages, Has.Count.EqualTo(1));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void DateAndCsvText()
        {
            DateTime? date;
            Assert.That(DateText.TryParse("4/5", 2026, out date) && date == new DateTime(2026, 4, 5), Is.True);
            Assert.That(DateText.TryParse("2026-12-01", 2025, out date) && date == new DateTime(2026, 12, 1), Is.True);
            Assert.That(DateText.TryParse("", 2026, out date) && date == null, Is.True);
            Assert.That(DateText.TryParse("2026/2/30", 2026, out date), Is.False);
            Assert.That(Csv.Build(new[] { new[] { "a,b", "\"q\"", "=1+1", null } }), Is.EqualTo("\"a,b\",\"\"\"q\"\"\",'=1+1,\r\n"));
        }

        /// <summary>コーディング規約：比較演算子は小なり・以下の向きだけを使う。</summary>
        [Test]
        public void SourcesUseOnlyLessThanComparisons()
        {
            var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile()), "..", ".."));
            var pattern = new Regex(@"\s>=?\s");
            var hits = new[] { "src", "tests" }
                .SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                .SelectMany(f => File.ReadAllLines(f).Where(l => pattern.IsMatch(l)).Select(l => Path.GetFileName(f) + ": " + l.Trim()))
                .ToList();
            Assert.That(hits, Is.Empty);
        }

        private static string ThisFile([CallerFilePath] string path = "")
        {
            return path;
        }
    }
}
