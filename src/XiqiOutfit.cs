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
            .WithAction("queen", "XiqiQueenLook.png");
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
            Secretary, Lecturer, Nurse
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
