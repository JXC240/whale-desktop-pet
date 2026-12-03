using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WhaleCompanion
{
    internal sealed class CompanionSpeech : CompanionForm
    {
        private const int ExtendedTransparent = 0x20;
        private const int ExtendedToolWindow = 0x80;
        private const int ExtendedNoActivate = 0x08000000;
        private const int NonClientHitTest = 0x84;
        private const int TransparentHit = -1;
        private static readonly Color Ink = Color.FromArgb(42, 51, 85);
        private static readonly Color Paper = Color.FromArgb(255, 253, 252);
        private static readonly Color Edge = Color.FromArgb(177, 185, 216);
        private static readonly Color Heart = Color.FromArgb(214, 87, 121);
        private const TextFormatFlags LayoutFlags = TextFormatFlags.WordBreak |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        private Font speechFont;
        private Rectangle textArea;
        private Rectangle heartArea;
        private GraphicsPath outline;

        internal CompanionSpeech()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Paper;
            // A layered, transparent window lets other processes receive clicks through the whole bubble.
            Opacity = 0.99;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams value = base.CreateParams;
                value.ExStyle |= ExtendedTransparent | ExtendedToolWindow | ExtendedNoActivate;
                return value;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == NonClientHitTest)
                message.Result = new IntPtr(TransparentHit);
            else
                base.WndProc(ref message);
        }

        internal void Speak(Form pet, string line)
        {
            Rectangle work = Screen.FromControl(pet).WorkingArea;
            Text = line;
            using (Graphics context = pet.CreateGraphics())
            {
                float scale = context.DpiX / 96f;
                int fontSize = (int)Math.Round(15 * scale);
                if (speechFont == null || Math.Abs(speechFont.Size - fontSize) > 0.1f)
                {
                    if (speechFont != null) speechFont.Dispose();
                    speechFont = new Font("Microsoft YaHei UI", fontSize, FontStyle.Regular, GraphicsUnit.Pixel);
                }
                int paddingX = (int)Math.Round(13 * scale);
                int paddingY = (int)Math.Round(9 * scale);
                int iconSize = (int)Math.Round(14 * scale);
                int gap = (int)Math.Round(8 * scale);
                int beak = gap;
                int left = paddingX + iconSize + gap;
                int textLimit = Math.Min((int)(242 * scale), Math.Max(1, work.Width - paddingX - left - 4));
                int singleLineWidth = TextRenderer.MeasureText(context, line, speechFont, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                if (singleLineWidth > textLimit)
                {
                    int rows = (singleLineWidth + textLimit - 1) / textLimit;
                    textLimit = Math.Min(textLimit, (singleLineWidth + rows - 1) / rows + fontSize);
                }
                Size measured = TextRenderer.MeasureText(context, line, speechFont, new Size(textLimit, 4096), LayoutFlags);
                int bodyHeight = Math.Max(measured.Height, iconSize) + paddingY * 2;
                int width = Math.Min(work.Width, left + measured.Width + paddingX + 2);
                int height = bodyHeight + beak + 1;
                int anchorX = pet.Left + pet.Width / 2;
                int x = Math.Max(work.Left, Math.Min(anchorX - width / 2, work.Right - width));
                bool above = pet.Top - height - 2 >= work.Top;
                int y = above ? pet.Top - height - 2 : pet.Bottom + 2;
                y = Math.Max(work.Top, Math.Min(y, work.Bottom - height));
                int bodyTop = above ? 0 : beak;
                textArea = new Rectangle(left, bodyTop + (bodyHeight - measured.Height) / 2,
                    width - left - paddingX, measured.Height);
                heartArea = new Rectangle(paddingX, bodyTop + (bodyHeight - iconSize) / 2, iconSize, iconSize);
                Bounds = new Rectangle(x, y, width, height);
                if (outline != null) outline.Dispose();
                outline = BalloonPath(width, height, above, anchorX - x, beak, paddingX);
                Region previousRegion = Region;
                Region = new Region(outline);
                if (previousRegion != null) previousRegion.Dispose();
            }
            if (!Visible) Show(pet);
            Invalidate();
        }

        private static GraphicsPath BalloonPath(int width, int height, bool above, int anchor, int beak, int radius)
        {
            float l = 0.6f, r = width - 0.8f;
            float t = above ? 0.6f : beak + 0.6f;
            float b = above ? height - beak - 0.8f : height - 0.8f;
            int diameter = radius * 2;
            int tip = Math.Max(radius + beak + 1, Math.Min(anchor, width - radius - beak - 1));
            var path = new GraphicsPath();
            path.StartFigure();
            path.AddArc(l, t, diameter, diameter, 180, 90);
            if (!above)
            {
                path.AddLine(tip - beak, t, tip, 0.6f);
                path.AddLine(tip, 0.6f, tip + beak, t);
            }
            path.AddArc(r - diameter, t, diameter, diameter, 270, 90);
            path.AddArc(r - diameter, b - diameter, diameter, diameter, 0, 90);
            if (above)
            {
                path.AddLine(tip + beak, b, tip, height - 0.8f);
                path.AddLine(tip, height - 0.8f, tip - beak, b);
            }
            path.AddArc(l, b - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (outline == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Edge, 1.4f)) g.DrawPath(pen, outline);
            TextRenderer.DrawText(g, Text, speechFont, textArea, Ink, LayoutFlags);
            GraphicsState beforeIcon = g.Save();
            g.TranslateTransform(heartArea.X, heartArea.Y);
            g.ScaleTransform(heartArea.Width / 16f, heartArea.Height / 16f);
            using (var icon = new GraphicsPath())
            using (var fill = new SolidBrush(Heart))
            {
                icon.AddBezier(8, 14, 7, 13, 0.8f, 9, 1, 5);
                icon.AddBezier(1, 5, 1, 1, 5.5f, 0, 8, 4);
                icon.AddBezier(8, 4, 10.5f, 0, 15, 1, 15, 5);
                icon.AddBezier(15, 5, 15.2f, 9, 9, 13, 8, 14);
                icon.CloseFigure();
                g.FillPath(fill, icon);
            }
            g.Restore(beforeIcon);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (outline != null) outline.Dispose();
                if (speechFont != null) speechFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
