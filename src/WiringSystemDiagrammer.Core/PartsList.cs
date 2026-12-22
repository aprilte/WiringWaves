using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>部品図・手配一覧の 1 行。</summary>
    public class PartsLine
    {
        public string Key { get; set; }
        public CatalogItem Part { get; set; }
        public int RequiredQty { get; set; }
        public List<string> UsedAt { get; } = new List<string>();

        /// <summary>手配情報。未入力なら初期値の仮レコード（図面へは未登録）。</summary>
        public ProcurementRecord Record { get; set; }

        public string UsedAtText { get { return string.Join(", ", UsedAt); } }

        /// <summary>手配状況の判定。</summary>
        public List<Issue> Evaluate(DateTime today)
        {
            var result = new List<Issue>();
            var r = Record;
            if (RequiredQty == 0)
            {
                result.Add(new Issue(IssueLevel.Warning, "図面に無い手配品"));
                return result;
            }
            switch (r.Status)
            {
                case ProcurementStatus.Stock:
                    return result;
                case ProcurementStatus.Received:
                    if (r.ReceivedQty < RequiredQty)
                        result.Add(new Issue(IssueLevel.Error, "入荷数不足 " + (RequiredQty - r.ReceivedQty)));
                    return result;
                case ProcurementStatus.NotOrdered:
                case ProcurementStatus.Quoting:
                    result.Add(new Issue(IssueLevel.Warning, EnumText.Of(r.Status)));
                    return result;
            }
            if (r.OrderedQty < RequiredQty)
                result.Add(new Issue(IssueLevel.Error, "手配数不足 " + (RequiredQty - r.OrderedQty)));
            if (r.DueDate == null)
                result.Add(new Issue(IssueLevel.Warning, "納期未入力"));
            else if (r.DueDate.Value.Date < today.Date)
                result.Add(new Issue(IssueLevel.Error, "納期超過 " + (today.Date - r.DueDate.Value.Date).Days + "日"));
            else if (r.DueDate.Value.Date <= today.Date.AddDays(PartsList.DueSoonDays))
                result.Add(new Issue(IssueLevel.Warning, "納期まで " + (r.DueDate.Value.Date - today.Date).Days + "日"));
            return result;
        }
    }

    /// <summary>図面から部品を集計し、手配情報と突き合わせる。</summary>
    public static class PartsList
    {
        /// <summary>納期間近とみなす残日数（暦日）。</summary>
        public const int DueSoonDays = 7;

        /// <summary>同一部品の判定キー。メーカー + 型式、ケーブルは長さも含む。</summary>
        public static string KeyOf(CatalogItem item)
        {
            var identity = string.IsNullOrWhiteSpace(item.Model)
                ? "#" + Normalize(item.Name) + "|" + item.EndsSummary
                : Normalize(item.Model);
            var length = item.LengthM.ToString("0.###", CultureInfo.InvariantCulture);
            return Normalize(item.Maker) + "|" + identity + "|" + length;
        }

        public static List<PartsLine> Build(Project project)
        {
            var lines = new Dictionary<string, PartsLine>();
            foreach (var device in project.Devices) Add(lines, device.Spec, device.Tag);
            foreach (var connection in project.Connections)
                foreach (var relay in connection.Relays) Add(lines, relay.Spec, connection.WireNo);

            foreach (var record in project.Procurements)
            {
                PartsLine line;
                if (lines.TryGetValue(record.Key, out line)) line.Record = record;
                else if (record.Part != null && (0 < record.OrderedQty || 0 < record.ReceivedQty))
                    lines[record.Key] = new PartsLine { Key = record.Key, Part = record.Part, Record = record };
            }
            foreach (var line in lines.Values.Where(l => l.Record == null))
                line.Record = new ProcurementRecord { Key = line.Key };

            return lines.Values
                .OrderBy(l => (int)l.Part.Category)
                .ThenBy(l => l.Part.Maker, StringComparer.Ordinal)
                .ThenBy(l => l.Part.Model, StringComparer.Ordinal)
                .ThenBy(l => l.Part.LengthM)
                .ToList();
        }

        /// <summary>編集対象の手配レコードを取得する。無ければ図面へ登録する。</summary>
        public static ProcurementRecord Ensure(Project project, PartsLine line)
        {
            var record = project.Procurements.FirstOrDefault(r => r.Key == line.Key);
            if (record == null)
            {
                record = new ProcurementRecord { Key = line.Key };
                project.Procurements.Add(record);
            }
            record.Part = line.Part.Clone();
            line.Record = record;
            return record;
        }

        /// <summary>状態を変更し、未入力の数量・手配日だけを補完する。納期は推定しない。</summary>
        public static void ApplyStatus(ProcurementRecord record, ProcurementStatus status, int requiredQty, DateTime today)
        {
            record.Status = status;
            if (status == ProcurementStatus.Ordered || status == ProcurementStatus.PartiallyReceived ||
                status == ProcurementStatus.Received)
            {
                if (record.OrderedQty <= 0) record.OrderedQty = requiredQty;
                if (record.OrderDate == null && status == ProcurementStatus.Ordered) record.OrderDate = today.Date;
            }
            if (status == ProcurementStatus.Received && record.ReceivedQty < record.OrderedQty)
                record.ReceivedQty = record.OrderedQty;
        }

        public static string ToCsv(IEnumerable<PartsLine> lines, DateTime today)
        {
            var rows = new List<string[]>
            {
                new[]
                {
                    "区分", "メーカー", "型式", "品名", "端末形状", "長さ[m]", "必要数", "使用箇所", "状態", "手配数", "入荷数",
                    "手配日", "納期", "標準LT[日]", "手配先", "注文番号", "判定", "備考"
                }
            };
            foreach (var l in lines)
            {
                var r = l.Record;
                rows.Add(new[]
                {
                    EnumText.Of(l.Part.Category), l.Part.Maker, l.Part.Model, l.Part.Name, l.Part.EndsSummary,
                    0 < l.Part.LengthM ? l.Part.LengthM.ToString("0.###", CultureInfo.InvariantCulture) : "",
                    l.RequiredQty.ToString(), l.UsedAtText, EnumText.Of(r.Status), r.OrderedQty.ToString(),
                    r.ReceivedQty.ToString(), DateText.Format(r.OrderDate), DateText.Format(r.DueDate),
                    0 < l.Part.LeadTimeDays ? l.Part.LeadTimeDays.ToString() : "", r.Supplier, r.OrderNo,
                    JudgementText(l, today), r.Note
                });
            }
            return Csv.Build(rows);
        }

        public static string JudgementText(PartsLine line, DateTime today)
        {
            var issues = line.Evaluate(today);
            return issues.Count == 0 ? "OK" : string.Join(" / ", issues.Select(i => i.Text));
        }

        private static void Add(Dictionary<string, PartsLine> lines, CatalogItem part, string usedAt)
        {
            if (!part.IncludeInParts) return;
            var key = KeyOf(part);
            PartsLine line;
            if (!lines.TryGetValue(key, out line))
            {
                line = new PartsLine { Key = key, Part = part };
                lines[key] = line;
            }
            line.RequiredQty++;
            if (!line.UsedAt.Contains(usedAt)) line.UsedAt.Add(usedAt);
        }

        private static string Normalize(string text)
        {
            return (text ?? "").Trim().ToUpperInvariant();
        }
    }

    /// <summary>配線一覧。</summary>
    public static class WiringList
    {
        public static readonly string[] Headers =
        {
            "線番", "接続元", "接続元 接続口", "接続元 端末", "中継", "接続先", "接続先 接続口", "接続先 端末", "判定", "内容", "備考"
        };

        public static string[] Row(Project project, Connection c)
        {
            var from = project.FindDevice(c.FromDevice);
            var to = project.FindDevice(c.ToDevice);
            var fromPort = from == null ? null : from.FindPort(c.FromPort);
            var toPort = to == null ? null : to.FindPort(c.ToPort);
            var issues = ConnectionChecker.Check(project, c);
            return new[]
            {
                c.WireNo,
                from == null ? "" : from.Tag, fromPort == null ? "" : fromPort.Name, fromPort == null ? "" : fromPort.End.Summary,
                string.Join(" → ", c.Relays.Select(r => (r.Spec.Title + " " + r.Spec.LengthText).Trim())),
                to == null ? "" : to.Tag, toPort == null ? "" : toPort.Name, toPort == null ? "" : toPort.End.Summary,
                EnumText.Of(ConnectionChecker.Worst(issues)), string.Join(" / ", issues.Select(i => i.Text)), c.Note
            };
        }

        public static string ToCsv(Project project)
        {
            var rows = new List<string[]> { Headers };
            rows.AddRange(project.Connections.Select(c => Row(project, c)));
            return Csv.Build(rows);
        }
    }

    public static class Csv
    {
        public static string Build(IEnumerable<string[]> rows)
        {
            return string.Concat(rows.Select(r => string.Join(",", r.Select(Escape)) + "\r\n"));
        }

        private static string Escape(string value)
        {
            var text = value ?? "";
            // 表計算ソフトで数式として実行されないようにする。
            if (0 < text.Length && 0 <= "=+@\t".IndexOf(text[0])) text = "'" + text;
            return text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }

    public static class DateText
    {
        private static readonly string[] Formats = { "yyyy/M/d", "yyyy-M-d", "yyyyMMdd", "yy/M/d" };

        public static string Format(DateTime? date)
        {
            return date == null ? "" : date.Value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        }

        /// <summary>空文字は null として成功。M/d は fallbackYear を補う。</summary>
        public static bool TryParse(string text, int fallbackYear, out DateTime? date)
        {
            date = null;
            var s = (text ?? "").Trim();
            if (s == "") return true;
            DateTime parsed;
            if (!DateTime.TryParseExact(s, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed) &&
                !DateTime.TryParseExact(fallbackYear + "/" + s, "yyyy/M/d", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                return false;
            date = parsed;
            return true;
        }
    }
}
