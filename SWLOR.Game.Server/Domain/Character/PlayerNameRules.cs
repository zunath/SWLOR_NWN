using System.Text;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// How a name a player types is cleaned before it is stored or compared: no state and no services, so the descriptors clean
    /// names without taking the player name service, which takes them. <see cref="PlayerNameService.SanitizeKnownName"/> answers
    /// from the same rule.
    /// </summary>
    public static class PlayerNameRules
    {
        /// <summary>Strips color tokens and control characters, trims, and collapses repeated spaces; a blank name is empty.</summary>
        public static string SanitizeKnownName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            var strippedName = UtilPlugin.StripColors(name).Trim();
            var builder = new StringBuilder();

            foreach (var character in strippedName)
            {
                if (char.IsControl(character))
                    continue;

                builder.Append(character);
            }

            var sanitizedName = builder.ToString().Trim();

            while (sanitizedName.Contains("  "))
            {
                sanitizedName = sanitizedName.Replace("  ", " ");
            }

            return sanitizedName;
        }
    }
}
