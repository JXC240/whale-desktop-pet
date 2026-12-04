using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace WhaleCompanion
{
    internal sealed class WhaleAnimation : IDisposable
    {
        private const int FrameWidth = 192;
        private const int FrameHeight = 208;
        private const int OriginalRows = 9;
        private const int AffectionRows = 4;
        private const int GameStart = OriginalRows + AffectionRows;
        private const int GameRows = 4;
        private const int SharedActionRows = GameStart + GameRows;
        private const int XiqiActionRows = SharedActionRows + 2;
        private const int DeskRow = XiqiActionRows;
        private const int ChalkRow = DeskRow + 1;
        private const int BreakRow = ChalkRow + 1;
        private const int QueenRow = BreakRow + 1;
        private const int SceneRow = QueenRow + 1;
        private const int OfficeLetterRow = SceneRow + 1;
        private const int XiqiColumns = 4;

        private sealed class Clip
        {
            internal readonly int Row;
            internal readonly int[] FrameEnds;
            internal readonly int Duration;
            internal readonly int LoopStart;
            internal readonly int Repetitions;

            // A zero repetition count loops indefinitely, from loopFrame onwards.
            internal Clip(int row, int repetitions, int loopFrame, params int[] durations)
            {
                Row = row;
                Repetitions = repetitions;
                FrameEnds = new int[durations.Length];
                int end = 0;
                for (int i = 0; i < durations.Length; i++)
                {
                    end += durations[i];
                    FrameEnds[i] = end;
                }
                Duration = end;
                LoopStart = loopFrame == 0 ? 0 : FrameEnds[loopFrame - 1];
            }

            internal int FrameAt(int position)
            {
                for (int i = 0; i < FrameEnds.Length; i++)
                {
                    if (position < FrameEnds[i])
                        return i;
                }
                throw new ArgumentOutOfRangeException("position");
            }
        }

        private static readonly Dictionary<string, Clip> Clips = new Dictionary<string, Clip>(StringComparer.Ordinal)
        {
            { "idle",      new Clip(0, 0, 0, 1300, 430, 140, 210, 370, 1000) },
            { "run-right", new Clip(1, 0, 0, 100, 100, 100, 100, 100, 100, 100, 100) },
            { "run-left",  new Clip(2, 0, 0, 100, 100, 100, 100, 100, 100, 100, 100) },
            { "wave",      new Clip(3, 2, 0, 190, 130, 330, 300) },
            { "think",     new Clip(4, 2, 0, 220, 330, 650, 480, 290) },
            { "tumble",    new Clip(5, 1, 0, 180, 160, 170, 210, 240, 550, 490, 360) },
            { "sleep",     new Clip(6, 0, 4, 350, 300, 460, 750, 1050, 950) },
            { "write",     new Clip(7, 4, 0, 280, 260, 340, 270, 470, 230) },
            { "drum",      new Clip(8, 6, 0, 120, 110, 130, 110, 175, 115) },
            { "heart",     new Clip(OriginalRows,     2, 0, 200, 220, 750, 260) },
            { "hug",       new Clip(OriginalRows + 1, 2, 0, 240, 310, 830, 300) },
            { "pat",       new Clip(OriginalRows + 2, 2, 0, 200, 240, 560, 240) },
            { "snack",     new Clip(OriginalRows + 3, 2, 0, 260, 330, 580, 430) },
            { "rock",      new Clip(GameStart,     1, 0, 140, 220, 760, 1600) },
            { "paper",     new Clip(GameStart + 1, 1, 0, 140, 220, 760, 1600) },
            { "scissors",  new Clip(GameStart + 2, 1, 0, 140, 220, 760, 1600) },
            { "hunt",      new Clip(GameStart + 3, 2, 0, 240, 380, 540, 370) },
            { "kiss",      new Clip(SharedActionRows, 1, 0, 310, 220, 430, 700) },
            { "dance",     new Clip(SharedActionRows + 1, 3, 0, 280, 240, 360, 240) },
            { "desk",      new Clip(DeskRow, 1, 0, 900, 650, 2800, 3450) },
            { "chalk",     new Clip(ChalkRow, 1, 0, 1050, 1000, 1800, 2550) },
            { "break",     new Clip(BreakRow, 1, 0, 1150, 1500, 2000, 2350) },
            { "queen",     new Clip(QueenRow, 1, 0, 680, 880, 2100, 1540) },
            { "scene",     new Clip(SceneRow, 1, 0, 1000, 1450, 2100, 4350) },
            { "office-letter", new Clip(OfficeLetterRow, 1, 0, 1150, 1350, 2100, 4300) }
        };

        private readonly Bitmap[][] frames = new Bitmap[SharedActionRows][];
        private Bitmap[][] xiaozhiFrames;
        private Bitmap[][] xiqiFrames;
        private XiqiArtwork commonArtwork;
        private readonly MotionInbetweens motion = new MotionInbetweens();
        private readonly GlideMotion glide;
        private readonly XiqiIdleMotion idleMotion = new XiqiIdleMotion();
        private readonly Bitmap[][] glideTransitions = new Bitmap[XiqiOutfit.Choices.Length][];
        private Clip active = Clips["idle"];
        private int elapsed;
        private int entryMs;
        private PoseStep entrySource;
        private bool disposed;
        private CharacterLook look;

        internal WhaleAnimation(Bitmap atlas, Bitmap affection, Bitmap games, XiqiOutfit outfit)
        {
            glide = new GlideMotion(motion);
            if (atlas == null)
                throw new ArgumentNullException("atlas");
            if (affection == null)
                throw new ArgumentNullException("affection");
            if (games == null)
                throw new ArgumentNullException("games");
            if (atlas.Width != FrameWidth * 8 ||
                (atlas.Height != FrameHeight * 9 && atlas.Height != FrameHeight * 11))
                throw new ArgumentException("Expected a 1536 by 1872 or 1536 by 2288 sprite sheet.", "atlas");
            if (affection.Width != FrameWidth * 4 || affection.Height != FrameHeight * AffectionRows)
                throw new ArgumentException("Expected four rows of four 192 by 208 frames.", "affection");
            if (games.Width != FrameWidth * 4 || games.Height != FrameHeight * GameRows)
                throw new ArgumentException("Expected four rows of four 192 by 208 frames.", "games");

            try
            {
                Bitmap[] sheets = { atlas, affection, games };
                string[] sheetNames = { "Whale.png", "Affection.png", "Games.png" };
                int[] startingRows = { 0, OriginalRows, GameStart };
                foreach (Clip clip in Clips.Values)
                {
                    if (clip.Row < SharedActionRows)
                    {
                        int group = clip.Row < OriginalRows ? 0 : (clip.Row < GameStart ? 1 : 2);
                        frames[clip.Row] = new Bitmap[clip.FrameEnds.Length];
                        ReadFrames(sheets[group], sheetNames[group], clip.Row - startingRows[group], frames[clip.Row]);
                    }
                }
                ReadOutfitRows("WhaleCompanion.XiqiGlideBridges.png", glideTransitions, 0, glideTransitions.Length);
                SelectOutfit(outfit);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal XiqiOutfit Outfit { get; private set; }
        internal bool CanUseDesk { get { return CanPlay("desk"); } }
        internal bool PlayingScene { get { return active.Row == SceneRow || active.Row == OfficeLetterRow; } }

        internal bool CanPlay(string action)
        {
            return CanPlay(Clips[action]);
        }

        private bool CanPlay(Clip clip)
        {
            return MatureLook ? xiqiFrames[clip.Row] != null : clip.Row < SharedActionRows;
        }

        internal void SelectOutfit(XiqiOutfit next)
        {
            if (disposed) throw new ObjectDisposedException("WhaleAnimation");
            if (next == null) throw new ArgumentNullException("next");
            if (next == Outfit) return;
            int outfitIndex = Array.IndexOf(XiqiOutfit.Choices, next);
            var fresh = new Bitmap[OfficeLetterRow + 1][];
            XiqiArtwork freshArtwork = null;
            try
            {
                ReadOutfitRows(next.ResourceName, fresh, 0, XiqiActionRows);
                string commonResource = next.ResourceName.Substring("WhaleCompanion.".Length)
                    .Replace(".png", "CommonHD.png");
                freshArtwork = new XiqiArtwork(commonResource, XiqiActionRows);
                freshArtwork.BindCommon(motion, fresh, XiqiActionRows);
                XiqiArtwork.BindGlide(motion, fresh, outfitIndex);
                foreach (var sheet in next.ActionSheets)
                {
                    int row = Clips[sheet.Key].Row;
                    ReadOutfitRows(sheet.Value, fresh, row, 1);
                    if (row == SceneRow)
                        XiqiArtwork.BindRow(motion, fresh[row], "XiqiScenesHD.png", outfitIndex);
                    else
                    {
                        int extra = XiqiArtwork.ExtraRow(sheet.Value);
                        if (extra >= 0) XiqiArtwork.BindRow(motion, fresh[row], "XiqiExtrasHD.png", extra);
                    }
                }
            }
            catch
            {
                DisposeRows(fresh);
                if (freshArtwork != null) freshArtwork.Dispose();
                throw;
            }
            Bitmap[][] previous = xiqiFrames;
            xiqiFrames = fresh;
            entryMs = 0;
            entrySource = default(PoseStep);
            idleMotion.Clear();
            glide.SetRows(fresh, glideTransitions[outfitIndex]);
            Outfit = next;
            if (PlayingScene || !CanPlay(active)) Play("idle");
            DisposeRows(previous);
            if (commonArtwork != null) commonArtwork.Dispose();
            commonArtwork = freshArtwork;
        }

        private void ReadOutfitRows(string resource, Bitmap[][] target, int firstRow, int rows)
        {
            using (Stream source = typeof(WhaleAnimation).Assembly.GetManifestResourceStream(resource))
            {
                if (source == null) throw new InvalidDataException("缺少汐绮的动作图：" + resource);
                using (var sheet = new Bitmap(source))
                {
                    if (sheet.Width != FrameWidth * XiqiColumns || sheet.Height != FrameHeight * rows)
                        throw new InvalidDataException("汐绮的动作图尺寸不正确：" + resource);
                    for (int row = 0; row < rows; row++)
                    {
                        var cells = new Bitmap[XiqiColumns];
                        target[firstRow + row] = cells;
                        ReadFrames(sheet, resource, row, cells);
                    }
                }
            }
        }

        private void ReadFrames(Bitmap sheet, string sheetName, int row, Bitmap[] destination)
        {
            Rectangle bounds = new Rectangle(0, 0, FrameWidth, FrameHeight);
            for (int i = 0; i < destination.Length; i++)
            {
                Rectangle source = new Rectangle(i * FrameWidth, row * FrameHeight, FrameWidth, FrameHeight);
                destination[i] = new Bitmap(FrameWidth, FrameHeight, PixelFormat.Format32bppArgb);
                using (Graphics canvas = Graphics.FromImage(destination[i]))
                {
                    canvas.CompositingMode = CompositingMode.SourceCopy;
                    canvas.InterpolationMode = InterpolationMode.NearestNeighbor;
                    canvas.PixelOffsetMode = PixelOffsetMode.Half;
                    canvas.DrawImage(sheet, bounds, source, GraphicsUnit.Pixel);
                }
                motion.Bind(destination[i], sheetName, row, i);
            }
        }

        private Bitmap[][] LoadXiaozhi()
        {
            var result = new Bitmap[SharedActionRows][];
            try
            {
                using (var stream = typeof(WhaleAnimation).Assembly.GetManifestResourceStream("WhaleCompanion.Xiaozhi.png"))
                using (var sheet = new Bitmap(stream))
                {
                    if (sheet.Size != new Size(8 * FrameWidth, SharedActionRows * FrameHeight))
                        throw new InvalidDataException("小知的动作图尺寸不正确。");
                    foreach (var clip in Clips.Values)
                    {
                        if (clip.Row >= SharedActionRows) continue;
                        result[clip.Row] = new Bitmap[clip.FrameEnds.Length];
                        ReadFrames(sheet, "Xiaozhi.png", clip.Row, result[clip.Row]);
                    }
                }
                return result;
            }
            catch
            {
                DisposeRows(result);
                throw;
            }
        }

        internal CharacterLook Look
        {
            get { return look; }
            set
            {
                if (value == look) return;
                if (value == CharacterLook.Xiaozhi && xiaozhiFrames == null)
                    xiaozhiFrames = LoadXiaozhi();
                if (glide.Active) Play("idle");
                look = value;
                entryMs = 0;
                entrySource = default(PoseStep);
                if (!CanPlay(active)) Play("idle");
            }
        }

        internal bool MatureLook
        {
            get { return look == CharacterLook.Xiqi; }
            set { Look = value ? CharacterLook.Xiqi : CharacterLook.Classic; }
        }

        internal static Size LogicalSize { get { return new Size(FrameWidth, FrameHeight); } }
        internal Bitmap CurrentFrame { get { return GetFrame(false); } }

        internal Bitmap GetFrame(bool highDefinition)
        {
            if (disposed)
                throw new ObjectDisposedException("WhaleAnimation");
            highDefinition = MatureLook && highDefinition;
            if (MatureLook && glide.Active) return glide.GetFrame(highDefinition);
            int position = elapsed % active.Duration;
            PoseStep step = SampleClip(CurrentRows, position);
            Bitmap pose = motion.Between(step.From, step.To, step.Fraction, highDefinition);
            return MatureLook && IsIdle ? idleMotion.Frame(pose, position, active.Duration) : pose;
        }

        private Bitmap[][] CurrentRows
        {
            get { return MatureLook ? xiqiFrames : look == CharacterLook.Xiaozhi ? xiaozhiFrames : frames; }
        }

        private struct PoseStep
        {
            internal readonly Bitmap From, To;
            internal readonly double Fraction;
            internal PoseStep(Bitmap from, Bitmap to, double fraction)
            {
                From = from; To = to; Fraction = fraction;
            }
        }

        private PoseStep SampleClip(Bitmap[][] poses, int position)
        {
            Bitmap[] row = poses[active.Row];
            int slots = active.FrameEnds.Length;
            int slot = active.FrameAt(position);
            int column = slot * row.Length / slots;
            // Some four-drawing outfits share the timing of six- or eight-drawing clips.
            // Merge adjacent slots belonging to the same drawing before interpolating.
            int firstSlot = (column * slots + row.Length - 1) / row.Length;
            int endSlot = ((column + 1) * slots + row.Length - 1) / row.Length;
            int start = firstSlot == 0 ? 0 : active.FrameEnds[firstSlot - 1];
            int end = active.FrameEnds[endSlot - 1];
            // A loop can begin in the middle of a held drawing (the adult sleep cycle).
            // Its first sample must match the pose approached by the end of that loop.
            if (active.LoopStart > start && active.LoopStart < end) start = active.LoopStart;
            Bitmap from = row[column];
            if (entryMs > 0 && elapsed < entryMs)
            {
                // Complete the partial step being shown before moving that hand or foot into a new pose.
                double anchor = entrySource.Fraction < 0.5 ? 0 : 1;
                int settle = (int)(entryMs * 0.7 * Math.Abs(anchor - entrySource.Fraction));
                if (elapsed < settle)
                    return new PoseStep(entrySource.From, entrySource.To,
                        entrySource.Fraction + (anchor - entrySource.Fraction) * EasedProgress(elapsed, settle));
                Bitmap key = anchor == 0 ? entrySource.From : entrySource.To;
                return new PoseStep(key, row[0], EasedProgress(elapsed - settle, entryMs - settle));
            }
            if (entryMs > 0 && firstSlot == 0) start = entryMs;

            bool last = endSlot == slots;
            bool returning = last && active.Repetitions > 0 &&
                elapsed / active.Duration == active.Repetitions - 1;
            Bitmap to;
            if (returning)
            {
                to = poses[0][0];
                // Leave time to see the finished pose or the result of a game before returning.
                start = Math.Max(start, end - Math.Min(540, (end - start) / 2));
            }
            else
            {
                int nextSlot = last ? active.FrameAt(active.LoopStart) : endSlot;
                to = row[nextSlot * row.Length / slots];
            }
            return new PoseStep(from, to, position <= start ? 0 : EasedProgress(position - start, end - start));
        }

        private static double EasedProgress(int time, int duration)
        {
            double t = time / (double)duration;
            // A little easing keeps hands from snapping to a stop without delaying the gesture.
            return t * (0.5 + t * (1.5 - t));
        }

        internal bool Sleeping { get { return active == Clips["sleep"]; } }
        internal bool IsIdle { get { return !glide.Active && active == Clips["idle"]; } }

        internal void DragTowards(int direction)
        {
            if (!MatureLook) return;
            entryMs = 0;
            if (!glide.Active) elapsed = 0;
            glide.Move(direction);
            active = direction < 0 ? Clips["run-left"] : Clips["run-right"];
        }

        internal void EndDrag()
        {
            if (MatureLook && glide.Active)
            {
                glide.Land();
                active = Clips["idle"];
                elapsed = 0;
            }
            else Play("idle");
        }

        internal void Play(string action)
        {
            // Fetch before assignment so an invalid command preserves the current action.
            Clip selected = Clips[action];
            if (MatureLook && (action == "run-left" || action == "run-right"))
            {
                DragTowards(action == "run-left" ? -1 : 1);
                return;
            }
            bool running = active == Clips["run-left"] || active == Clips["run-right"];
            if (!MatureLook && running && (selected == Clips["run-left"] || selected == Clips["run-right"]))
            {
                active = selected;
                entryMs = 0;
                return;
            }
            bool join = IsIdle && selected != Clips["idle"] || (!MatureLook && running && selected == Clips["idle"]);
            if (join) entrySource = SampleClip(CurrentRows, elapsed % active.Duration);
            glide.Cancel();
            active = CanPlay(selected) ? selected : Clips["idle"];
            entryMs = join ? Math.Min(130, active.FrameEnds[0] / 2) : 0;
            elapsed = 0;
        }

        internal void Advance(int elapsedMs)
        {
            if (elapsedMs <= 0)
                return;
            if (glide.Active)
            {
                glide.Advance(elapsedMs);
                return;
            }

            long next = (long)elapsed + elapsedMs;
            if (active.Repetitions > 0)
            {
                int finish = active.Duration * active.Repetitions;
                if (next < finish)
                {
                    elapsed = (int)next;
                    if (elapsed >= active.Duration) entryMs = 0;
                    return;
                }
                next -= finish;
                active = Clips["idle"];
                entryMs = 0;
            }

            if (next >= active.Duration)
            {
                entryMs = 0;
                int loopLength = active.Duration - active.LoopStart;
                next = active.LoopStart + (next - active.LoopStart) % loopLength;
            }
            elapsed = (int)next;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            glide.Dispose();
            idleMotion.Clear();
            motion.Dispose();
            DisposeRows(glideTransitions);
            DisposeRows(frames);
            DisposeRows(xiaozhiFrames);
            DisposeRows(xiqiFrames);
            if (commonArtwork != null) commonArtwork.Dispose();
        }

        private void DisposeRows(Bitmap[][] collection)
        {
            if (collection == null) return;
            foreach (Bitmap[] row in collection)
            {
                if (row == null)
                    continue;
                foreach (Bitmap frame in row)
                {
                    if (frame != null)
                    {
                        motion.Forget(frame);
                        frame.Dispose();
                    }
                }
            }
        }
    }
}
