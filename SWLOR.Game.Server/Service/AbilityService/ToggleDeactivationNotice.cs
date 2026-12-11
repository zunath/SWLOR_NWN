using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AbilityService
{
    /// <summary>
    /// Tells a player that one of their toggles (an aura or a stance) ended, either because they
    /// switched it off or because activating another toggle replaced it. Both cases share the same
    /// "deactivated" line so players with several toggles active can see which one ended.
    /// </summary>
    public static class ToggleDeactivationNotice
    {
        public static string BuildAuraMessage(string auraName, string replacementName = null)
        {
            return string.IsNullOrEmpty(replacementName)
                ? $"Aura '{auraName}' deactivated."
                : $"Aura '{auraName}' deactivated (replaced by '{replacementName}').";
        }

        public static string BuildStanceMessage(string stanceName, string replacementName = null)
        {
            return string.IsNullOrEmpty(replacementName)
                ? $"{stanceName} deactivated."
                : $"{stanceName} deactivated (replaced by {replacementName}).";
        }

        public static void SendAura(uint player, Type auraType, Type replacementType = null)
        {
            var replacementName = replacementType == null
                ? null
                : StatusEffect.GetStatusEffectName(replacementType);
            SendMessageToPC(player, ColorToken.Red(BuildAuraMessage(StatusEffect.GetStatusEffectName(auraType), replacementName)));
        }

        /// <summary>
        /// Tells <paramref name="player"/> that a stance ended. The stances are named as they show on
        /// <paramref name="holder"/> (the player unless given): a ship names its piloting stances.
        /// </summary>
        public static void SendStance(uint player, Type stanceType, Type replacementType = null, uint holder = OBJECT_INVALID)
        {
            var namedOn = holder == OBJECT_INVALID ? player : holder;
            var replacementName = replacementType == null
                ? null
                : StatusEffect.GetStatusEffectName(namedOn, replacementType);
            SendMessageToPC(player, BuildStanceMessage(StatusEffect.GetStatusEffectName(namedOn, stanceType), replacementName));
        }

        /// <summary>
        /// Ends every other stance on <paramref name="player"/> before <paramref name="newStanceType"/>
        /// is applied, and names each stance that ended.
        /// </summary>
        public static void ReplaceStances(uint player, Type newStanceType)
        {
            ReplaceStances(player, newStanceType, player);
        }

        /// <summary>
        /// Ends every other stance on <paramref name="holder"/> before <paramref name="newStanceType"/> is applied,
        /// and names each stance that ended to <paramref name="recipient"/>: the crew member whose station stance sits on the ship.
        /// </summary>
        public static void ReplaceStances(uint holder, Type newStanceType, uint recipient)
        {
            foreach (var replacedType in StatusEffect.RemoveOtherStanceStatuses(holder, newStanceType))
                SendStance(recipient, replacedType, newStanceType, holder);
        }
    }
}
