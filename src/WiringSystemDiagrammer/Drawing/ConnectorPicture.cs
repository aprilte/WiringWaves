using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using WiringSystemDiagrammer.Core;

namespace WiringSystemDiagrammer.Drawing
{
    /// <summary>コネクタ外観モードの端末表示。登録画像が無ければ仮アイコンを描く。</summary>
    internal static class ConnectorPicture
    {
        /// <summary>登録時の最大辺。図面ファイルと描画負荷を抑えるため、これより大きい画像は縮小する。</summary>
        private const int MaxSize = 480;
        private const int OrientationTag = 0x0112;

        /// <param name="direction">嵌合側を向ける方向。左 -1、右 +1。</param>
        public static void Draw(Graphics g, ConnectorImageStore images, Termination end, RectangleF bounds, int direction)
        {
            if (end.Kind != TerminationKind.Connector)
            {
                ShapeGlyph.Draw(g, end, bounds, direction);
                DrawLead(g, bounds, Centered(bounds, Math.Min(bounds.Width, bounds.Height), Math.Min(bounds.Width, bounds.Height)));
                return;
            }
            ImageFacing facing;
            var image = images.Find(end, out facing);
            if (image == null) DrawPlaceholder(g, end, bounds, direction);
            else DrawImage(g, image, facing, bounds, direction);
        }

        private static void DrawImage(Graphics g, Image image, ImageFacing facing, RectangleF bounds, int direction)
        {
            // 画像の余白が機器の枠線を消さないよう、左右を少し空ける。
            const float margin = 2;
            var scale = Math.Min((bounds.Width - 2 * margin) / image.Width, bounds.Height / image.Height);
            var r = Centered(bounds, image.Width * scale, image.Height * scale);
            DrawLead(g, bounds, r);
            var flip = facing == ImageFacing.Right && direction < 0 || facing == ImageFacing.Left && 0 < direction;
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TranslateTransform(r.X + r.Width / 2, r.Y + r.Height / 2);
            if (flip) g.ScaleTransform(-1, 1);
            g.DrawImage(image, new RectangleF(-r.Width / 2, -r.Height / 2, r.Width, r.Height));
            g.Restore(state);
        }

        /// <summary>仮アイコン。登録画像と見分けられるよう、破線枠と「仮」を付けた略図にする。</summary>
        private static void DrawPlaceholder(Graphics g, Termination end, RectangleF bounds, int direction)
        {
            var r = RectangleF.Inflate(bounds, -bounds.Width * 0.04f, -bounds.Height * 0.04f);
            DrawLead(g, bounds, r);
            using (var back = new SolidBrush(Color.FromArgb(246, 247, 249))) g.FillRectangle(back, r);
            using (var pen = new Pen(Color.FromArgb(150, 158, 168), 1f) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            var size = Math.Min(r.Width * 0.68f, r.Height * 0.9f);
            // 略図は嵌合側へ寄せ、反対側に「仮」を置く。
            var x = 0 < direction ? r.Right - size - r.Width * 0.03f : r.Left + r.Width * 0.03f;
            ShapeGlyph.Draw(g, end, new RectangleF(x, r.Y + (r.Height - size) / 2, size, size), direction);
            var textWidth = r.Width - size;
            using (var font = new Font(Ui.FontName, Math.Max(4f, r.Height * 0.24f), GraphicsUnit.Pixel))
            using (var format = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip)
                { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("仮", font, Brushes.Gray,
                    new PointF(0 < direction ? r.Left + textWidth / 2 : r.Right - textWidth / 2, r.Top + r.Height / 2), format);
        }

        /// <summary>絵が枠より細いとき、配線との隙間を線でつなぐ。</summary>
        private static void DrawLead(Graphics g, RectangleF bounds, RectangleF picture)
        {
            var y = bounds.Y + bounds.Height / 2;
            using (var pen = new Pen(Color.FromArgb(60, 80, 105), 1.8f))
            {
                if (bounds.Left < picture.Left) g.DrawLine(pen, bounds.Left, y, picture.Left, y);
                if (picture.Right < bounds.Right) g.DrawLine(pen, picture.Right, y, bounds.Right, y);
            }
        }

        private static RectangleF Centered(RectangleF b, float width, float height)
        {
            return new RectangleF(b.X + (b.Width - width) / 2, b.Y + (b.Height - height) / 2, width, height);
        }

        /// <summary>撮影時の向き情報を反映し、縮小して PNG に変換する。</summary>
        public static byte[] Normalize(Image source)
        {
            using (var upright = new Bitmap(source))
            {
                if (source.PropertyIdList.Contains(OrientationTag))
                {
                    var orientation = source.GetPropertyItem(OrientationTag).Value[0];
                    if (orientation == 3) upright.RotateFlip(RotateFlipType.Rotate180FlipNone);
                    else if (orientation == 6) upright.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    else if (orientation == 8) upright.RotateFlip(RotateFlipType.Rotate270FlipNone);
                }
                var scale = Math.Min(1f, (float)MaxSize / Math.Max(upright.Width, upright.Height));
                var width = Math.Max(1, (int)Math.Round(upright.Width * scale));
                var height = Math.Max(1, (int)Math.Round(upright.Height * scale));
                using (var result = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                using (var stream = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(result))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(upright, new Rectangle(0, 0, width, height));
                    }
                    result.Save(stream, ImageFormat.Png);
                    return stream.ToArray();
                }
            }
        }
    }
}
