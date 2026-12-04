using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WhaleCompanion
{
    internal static class SpriteDetail
    {
        internal static Bitmap Enlarge(Bitmap source, int scale)
        {
            var result = new Bitmap(source.Width * scale, source.Height * scale, PixelFormat.Format32bppPArgb);
            using (Graphics canvas = Graphics.FromImage(result))
            {
                canvas.CompositingMode = CompositingMode.SourceCopy;
                canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                canvas.DrawImage(source, new Rectangle(Point.Empty, result.Size), 0, 0,
                    source.Width, source.Height, GraphicsUnit.Pixel);
            }
            SharpenPaint(result);
            return result;
        }

        // Recover local contrast in older drawings without outlining the transparent silhouette.
        private static void SharpenPaint(Bitmap result)
        {
            BitmapData bitmap = result.LockBits(new Rectangle(Point.Empty, result.Size),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = bitmap.Stride;
                byte[] raw = new byte[stride * result.Height];
                Marshal.Copy(bitmap.Scan0, raw, 0, raw.Length);
                byte[] output = (byte[])raw.Clone();
                for (int y = 1; y < result.Height - 1; y++)
                {
                    int p = y * stride + 4;
                    for (int x = 1; x < result.Width - 1; x++, p += 4)
                    {
                        int alpha = raw[p + 3];
                        if (alpha < 240 || raw[p - 1] < 240 || raw[p + 7] < 240 ||
                            raw[p - stride + 3] < 240 || raw[p + stride + 3] < 240) continue;
                        for (int channel = p; channel < p + 3; channel++)
                        {
                            int center = raw[channel];
                            int neighbors = raw[channel - 4] + raw[channel + 4] +
                                raw[channel - stride] + raw[channel + stride];
                            int detail = (center * 4 - neighbors) / 3;
                            output[channel] = (byte)Math.Min(alpha,
                                Math.Max(0, center + Math.Min(16, Math.Max(-16, detail))));
                        }
                    }
                }
                Marshal.Copy(output, 0, bitmap.Scan0, output.Length);
            }
            finally { result.UnlockBits(bitmap); }
        }
    }
}
