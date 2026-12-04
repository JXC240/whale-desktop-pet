using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WhaleCompanion
{
    internal sealed class GlideMotion : IDisposable
    {
        private enum Stage { Rest, Enter, Cruise, Align, Land }
        private const int PhaseMs = 155;
        private const int BridgeMs = 42;
        private const int PathMs = 5 * BridgeMs;
        private const int SettleMs = 80;
        private const int PhaseCount = 8;
        private readonly MotionInbetweens motion;
        private Stage stage;
        private Bitmap[][] rows;
        private Bitmap[] bridge;
        private Bitmap tilted, lastPose;
        private int lastTilt;
        private int cycle, pathTime, pathAnchor, quiet;
        private int settleTime, settleStart, settleDistance, target;
        private float lean, settleLean;

        internal GlideMotion(MotionInbetweens motion) { this.motion = motion; }

        internal bool Active { get { return stage != Stage.Rest; } }

        internal void SetRows(Bitmap[][] newRows, Bitmap[] transitions)
        {
            ClearTilt();
            rows = newRows;
            bridge = transitions;
        }

        internal void Move(int direction)
        {
            if (stage == Stage.Rest)
            {
                cycle = 0;
                lean = 0;
                pathTime = pathAnchor = 0;
                stage = Stage.Enter;
            }
            else if (stage == Stage.Land) stage = Stage.Enter;
            else if (stage == Stage.Align) stage = Stage.Cruise;
            target = Math.Sign(direction) * 2;
            quiet = 0;
        }

        internal void Land()
        {
            if (stage == Stage.Enter) { stage = Stage.Land; return; }
            if (stage != Stage.Cruise) return;
            // Finish the nearest half-step before folding the fins back into the standing pose.
            int nearest = (cycle + PhaseMs / 2) / PhaseMs;
            pathAnchor = nearest % PhaseCount;
            settleStart = cycle;
            settleDistance = nearest * PhaseMs - cycle;
            settleLean = lean;
            settleTime = 0;
            stage = Stage.Align;
        }

        internal void Cancel()
        {
            stage = Stage.Rest;
            cycle = pathTime = pathAnchor = quiet = target = 0;
            lean = 0;
        }

        internal void Advance(int ms)
        {
            if (!Active || ms <= 0) return;
            if (stage == Stage.Align)
            {
                int used = Math.Min(SettleMs - settleTime, ms);
                settleTime += used;
                ms -= used;
                float t = settleTime / (float)SettleMs;
                cycle = (settleStart + (int)Math.Round(settleDistance * t)) % (PhaseCount * PhaseMs);
                lean = settleLean * (1 - t);
                if (settleTime < SettleMs) return;
                stage = Stage.Land;
                pathTime = PathMs;
            }
            if (stage == Stage.Land)
            {
                pathTime = Math.Max(0, pathTime - ms);
                if (pathTime == 0) stage = Stage.Rest;
                return;
            }
            if (stage == Stage.Enter)
            {
                int used = Math.Min(PathMs - pathTime, ms);
                pathTime += used;
                if (pathTime < PathMs) return;
                ms -= used;
                stage = Stage.Cruise;
                cycle = pathAnchor * PhaseMs;
            }
            cycle = (int)(((long)cycle + ms) % (PhaseCount * PhaseMs));
            quiet = (int)Math.Min(500L, (long)quiet + ms);
            if (quiet > 230) target = 0;
            float step = ms / 68f;
            lean += Math.Max(-step, Math.Min(step, target - lean));
        }

        internal Bitmap GetFrame(bool highDefinition)
        {
            if (stage == Stage.Enter || stage == Stage.Land)
            {
                if (pathTime == PathMs)
                {
                    Bitmap key = CruiseKey(pathAnchor);
                    return motion.Between(key, key, 0, highDefinition);
                }
                int segment = pathTime / BridgeMs;
                Bitmap from = segment == 0 ? rows[0][0] : bridge[segment - 1];
                Bitmap to = segment == 4 ? CruiseKey(pathAnchor) : bridge[segment];
                return motion.Between(from, to, (pathTime % BridgeMs) / (double)BridgeMs, highDefinition);
            }
            int phase = cycle / PhaseMs;
            Bitmap pose = motion.Between(CruiseKey(phase), CruiseKey((phase + 1) % PhaseCount),
                (cycle % PhaseMs) / (double)PhaseMs, highDefinition);
            return Tilt(pose, (int)Math.Round(lean * 12));
        }

        private Bitmap CruiseKey(int phase)
        {
            return rows[1 + phase / 4][phase % 4];
        }

        private Bitmap Tilt(Bitmap pose, int angle)
        {
            if (angle == 0) return pose;
            if (lastPose == pose && lastTilt == angle) return tilted;
            ClearTilt();
            tilted = new Bitmap(pose.Width, pose.Height, PixelFormat.Format32bppPArgb);
            using (Graphics canvas = Graphics.FromImage(tilted))
            {
                canvas.InterpolationMode = InterpolationMode.HighQualityBilinear;
                canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float x = pose.Width * 0.45f, y = pose.Height * 0.49f;
                canvas.TranslateTransform(x, y);
                canvas.RotateTransform(angle / 8f);
                canvas.TranslateTransform(-x, -y);
                canvas.DrawImage(pose, new Rectangle(0, 0, pose.Width, pose.Height),
                    0, 0, pose.Width, pose.Height, GraphicsUnit.Pixel);
            }
            lastPose = pose;
            lastTilt = angle;
            return tilted;
        }

        private void ClearTilt()
        {
            if (tilted != null) tilted.Dispose();
            tilted = lastPose = null;
        }

        public void Dispose()
        {
            Cancel();
            ClearTilt();
            rows = null;
            bridge = null;
        }
    }
}
