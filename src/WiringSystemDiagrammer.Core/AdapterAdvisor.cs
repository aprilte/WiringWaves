using System;
using System.Collections.Generic;
using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>
    /// M8 コネクタのセンサー向けの M8-M12 変換。中継部品は配線の上にしか置けないため、
    /// 選んだ変換は機器に記録し（Device.Adapter）、配線した時点で挿入する。
    /// </summary>
    public static class AdapterAdvisor
    {
        /// <summary>最初に提案する変換（キーエンス 300 mm）。現場で最もよく使う品として指定されたもの。</summary>
        private const string Preferred = "KEYENCE:OP-80282";

        /// <summary>変換の対象になる口。無ければ空。</summary>
        public static List<Port> Targets(Device device)
        {
            return device.Spec.Category != PartCategory.Sensor
                ? new List<Port>()
                : device.Spec.Ports.Where(p => IsM8(p.End)).ToList();
        }

        /// <summary>機器の口に合う変換を、標準の品、機器と同じメーカー、短い順、ストレート・LED 無しの順に返す。先頭を最初の選択にする。</summary>
        public static List<CatalogItem> Candidates(Catalog catalog, Device device)
        {
            var targets = Targets(device);
            return targets.Count == 0
                ? new List<CatalogItem>()
                : catalog.Items.Where(i => targets.All(p => Fits(i, p.End)))
                    .OrderBy(i => i.CatalogId == Preferred ? 0 : i.Maker == device.Spec.Maker ? 1 : 2).ThenBy(i => i.LengthM).ThenBy(i => Extras(i.Name)).ThenBy(i => i.Model, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// 変換を機器に記録し、配線済みの口にも挿入する。口にある別の変換は入れ替える。
        /// null は記録の解除で、記録していた変換を配線からも外す。挿入・入れ替えの数を返す。
        /// </summary>
        public static int Assign(Project project, Device device, CatalogItem adapter)
        {
            foreach (var connection in project.Connections.Where(c => c.Uses(device.Id)))
            {
                var isFrom = connection.FromDevice == device.Id;
                var port = device.FindPort(isFrom ? connection.FromPort : connection.ToPort);
                var relay = isFrom ? connection.Relays.FirstOrDefault() : connection.Relays.LastOrDefault();
                if (port == null || relay == null || !Targets(device).Contains(port) || !Fits(relay.Spec, port.End)) continue;
                if (adapter == null
                    ? device.Adapter != null && device.Adapter.CatalogId == relay.Spec.CatalogId
                    : Fits(adapter, port.End) && XmlStore.ToXml(adapter) != XmlStore.ToXml(relay.Spec))
                    connection.Relays.Remove(relay);
            }
            device.Adapter = adapter == null ? null : adapter.Clone();
            return project.Connections.Where(c => c.Uses(device.Id)).ToList().Count(c => Apply(project, c, device));
        }

        /// <summary>機器に記録した変換を配線へ挿入する。口の相手がすでに M8 なら何もしない。</summary>
        internal static bool Apply(Project project, Connection connection, Device device)
        {
            var isFrom = connection.FromDevice == device.Id;
            var port = device.FindPort(isFrom ? connection.FromPort : connection.ToPort);
            var other = project.FindDevice(isFrom ? connection.ToDevice : connection.FromDevice);
            var otherPort = other == null ? null : other.FindPort(isFrom ? connection.ToPort : connection.FromPort);
            if (device.Adapter == null || port == null || otherPort == null || !Targets(device).Contains(port) || !Fits(device.Adapter, port.End))
                return false;
            var next = connection.Relays.Count == 0 ? otherPort.End
                : isFrom ? connection.Relays[0].FromEnd : connection.Relays[connection.Relays.Count - 1].ToEnd;
            if (IsM8(next)) return false;
            ConnectionChecker.InsertRelay(project, connection, device.Adapter);
            return true;
        }

        /// <summary>片側が口と嵌合する M8、反対側が口と同じオスメスの M12 か。</summary>
        private static bool Fits(CatalogItem item, Termination end)
        {
            if (!item.IsRelay || item.Ports.Count != 2) return false;
            var near = item.Ports.Select(p => p.End).FirstOrDefault(IsM8);
            var far = item.Ports.Select(p => p.End).FirstOrDefault(e => e.Kind == TerminationKind.Connector && e.Shape == ConnectorShape.M12);
            return near != null && far != null && far.Gender == end.Gender && ConnectionChecker.CheckJoint(end, near).Count == 0;
        }

        private static bool IsM8(Termination end)
        {
            return end.Kind == TerminationKind.Connector && end.Shape == ConnectorShape.M8;
        }

        private static int Extras(string name)
        {
            return (name.Split(new[] { "L字" }, StringSplitOptions.None).Length - 1) * 2 + (name.Contains("LED") ? 1 : 0);
        }
    }
}
