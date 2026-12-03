using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace WhaleCompanion
{
    internal sealed class TreasureBox : CompanionForm
    {
        private bool restoring;

        protected override bool ShowWithoutActivation { get { return restoring; } }

        internal void RestoreWithoutFocus()
        {
            restoring = true;
            try { Show(); }
            finally { restoring = false; }
        }

        private static readonly Color Paper = Color.FromArgb(250, 249, 246);
        private static readonly Color Ink = Color.FromArgb(38, 55, 76);
        private static readonly Color Muted = Color.FromArgb(80, 95, 109);
        private static readonly Color[] Tints = {
            Color.FromArgb(220, 240, 236), Color.FromArgb(251, 231, 218), Color.FromArgb(226, 232, 248)
        };
        private readonly Label progress = new Label();
        private readonly Label[] names = new Label[TreasureHunt.Treasures.Length];
        private readonly Label[] captions = new Label[TreasureHunt.Treasures.Length];
        private readonly Panel[] cards = new Panel[TreasureHunt.Treasures.Length];
        private readonly PictureBox[] pictures = new PictureBox[TreasureHunt.Treasures.Length];
        private readonly Label[] mysteries = new Label[TreasureHunt.Treasures.Length];
        private readonly Font headingFont;
        private readonly Font nameFont;
        private readonly Font smallFont;
        private readonly float scale;

        internal TreasureBox(Form pet)
        {
            Text = "海边收藏盒";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            };

            using (Graphics g = pet.CreateGraphics()) scale = g.DpiX / 96f;
            headingFont = new Font("Microsoft YaHei UI", Px(21), FontStyle.Bold, GraphicsUnit.Pixel);
            nameFont = new Font("Microsoft YaHei UI", Px(14), FontStyle.Bold, GraphicsUnit.Pixel);
            smallFont = new Font("Microsoft YaHei UI", Px(12), FontStyle.Regular, GraphicsUnit.Pixel);

            const int width = 512;
            const int height = 352;
            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Paper, AutoScroll = true };
            var body = new Panel { Size = new Size(Px(width), Px(height)), BackColor = Paper };
            scroll.Controls.Add(body);
            Controls.Add(scroll);

            Label title = NewLabel("我的收藏盒", headingFont, Ink);
            Place(title, 18, 11, 176, 36);
            body.Controls.Add(title);
            progress.Font = smallFont;
            progress.ForeColor = Muted;
            progress.TextAlign = ContentAlignment.MiddleRight;
            progress.UseMnemonic = false;
            Place(progress, width - 216, 12, 198, 36);
            body.Controls.Add(progress);

            for (int shore = 0; shore < TreasureHunt.Shores.Length; shore++)
            {
                int top = 52 + shore * 98;
                Label location = NewLabel(TreasureHunt.Shores[shore], nameFont, Ink);
                Place(location, 19, top, 210, 23);
                body.Controls.Add(location);
                for (int column = 0; column < 3; column++)
                {
                    int index = shore * 3 + column;
                    Panel card = cards[index] = new Panel();
                    Place(card, 18 + 161 * column, top + 25, 153, 60);
                    PictureBox image = pictures[index] = new PictureBox();
                    image.SizeMode = PictureBoxSizeMode.Zoom;
                    Place(image, 5, 8, 44, 44);
                    Label unknown = mysteries[index] = NewLabel("?", nameFont, Muted);
                    unknown.TextAlign = ContentAlignment.MiddleCenter;
                    Place(unknown, 5, 8, 44, 44);
                    card.Controls.Add(image);
                    card.Controls.Add(unknown);
                    names[index] = NewLabel("", nameFont, Ink);
                    captions[index] = NewLabel("", smallFont, Muted);
                    Place(names[index], 53, 5, 96, 25);
                    Place(captions[index], 53, 30, 96, 23);
                    card.Controls.Add(names[index]);
                    card.Controls.Add(captions[index]);
                    body.Controls.Add(card);
                }
            }

            using (Stream asset = typeof(TreasureBox).Assembly.GetManifestResourceStream("WhaleCompanion.TreasureIcons.png"))
            using (var sheet = new Bitmap(asset))
            {
                for (int i = 0; i < pictures.Length; i++)
                    pictures[i].Image = sheet.Clone(new Rectangle((i % 3) * 96, (i / 3) * 96, 96, 96),
                        PixelFormat.Format32bppArgb);
            }

            ClientSize = body.Size;
            Rectangle work = Screen.FromControl(pet).WorkingArea;
            Size = new Size(Math.Min(Width, work.Width), Math.Min(Height, work.Height));
            int gap = Px(10);
            int x = pet.Left - gap - Width;
            if (x < work.Left) x = pet.Right + gap;
            x = Math.Max(work.Left, Math.Min(x, work.Right - Width));
            int y = Math.Max(work.Top, Math.Min(pet.Top + (pet.Height - Height) / 2, work.Bottom - Height));
            Location = new Point(x, y);
        }

        private int Px(int designPixels) { return (int)Math.Round(scale * designPixels); }

        private void Place(Control control, int x, int y, int width, int height)
        {
            control.SetBounds(Px(x), Px(y), Px(width), Px(height));
        }

        private static Label NewLabel(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, ForeColor = color,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        }

        internal void RefreshCollection(int[] counts)
        {
            int discovered = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                bool found = counts[i] > 0;
                if (found) discovered++;
                names[i].Text = found ? TreasureHunt.Treasures[i] : "待发现";
                captions[i].Text = found ? counts[i] + " 件" : TreasureHunt.Hints[i];
                cards[i].BackColor = found ? Tints[i / 3] : Color.FromArgb(237, 238, 235);
                pictures[i].Visible = found;
                mysteries[i].Visible = !found;
                names[i].ForeColor = found ? Ink : Muted;
            }
            progress.Text = "已找到 " + discovered + " / " + counts.Length + " 种";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var picture in pictures)
                {
                    if (picture == null || picture.Image == null) continue;
                    Image old = picture.Image;
                    picture.Image = null;
                    old.Dispose();
                }
                headingFont.Dispose();
                nameFont.Dispose();
                smallFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
