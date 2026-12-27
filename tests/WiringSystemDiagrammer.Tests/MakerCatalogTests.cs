using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Tests
{
    /// <summary>同梱メーカーカタログの整合性。</summary>
    public class MakerCatalogTests
    {
        private static readonly Catalog All = MakerCatalog.LoadAll();

        private static CatalogItem Find(string catalogId)
        {
            var item = All.Find(catalogId);
            Assert.That(item, Is.Not.Null, catalogId);
            return item;
        }

        private static string Pins(Termination end)
        {
            return string.Join(",", end.PinMap.Select(p => p.No + p.Wire));
        }

        [Test]
        public void EveryMakerIsLoadedWithoutLoss()
        {
            var raw = MakerCatalog.ResourceNames.Count;
            Assert.That(raw, Is.EqualTo(5));
            Assert.That(All.Items.Select(i => i.Maker).Distinct(), Is.EquivalentTo(new[] { "キーエンス", "BALLUFF", "オムロン", "SMC", "（汎用）" }));
            Assert.That(All.Items.Select(i => i.CatalogId), Is.Unique);
            Assert.That(All.Items.Where(i => string.IsNullOrWhiteSpace(i.Model) || !i.Note.Contains(i.Maker == "（汎用）" ? "実在の型式ではない" : "出典")), Is.Empty);
        }

        [Test]
        public void PortsAndPinsAreConsistent()
        {
            foreach (var item in All.Items)
            {
                Assert.That(item.Ports.Select(p => p.Id), Is.Unique, item.Model);
                Assert.That(CatalogItem.MinPorts(item.Category) <= item.Ports.Count, Is.True, item.Model);
                if (item.IsRelay) Assert.That(item.Ports.Count, Is.EqualTo(2), item.Model);
                if (item.Category == PartCategory.Branch) Assert.That(item.Ports.Count, Is.EqualTo(3), item.Model);
                if (item.Category == PartCategory.RelayCable) Assert.That(item.LengthM, Is.Not.EqualTo(0m), item.Model);
                foreach (var end in item.Ports.Select(p => p.End))
                {
                    Assert.That(end.PinMap.Where(p => p.No != "").Select(p => p.No), Is.Unique, item.Model);
                    Assert.That(end.PinMap.Count <= end.Pins || end.Pins == 0, Is.True, item.Model + " のピン配置が極数を超える");
                }
            }
        }

        /// <summary>キーエンスのセンサーは、全件に種類と出力形式がある。候補に無い表記は並び順が乱れるため使わない。</summary>
        [Test]
        public void KeyenceSensorsAreClassified()
        {
            var sensors = All.Items.Where(i => i.Maker == "キーエンス" && !i.IsRelay).ToList();
            Assert.That(sensors.Where(i => !CatalogClass.Kinds.Contains(i.Kind) || !CatalogClass.Outputs.Contains(i.Output)).Select(i => i.Model), Is.Empty);
            Assert.That(sensors.Where(i => i.Name.Contains("NPN出力") && i.Output != "NPN" || i.Name.Contains("PNP出力") && i.Output != "PNP"), Is.Empty);
            foreach (var row in new[]
            {
                "PR-G51N|光電センサ（透過型）|NPN", "PZ-G61CP|光電センサ（回帰反射型）|PNP", "PZ-G41B|光電センサ（反射型）|NPN+PNP",
                "LR-W500C|光電センサ（反射型）|NPN/PNP切換", "ER-08PNC|近接センサ|PNP", "ER-M05NC|近接センサ|NPN", "IV4-500CA|画像センサ（カメラ）|NPN/PNP切換",
                "IV3-500CA|画像センサ（カメラ）|フォトMOSリレー", "GS-M51N|セーフティドアセンサ|NPN"
            })
            {
                var item = Find("KEYENCE:" + row.Split('|')[0]);
                Assert.That(item.Model + "|" + item.Kind + "|" + item.Output, Is.EqualTo(row));
            }
        }

        [Test]
        public void LevelsFollowOrderAndSkipUnclassified()
        {
            List<CatalogItem> rest;
            var items = new[] { "", "自作", "近接センサ", "光電センサ（反射型）" }.Select(k => new CatalogItem { Kind = k }).ToList();
            Assert.That(CatalogClass.Levels[0].Split(items, out rest).Select(g => g.Key).ToArray(),
                Is.EqualTo(new[] { "光電センサ（反射型）", "近接センサ", "自作" }));
            Assert.That(rest, Is.EqualTo(new[] { items[0] }), "分類の無い品目はグループにしない");
            Assert.That(CatalogClass.Levels[1].Split(items, out rest), Is.Empty);
            Assert.That(rest.Count, Is.EqualTo(4));
        }

        [Test]
        public void FillClassKeepsRegisteredValues()
        {
            var old = new Catalog();
            foreach (var id in new[] { "KEYENCE:PR-G51N", "KEYENCE:PR-G51P" })
            {
                var item = Find(id).Clone();
                item.Output = "";
                item.Kind = "";
                old.Items.Add(item);
            }
            old.Items[1].Kind = "自作の分類";
            Assert.That(old.FillClass(All), Is.EqualTo(2));
            Assert.That(old.Items.Select(i => i.Kind + i.Output).ToArray(), Is.EqualTo(new[] { "光電センサ（透過型）NPN", "自作の分類PNP" }));
            Assert.That(old.FillClass(All), Is.EqualTo(0));
            Assert.That(XmlStore.Clone(old).Items[1].Kind, Is.EqualTo("自作の分類"));
        }

        /// <summary>製品画像は利用者が登録する。同梱データに画像の指定を入れない。</summary>
        [Test]
        public void NoImageIsBundled()
        {
            Assert.That(All.Items.SelectMany(i => i.Ports).Where(p => !string.IsNullOrEmpty(p.End.ImageId)), Is.Empty);
        }

        [Test]
        public void RepresentativePinAssignments()
        {
            Assert.That(Pins(Find("OMRON:XS5F-D421-D80-F").Ports[1].End), Is.EqualTo("1茶,2白,3青,4黒"));
            Assert.That(Pins(Find("BALLUFF:BCC032J").Ports[1].End), Is.EqualTo("1茶,2白,3青,4黒"));
            Assert.That(Pins(Find("SMC:PCA-1557633").Ports[1].End), Is.EqualTo("1シールド,2赤,3黒,4白,5青"));
            Assert.That(Pins(Find("KEYENCE:OP-73864").Ports[1].End), Is.EqualTo("1茶,2白,3青,4黒"));
            Assert.That(Find("KEYENCE:PR-G51CN").Ports.Select(p => p.Name), Is.EqualTo(new[] { "投光器", "受光器" }));
            Assert.That(Find("OMRON:XS5R-D426-1").Ports[0].End.PinMap.Select(p => p.Signal), Is.EqualTo(new[] { "共通", "CN1-4", "共通", "CN2-4" }));
        }

        [Test]
        public void MergeAddsOnlyUnknownItemsAndKeepsPinMap()
        {
            var catalog = SampleCatalog.Create();
            var before = catalog.Items.Count;
            Assert.That(catalog.Merge(MakerCatalog.LoadAll()), Is.EqualTo(All.Items.Count));
            Assert.That(catalog.Merge(MakerCatalog.LoadAll()), Is.EqualTo(0));
            Assert.That(catalog.Items.Count, Is.EqualTo(before + All.Items.Count));
            var copy = XmlStore.Clone(Find("OMRON:XS5R-D426-1"));
            Assert.That(copy.Ports[0].End.PinMap[1].Signal, Is.EqualTo("CN1-4"));
        }

        /// <summary>リモート I/O - 中継ケーブル - 分岐コネクタ - センサーが、注意なしでつながる。</summary>
        [Test]
        public void BranchConnectorIsWiredBetweenRemoteAndSensor()
        {
            var project = new Project();
            var remoteSpec = new CatalogItem { Category = PartCategory.Remote, Model = "RIO" };
            remoteSpec.Ports.Add(new Port { End = Termination.Connector(ConnectorShape.M12, ConnectorGender.Female, 4, "A") });
            var sensorSpec = new CatalogItem { Category = PartCategory.Sensor, Model = "PX" };
            sensorSpec.Ports.Add(new Port { End = Termination.Connector(ConnectorShape.M12, ConnectorGender.Male, 4, "A") });
            var remote = project.AddDevice(remoteSpec, 0, 0);
            var branch = project.AddDevice(Find("OMRON:XS5R-D426-1"), 300, 0);
            var sensor = project.AddDevice(sensorSpec, 600, 0);

            var trunk = project.Connect(branch, branch.Spec.Ports[0], remote, remote.Spec.Ports[0]);
            var leg = project.Connect(sensor, sensor.Spec.Ports[0], branch, branch.Spec.Ports[1]);
            ConnectionChecker.InsertRelay(project, trunk, Find("OMRON:XS5W-D421-D81-F"));
            Assert.That(trunk.FromDevice, Is.EqualTo(remote.Id));
            Assert.That(leg.FromDevice, Is.EqualTo(branch.Id));
            Assert.That(ConnectionChecker.Worst(ConnectionChecker.Check(project, trunk)), Is.EqualTo(IssueLevel.Ok));
            Assert.That(ConnectionChecker.Worst(ConnectionChecker.Check(project, leg)), Is.EqualTo(IssueLevel.Ok));
        }
    }
}
