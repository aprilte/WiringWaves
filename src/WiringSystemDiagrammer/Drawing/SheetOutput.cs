using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Drawing
{
    /// <summary>系統図・部品図の PNG 出力と印刷。</summary>
    internal static class SheetOutput
    {
        private const int MaxPixels = 12000;

        public static void SaveDiagramPng(Project project, ConnectorImageStore images, DiagramViewMode mode, bool showProcurement, string path)
        {
            var content = RectangleF.Inflate(DiagramGeometry.For(mode).ContentBounds(project), 30, 30);
            var scale = Math.Min(2f, MaxPixels / Math.Max(content.Width, content.Height));
            using (var bitmap = new Bitmap((int)Math.Ceiling(content.Width * scale), (int)Math.Ceiling(content.Height * scale)))
            using (var g = Graphics.FromImage(bitmap))
            using (var renderer = new DiagramRenderer(images) { Mode = mode, ShowProcurement = showProcurement })
            {
                g.Clear(Color.White);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(-content.X, -content.Y);
                renderer.Draw(g, project);
                bitmap.Save(path, ImageFormat.Png);
            }
        }

        public static void SavePartsPng(Project project, IList<PartsLine> lines, string path)
        {
            using (var sheet = new PartsSheet())
            {
                var height = PartsSheet.HeaderHeight + lines.Count * PartsSheet.RowHeight + 40;
                var scale = Math.Min(2f, MaxPixels / Math.Max(PartsSheet.Width + 40, height));
                using (var bitmap = new Bitmap((int)((PartsSheet.Width + 40) * scale), (int)(height * scale)))
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.ScaleTransform(scale, scale);
                    g.TranslateTransform(20, 20);
                    sheet.Draw(g, project, lines, 0, float.MaxValue, DateTime.Today);
                    bitmap.Save(path, ImageFormat.Png);
                }
            }
        }

        public static void PreviewDiagram(IWin32Window owner, Project project, ConnectorImageStore images,
            DiagramViewMode mode, bool showProcurement)
        {
            Preview(owner, project, (g, area, page) =>
            {
                const float footer = 24;
                var content = RectangleF.Inflate(DiagramGeometry.For(mode).ContentBounds(project), 10, 10);
                var scale = Math.Min(area.Width / content.Width, (area.Height - footer) / content.Height);
                var state = g.Save();
                g.TranslateTransform(area.X, area.Y);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(-content.X, -content.Y);
                using (var renderer = new DiagramRenderer(images) { Mode = mode, ShowProcurement = showProcurement }) renderer.Draw(g, project);
                g.Restore(state);
                g.DrawRectangle(Pens.Black, area.X, area.Y, area.Width, area.Height);
                g.DrawString(PartsSheet.TitleLine(project), Ui.Font, Brushes.Black, area.X + 6, area.Bottom - footer + 4);
                return false;
            });
        }

        public static void PreviewParts(IWin32Window owner, Project project, IList<PartsLine> lines)
        {
            var next = 0;
            Preview(owner, project, (g, area, page) =>
            {
                if (page == 0) next = 0;
                var scale = area.Width / PartsSheet.Width;
                var state = g.Save();
                g.TranslateTransform(area.X, area.Y);
                g.ScaleTransform(scale, scale);
                using (var sheet = new PartsSheet())
                    next = sheet.Draw(g, project, lines, next, area.Height / scale, DateTime.Today);
                g.Restore(state);
                return next < lines.Count;
            });
        }

        private static void Preview(IWin32Window owner, Project project, Func<Graphics, RectangleF, int, bool> drawPage)
        {
            var page = 0;
            using (var document = new PrintDocument { DocumentName = project.Title == "" ? Ui.AppName : project.Title })
            using (var dialog = new PrintPreviewDialog { Document = document, Width = 1100, Height = 800, UseAntiAlias = true })
            {
                document.DefaultPageSettings.Landscape = true;
                document.DefaultPageSettings.Margins = new Margins(40, 40, 40, 40);
                document.OriginAtMargins = false;
                document.BeginPrint += (s, e) => page = 0;
                document.PrintPage += (s, e) =>
                {
                    e.HasMorePages = drawPage(e.Graphics, e.MarginBounds, page);
                    page++;
                };
                dialog.ShowDialog(owner);
            }
        }
    }

    /// <summary>部品図（形状図付きの部品表）。</summary>
    internal class PartsSheet : IDisposable
    {
        public const float RowHeight = 40;
        public const float HeaderHeight = 56;
        private static readonly string[] Headers =
            { "No", "形状", "区分 / メーカー", "型式 / 品名", "端末", "数量", "使用箇所", "状態", "手配/入荷", "納期", "判定" };
        private static readonly float[] Widths = { 34, 84, 120, 230, 190, 44, 180, 70, 70, 80, 138 };
        public static readonly float Width = Widths.Sum();

        private readonly Font _font = new Font(Ui.FontName, 11, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _bold = new Font(Ui.FontName, 14, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly StringFormat _format = new StringFormat
        {
            LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter
        };

        public static string TitleLine(Project project)
        {
            return string.Join("    ", new[]
            {
                project.Title, project.DrawingNo == "" ? "" : "図番 " + project.DrawingNo,
                project.Author == "" ? "" : "作成 " + project.Author, "出力 " + DateTime.Today.ToString("yyyy/MM/dd")
            }.Where(t => t != ""));
        }

        /// <summary>height に収まる行まで描き、次に描く行番号を返す。</summary>
        public int Draw(Graphics g, Project project, IList<PartsLine> lines, int start, float height, DateTime today)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawString("部品図    " + TitleLine(project), _bold, Brushes.Black, 0, 4);
            Row(g, 30, 26, Headers, Brushes.Gainsboro);
            var y = HeaderHeight;
            var i = start;
            // 用紙が極端に小さくても最低 1 行は進め、無限に改ページしないようにする。
            while (i < lines.Count && (y + RowHeight <= height || i == start))
            {
                var l = lines[i];
                Row(g, y, RowHeight, new[]
                {
                    (i + 1).ToString(), "", EnumText.Of(l.Part.Category) + "\n" + l.Part.Maker,
                    l.Part.Model + "\n" + (l.Part.Name + " " + l.Part.LengthText).Trim(), l.Part.EndsSummary,
                    l.RequiredQty.ToString(), l.UsedAtText, EnumText.Of(l.Record.Status),
                    l.Record.OrderedQty + " / " + l.Record.ReceivedQty, DateText.Format(l.Record.DueDate),
                    PartsList.JudgementText(l, today)
                }, null);
                DrawShape(g, l.Part, new RectangleF(Widths[0] + 3, y + 4, Widths[1] - 6, RowHeight - 8));
                y += RowHeight;
                i++;
            }
            return i;
        }

        /// <summary>機器略図と端末形状（最大 2 種）を横に並べる。</summary>
        public static void DrawShape(Graphics g, CatalogItem part, RectangleF r)
        {
            var size = Math.Min(r.Height, r.Width / 3);
            var y = r.Y + (r.Height - size) / 2;
            var ends = part.IsRelay
                ? part.Ports.Take(2).Select(p => p.End).ToList()
                : part.Ports.GroupBy(p => p.End.Summary).Take(2).Select(x => x.First().End).ToList();
            var x0 = r.X;
            if (part.IsRelay)
            {
                if (0 < ends.Count) ShapeGlyph.Draw(g, ends[0], RectangleF.Inflate(new RectangleF(x0, y, size, size), -2, -2), -1);
                DeviceSymbol.Draw(g, part.Category, RectangleF.Inflate(new RectangleF(x0 + size, y, size, size), -2, -2));
                if (1 < ends.Count) ShapeGlyph.Draw(g, ends[1], RectangleF.Inflate(new RectangleF(x0 + size * 2, y, size, size), -2, -2), 1);
                return;
            }
            DeviceSymbol.Draw(g, part.Category, RectangleF.Inflate(new RectangleF(x0, y, size, size), -1, -1));
            for (var i = 0; i < ends.Count; i++)
                ShapeGlyph.Draw(g, ends[i], RectangleF.Inflate(new RectangleF(x0 + size * (i + 1), y, size, size), -2, -2), 1);
        }

        private void Row(Graphics g, float y, float height, string[] texts, Brush back)
        {
            var x = 0f;
            for (var i = 0; i < Widths.Length; i++)
            {
                var r = new RectangleF(x, y, Widths[i], height);
                if (back != null) g.FillRectangle(back, r);
                g.DrawRectangle(Pens.Gray, r.X, r.Y, r.Width, r.Height);
                g.DrawString(texts[i], _font, Brushes.Black, RectangleF.Inflate(r, -3, -1), _format);
                x += Widths[i];
            }
        }

        public void Dispose()
        {
            _font.Dispose();
            _bold.Dispose();
            _format.Dispose();
        }
    }
}
