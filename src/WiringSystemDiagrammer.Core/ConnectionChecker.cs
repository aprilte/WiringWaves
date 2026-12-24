using System;
using System.Collections.Generic;
using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    public class Issue
    {
        public Issue(IssueLevel level, string text)
        {
            Level = level;
            Text = text;
        }

        public IssueLevel Level { get; private set; }
        public string Text { get; private set; }
    }

    /// <summary>接続元 → 中継 → 接続先の各接合点で、端末どうしが結合できるかを判定する。</summary>
    public static class ConnectionChecker
    {
        /// <summary>M12 A コードの 5 極メスには 4 極オスを接続できる（逆は対象外）。</summary>
        private static bool IsFivePoleSocketForFourPolePlug(Termination a, Termination b)
        {
            var socket = a.Gender == ConnectorGender.Female ? a : b;
            var plug = a.Gender == ConnectorGender.Female ? b : a;
            return IsM12A(socket) && IsM12A(plug)
                && socket.Gender == ConnectorGender.Female && socket.Pins == 5
                && plug.Gender == ConnectorGender.Male && plug.Pins == 4;
        }

        private static bool IsM12A(Termination end)
        {
            return end.Shape == ConnectorShape.M12
                && string.Equals((end.Coding ?? "").Trim(), "A", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>接合 1 か所の判定。問題が無ければ空。</summary>
        public static List<Issue> CheckJoint(Termination a, Termination b)
        {
            var result = new List<Issue>();
            var connectors = (a.Kind == TerminationKind.Connector ? 1 : 0) + (b.Kind == TerminationKind.Connector ? 1 : 0);
            if (connectors == 1)
            {
                var other = a.Kind == TerminationKind.Connector ? b : a;
                result.Add(new Issue(IssueLevel.Error,
                    "コネクタと" + EnumText.Of(other.Kind) + "は直接結合できません"));
                return result;
            }
            if (connectors == 0)
            {
                if (a.Kind == TerminationKind.LooseWire && b.Kind == TerminationKind.LooseWire)
                    result.Add(new Issue(IssueLevel.Warning, "バラ線どうしの接続です（中継端子・圧着などの処理が必要）"));
                if (a.Kind == TerminationKind.Terminal && b.Kind == TerminationKind.Terminal)
                    result.Add(new Issue(IssueLevel.Error, "端子台どうしの間に電線・ケーブルがありません"));
                return result;
            }

            if (a.Shape == ConnectorShape.None || b.Shape == ConnectorShape.None)
                result.Add(new Issue(IssueLevel.Warning, "コネクタ形状が未登録のため判定できません"));
            else if (a.Shape != b.Shape)
                result.Add(new Issue(IssueLevel.Error,
                    "コネクタ形状が不一致（" + EnumText.Of(a.Shape) + " と " + EnumText.Of(b.Shape) + "）"));

            if (a.Gender == ConnectorGender.None || b.Gender == ConnectorGender.None)
                result.Add(new Issue(IssueLevel.Warning, "オス・メスが未登録のため判定できません"));
            else if (a.Gender == b.Gender)
                result.Add(new Issue(IssueLevel.Error, EnumText.Of(a.Gender) + "どうしは嵌合できません"));

            if (0 < a.Pins && 0 < b.Pins && a.Pins != b.Pins && !IsFivePoleSocketForFourPolePlug(a, b))
            {
                var bothM8 = a.Shape == ConnectorShape.M8 && b.Shape == ConnectorShape.M8;
                result.Add(new Issue(bothM8 ? IssueLevel.Error : IssueLevel.Warning,
                    "極数が異なります（" + a.Pins + "P と " + b.Pins + "P）" + (bothM8 ? "。M8 は極数違いを嵌合できません" : "")));
            }

            var codeA = (a.Coding ?? "").Trim();
            var codeB = (b.Coding ?? "").Trim();
            if (codeA != "" && codeB != "" && !string.Equals(codeA, codeB, StringComparison.OrdinalIgnoreCase))
                result.Add(new Issue(IssueLevel.Error, "コーディングが不一致（" + codeA + " と " + codeB + "）"));
            return result;
        }

        public static List<Issue> Check(Project project, Connection connection)
        {
            var result = new List<Issue>();
            var from = project.FindDevice(connection.FromDevice);
            var to = project.FindDevice(connection.ToDevice);
            var fromPort = from == null ? null : from.FindPort(connection.FromPort);
            var toPort = to == null ? null : to.FindPort(connection.ToPort);
            if (fromPort == null || toPort == null)
            {
                result.Add(new Issue(IssueLevel.Error, "接続先の機器または接続口がありません"));
                return result;
            }
            if (!from.Spec.IsHost && !to.Spec.IsHost)
                result.Add(new Issue(IssueLevel.Warning, "盤・リモート機器を介さない機器間の接続です"));

            result.AddRange(CheckChain(fromPort.End, connection.Relays, toPort.End, from.Tag, to.Tag));
            result.AddRange(SignalTrace.Check(project, from, fromPort));
            result.AddRange(SignalTrace.Check(project, to, toPort));
            return result;
        }

        public static IssueLevel Worst(IEnumerable<Issue> issues)
        {
            return issues.Select(i => i.Level).DefaultIfEmpty(IssueLevel.Ok).Max();
        }

        /// <summary>
        /// 中継部品を、NG・注意が最も少なくなる位置と向きで挿入する。
        /// 同点なら接続先に近い位置を選ぶ。
        /// </summary>
        public static RelayPart InsertRelay(Project project, Connection connection, CatalogItem item)
        {
            if (!item.IsRelay) throw new InvalidOperationException("中継コネクタ・中継ケーブルだけを配線へ挿入できます。");
            var fromEnd = project.FindDevice(connection.FromDevice).FindPort(connection.FromPort).End;
            var toEnd = project.FindDevice(connection.ToDevice).FindPort(connection.ToPort).End;
            var relay = new RelayPart { Spec = item.Clone() };
            var bestScore = int.MaxValue;
            var bestIndex = 0;
            var bestReversed = false;
            for (var index = connection.Relays.Count; 0 <= index; index--)
            {
                foreach (var reversed in new[] { false, true })
                {
                    relay.Reversed = reversed;
                    var trial = connection.Relays.ToList();
                    trial.Insert(index, relay);
                    var score = CheckChain(fromEnd, trial, toEnd, "", "")
                        .Sum(i => i.Level == IssueLevel.Error ? 100 : 1);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIndex = index;
                        bestReversed = reversed;
                    }
                }
            }
            relay.Reversed = bestReversed;
            connection.Relays.Insert(bestIndex, relay);
            return relay;
        }

        private static List<Issue> CheckChain(Termination from, IList<RelayPart> relays, Termination to,
            string fromName, string toName)
        {
            var result = new List<Issue>();
            var previous = from;
            var previousName = fromName;
            for (var i = 0; i <= relays.Count; i++)
            {
                var last = i == relays.Count;
                var next = last ? to : relays[i].FromEnd;
                var nextName = last ? toName : "中継" + (i + 1);
                foreach (var issue in CheckJoint(previous, next))
                    result.Add(new Issue(issue.Level, previousName + " – " + nextName + "：" + issue.Text));
                if (last) break;
                previous = relays[i].ToEnd;
                previousName = nextName;
            }
            return result;
        }
    }
}
