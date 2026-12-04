using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace WhaleCompanion
{
    internal sealed class XiqiArtwork : IDisposable
    {
        private static readonly string[] ExtraRows = {
            "WhaleCompanion.XiqiDesk.png", "WhaleCompanion.XiqiChalk.png",
            "WhaleCompanion.XiqiSecretaryBreak.png", "WhaleCompanion.XiqiNurseBreak.png",
            "WhaleCompanion.XiqiQueenLook.png", "WhaleCompanion.XiqiSealedLetter.png"
        };
        private readonly Stream source;
        private readonly Bitmap sheet;
        private readonly int width;
        private readonly int height;

        internal static int ExtraRow(string resource) { return Array.IndexOf(ExtraRows, resource); }

        internal XiqiArtwork(string resource, int rows)
        {
            source = typeof(XiqiArtwork).Assembly.GetManifestResourceStream("WhaleCompanion." + resource);
            if (source == null) throw new InvalidDataException("缺少高清动作图：" + resource);
            width = WhaleAnimation.LogicalSize.Width * MotionInbetweens.DetailScale;
            height = WhaleAnimation.LogicalSize.Height * MotionInbetweens.DetailScale;
            try
            {
                sheet = new Bitmap(source);
                if (sheet.Width != 4 * width || sheet.Height != height * rows)
                    throw new InvalidDataException("高清动作图尺寸不正确：" + resource);
            }
            catch { Dispose(); throw; }
        }

        internal void BindCommon(MotionInbetweens motion, Bitmap[][] originals, int rows)
        {
            for (int row = 0; row < rows; row++)
            {
                if (row == 1 || row == 2) continue; // The current glide has its own artwork.
                for (int column = 0; column < originals[row].Length; column++)
                {
                    Rectangle bounds = new Rectangle(column * width, row * height, width, height);
                    motion.AttachDetail(originals[row][column], () => sheet.Clone(bounds, PixelFormat.Format32bppArgb));
                }
            }
        }

        public void Dispose()
        {
            if (sheet != null) sheet.Dispose();
            source.Dispose();
        }

        internal static void BindRow(MotionInbetweens motion, Bitmap[] originals, string sheet, int row)
        {
            using (Stream source = typeof(XiqiArtwork).Assembly.GetManifestResourceStream("WhaleCompanion." + sheet))
            {
                if (source == null) throw new InvalidDataException("缺少高清动作图：" + sheet);
                using (var atlas = new Bitmap(source))
                {
                    int width = originals[0].Width * MotionInbetweens.DetailScale;
                    int height = originals[0].Height * MotionInbetweens.DetailScale;
                    if (atlas.Width != originals.Length * width || atlas.Height < (row + 1) * height)
                        throw new InvalidDataException("高清动作图尺寸不正确：" + sheet);
                    for (int col = 0; col < originals.Length; col++)
                    {
                        var part = atlas.Clone(new Rectangle(col * width, row * height, width, height),
                            PixelFormat.Format32bppArgb);
                        try { motion.AttachDetail(originals[col], part); }
                        catch { part.Dispose(); throw; }
                    }
                }
            }
        }

        internal static void BindGlide(MotionInbetweens motion, Bitmap[][] originals, int outfit)
        {
            using (var glide = new XiqiArtwork("XiqiGlideHD.png", XiqiOutfit.Choices.Length * 2))
            {
                glide.BindImmediateRow(motion, originals[1], outfit * 2);
                glide.BindImmediateRow(motion, originals[2], outfit * 2 + 1);
            }
        }

        private void BindImmediateRow(MotionInbetweens motion, Bitmap[] originals, int row)
        {
            for (int col = 0; col < originals.Length; col++)
            {
                var part = sheet.Clone(new Rectangle(col * width, row * height, width, height),
                    PixelFormat.Format32bppArgb);
                try { motion.AttachDetail(originals[col], part); }
                catch { part.Dispose(); throw; }
            }
        }
    }
}
