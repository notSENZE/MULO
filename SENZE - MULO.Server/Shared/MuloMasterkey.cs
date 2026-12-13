using System;

namespace Senze.Mulo
{
    public static class MuloMasterkey
    {
        public const string TemplateId = "6b0c62771cead05bf1179b0f";
        public const int Uses = 20;
        public const int DropChancePercent = 5;
        public static bool ConsumesEntryUse(string template, string location)
        {
            return template != TemplateId || !string.Equals(location, "laboratory", StringComparison.OrdinalIgnoreCase);
        }

        public static bool CanRegisterForReader(string key, string required, string location)
        {
            return key == TemplateId && !string.IsNullOrEmpty(required)
                && string.Equals(location, "laboratory", StringComparison.OrdinalIgnoreCase);
        }

        public static bool ShouldDrop(double rollPercent, int chance)
        {
            return chance > 0 && rollPercent >= 0d && rollPercent < chance;
        }
    }
}
