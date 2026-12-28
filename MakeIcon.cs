using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

class Asset
{
    static void Main()
    {
        int[] sizes =
        {
            16,
            20,
            24,
            32,
            40,
            48,
            64,
            96,
            128,
            256
        };
        using (BinaryWriter bw = new BinaryWriter(File.Create("NodeLatency.ico")))
        {
            bw.Write((short)0);
            bw.Write((short)1);
            bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            var payload = new MemoryStream();
            foreach (int n in sizes)
            {
                using (Bitmap bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                using (MemoryStream ms = new MemoryStream())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(n / 96f, n / 96f);
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddArc(2, 2, 42, 42, 180, 90);
                        p.AddArc(52, 2, 42, 42, 270, 90);
                        p.AddArc(52, 52, 42, 42, 0, 90);
                        p.AddArc(2, 52, 42, 42, 90, 90);
                        p.CloseFigure();
                        using (var brush = new LinearGradientBrush(new Point(0, 0), new Point(70, 96), Color.FromArgb(37, 65, 88), Color.FromArgb(13, 22, 39)))
                            g.FillPath(brush, p);
                    }

                    using (var pen = new Pen(Color.FromArgb(100, 242, 200), 7.4f))
                    {
                        pen.LineJoin = LineJoin.Round;
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new PointF[] { new PointF(16, 53), new PointF(30, 53), new PointF(40, 28), new PointF(53, 69), new PointF(64, 44), new PointF(78, 44) });
                        g.FillEllipse(Brushes.White, 71, 37, 14, 14);
                    }

                    bmp.Save(ms, ImageFormat.Png);
                    byte[] bytes = ms.ToArray();
                    bw.Write((byte)n);
                    bw.Write((byte)n);
                    bw.Write((short)0);
                    bw.Write((short)1);
                    bw.Write((short)32);
                    bw.Write(bytes.Length);
                    bw.Write(offset);
                    offset += bytes.Length;
                    payload.Write(bytes, 0, bytes.Length);
                }
            }

            bw.Write(payload.ToArray());
            payload.Dispose();
        }
    }
}
