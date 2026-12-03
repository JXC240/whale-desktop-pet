using System;
using System.Collections.Generic;

namespace WhaleCompanion
{
    internal sealed class XiqiOutfit
    {
        internal const string PreferenceKey = "XiqiOutfit";
        internal static readonly XiqiOutfit Secretary = new XiqiOutfit("secretary", "夜幕秘书", "XiqiSecretary.png")
            .WithAction("desk", "XiqiDesk.png").WithAction("break", "XiqiSecretaryBreak.png")
            .WithAction("queen", "XiqiQueenLook.png");
        internal static readonly XiqiOutfit Lecturer = new XiqiOutfit("lecturer", "暮色讲师", "XiqiLecturer.png")
            .WithAction("chalk", "XiqiChalk.png");
        internal static readonly XiqiOutfit Nurse = new XiqiOutfit("nurse", "晨光护士", "XiqiNurse.png")
            .WithAction("break", "XiqiNurseBreak.png");
        internal static readonly XiqiOutfit[] Choices = {
            new XiqiOutfit("midnight", "午夜礼裙", "Xiqi.png"),
            new XiqiOutfit("qipao", "绛月旗袍", "XiqiQipao.png"),
            new XiqiOutfit("captain", "雪港船长", "XiqiCaptain.png"),
            Secretary, Lecturer, Nurse
        };

        internal readonly string Id;
        internal readonly string Name;
        internal readonly string ResourceName;
        private readonly Dictionary<string, string> actions = new Dictionary<string, string>();
        internal IEnumerable<KeyValuePair<string, string>> ActionSheets { get { return actions; } }

        private XiqiOutfit WithAction(string action, string resource)
        {
            actions.Add(action, "WhaleCompanion." + resource);
            return this;
        }

        private XiqiOutfit(string id, string name, string resource)
        {
            Id = id;
            Name = name;
            ResourceName = "WhaleCompanion." + resource;
        }

        internal static XiqiOutfit FromId(string id)
        {
            foreach (var outfit in Choices)
                if (String.Equals(outfit.Id, id, StringComparison.Ordinal)) return outfit;
            return Choices[0];
        }
    }
}
