namespace WhaleCompanion
{
    internal enum CharacterLook { Classic, Xiqi, Xiaozhi }

    internal static class CharacterNames
    {
        internal static CharacterLook FromPreference(object value)
        {
            if (object.Equals(value, "classic")) return CharacterLook.Classic;
            if (object.Equals(value, "xiaozhi")) return CharacterLook.Xiaozhi;
            return CharacterLook.Xiqi;
        }

        internal static string Id(this CharacterLook look)
        {
            if (look == CharacterLook.Classic) return "classic";
            if (look == CharacterLook.Xiaozhi) return "xiaozhi";
            return "xiqi";
        }

        internal static string DisplayName(this CharacterLook look)
        {
            if (look == CharacterLook.Classic) return "大肥鱼";
            if (look == CharacterLook.Xiaozhi) return "小知";
            return "汐绮";
        }
    }
}
