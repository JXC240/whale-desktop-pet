using System;
using System.Collections.Generic;

namespace WhaleCompanion
{
    internal sealed class XiqiOutfit
    {
        internal const string PreferenceKey = "XiqiOutfit";
        internal static readonly XiqiOutfit Secretary = new XiqiOutfit("secretary", "夜幕秘书", "XiqiSecretary.png",
            "合上日程", "XiqiAppointment.png",
            "今天最后一项日程结束了。过来一点，接下来听你的。", "那我把日程本合上。今晚想去哪儿，我跟你走。")
            .WithAction("desk", "XiqiDesk.png").WithAction("break", "XiqiSecretaryBreak.png")
            .WithAction("queen", "XiqiQueenLook.png").WithAction("office-letter", "XiqiSealedLetter.png");
        internal static readonly XiqiOutfit Lecturer = new XiqiOutfit("lecturer", "暮色讲师", "XiqiLecturer.png",
            "课后密语", "XiqiAfterClass.png",
            "课已经结束了。靠近一点，这句话我只想说给你听。", "刚才是我在讲。现在我想安安静静听你说。")
            .WithAction("chalk", "XiqiChalk.png");
        internal static readonly XiqiOutfit Nurse = new XiqiOutfit("nurse", "晨光护士", "XiqiNurse.png",
            "交班后的约定", "XiqiAfterShift.png",
            "我刚交完班。走近一点，可以牵我的手吗？", "好，接下来的路你挑。我只想和你慢慢走。")
            .WithAction("break", "XiqiNurseBreak.png");
        internal static readonly XiqiOutfit[] Choices = {
            new XiqiOutfit("midnight", "午夜礼裙", "Xiqi.png", "邀你领舞", "XiqiLeadDance.png",
                "这场舞，我把第一步留给你。要牵我的手吗？", "手给你。今晚由你领舞，我跟着你的节拍。"),
            new XiqiOutfit("qipao", "绛月旗袍", "XiqiQipao.png", "扇后邀约", "XiqiFan.png",
                "猜猜我在扇子后面看谁？再近一点，我就给你答案。", "猜对了。扇子放下，我只看你。"),
            new XiqiOutfit("captain", "雪港船长", "XiqiCaptain.png", "交出船舵", "XiqiHelm.png",
                "收下我的罗盘吧。今晚这艘船，我想让你掌舵。", "航线交给你。浪大一点也没关系，我信你。"),
            Secretary, Lecturer, Nurse,
            new XiqiOutfit("researcher", "雾灯研究员", "XiqiResearcher.png", "只给你的线索", "XiqiResearchNote.png",
                "实验结束后，我发现了第二条线索。靠近一点，我只给你看。", "你想先从哪一页查起？今晚这一班，我跟你一起值。"),
            new XiqiOutfit("mage", "霜铃旅法师", "XiqiMage.png", "掌心借星", "XiqiStarlight.png",
                "路有点暗。伸手，这颗星先借给你。", "收好了。接下来你照亮前面，我跟在你身边。"),
            new XiqiOutfit("duelist", "紫电剑使", "XiqiDuelist.png", "雷纹约战", "XiqiVoltage.png",
                "听见剑鞘上的雷声了吗？来挑个时辰，我陪你练一场。", "时间由你定。你肯来，我就把今晚留给你。"),
            new XiqiOutfit("fighter", "黑曜格斗家", "XiqiFighter.png", "终场碰拳", "XiqiFinalRound.png",
                "训练结束。过来，最后一拳只跟你碰。", "碰过拳就算约好了。下一回合，还是我们两个。")
        };

        internal readonly string Id;
        internal readonly string Name;
        internal readonly string ResourceName;
        internal readonly string SceneTitle, SceneInvitation, SceneReply;
        private readonly Dictionary<string, string> actions = new Dictionary<string, string>();
        internal IEnumerable<KeyValuePair<string, string>> ActionSheets { get { return actions; } }

        private XiqiOutfit WithAction(string action, string resource)
        {
            actions.Add(action, "WhaleCompanion." + resource);
            return this;
        }

        private XiqiOutfit(string id, string name, string resource, string sceneTitle,
            string sceneResource, string sceneInvitation, string sceneReply)
        {
            Id = id;
            Name = name;
            ResourceName = "WhaleCompanion." + resource;
            SceneTitle = sceneTitle;
            SceneInvitation = sceneInvitation;
            SceneReply = sceneReply;
            WithAction("scene", sceneResource);
        }

        internal static XiqiOutfit FromId(string id)
        {
            foreach (var outfit in Choices)
                if (String.Equals(outfit.Id, id, StringComparison.Ordinal)) return outfit;
            return Choices[0];
        }
    }
}
