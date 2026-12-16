using System;

namespace SWLOR.Game.Server.Service.PropertyService
{
    /// <summary>
    /// Player property instance areas are named with a "{PC} " prefix so DMs find them at the bottom of the area chooser.
    /// Players see the name without it.
    /// </summary>
    public static class PropertyAreaName
    {
        public const string DmChooserPrefix = "{PC} ";

        /// <summary>The area name as players read it: without the DM chooser prefix.</summary>
        public static string ForPlayers(string areaName)
        {
            if (string.IsNullOrEmpty(areaName))
                return string.Empty;

            return areaName.StartsWith(DmChooserPrefix, StringComparison.Ordinal)
                ? areaName.Substring(DmChooserPrefix.Length)
                : areaName;
        }
    }
}
