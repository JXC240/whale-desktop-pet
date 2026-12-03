using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WhaleCompanion
{
    internal sealed class GlideMotion : IDisposable
    {
        private enum Stage { Rest, Enter, Cruise, Land }
        private const int PhaseMs = 155;
        private const int BlendMs = 40;
        private const int PhaseCount = 8;
        private Stage stage;
        private Bitmap[][] rows;
        private readonly Bitmap[,] banks = new Bitmap[5, PhaseCount];
        private Bitmap[] bridge;
        private int cycle, transition, quiet;
        private float lean;
        private int target;

        internal bool Active { get { return stage != Stage.Rest; } }

        internal void SetRows(Bitmap[][] newRows, Bitmap[] transitions)
        {
            ClearBanks();
            rows = newRows;
            bridge = transitions;
        }

        internal void Move(int direction)
        {
            if (stage == Stage.Rest)
            {
                cycle = 0;
                lean = 0;
                transition = 0;
                stage = Stage.Enter;
            }
            else if (stage == Stage.Land)
            {
                transition = 4 * BlendMs - 1 - transition;
                stage = Stage.Enter;
            }
            target = Math.Sign(direction) * 2;
            quiet = 0;
        }

        internal void Land()
        {
            if (!Active || stage == Stage.Land) return;
            transition = stage == Stage.Enter ? 4 * BlendMs - 1 - transition : 0;
            stage = Stage.Land;
        }

        internal void Cancel()
        {
            stage = Stage.Rest;
            cycle = transition = quiet = target = 0;
            lean = 0;
        }

        internal void Advance(int ms)
        {
            if (!Active || ms <= 0) return;
            if (stage == Stage.Enter || stage == Stage.Land)
            {
                int remaining = 4 * BlendMs - transition;
                if (ms < remaining)
                {
                    transition += ms;
                    return;
                }
                bool landed = stage == Stage.Land;
                stage = landed ? Stage.Rest : Stage.Cruise;
                if (landed) return;
                ms -= remaining;
            }
            cycle = (int)(((long)cycle + ms) % (PhaseCount * PhaseMs));
            quiet = (int)Math.Min(500L, (long)quiet + ms);
            if (quiet > 230) target = 0;
            float step = ms / 68f;
            lean += Math.Max(-step, Math.Min(step, target - lean));
        }

        internal Bitmap Current
        {
            get
            {
                if (stage == Stage.Enter) return bridge[transition / BlendMs];
                if (stage == Stage.Land) return bridge[3 - transition / BlendMs];
                return Pose();
            }
        }

        private Bitmap Pose()
        {
            int phase = cycle / PhaseMs;
            int bank = (int)Math.Round(lean) + 2;
            // Both movement rows of an adult outfit form one forward-facing cycle.
            Bitmap straight = rows[1 + phase / 4][phase % 4];
            if (bank == 2) return straight;
            Bitmap cached = banks[bank, phase];
            if (cached != null) return cached;
            cached = new Bitmap(straight.Width, straight.Height, PixelFormat.Format32bppPArgb);
            using (Graphics canvas = Graphics.FromImage(cached))
            {
                canvas.InterpolationMode = InterpolationMode.HighQualityBilinear;
                canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float x = straight.Width * 0.45f, y = straight.Height * 0.49f;
                canvas.TranslateTransform(x, y);
                canvas.RotateTransform((bank - 2) * 1.5f);
                canvas.TranslateTransform(-x, -y);
                canvas.DrawImage(straight, new Rectangle(0, 0, straight.Width, straight.Height),
                    0, 0, straight.Width, straight.Height, GraphicsUnit.Pixel);
            }
            banks[bank, phase] = cached;
            return cached;
        }

        private void ClearBanks()
        {
            foreach (Bitmap frame in banks) if (frame != null) frame.Dispose();
            Array.Clear(banks, 0, banks.Length);
        }

        public void Dispose()
        {
            Cancel();
            ClearBanks();
            rows = null;
            bridge = null;
        }
    }
}
