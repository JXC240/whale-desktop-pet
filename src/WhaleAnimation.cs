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
            { "queen",     new Clip(QueenRow, 1, 0, 680, 880, 2100, 1540) }
        };

        private readonly Bitmap[][] frames = new Bitmap[SharedActionRows][];
        private Bitmap[][] xiqiFrames;
        private readonly GlideMotion glide = new GlideMotion();
        private readonly XiqiIdleMotion idleMotion = new XiqiIdleMotion();
        private readonly Bitmap[][] glideTransitions = new Bitmap[XiqiOutfit.Choices.Length][];
        private Clip active = Clips["idle"];
        private int elapsed;
        private bool disposed;
        private bool matureLook;

        internal WhaleAnimation(Bitmap atlas, Bitmap affection, Bitmap games, XiqiOutfit outfit)
        {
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
                int[] startingRows = { 0, OriginalRows, GameStart };
                foreach (Clip clip in Clips.Values)
                {
                    if (clip.Row < SharedActionRows)
                    {
                        int group = clip.Row < OriginalRows ? 0 : (clip.Row < GameStart ? 1 : 2);
                        frames[clip.Row] = new Bitmap[clip.FrameEnds.Length];
                        ReadFrames(sheets[group], clip.Row - startingRows[group], frames[clip.Row]);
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
            var fresh = new Bitmap[QueenRow + 1][];
            try
            {
                ReadOutfitRows(next.ResourceName, fresh, 0, XiqiActionRows);
                foreach (var sheet in next.ActionSheets)
                    ReadOutfitRows(sheet.Value, fresh, Clips[sheet.Key].Row, 1);
            }
            catch
            {
                DisposeRows(fresh);
                throw;
            }
            Bitmap[][] previous = xiqiFrames;
            xiqiFrames = fresh;
            idleMotion.Clear();
            glide.SetRows(fresh, glideTransitions[Array.IndexOf(XiqiOutfit.Choices, next)]);
            Outfit = next;
            if (!CanPlay(active)) Play("idle");
            DisposeRows(previous);
        }

        private static void ReadOutfitRows(string resource, Bitmap[][] target, int firstRow, int rows)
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
                        ReadFrames(sheet, row, cells);
                    }
                }
            }
        }

        private static void ReadFrames(Bitmap sheet, int row, Bitmap[] destination)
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
            }
        }

        internal bool MatureLook
        {
            get { return matureLook; }
            set
            {
                if (value != matureLook && glide.Active) Play("idle");
                matureLook = value;
                if (!value && active.Row >= SharedActionRows) Play("idle");
            }
        }

        internal Bitmap CurrentFrame
        {
            get
            {
                if (disposed)
                    throw new ObjectDisposedException("WhaleAnimation");
                if (MatureLook && glide.Active) return glide.Current;
                int frame = active.FrameAt(elapsed % active.Duration);
                if (MatureLook)
                {
                    int column = frame * XiqiColumns / active.FrameEnds.Length;
                    Bitmap pose = xiqiFrames[active.Row][column];
                    return IsIdle ? idleMotion.Frame(pose, column, elapsed, active.Duration) : pose;
                }
                return frames[active.Row][frame];
            }
        }

        internal bool Sleeping { get { return active == Clips["sleep"]; } }
        internal bool IsIdle { get { return !glide.Active && active == Clips["idle"]; } }

        internal void DragTowards(int direction)
        {
            if (!MatureLook) return;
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
            glide.Cancel();
            active = CanPlay(selected) ? selected : Clips["idle"];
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
                    return;
                }
                next -= finish;
                active = Clips["idle"];
            }

            if (next >= active.Duration)
            {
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
            DisposeRows(glideTransitions);
            DisposeRows(frames);
            DisposeRows(xiqiFrames);
        }

        private static void DisposeRows(Bitmap[][] collection)
        {
            if (collection == null) return;
            foreach (Bitmap[] row in collection)
            {
                if (row == null)
                    continue;
                foreach (Bitmap frame in row)
                {
                    if (frame != null)
                        frame.Dispose();
                }
            }
        }
    }
}
