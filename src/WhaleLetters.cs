using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class WhaleLetters
    {
        private const string SavedLetter = "LastWhaleLetter";
        private static readonly string[,] Classic = {
            { "刚想把这枚圆贝壳给你，你就来了。巧了，我也在想你。", "我把小鱼饼分成两半啦。快来，你那半块比我的大一点。", "要是想我就敲敲玻璃。听见咚咚两声没？是我在回你。" },
            { "累的话，先把手松开。我浮在这里，等你慢慢喘口气。", "今天的小浪花也打了个哈欠。陪我歇一会儿好不好？", "给你留了一块晒暖的礁石。坐一下，让脚丫晃一会儿。" },
            { "让我敲三下小鼓！第一下给你，第二下给你，第三下还是给你！", "我已经绕着珊瑚游了两圈。好高兴呀，我想替你再游一圈！", "快伸手！给你一枚亮晶晶的贝壳奖章，是大肥鱼亲手挑的。" }
        };
        private static readonly string[,] Mature = {
            { "你说想我？这封信我可要收好。过来，让我也认真看你一眼。", "刚才潮水涨了半寸。我想，大概是我想你的心思没藏好。", "灯塔亮了。我在窗边给你留了个位置，今晚的海一起看吧。" },
            { "肩膀借你。什么都不用讲，等这一阵潮声过去再起身。", "把眉头舒开一点。今天最累的那件事，可以晚些再想。", "杯口还热，我给你留了第一口茶。来，陪我坐一会儿。" },
            { "过来，和我碰个杯。这一刻是你赢来的，我想记住你现在的笑。", "我把今天的日期写进航海日志了。旁边只添一句：你做到了。", "今晚的第一支舞留给你。慢一点，我想把这个好消息听两遍。" }
        };

        private static readonly string[,] Xiaozhi = {
            { "我在书页角上画了个结。想你的时候，就多描一笔。", "刚翻到好玩的段落，忍不住想读给你听。", "今天的书签留在这里，下次和你一起往后翻。" },
            { "笔先放下吧。我帮你夹好这一页，回来再慢慢写。", "你歇一歇，我陪你数三次呼吸。", "写到一半也没关系，这里还有空白留给明天。" },
            { "这次真的解开了！我想给今天画一颗大大的星。", "来，把这一页折个角。以后翻到就知道你有多棒。", "我练了三个庆祝的鼓点，现在敲给你听！" }
        };
        private static readonly string[] Actions = { "heart", "hug", "drum" };
        private readonly Func<CharacterLook> currentLook;
        private readonly Func<string> getNickname;
        private readonly Action<string, string> respond;
        private readonly Random random = new Random();
        private readonly ToolStripMenuItem reread = new ToolStripMenuItem("重读上一封");
        private string[] last;
        internal ToolStripMenuItem Menu { get; private set; }

        internal WhaleLetters(Func<CharacterLook> currentLook, Func<string> getNickname, Action<string, string> respond)
        {
            this.currentLook = currentLook;
            this.getNickname = getNickname;
            this.respond = respond;
            Menu = new ToolStripMenuItem("鲸落来信");
            AddOccasion("想你了", 0);
            AddOccasion("有点累", 1);
            AddOccasion("一起庆祝", 2);
            Menu.DropDownItems.Add(new ToolStripSeparator());
            Menu.DropDownItems.Add(reread);
            reread.Click += delegate { if (last != null) ReadAloud(); };

            var saved = PetWindow.ReadPreference(SavedLetter) as string[];
            if (saved != null && saved.Length == 3 && !String.IsNullOrEmpty(saved[0]) &&
                saved[0].Length <= 16 && Array.IndexOf(Actions, saved[1]) >= 0 &&
                !String.IsNullOrWhiteSpace(saved[2]) && saved[2].Length <= 160)
                last = saved;
            UpdateReread();
        }

        private void AddOccasion(string title, int occasion)
        {
            Menu.DropDownItems.Add(title, null, delegate
            {
                CharacterLook look = currentLook();
                string[,] lines = look == CharacterLook.Xiaozhi ? Xiaozhi : look == CharacterLook.Xiqi ? Mature : Classic;
                int count = lines.GetLength(1);
                int pick = random.Next(count);
                if (last != null && last[2].EndsWith(lines[occasion, pick], StringComparison.Ordinal))
                    pick = (pick + 1 + random.Next(count - 1)) % count;
                string address = getNickname();
                string opening = String.IsNullOrWhiteSpace(address) ? "" : address.Trim() + "，";
                last = new[] { look.DisplayName(), Actions[occasion], opening + lines[occasion, pick] };
                PetWindow.SavePreference(SavedLetter, last, RegistryValueKind.MultiString);
                UpdateReread();
                ReadAloud();
            });
        }

        private void UpdateReread()
        {
            reread.Enabled = last != null;
            if (last != null) reread.Text = "重读上一封（" + last[0] + "）";
        }

        private void ReadAloud()
        {
            respond(last[1], last[2] + "  ——" + last[0]);
        }
    }
}
