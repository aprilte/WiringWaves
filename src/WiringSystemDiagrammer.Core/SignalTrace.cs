using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WiringSystemDiagrammer.Core
{
    public enum TraceEndKind
    {
        /// <summary>機器の接続口に届いた。</summary>
        Reached,

        /// <summary>中継盤・分岐コネクタの、配線されていない口に出た。</summary>
        Open,

        /// <summary>登録されたピン配置で、相手の無いピンに当たった。</summary>
        Broken,

        /// <summary>ピン配置の未登録などで、行き先を決められない。</summary>
        Unknown
    }

    /// <summary>信号をたどった行き先 1 つ。</summary>
    public class TraceEnd
    {
        public TraceEndKind Kind { get; set; }
        public string Text { get; set; } = "";

        /// <summary>届いた機器、または未接続の口を持つ中継盤・分岐コネクタ。</summary>
        public Device Device { get; set; }
        public Port Port { get; set; }

        /// <summary>不明だが、その先で盤・リモート機器へ届く可能性がある。</summary>
        internal bool MayReachHost { get; set; }
        public bool IsHost
        {
            get { return Kind == TraceEndKind.Reached && SignalTrace.IsHostDevice(Device); }
        }
    }

    /// <summary>接続口のピン 1 本と、その行き先。</summary>
    public class SignalPath
    {
        public PinInfo Pin { get; set; }

        /// <summary>ピン配置に登録されたピンか。false は極数から仮に作った番号だけのピン。</summary>
        public bool Registered { get; set; }
        public List<TraceEnd> Ends { get; set; } = new List<TraceEnd>();

        public string Text
        {
            get { return Pin.Text + " → " + string.Join("、", Ends.Select(e => e.Text)); }
        }
    }

    /// <summary>
    /// ピン配置をたどって、機器のピンがどこへつながるかを求める。
    /// 中継盤は、左右の同じ順番の口を、同じ番号の端子どうしで直結しているとみなす（信号欄に下の書き方があればそれに従う）。
    /// 分岐コネクタの内部結線は、信号欄の次の書き方で表す（どちらか片側の口に書いてあればよい）。
    ///   共通 / 全口並列 … 同じ番号で同じ表記の全口、「口名-番号」… 相手のピン、「番号と内部短絡」… 同じ口の別ピン、未接続 … 結線なし
    /// </summary>
    public static class SignalTrace
    {
        public const string NotConnected = "未接続";
        private static readonly string[] Bus = { "共通", "全口並列" };
        private static readonly Regex Shorted = new Regex(@"^(\S+?)と内部短絡$");

        internal static bool IsHostDevice(Device device)
        {
            return device != null && (device.Spec.Category == PartCategory.Panel || device.Spec.Category == PartCategory.Remote);
        }

        public static List<SignalPath> Trace(Project project, Device device, Port port)
        {
            var end = port.End;
            var registered = 0 < end.PinMap.Count;
            // 番号で嵌合するコネクタは、ピン配置が無くても番号だけで追跡できる。
            var pins = registered || end.Kind != TerminationKind.Connector
                ? end.PinMap
                : PinNumbers(end).Select(n => new PinInfo { No = n }).ToList();
            var result = new List<SignalPath>();
            foreach (var pin in pins)
            {
                var path = new SignalPath { Pin = pin, Registered = registered };
                Leave(project, device, port, pin, path.Ends, new HashSet<string> { Key(device, port, pin) });
                path.Ends = path.Ends.GroupBy(e => e.Text).Select(g => g.First()).OrderBy(e => e.IsHost ? 0 : 1).ToList();
                if (0 < path.Ends.Count) result.Add(path);
            }
            return result;
        }

        /// <summary>機器側の口から見て、信号が盤・リモート機器へ届かない原因を注意として返す。</summary>
        internal static List<Issue> Check(Project project, Device device, Port port)
        {
            var result = new List<Issue>();
            if (device.Spec.IsJunction || IsHostDevice(device)) return result;
            var paths = Trace(project, device, port);
            var open = paths.Where(p => IsCut(p) && p.Ends.Any(e => e.Kind == TraceEndKind.Open)).ToList();
            var isolated = 0 < open.Count && !paths.SelectMany(p => p.Ends).Any(e => e.IsHost);
            if (isolated)
            {
                // 共通線は空いている枝にも出るため、全信号に共通する口（＝幹線側）を優先して示す。
                var sets = open.Select(p => p.Ends.Where(e => e.Kind == TraceEndKind.Open).Select(PortName).ToList()).ToList();
                var names = sets.Aggregate((a, b) => a.Intersect(b).ToList());
                if (names.Count == 0) names = sets.SelectMany(s => s).Distinct().ToList();
                result.Add(new Issue(IssueLevel.Warning,
                    device.Tag + " の信号が盤・リモート機器まで届いていません（" + string.Join("・", names) + " が未接続）"));
            }
            foreach (var path in paths.Where(p => p.Registered && IsUsed(p.Pin) && IsCut(p)))
            {
                var broken = path.Ends.FirstOrDefault(e => e.Kind == TraceEndKind.Broken);
                if (broken != null)
                    result.Add(new Issue(IssueLevel.Warning, device.Tag + " の「" + path.Pin.Text + "」は " + broken.Text + " で途切れます"));
                // 全ピンが届いていない場合は、上の 1 件にまとめて表示済み。
                else if (!isolated && path.Ends.Any(e => e.Kind == TraceEndKind.Open))
                    result.Add(new Issue(IssueLevel.Warning, device.Tag + " の「" + path.Pin.Text + "」は盤・リモート機器まで届いていません（" +
                        string.Join("・", path.Ends.Where(e => e.Kind == TraceEndKind.Open).Select(PortName).Distinct()) + " が未接続）"));
            }
            return result;
        }

        /// <summary>電源線（+V / 0V）が、盤・リモート機器へ届く前に途切れると確定しているか。不明な場合は false。</summary>
        internal static bool IsSupplyBroken(Project project, Device device, Port port)
        {
            return port.End.PinMap.Any(IsSupply) && Trace(project, device, port)
                .Any(p => IsSupply(p.Pin) && IsCut(p));
        }

        /// <summary>盤・リモート機器へ届かないと確定しているか。届く可能性のある不明な経路が残る場合は false。</summary>
        private static bool IsCut(SignalPath path)
        {
            return path.Ends.Any(e => e.Kind == TraceEndKind.Broken || e.Kind == TraceEndKind.Open) &&
                   !path.Ends.Any(e => e.IsHost || e.MayReachHost);
        }

        private static bool IsSupply(PinInfo pin)
        {
            var signal = Trim(pin.Signal);
            return signal == "0V" || signal.EndsWith("+V", StringComparison.Ordinal);
        }

        /// <summary>極数から決まるピン番号。M8 / M12 の 3 極は 2 番が欠番で 1・3・4。</summary>
        private static IEnumerable<string> PinNumbers(Termination end)
        {
            if (end.Pins == 3 && (end.Shape == ConnectorShape.M8 || end.Shape == ConnectorShape.M12)) return new[] { "1", "3", "4" };
            return Enumerable.Range(1, Math.Max(0, end.Pins)).Select(n => n.ToString());
        }

        private static bool IsUsed(PinInfo pin)
        {
            var signal = Trim(pin.Signal);
            return signal != "" && signal != NotConnected;
        }

        /// <summary>口から配線へ出て、反対側の機器までたどる。</summary>
        private static void Leave(Project project, Device device, Port port, PinInfo pin, List<TraceEnd> ends, HashSet<string> visited)
        {
            foreach (var wire in project.Connections.Where(c =>
                (c.FromDevice == device.Id && c.FromPort == port.Id) || (c.ToDevice == device.Id && c.ToPort == port.Id)))
            {
                var forward = wire.FromDevice == device.Id && wire.FromPort == port.Id;
                var target = project.FindDevice(forward ? wire.ToDevice : wire.FromDevice);
                var targetPort = target == null ? null : target.FindPort(forward ? wire.ToPort : wire.FromPort);
                if (targetPort == null) continue;

                var current = pin;
                var side = port.End;
                TraceEnd stop = null;
                var relays = forward ? wire.Relays : Enumerable.Reverse(wire.Relays).ToList();
                foreach (var relay in relays)
                {
                    var near = forward ? relay.FromEnd : relay.ToEnd;
                    var far = forward ? relay.ToEnd : relay.FromEnd;
                    var name = wire.WireNo + " " + relay.Spec.Title;
                    current = Join(side, current, near, far, name, out stop);
                    if (stop != null) break;
                    current = Through(current, near, far, name, out stop);
                    if (stop != null) break;
                    side = far;
                }
                if (stop == null) current = Join(side, current, targetPort.End, null, target.Tag + " / " + targetPort.Name, out stop);
                if (stop != null)
                {
                    stop.MayReachHost = stop.Kind == TraceEndKind.Unknown && (IsHostDevice(target) || target.Spec.IsJunction);
                    ends.Add(stop);
                }
                else Arrive(project, target, targetPort, current, ends, visited);
            }
        }

        private static void Arrive(Project project, Device device, Port port, PinInfo pin, List<TraceEnd> ends, HashSet<string> visited)
        {
            if (!visited.Add(Key(device, port, pin))) return;
            var place = device.Tag + " / " + port.Name + PinName(pin);
            if (!device.Spec.IsJunction)
            {
                ends.Add(Trim(pin.Signal) == NotConnected
                    ? Broken(place + "（未接続のピン）")
                    : new TraceEnd { Kind = TraceEndKind.Reached, Device = device, Port = port, Text = place });
                return;
            }
            if (device.Spec.Category == PartCategory.RelayBox)
            {
                // 端子番号の分からない線は、盤の端子に登録した線色で 1 本に決まれば、その端子に入ったとみなす。
                if (Trim(pin.No) == "") pin = Only(port.End.PinMap, p => p.Wire, pin.Wire) ?? pin;
                TraceEnd stop;
                var straight = Straight(project, device, port, pin, place, out stop);
                if (stop != null)
                {
                    ends.Add(stop);
                    return;
                }
                if (straight != null)
                {
                    Exit(project, device, straight.Item1, straight.Item2, ends, visited);
                    return;
                }
            }
            if (port.End.PinMap.Count == 0)
            {
                var unknown = Unknown(place + "（内部結線が未登録）");
                unknown.MayReachHost = true;
                ends.Add(unknown);
                return;
            }
            var linked = Linked(device.Spec, port, pin);
            var exits = linked.Where(l => l.Item1 != port).ToList();
            if (exits.Count == 0)
            {
                // 信号欄が空のピンは「資料に記載なし」。未接続とは断定しない。
                var isolated = 0 < linked.Count && linked.All(l => Trim(l.Item2.Signal) == NotConnected);
                var end = isolated ? Broken(place + "（内部で未接続）") : Unknown(place + "（内部結線が不明）");
                end.MayReachHost = !isolated;
                ends.Add(end);
                return;
            }
            foreach (var exit in exits) Exit(project, device, exit.Item1, exit.Item2, ends, visited);
        }

        /// <summary>中継盤・分岐コネクタの口から、次の配線へ出る。</summary>
        private static void Exit(Project project, Device device, Port port, PinInfo pin, List<TraceEnd> ends, HashSet<string> visited)
        {
            if (!visited.Add(Key(device, port, pin))) return;
            if (project.CountConnections(device.Id, port.Id) == 0)
                ends.Add(new TraceEnd
                {
                    Kind = TraceEndKind.Open, Device = device, Port = port,
                    Text = device.Tag + " / " + port.Name + PinName(pin) + "（未接続の口）"
                });
            else
                Leave(project, device, port, pin, ends, visited);
        }

        /// <summary>中継盤で、反対側の同じ順番にある口。無ければ null。</summary>
        private static Port Opposite(CatalogItem spec, Port port)
        {
            var index = spec.Ports.Where(p => p.Side == port.Side).ToList().IndexOf(port);
            return spec.Ports.Where(p => p.Side != port.Side).Skip(index).FirstOrDefault();
        }

        /// <summary>中継盤の直結で出る口とピン。信号欄で内部結線を指定したピン（指定された側も含む）と、相手の口が無い場合は null。</summary>
        private static Tuple<Port, PinInfo> Straight(Project project, Device device, Port port, PinInfo pin, string place, out TraceEnd stop)
        {
            stop = null;
            var other = Opposite(device.Spec, port);
            var no = Trim(pin.No);
            if (other == null || Trim(pin.Signal) != "" || 1 < Linked(device.Spec, port, pin).Count) return null;
            if (no == "")
            {
                // 線色だけが手掛かりのときは、信号欄の指定や、1 つの口への複数配線があると端子を決められない。
                if (new[] { port, other }.Any(p => p.End.PinMap.Any(m => Trim(m.Signal) != "") || 1 < project.CountConnections(device.Id, p.Id)))
                {
                    stop = Unknown(place + "（入る端子を決められない）");
                    stop.MayReachHost = true;
                }
                return Tuple.Create(other, pin);
            }
            if (0 < other.End.Pins && !PinNumbers(other.End).Contains(no))
            {
                stop = Broken(place + "（" + other.Name + " に同じ番号の端子なし）");
                return null;
            }
            var target = other.End.PinMap.FirstOrDefault(p => Trim(p.No) == no);
            if (target == null) return Tuple.Create(other, new PinInfo { No = no, Wire = pin.Wire });
            return Trim(target.Signal) == "" && Linked(device.Spec, other, target).Count <= 1 ? Tuple.Create(other, target) : null;
        }

        /// <summary>中継盤の内部で、指定した口とつながる口。</summary>
        internal static List<Port> LinkedPorts(CatalogItem spec, Port port)
        {
            var map = port.End.PinMap;
            var ports = map.SelectMany(p => Linked(spec, port, p)).Select(l => l.Item1).ToList();
            var other = Opposite(spec, port);
            if (other != null && (map.Count == 0 || map.Count < port.End.Pins || map.Any(p => Trim(p.Signal) == ""))) ports.Add(other);
            return ports.Where(p => p != port).Distinct().ToList();
        }

        /// <summary>中継盤・分岐コネクタの内部で、指定ピンと同じ線になるピンの一覧（自分を含む）。</summary>
        public static List<Tuple<Port, PinInfo>> Linked(CatalogItem spec, Port port, PinInfo pin)
        {
            var all = spec.Ports.SelectMany(p => p.End.PinMap.Select(m => Tuple.Create(p, m))).ToList();
            var result = all.Where(x => x.Item1 == port && x.Item2 == pin).ToList();
            for (var i = 0; i < result.Count; i++)
                result.AddRange(all.Where(x => !result.Contains(x) && (Refers(result[i], x) || Refers(x, result[i]))).ToList());
            return result;
        }

        private static bool Refers(Tuple<Port, PinInfo> a, Tuple<Port, PinInfo> b)
        {
            var signal = Trim(a.Item2.Signal);
            var no = Trim(b.Item2.No);
            if (signal == "" || no == "") return false;
            if (a.Item1 == b.Item1)
            {
                var shorted = Shorted.Match(signal);
                return shorted.Success && shorted.Groups[1].Value == no;
            }
            if (Bus.Contains(signal)) return signal == Trim(b.Item2.Signal) && Trim(a.Item2.No) == no;
            return signal == Trim(b.Item1.Name) + "-" + no;
        }

        /// <summary>端末どうしの接合。相手側のピンを返す。far は相手が中継部品のときの反対側の端末。</summary>
        private static PinInfo Join(Termination from, PinInfo pin, Termination to, Termination far, string place, out TraceEnd stop)
        {
            stop = null;
            if (ConnectionChecker.CheckJoint(from, to).Any(i => i.Level == IssueLevel.Error))
            {
                stop = Unknown(place + "（結合できない接続）");
                return null;
            }
            if (from.Kind == TerminationKind.Connector)
            {
                var no = Trim(pin.No);
                if (no == "")
                {
                    stop = Unknown(place + "（ピン番号が未登録）");
                    return null;
                }
                if (0 < to.PinMap.Count)
                {
                    var matches = to.PinMap.Where(p => Trim(p.No) == no).ToList();
                    if (matches.Count == 1) return matches[0];
                    if (1 < matches.Count) stop = Unknown(place + " " + no + "番（ピン番号が重複）");
                    // 中継部品は芯線の一覧なので、無い番号は欠芯。機器側は登録漏れの可能性があるため断定しない。
                    else if (far != null) stop = Broken(place + " " + no + "番（結線なし）");
                    else if (to.Pins == 0 || PinNumbers(to).Contains(no)) stop = Unknown(place + " " + no + "番（ピン配置に記載なし）");
                    if (stop != null) return null;
                }
                if (0 < to.Pins && !PinNumbers(to).Contains(no))
                {
                    stop = Broken(place + " " + no + "番（" + to.Pins + "P のためピンなし）");
                    return null;
                }
                return new PinInfo { No = no };
            }
            // 端子台・バラ線の結線先は現地で決まる。機器側の端子台には、線の名前のまま届いたとみなす。
            if (from.Kind == TerminationKind.LooseWire && to.Kind == TerminationKind.Terminal && far == null)
                return new PinInfo { Wire = pin.Wire, No = Trim(pin.Wire) == "" ? pin.No : "" };
            // 組立式コネクタの端子は、資料の線色表で 1 本に決まるときだけ対応付ける。
            var map = to.Kind == TerminationKind.Terminal && far != null && to.PinMap.Count == 0 ? far.PinMap : to.PinMap;
            var sameWire = from.Kind == TerminationKind.LooseWire && to.Kind == TerminationKind.LooseWire ? null : Only(map, p => p.Wire, pin.Wire);
            if (sameWire == null) stop = Unknown(place + "（現地結線のため不明）");
            return sameWire;
        }

        /// <summary>中継部品の中を通す。信号名、線色、番号の順に、両端で 1 本に決まるもので対応付ける。</summary>
        private static PinInfo Through(PinInfo pin, Termination near, Termination far, string place, out TraceEnd stop)
        {
            stop = null;
            // 組立式コネクタは端子側にピン配置を持たない。端子番号はコネクタのピン番号と同じ。
            if (near.Kind == TerminationKind.Terminal || far.Kind == TerminationKind.Terminal)
                return pin;
            if (near.PinMap.Count == 0 || far.PinMap.Count == 0)
            {
                stop = Unknown(place + "（ピン配置が未登録）");
                return null;
            }
            if (Trim(pin.Signal) == NotConnected)
            {
                stop = Broken(place + PinName(pin) + "（未接続の芯線）");
                return null;
            }
            foreach (var key in new Func<PinInfo, string>[] { p => p.Signal, p => p.Wire })
            {
                if (Only(near.PinMap, key, key(pin)) == null) continue;
                var match = Only(far.PinMap, key, key(pin));
                if (match != null) return match;
            }
            var same = Only(far.PinMap, p => p.No, pin.No);
            if (same != null && (Trim(same.Wire) == "" || Trim(pin.Wire) == "" || Trim(same.Wire) == Trim(pin.Wire))) return same;
            stop = same == null ? Broken(place + PinName(pin) + "（反対側に結線なし）") : Unknown(place + PinName(pin) + "（両端の対応が不明）");
            return null;
        }

        private static PinInfo Only(IEnumerable<PinInfo> map, Func<PinInfo, string> key, string value)
        {
            if (Trim(value) == "") return null;
            var found = map.Where(p => Trim(key(p)) == Trim(value)).Take(2).ToList();
            return found.Count == 1 ? found[0] : null;
        }

        private static TraceEnd Broken(string text)
        {
            return new TraceEnd { Kind = TraceEndKind.Broken, Text = text };
        }

        private static TraceEnd Unknown(string text)
        {
            return new TraceEnd { Kind = TraceEndKind.Unknown, Text = text };
        }

        private static string PortName(TraceEnd end)
        {
            return end.Device.Tag + " / " + end.Port.Name;
        }

        private static string PinName(PinInfo pin)
        {
            return Trim(pin.No) != "" ? " " + Trim(pin.No) + "番" : Trim(pin.Wire) != "" ? "（" + Trim(pin.Wire) + "）" : "";
        }

        private static string Key(Device device, Port port, PinInfo pin)
        {
            return device.Id + "|" + port.Id + "|" + Trim(pin.No) + "|" + Trim(pin.Wire);
        }

        private static string Trim(string text)
        {
            return (text ?? "").Trim();
        }
    }
}
