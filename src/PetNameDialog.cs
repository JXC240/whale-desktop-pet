using System;
using System.Drawing;
using System.Windows.Forms;

namespace WhaleCompanion
{
    internal sealed class PetNameDialog : Form
    {
        private readonly TextBox editor = new TextBox();
        private readonly Label hint = new Label();
        private readonly Button save = new Button();
        private readonly Func<string, bool> store;
        private readonly string startingValue;

        internal PetNameDialog(string title, string label, string current, string defaultValue,
            string resetLabel, Func<string, bool> store)
        {
            Text = title;
            this.store = store;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(380, 154);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            Font = SystemFonts.MessageBoxFont;

            var caption = new Label { Text = label, UseMnemonic = false, AutoSize = false,
                Location = new Point(16, 17), Size = new Size(348, 24) };
            startingValue = current.Length > 0 ? current : defaultValue;
            editor.Text = startingValue;
            editor.AccessibleName = title;
            editor.Location = new Point(16, 46);
            // Accept a longer draft so that pasting an overlong name shows the validation error.
            editor.MaxLength = PetNames.MaxCodeUnits * 2;
            editor.Width = 348;
            hint.Location = new Point(16, 76);
            hint.Size = new Size(348, 24);
            hint.UseMnemonic = false;
            hint.ForeColor = SystemColors.GrayText;

            var reset = new Button { Text = resetLabel, Location = new Point(16, 110),
                Size = new Size(114, 29), Enabled = current.Length > 0 };
            reset.Click += delegate { Apply(""); };
            save.Text = "保存";
            save.Bounds = new Rectangle(194, 110, 80, 29);
            save.Click += delegate { Apply(editor.Text.Trim()); };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel,
                Location = new Point(284, 110), Size = new Size(80, 29) };
            AcceptButton = save;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { caption, editor, hint, reset, save, cancel });
            editor.TextChanged += delegate { ValidateDraft(); };
            ValidateDraft();
            Shown += delegate { editor.Focus(); editor.SelectAll(); };
        }

        private void ValidateDraft()
        {
            string draft = editor.Text.Trim();
            bool valid = PetNames.IsValid(draft);
            hint.Text = valid ? "最多 12 个字，支持中英文与常用符号。" : "请输入不超过 12 个字的单行文本。";
            hint.ForeColor = valid ? SystemColors.GrayText : Color.Firebrick;
            save.Enabled = valid && draft.Length > 0 && draft != startingValue;
        }

        private void Apply(string value)
        {
            if (store(value))
            {
                DialogResult = DialogResult.OK;
                return;
            }
            hint.Text = "保存失败，请重试。";
            hint.ForeColor = Color.Firebrick;
        }
    }
}
