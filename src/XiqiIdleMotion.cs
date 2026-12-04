using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WhaleCompanion
{
    internal sealed class XiqiIdleMotion
    {
        private const int Phases = 96;
        private Bitmap previousSource, rendered;
        private int previousPhase;

        internal Bitmap Frame(Bitmap source, int elapsed, int period)
        {
            int phase = elapsed * Phases / period;
            if (phase == 0) return source;
            if (source == previousSource && phase == previousPhase) return rendered;

            double angle = phase * (2 * Math.PI / Phases);
            var result = (Bitmap)source.Clone();
            try
            {
                // Each standing outfit shares these anchors. The face, hands and heels stay still.
                int scale = source.Width / WhaleAnimation.LogicalSize.Width;
                Warp(result, scale, new Rectangle(39, 22, 36, 84), false,
                    1.8 * Math.Sin(angle), 0.9 * (1 - Math.Cos(angle)));
                Warp(result, scale, new Rectangle(112, 42, 42, 66), true,
                    1.7 * (1 - Math.Cos(angle)), -4.7 * Math.Sin(angle));
                Clear();
                rendered = result;
                previousSource = source;
                previousPhase = phase;
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        private static double Ease(double value)
        {
            double t = Math.Max(0, Math.Min(1, value));
            return t * t * (3 - 2 * t);
        }

        private static void Warp(Bitmap frame, int scale, Rectangle region, bool tail, double dx, double dy)
        {
            region = new Rectangle(region.X * scale, region.Y * scale, region.Width * scale, region.Height * scale);
            dx *= scale;
            dy *= scale;
            BitmapData data = frame.LockBits(region, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int width = region.Width, height = region.Height;
                int rowBytes = width * 4;
                var original = new byte[rowBytes * height];
                for (int y = 0; y < height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), original, y * rowBytes, rowBytes);

                var output = (byte[])original.Clone();
                for (int y = 1; y < height - 1; y++)
                {
                    double py = (region.Top + y) / (double)scale;
                    double vertical = tail ? Ease((99 - py) / 31.0) :
                        Ease((py - 24) / 28.0) * Ease((103 - py) / 15.0);
                    for (int x = 1; x < width - 1; x++)
                    {
                        double px = (region.Left + x) / (double)scale;
                        double weight = vertical * (tail ? Ease((px - 113) / 26.0) : Ease((74 - px) / 20.0));
                        if (weight == 0) continue;
                        double sx = Math.Max(0, Math.Min(width - 2, x - dx * weight));
                        double sy = Math.Max(0, Math.Min(height - 2, y - dy * weight));
                        int left = (int)sx, top = (int)sy;
                        double fx = sx - left, fy = sy - top;
                        int a = top * rowBytes + left * 4, b = a + rowBytes;
                        int dest = y * rowBytes + x * 4;
                        for (int channel = 0; channel < 4; channel++)
                        {
                            double first = original[a + channel] * (1 - fx) + original[a + 4 + channel] * fx;
                            double second = original[b + channel] * (1 - fx) + original[b + 4 + channel] * fx;
                            output[dest + channel] = (byte)(first * (1 - fy) + second * fy + 0.5);
                        }
                    }
                }
                for (int y = 0; y < height; y++)
                    Marshal.Copy(output, y * rowBytes, IntPtr.Add(data.Scan0, data.Stride * y), rowBytes);
            }
            finally { frame.UnlockBits(data); }
        }

        internal void Clear()
        {
            if (rendered != null) rendered.Dispose();
            rendered = previousSource = null;
        }
    }
}
