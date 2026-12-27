using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>接続口の電源仕様（電圧・消費電流・消費電力）の扱い。</summary>
    public static class PowerSpec
    {
        private static readonly Regex Format = new Regex(@"^(DC|AC)?\s*(\d+(?:\.\d+)?)\s*V?\s*(.*)$", RegexOptions.IgnoreCase);

        /// <summary>「24」「dc 24v」を「DC24V」にそろえる。空は空、読めない表記は null。</summary>
        public static string Normalize(string supply)
        {
            var text = (supply ?? "").Trim();
            if (text == "") return "";
            var m = Format.Match(text);
            if (!m.Success) return null;
            var kind = m.Groups[1].Value == "" ? "DC" : m.Groups[1].Value.ToUpperInvariant();
            var volts = decimal.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture).ToString("0.############", CultureInfo.InvariantCulture);
            return (kind + volts + "V " + m.Groups[3].Value).Trim();
        }

        /// <summary>直流の電圧。交流・未登録は 0。</summary>
        private static decimal DcVolts(Port port)
        {
            var text = Normalize(port.Supply);
            return string.IsNullOrEmpty(text) || !text.StartsWith("DC", StringComparison.Ordinal)
                ? 0 : decimal.Parse(Format.Match(text).Groups[2].Value, CultureInfo.InvariantCulture);
        }

        /// <summary>電流 [mA]。直流で電力だけが登録済みなら換算する。決まらないときは null。</summary>
        public static decimal? Current(Port port)
        {
            if (0 < port.CurrentMa) return port.CurrentMa;
            if (port.PowerW == 0) return 0;
            var volts = DcVolts(port);
            return 0 < volts ? port.PowerW * 1000 / volts : (decimal?)null;
        }

        /// <summary>電力 [W]。直流で電流だけが登録済みなら換算する。交流は力率が要るため換算せず null。</summary>
        public static decimal? Power(Port port)
        {
            if (0 < port.PowerW) return port.PowerW;
            if (port.CurrentMa == 0) return 0;
            var volts = DcVolts(port);
            return 0 < volts ? port.CurrentMa * volts / 1000 : (decimal?)null;
        }

        public static string Text(Port port)
        {
            return port.HasPower ? port.Supply + " " + CurrentText(Current(port)) + " " + PowerText(Power(port)) : "";
        }

        public static string CurrentText(decimal? milliAmps)
        {
            return milliAmps == null ? "電流不明" : milliAmps.Value.ToString("#,0.#", CultureInfo.InvariantCulture) + " mA";
        }

        public static string PowerText(decimal? watts)
        {
            return watts == null ? "電力不明" : watts.Value.ToString("#,0.##", CultureInfo.InvariantCulture) + " W";
        }
    }

    /// <summary>消費電力一覧の 1 行（系統 1 つ・電圧 1 種類）。</summary>
    public class PowerRow
    {
        public string Name { get; set; } = "";

        /// <summary>系統の供給元の機器。全体・系統外は空。</summary>
        public string DeviceId { get; set; } = "";
        public bool IsTotal { get; set; }
        public string Supply { get; set; } = "";
        public decimal CurrentMa { get; set; }
        public decimal PowerW { get; set; }
        public List<string> Loads { get; } = new List<string>();

        /// <summary>値が未登録、または電源線が途切れているため、合計に入っていない負荷。</summary>
        public List<string> Missing { get; } = new List<string>();
    }

    /// <summary>
    /// 消費電力・電流の集計。盤・リモート機器の接続口 1 つを 1 系統とし、中継と分岐の先にある負荷を合計する。
    /// リモート機器の電源仕様を持つ口は受電口とみなし、その機器の下位の系統も上位の系統に含める。
    /// </summary>
    public static class PowerReport
    {
        public static readonly string[] Headers = { "系統", "電源", "負荷数", "電流 [mA]", "電力 [W]", "負荷", "合計に含まない負荷" };
        private const string NoData = "電源未登録";

        /// <summary>系統ごとの行、系統外の行、全体の行の順に返す。</summary>
        public static List<PowerRow> Build(Project project)
        {
            var rows = new List<PowerRow>();
            var covered = new HashSet<string>();
            foreach (var device in project.Devices.Where(SignalTrace.IsHostDevice))
            {
                foreach (var port in device.Spec.Ports.Where(p => !p.HasPower))
                {
                    var cut = new List<string>();
                    var ends = Downstream(project, device, port, cut);
                    foreach (var end in ends) covered.Add(Key(end.Item1, end.Item2));
                    rows.AddRange(Sum(device.Tag + " / " + port.Name, ends, device.Id, cut));
                }
            }
            var all = project.Devices.SelectMany(d => d.Spec.Ports.Select(p => Tuple.Create(d, p))).ToList();
            rows.AddRange(Sum("系統外（盤・リモート機器から受電していない）",
                all.Where(e => e.Item2.HasPower && !covered.Contains(Key(e.Item1, e.Item2))).ToList(), ""));
            var total = Sum("全体", all, "");
            foreach (var row in total) row.IsTotal = true;
            rows.AddRange(total);
            return rows;
        }

        /// <summary>指定した接続口の系統。負荷が無ければ空。</summary>
        public static List<PowerRow> System(Project project, Device device, Port port)
        {
            if (port.HasPower || !SignalTrace.IsHostDevice(device)) return new List<PowerRow>();
            var cut = new List<string>();
            return Sum(device.Tag + " / " + port.Name, Downstream(project, device, port, cut), device.Id, cut);
        }

        public static string TotalText(Project project)
        {
            var total = Build(project).Where(r => r.IsTotal).ToList();
            if (total.Count == 0) return "";
            return "消費電力 " + PowerSpec.PowerText(total.Sum(r => r.PowerW)) + (total.Any(r => 0 < r.Missing.Count) ? "（未登録あり）" : "");
        }

        public static string[] Cells(PowerRow row)
        {
            var known = row.Supply != "";
            return new[]
            {
                row.Name, row.Supply, known ? row.Loads.Count.ToString() : "",
                known ? row.CurrentMa.ToString("0.#", CultureInfo.InvariantCulture) : "",
                known ? row.PowerW.ToString("0.##", CultureInfo.InvariantCulture) : "",
                string.Join(", ", row.Loads), string.Join(", ", row.Missing)
            };
        }

        public static string ToCsv(Project project)
        {
            return Csv.Build(new[] { Headers }.Concat(Build(project).Select(Cells)));
        }

        /// <summary>電圧ごとに合計する。電圧の異なる電流は足し合わせない。</summary>
        private static List<PowerRow> Sum(string name, List<Tuple<Device, Port>> ends, string deviceId,
            IEnumerable<string> cut = null)
        {
            var rows = new List<PowerRow>();
            foreach (var group in ends.Where(e => e.Item2.HasPower).GroupBy(e => PowerSpec.Normalize(e.Item2.Supply) ?? e.Item2.Supply))
            {
                var row = new PowerRow { Name = name, DeviceId = deviceId, Supply = group.Key };
                foreach (var end in group)
                {
                    var label = Label(end.Item1, end.Item2);
                    var current = PowerSpec.Current(end.Item2);
                    var power = PowerSpec.Power(end.Item2);
                    row.Loads.Add(label);
                    row.CurrentMa += current ?? 0;
                    row.PowerW += power ?? 0;
                    if (current == null) row.Missing.Add(label + " 電流");
                    if (power == null) row.Missing.Add(label + " 電力");
                }
                rows.Add(row);
            }
            var missing = ends.Select(e => e.Item1).Distinct().Where(NeedsPower).Select(d => d.Tag + " " + NoData)
                .Concat(cut ?? new string[0]).ToList();
            if (0 < missing.Count)
            {
                if (rows.Count == 0) rows.Add(new PowerRow { Name = name, DeviceId = deviceId });
                rows[0].Missing.AddRange(missing);
            }
            return rows;
        }

        /// <summary>電源仕様がどの口にも無い機器。盤は供給側、中継盤と分岐は結線だけなので対象外。</summary>
        private static bool NeedsPower(Device device)
        {
            return device.Spec.Category != PartCategory.Panel && !device.Spec.IsJunction
                && !device.Spec.Ports.Any(p => p.HasPower);
        }

        /// <summary>口の先にある負荷。電源線の途切れが確定した負荷は除き、cut へ入れる。導通が不明な負荷は含める。</summary>
        private static List<Tuple<Device, Port>> Downstream(Project project, Device source, Port sourcePort, List<string> cut)
        {
            var result = new List<Tuple<Device, Port>>();
            var visited = new HashSet<string> { Key(source, sourcePort) };
            var queue = new Queue<Tuple<Device, Port>>();
            queue.Enqueue(Tuple.Create(source, sourcePort));
            while (0 < queue.Count)
            {
                var from = queue.Dequeue();
                foreach (var end in Neighbors(project, from.Item1, from.Item2))
                {
                    var device = end.Item1;
                    if (!visited.Add(Key(device, end.Item2))) continue;
                    IEnumerable<Port> next = new Port[0];
                    if (device.Spec.Category == PartCategory.Branch) next = device.Spec.Ports;
                    else if (device.Spec.Category == PartCategory.RelayBox) next = SignalTrace.LinkedPorts(device.Spec, end.Item2);
                    else if (end.Item2.HasPower && SignalTrace.IsSupplyBroken(project, device, end.Item2))
                        cut.Add(Label(device, end.Item2) + " 電源線の途切れ");
                    else
                    {
                        result.Add(end);
                        // 受電口が複数あるときは、下位の系統を先頭の受電口にだけ含める（二重計上を防ぐ）。
                        if (SignalTrace.IsHostDevice(device) && device.Spec.Ports.FirstOrDefault(p => p.HasPower) == end.Item2)
                            next = device.Spec.Ports.Where(p => !p.HasPower);
                    }
                    foreach (var port in next.Where(p => visited.Add(Key(device, p)))) queue.Enqueue(Tuple.Create(device, port));
                }
            }
            return result;
        }

        private static IEnumerable<Tuple<Device, Port>> Neighbors(Project project, Device device, Port port)
        {
            foreach (var c in project.Connections)
            {
                var forward = c.FromDevice == device.Id && c.FromPort == port.Id;
                if (!forward && !(c.ToDevice == device.Id && c.ToPort == port.Id)) continue;
                var other = project.FindDevice(forward ? c.ToDevice : c.FromDevice);
                var otherPort = other == null ? null : other.FindPort(forward ? c.ToPort : c.FromPort);
                if (otherPort != null) yield return Tuple.Create(other, otherPort);
            }
        }

        private static string Label(Device device, Port port)
        {
            return device.Spec.Ports.Count(p => p.HasPower) <= 1 ? device.Tag : device.Tag + " / " + port.Name;
        }

        private static string Key(Device device, Port port)
        {
            return device.Id + "|" + port.Id;
        }
    }
}
