using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace WhaleCompanion
{
    // The file contains optical flow in both directions, sampled on a coarse
    // grid. Original drawings stay sharp at the ends of every transition.
    internal sealed class MotionInbetweens : IDisposable
    {
        private const int Width = 192, Height = 208, Phases = 48;
        private const int FrameLimit = 64;
        private const int ByteLimit = 24 * 1024 * 1024;
        internal const int DetailScale = 2;
        private readonly Dictionary<string, int> sheets = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<uint, Pair> pairs = new Dictionary<uint, Pair>();
        private readonly ConditionalWeakTable<Bitmap, Pose> bindings = new ConditionalWeakTable<Bitmap, Pose>();
        private readonly Dictionary<long, LinkedListNode<Rendered>> frames = new Dictionary<long, LinkedListNode<Rendered>>();
        private readonly LinkedList<Rendered> order = new LinkedList<Rendered>();
        private readonly int step, columns, rows;
        private readonly Raster standard = new Raster(1);
        private readonly Raster detailed = new Raster(DetailScale);
        private Pose previousDetailSource, previousDetailTarget;
        private byte[] detailSourcePixels, detailTargetPixels;
        private int cachedBytes;

        private sealed class Pose
        {
            internal int Id;
            internal byte[] Pixels;
            internal Bitmap Detail;
            internal Func<Bitmap> LoadDetail;

            internal Bitmap GetDetail(Bitmap original)
            {
                if (Detail == null)
                {
                    Detail = LoadDetail == null ? SpriteDetail.Enlarge(original, DetailScale) : LoadDetail();
                    LoadDetail = null;
                }
                return Detail;
            }
        }

        private sealed class Pair
        {
            internal Rectangle Bounds;
            internal byte[] Compressed;
            internal byte[][] Illustrated;
        }

        private sealed class Rendered
        {
            internal long Key;
            internal Bitmap Image;
        }

        internal MotionInbetweens()
        {
            Stream resource = typeof(MotionInbetweens).Assembly.GetManifestResourceStream("WhaleCompanion.MotionFields.bin");
            if (resource == null) throw new InvalidDataException("缺少桌宠动作过渡资源");
            using (var input = new BinaryReader(resource))
            {
                if (Encoding.ASCII.GetString(input.ReadBytes(4)) != "MF03") throw new InvalidDataException("动作过渡格式不匹配");
                step = input.ReadByte(); columns = input.ReadByte(); rows = input.ReadByte();
                int sheetsCount = input.ReadByte(), pairCount = input.ReadInt32();
                if (step != 5 || columns != 40 || rows != 43 || pairCount < 1 || pairCount > 10000)
                    throw new InvalidDataException("动作过渡目录错误");
                for (int i = 1; i <= sheetsCount; i++)
                    sheets.Add(Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte())), i);
                for (int i = 0; i < pairCount; i++)
                {
                    uint key = ((uint)input.ReadUInt16() << 16) | input.ReadUInt16();
                    var bounds = Rectangle.FromLTRB(input.ReadByte(), input.ReadByte(), input.ReadByte(), input.ReadByte());
                    int length = input.ReadInt32();
                    if (length < 1 || length > columns * rows * 4 + 32 ||
                        bounds.IsEmpty || bounds.Right > Width || bounds.Bottom > Height) throw new InvalidDataException();
                    var bytes = input.ReadBytes(length);
                    if (bytes.Length != length) throw new EndOfStreamException();
                    pairs.Add(key, new Pair { Bounds = bounds, Compressed = bytes });
                }
                int illustratedCount = input.ReadByte();
                for (int i = 0; i < illustratedCount; i++)
                {
                    uint key = ((uint)input.ReadUInt16() << 16) | input.ReadUInt16();
                    Pair pair;
                    if (!pairs.TryGetValue(key, out pair)) pairs.Add(key, pair = new Pair());
                    pair.Illustrated = new byte[15][];
                    for (int j = 0; j < pair.Illustrated.Length; j++)
                    {
                        int length = input.ReadInt32();
                        if (length < 1 || length > Width * Height * 5) throw new InvalidDataException();
                        var bytes = input.ReadBytes(length);
                        if (bytes.Length != length) throw new EndOfStreamException();
                        pair.Illustrated[j] = bytes;
                    }
                }
            }
        }

        internal void Bind(Bitmap image, string sheetName, int row, int column)
        {
            const string prefix = "WhaleCompanion.";
            if (sheetName.StartsWith(prefix, StringComparison.Ordinal)) sheetName = sheetName.Substring(prefix.Length);
            int sheet;
            if (!sheets.TryGetValue(sheetName, out sheet)) return;
            bindings.Add(image, new Pose { Id = (sheet << 10) | (row << 4) | column });
        }

        internal void AttachDetail(Bitmap original, Bitmap detail)
        {
            Pose binding;
            if (!bindings.TryGetValue(original, out binding)) throw new InvalidDataException("没有对应的桌宠动作帧");
            binding.Detail = detail;
            binding.LoadDetail = null;
        }

        internal void AttachDetail(Bitmap original, Func<Bitmap> load)
        {
            Pose binding;
            if (!bindings.TryGetValue(original, out binding)) throw new InvalidDataException("没有对应的桌宠动作帧");
            binding.LoadDetail = load;
        }

        internal void Forget(Bitmap image)
        {
            Pose pose;
            if (bindings.TryGetValue(image, out pose))
            {
                if (pose.Detail != null) pose.Detail.Dispose();
                pose.Detail = null;
                pose.LoadDetail = null;
            }
            bindings.Remove(image);
        }

        internal Bitmap Between(Bitmap from, Bitmap to, double t, bool highDefinition = false)
        {
            if (from == to || t <= 0) return DetailIfBound(from, highDefinition);
            if (t >= 1) return DetailIfBound(to, highDefinition);
            Pose first, second;
            if (!bindings.TryGetValue(from, out first) || !bindings.TryGetValue(to, out second))
                return DetailIfBound(t < 0.5 ? from : to, highDefinition);
            if (first.Id > second.Id)
            {
                Pose tmp = first; first = second; second = tmp;
                Bitmap image = from; from = to; to = image;
                t = 1 - t;
            }
            int phase = (int)(t * Phases + 0.5);
            if (phase <= 0) return DetailIfBound(from, highDefinition);
            if (phase >= Phases) return DetailIfBound(to, highDefinition);
            uint key = ((uint)first.Id << 16) | (uint)second.Id;
            Pair pair;
            if (!pairs.TryGetValue(key, out pair)) return DetailIfBound(t < 0.5 ? from : to, highDefinition);
            if (pair.Illustrated != null)
            {
                phase = ((phase + 1) / 3) * 3;
                if (phase == 0) return DetailIfBound(from, highDefinition);
                if (phase == Phases) return DetailIfBound(to, highDefinition);
            }
            long frameKey = ((long)key << 7) | (uint)(phase | (highDefinition ? 64 : 0));
            LinkedListNode<Rendered> hit;
            if (frames.TryGetValue(frameKey, out hit))
            {
                order.Remove(hit); order.AddFirst(hit);
                return hit.Value.Image;
            }
            Bitmap result;
            if (pair.Illustrated != null)
            {
                using (var stream = new MemoryStream(pair.Illustrated[phase / 3 - 1], false))
                using (var image = new Bitmap(stream)) result = new Bitmap(image);
            }
            else
            {
                Raster raster = highDefinition ? detailed : standard;
                if (raster.CurrentPair != pair)
                {
                    raster.Expand(pair, step, columns, rows);
                }
                if (highDefinition)
                {
                    if (previousDetailSource != first) detailSourcePixels = ReadPixels(first.GetDetail(from));
                    if (previousDetailTarget != second) detailTargetPixels = ReadPixels(second.GetDetail(to));
                    previousDetailSource = first;
                    previousDetailTarget = second;
                    result = raster.Draw(pair.Bounds, detailSourcePixels, detailTargetPixels, phase);
                }
                else
                {
                    if (first.Pixels == null) first.Pixels = ReadPixels(from);
                    if (second.Pixels == null) second.Pixels = ReadPixels(to);
                    result = raster.Draw(pair.Bounds, first.Pixels, second.Pixels, phase);
                }
            }
            frames.Add(frameKey, order.AddFirst(new Rendered { Key = frameKey, Image = result }));
            cachedBytes += result.Width * result.Height * 4;
            while (frames.Count > FrameLimit || cachedBytes > ByteLimit)
            {
                var last = order.Last.Value;
                order.RemoveLast(); frames.Remove(last.Key);
                cachedBytes -= last.Image.Width * last.Image.Height * 4;
                last.Image.Dispose();
            }
            return result;
        }

        private Bitmap DetailIfBound(Bitmap image, bool highDefinition)
        {
            Pose pose;
            return highDefinition && bindings.TryGetValue(image, out pose) ? pose.GetDetail(image) : image;
        }

        private sealed class Raster
        {
            private static readonly ParallelOptions Workers = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 4)
            };
            private readonly int scale, width, height;
            private readonly short[] currentFlow;
            private readonly byte[] output;
            internal Pair CurrentPair { get; private set; }

            internal Raster(int scale)
            {
                this.scale = scale;
                width = Width * scale;
                height = Height * scale;
                currentFlow = new short[width * height * 4];
                output = new byte[currentFlow.Length];
            }

            internal void Expand(Pair pair, int step, int columns, int rows)
            {
                step *= scale;
                byte[] grid = new byte[columns * rows * 4];
                using (var compressed = new MemoryStream(pair.Compressed, false))
                using (var input = new DeflateStream(compressed, CompressionMode.Decompress))
                {
                    int read = 0;
                    while (read < grid.Length)
                    {
                        int n = input.Read(grid, read, grid.Length - read);
                        if (n == 0) throw new EndOfStreamException();
                        read += n;
                    }
                }
                // Full-resolution vectors are signed 1/64 pixel displacements.
                Array.Clear(currentFlow, 0, currentFlow.Length);
                Rectangle area = Scale(pair.Bounds);
                EachBand(area, (start, end) =>
                {
                    for (int y = start; y < end; y++)
                    {
                        int cy = y / step, fy = y % step;
                        for (int x = area.Left; x < area.Right; x++)
                        {
                            int index = (cy * columns + x / step) * 4;
                            int fx = x % step;
                            for (int c = 0; c < 4; c++)
                            {
                                int a = (sbyte)grid[index + c], b = (sbyte)grid[index + 4 + c];
                                int j = index + columns * 4;
                                int d = (sbyte)grid[j + c], e = (sbyte)grid[j + 4 + c];
                                int top = a * (step - fx) + b * fx, bottom = d * (step - fx) + e * fx;
                                currentFlow[(y * width + x) * 4 + c] = (short)((top * (step - fy) + bottom * fy) * 32 * scale / (step * step));
                            }
                        }
                    }
                });
                CurrentPair = pair;
            }

            private static int Limit(int a, int max) { return a < 0 ? 0 : a > max ? max : a; }

            private void Sample(byte[] source, int x, int y, int channel, int phase, byte[] color)
            {
                int vec = (y * width + x) * 4 + channel;
                int dx = currentFlow[vec], dy = currentFlow[vec + 1];
                if (dx == 0 && dy == 0)
                {
                    int position = vec - channel;
                    for (int c = 0; c < 4; c++) color[c] = source[position + c];
                    return;
                }
                // One inverse-map refinement follows a moving silhouette through the
                // halfway position instead of reading an unsupported background vector.
                int nx = Limit(x - dx * phase / (64 * Phases), width - 1);
                int ny = Limit(y - dy * phase / (64 * Phases), height - 1);
                int update = (ny * width + nx) * 4 + channel;
                int sx = Limit(x * 64 - (dx + currentFlow[update]) * phase / (2 * Phases), (width - 1) * 64 - 1);
                int sy = Limit(y * 64 - (dy + currentFlow[update + 1]) * phase / (2 * Phases), (height - 1) * 64 - 1);
                int offset = ((sy >> 6) * width + (sx >> 6)) * 4;
                int fx = sx & 63, fy = sy & 63;
                int nextRow = offset + width * 4;
                color[3] = Bilinear(source, offset + 3, nextRow + 3, fx, fy);
                if (color[3] == 0)
                {
                    color[0] = color[1] = color[2] = 0;
                    return;
                }
                for (int c = 0; c < 3; c++)
                    color[c] = Bilinear(source, offset + c, nextRow + c, fx, fy);
            }

            private static byte Bilinear(byte[] values, int a, int b, int x, int y)
            {
                int leftTop = values[a], leftBottom = values[b];
                int top = (leftTop << 6) + (values[a + 4] - leftTop) * x;
                int bottom = (leftBottom << 6) + (values[b + 4] - leftBottom) * x;
                return (byte)(((top << 6) + (bottom - top) * y + 2048) >> 12);
            }

            internal Bitmap Draw(Rectangle bounds, byte[] first, byte[] second, int phase)
            {
                Rectangle region = Scale(bounds);
                int normal = phase * 256 / Phases;
                Array.Clear(output, 0, output.Length);
                EachBand(region, (start, end) =>
                {
                    var a = new byte[4]; var b = new byte[4];
                    for (int y = start; y < end; y++)
                    {
                        for (int x = region.Left; x < region.Right; x++)
                        {
                            Sample(first, x, y, 0, phase, a);
                            Sample(second, x, y, 2, Phases - phase, b);
                            if (a[3] == 0 && b[3] == 0) continue;
                            // If a hand uncovers the face or a prop is introduced, switch
                            // the occlusion at mid-motion instead of creating a second hand.
                            int weight = normal;
                            if (Math.Abs(a[3] - b[3]) > 72 ||
                                Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) + Math.Abs(a[2] - b[2]) > 100)
                                weight = phase < Phases / 2 ? 0 : 256;
                            int pos = (y * width + x) * 4;
                            for (int c = 0; c < 4; c++)
                                output[pos + c] = (byte)((a[c] * (256 - weight) + b[c] * weight + 128) >> 8);
                        }
                    }
                });
                var image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { Marshal.Copy(output, 0, bits.Scan0, output.Length); }
                finally { image.UnlockBits(bits); }
                return image;
            }

            private void EachBand(Rectangle bounds, Action<int, int> render)
            {
                if (scale == 1 || Workers.MaxDegreeOfParallelism == 1)
                {
                    render(bounds.Top, bounds.Bottom);
                    return;
                }
                const int BandHeight = 24;
                int bands = (bounds.Height + BandHeight - 1) / BandHeight;
                Parallel.For(0, bands, Workers, band =>
                {
                    int start = bounds.Top + band * BandHeight;
                    render(start, Math.Min(start + BandHeight, bounds.Bottom));
                });
            }

            private Rectangle Scale(Rectangle bounds)
            {
                return new Rectangle(bounds.X * scale, bounds.Y * scale, bounds.Width * scale, bounds.Height * scale);
            }
        }

        private static byte[] ReadPixels(Bitmap image)
        {
            var pixels = new byte[image.Width * image.Height * 4];
            var bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = image.Width * 4;
                for (int y = 0; y < image.Height; y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * stride, stride);
            }
            finally { image.UnlockBits(bits); }
            return pixels;
        }

        public void Dispose()
        {
            foreach (var entry in order) entry.Image.Dispose();
            order.Clear(); frames.Clear();
            cachedBytes = 0;
            previousDetailSource = previousDetailTarget = null;
            detailSourcePixels = detailTargetPixels = null;
        }
    }
}
