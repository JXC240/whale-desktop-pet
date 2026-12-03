using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WhaleCompanion
{
    internal sealed class TideRadio : IDisposable
    {
        // Play a private in-memory WAV asynchronously in a loop; never use a system fallback sound.
        private const uint PlayLoop = 0x0001 | 0x0002 | 0x0004 | 0x0008;
        private readonly Func<IntPtr, uint, bool> playSound =
            (buffer, flags) => PlaySound(buffer, IntPtr.Zero, flags);
        private readonly Action<string, string> respond;
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly Timer timer = new Timer { Interval = 1000 };
        private readonly ToolStripMenuItem status = new ToolStripMenuItem("电台已关闭") { Enabled = false };
        private readonly ToolStripMenuItem stop = new ToolStripMenuItem("关闭电台");
        private int minutes;
        private bool hidden, disposed;
        private byte[] wave;
        private GCHandle playingBuffer;
        internal ToolStripMenuItem Menu { get; private set; }

        internal TideRadio(Action<string, string> respond)
        {
            this.respond = respond;
            Menu = new ToolStripMenuItem("深海电台");
            Menu.DropDownItems.Add(status);
            Menu.DropDownItems.Add(new ToolStripSeparator());
            Menu.DropDownItems.Add("听 5 分钟海浪", null, delegate { Start(5); });
            Menu.DropDownItems.Add("听 15 分钟海浪", null, delegate { Start(15); });
            Menu.DropDownItems.Add(stop);
            stop.Enabled = false;
            stop.Click += delegate
            {
                Finish();
                respond("wave", "海浪声收好了。");
            };
            timer.Tick += delegate { RefreshStatus(); };
            Menu.DropDownOpening += delegate { RefreshStatus(); };
        }

        private void Start(int duration)
        {
            if (disposed) return;
            minutes = duration;
            elapsed.Restart();
            stop.Enabled = true;
            if (!hidden && !StartAudio()) return;
            timer.Start();
            RefreshStatus();
            if (!hidden) respond("idle", "把耳朵借给海吧。我会在 " + minutes + " 分钟后关掉浪声。");
        }

        private bool StartAudio()
        {
            if (playingBuffer.IsAllocated) return true;
            if (wave == null) wave = MakeWaves();
            playingBuffer = GCHandle.Alloc(wave, GCHandleType.Pinned);
            if (playSound(playingBuffer.AddrOfPinnedObject(), PlayLoop)) return true;

            playingBuffer.Free();
            Finish();
            respond("think", "这会儿播不出海浪声，检查一下声音输出，再来找我。");
            return false;
        }

        internal void SetAutomaticallyHidden(bool value)
        {
            if (disposed || hidden == value) return;
            hidden = value;
            if (hidden) Silence();
            RefreshStatus();
            if (!hidden && elapsed.IsRunning) StartAudio();
        }

        private void RefreshStatus()
        {
            if (!elapsed.IsRunning) return;
            TimeSpan left = TimeSpan.FromMinutes(minutes) - elapsed.Elapsed;
            if (left <= TimeSpan.Zero) { Finish(); return; }
            int seconds = (int)Math.Ceiling(left.TotalSeconds);
            status.Text = String.Format("{0} · 剩余 {1}:{2:00}", hidden ? "已静音" : "海浪声", seconds / 60, seconds % 60);
        }

        private void Silence()
        {
            if (!playingBuffer.IsAllocated) return;
            playSound(IntPtr.Zero, 0);
            playingBuffer.Free();
        }

        private void Finish()
        {
            timer.Stop();
            Silence();
            wave = null;
            elapsed.Reset();
            status.Text = "电台已关闭";
            stop.Enabled = false;
        }

        // Filtered surf and receding foam share a slowly varying swell. Silence at both seams
        // makes the loop click-free; the conservative gain leaves room for other desktop audio.
        private static byte[] MakeWaves()
        {
            const int rate = 16000, seconds = 18, samples = rate * seconds;
            var noise = new Random(70429);
            using (var stream = new MemoryStream(44 + samples * 2))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + samples * 2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(rate);
                writer.Write(rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(samples * 2);
                double deep = 0, wash = 0, foam = 0;
                for (int i = 0; i < samples; ++i)
                {
                    double t = (double)i / rate;
                    double phase = t * Math.PI * 2 / seconds;
                    double crest = 0.5 - 0.5 * Math.Cos(phase * 3 + 0.75 * Math.Sin(phase));
                    double white = 2 * noise.NextDouble() - 1;
                    deep += 0.026 * (white - deep);
                    wash += 0.14 * (white - wash);
                    foam += 0.48 * (white - foam);
                    double sound = (0.022 + 0.12 * crest) * deep +
                        (0.020 + 0.09 * crest * crest) * wash + 0.035 * crest * (foam - wash);
                    double seam = Math.Min(1, Math.Min(i, samples - 1 - i) / (rate * 0.12));
                    writer.Write((short)(32767 * seam * sound));
                }
                return stream.ToArray();
            }
        }

        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Finish();
            timer.Dispose();
            Menu.Dispose();
        }
    }
}
