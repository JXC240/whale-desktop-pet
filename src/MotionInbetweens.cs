using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace WhaleCompanion
{
    // The file contains optical flow in both directions, sampled on a coarse
    // grid. Original drawings stay sharp at the ends of every transition.
    internal sealed class MotionInbetweens : IDisposable
    {
        private const int Width = 192, Height = 208, Phases = 48;
        private const int FrameLimit = 64;
        private readonly Dictionary<string, int> sheets = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<uint, Pair> pairs = new Dictionary<uint, Pair>();
        private readonly ConditionalWeakTable<Bitmap, Pose> bindings = new ConditionalWeakTable<Bitmap, Pose>();
        private readonly Dictionary<long, LinkedListNode<Rendered>> frames = new Dictionary<long, LinkedListNode<Rendered>>();
        private readonly LinkedList<Rendered> order = new LinkedList<Rendered>();
        private readonly int step, columns, rows;
        private Pair currentPair;
        private readonly short[] currentFlow = new short[Width * Height * 4];
        private readonly byte[] output = new byte[Width * Height * 4];

        private sealed class Pose
        {
            internal int Id;
            internal byte[] Pixels;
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

        internal void Forget(Bitmap image) { bindings.Remove(image); }

        internal Bitmap Between(Bitmap from, Bitmap to, double t)
        {
            if (from == to || t <= 0) return from;
            if (t >= 1) return to;
            Pose first, second;
            if (!bindings.TryGetValue(from, out first) || !bindings.TryGetValue(to, out second))
                return t < 0.5 ? from : to;
            if (first.Id > second.Id)
            {
                Pose tmp = first; first = second; second = tmp;
                Bitmap image = from; from = to; to = image;
                t = 1 - t;
            }
            int phase = (int)(t * Phases + 0.5);
            if (phase <= 0) return from;
            if (phase >= Phases) return to;
            uint key = ((uint)first.Id << 16) | (uint)second.Id;
            Pair pair;
            if (!pairs.TryGetValue(key, out pair)) return t < 0.5 ? from : to;
            if (pair.Illustrated != null)
            {
                phase = ((phase + 1) / 3) * 3;
                if (phase == 0) return from;
                if (phase == Phases) return to;
            }
            long frameKey = ((long)key << 6) | (uint)phase;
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
                if (currentPair != pair)
                {
                    Expand(pair);
                    currentPair = pair;
                }
                if (first.Pixels == null) first.Pixels = ReadPixels(from);
                if (second.Pixels == null) second.Pixels = ReadPixels(to);
                result = Draw(pair.Bounds, first.Pixels, second.Pixels, phase);
            }
            frames.Add(frameKey, order.AddFirst(new Rendered { Key = frameKey, Image = result }));
            if (frames.Count > FrameLimit)
            {
                var last = order.Last.Value;
                order.RemoveLast(); frames.Remove(last.Key);
                last.Image.Dispose();
            }
            return result;
        }

        private void Expand(Pair pair)
        {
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
            Rectangle area = pair.Bounds;
            for (int y = area.Top; y < area.Bottom; y++)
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
                        currentFlow[(y * Width + x) * 4 + c] = (short)((top * (step - fy) + bottom * fy) * 32 / (step * step));
                    }
                }
            }
        }

        private static byte[] ReadPixels(Bitmap image)
        {
            var pixels = new byte[Width * Height * 4];
            var bits = image.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < Height; y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * Width * 4, Width * 4);
            }
            finally { image.UnlockBits(bits); }
            return pixels;
        }

        private static int Limit(int a, int max) { return a < 0 ? 0 : a > max ? max : a; }

        private void Sample(byte[] source, int x, int y, int channel, int phase, byte[] color)
        {
            int vec = (y * Width + x) * 4 + channel;
            int dx = currentFlow[vec], dy = currentFlow[vec + 1];
            // One inverse-map refinement follows a moving silhouette through the
            // halfway position instead of reading an unsupported background vector.
            int nx = Limit(x - dx * phase / (64 * Phases), Width - 1);
            int ny = Limit(y - dy * phase / (64 * Phases), Height - 1);
            int update = (ny * Width + nx) * 4 + channel;
            int sx = Limit(x * 64 - (dx + currentFlow[update]) * phase / (2 * Phases), (Width - 1) * 64 - 1);
            int sy = Limit(y * 64 - (dy + currentFlow[update + 1]) * phase / (2 * Phases), (Height - 1) * 64 - 1);
            int offset = ((sy >> 6) * Width + (sx >> 6)) * 4;
            int fx = sx & 63, fy = sy & 63;
            for (int c = 0; c < 4; c++)
            {
                int a = source[offset + c], b = source[offset + c + 4];
                int d = source[offset + c + Width * 4], e = source[offset + c + Width * 4 + 4];
                int top = a * (64 - fx) + b * fx, bottom = d * (64 - fx) + e * fx;
                color[c] = (byte)((top * (64 - fy) + bottom * fy + 2048) >> 12);
            }
        }

        private Bitmap Draw(Rectangle region, byte[] first, byte[] second, int phase)
        {
            int normal = phase * 256 / Phases;
            Array.Clear(output, 0, output.Length);
            var a = new byte[4]; var b = new byte[4];
            for (int y = region.Top; y < region.Bottom; y++)
            {
                for (int x = region.Left; x < region.Right; x++)
                {
                    Sample(first, x, y, 0, phase, a);
                    Sample(second, x, y, 2, Phases - phase, b);
                    // If a hand uncovers the face or a prop is introduced, switch
                    // the occlusion at mid-motion instead of creating a second hand.
                    int weight = normal;
                    if (Math.Abs(a[3] - b[3]) > 72)
                        weight = phase < Phases / 2 ? 0 : 256;
                    else if (Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) + Math.Abs(a[2] - b[2]) > 100)
                        weight = phase < Phases / 2 ? 0 : 256;
                    int pos = (y * Width + x) * 4;
                    for (int c = 0; c < 4; c++)
                        output[pos + c] = (byte)((a[c] * (256 - weight) + b[c] * weight + 128) >> 8);
                }
            }
            var image = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            var bits = image.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(output, 0, bits.Scan0, output.Length); }
            finally { image.UnlockBits(bits); }
            return image;
        }

        public void Dispose()
        {
            foreach (var entry in order) entry.Image.Dispose();
            order.Clear(); frames.Clear();
            currentPair = null;
        }
    }
}
