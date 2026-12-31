using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Build-time only. Terminal prompt and connected nodes use the 50-unit UI mark.
internal static class IconBuilder
{
    private static byte[] Frame(int size)
    {
        float scale = size / 50f;
        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        using (var prompt = new Pen(Color.White, Math.Max(1.4f, 3.25f * scale)))
        using (var green = new SolidBrush(Color.FromArgb(104, 207, 83)))
        using (var link = new Pen(green, Math.Max(1f, 2.2f * scale)))
        using (var data = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.FillEllipse(Brushes.Black, 0, 0, size, size);

            prompt.StartCap = prompt.EndCap = LineCap.Round;
            prompt.LineJoin = LineJoin.Round;
            g.DrawLines(prompt, new[] {
                new PointF(14.5f * scale, 15.5f * scale),
                new PointF(23.25f * scale, 24.25f * scale),
                new PointF(14.5f * scale, 33f * scale)
            });

            // At 16 and 20 px align the one-pixel link with a row of pixel centers.
            float y = 32.25f * scale;
            if (size <= 20) y = (float)Math.Floor(y) + 0.5f;
            float left = 27f * scale, right = 36.5f * scale;
            float radius = Math.Max(1.1f, 2.75f * scale);
            g.DrawLine(link, left, y, right, y);
            g.FillEllipse(green, left - radius, y - radius, radius * 2, radius * 2);
            g.FillEllipse(green, right - radius, y - radius, radius * 2, radius * 2);
            bmp.Save(data, ImageFormat.Png);
            return data.ToArray();
        }
    }

    public static void Main(string[] args)
    {
        int[] sizes = {16, 20, 24, 32, 40, 48, 64, 96, 128, 256};
        byte[][] pages = Array.ConvertAll(sizes, Frame);
        using (var writer = new BinaryWriter(File.Create(args[0])))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; ++i)
            {
                writer.Write((byte)(sizes[i] % 256));
                writer.Write((byte)(sizes[i] % 256));
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(pages[i].Length);
                writer.Write(offset);
                offset += pages[i].Length;
            }
            foreach (byte[] page in pages) writer.Write(page);
        }
    }
}
