using System;
using System.Globalization;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class PetNames
    {
        private const string AddressKey = "CompanionNickname";
        internal const int MaxTextElements = 12;
        internal const int MaxCodeUnits = 96;

        internal string Address { get { return Read(AddressKey); } }

        internal string Name(CharacterLook look)
        {
            string custom = Read(NameKey(look));
            return custom.Length == 0 ? look.DisplayName() : custom;
        }

        internal string CustomName(CharacterLook look) { return Read(NameKey(look)); }
        internal bool SetAddress(string value) { return Store(AddressKey, value); }
        internal bool SetName(CharacterLook look, string value)
        {
            return Store(NameKey(look), value == look.DisplayName() ? "" : value);
        }

        internal string AddressLine(string line)
        {
            string address = Address;
            return address.Length == 0 ? line : address + "，" + line;
        }

        internal static string MenuText(string text) { return text.Replace("&", "&&"); }

        internal static bool IsValid(string value)
        {
            if (value.Length > MaxCodeUnits) return false;
            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (Char.IsControl(character) || character == '\u2028' || character == '\u2029')
                    return false;
                if (Char.IsHighSurrogate(character))
                {
                    if (index + 1 == value.Length || !Char.IsLowSurrogate(value[index + 1])) return false;
                    index++;
                }
                else if (Char.IsLowSurrogate(character)) return false;
            }
            return new StringInfo(value).LengthInTextElements <= MaxTextElements;
        }

        private static string NameKey(CharacterLook look) { return "CompanionName." + look.Id(); }

        private static string Read(string key)
        {
            string value = (PetWindow.ReadPreference(key) as string ?? "").Trim();
            return IsValid(value) ? value : "";
        }

        private static bool Store(string key, string value)
        {
            return IsValid(value) && PetWindow.SavePreference(key, value, RegistryValueKind.String);
        }
    }
}
