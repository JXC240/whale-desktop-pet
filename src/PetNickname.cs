using System;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class PetNickname
    {
        private const int MaxLetters = 12;
        private const string Key = "CompanionNickname";
        private readonly ToolStripTextBox editor = new ToolStripTextBox();
        private readonly ToolStripMenuItem save = new ToolStripMenuItem("保存称呼");
        private readonly ToolStripMenuItem clear = new ToolStripMenuItem("清除称呼");

        internal ToolStripMenuItem Menu { get; private set; }
        internal string Nickname { get; private set; }

        internal PetNickname()
        {
            string stored = (PetWindow.ReadPreference(Key) as string ?? "").Trim();
            Nickname = IsValid(stored) ? stored : "";
            Menu = new ToolStripMenuItem("专属称呼");
            Menu.DropDownItems.Add(new ToolStripMenuItem("新信里怎么叫你？（最多 12 个字）") { Enabled = false });
            editor.AccessibleName = "新信里的专属称呼";
            editor.MaxLength = 96;
            editor.AutoSize = false;
            editor.Width = 195;
            Menu.DropDownItems.Add(editor);
            Menu.DropDownItems.Add(save);
            Menu.DropDownItems.Add(clear);
            Menu.DropDownOpening += delegate
            {
                editor.Text = Nickname;
                UpdateButtons();
            };
            editor.TextChanged += delegate { UpdateButtons(); };
            save.Click += delegate { Store(editor.Text.Trim()); };
            clear.Click += delegate { Store(""); };
        }

        private static bool IsValid(string value)
        {
            if (value.Length > 96 || new StringInfo(value).LengthInTextElements > MaxLetters) return false;
            foreach (char c in value) if (Char.IsControl(c)) return false;
            return true;
        }

        private void UpdateButtons()
        {
            string draft = editor.Text.Trim();
            save.Enabled = IsValid(draft) && draft != Nickname;
            clear.Enabled = Nickname.Length > 0;
        }

        private void Store(string value)
        {
            if (!IsValid(value)) return;
            Nickname = value;
            PetWindow.SavePreference(Key, Nickname, RegistryValueKind.String);
            editor.Text = value;
            UpdateButtons();
        }
    }
}
