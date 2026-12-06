namespace SWLOR.Game.Server.Domain.Character;

/// <summary>
/// The text that tells a player one of their toggles (an aura or a stance) ended, either because they switched it off or
/// because activating another toggle replaced it. Both cases share the same "deactivated" line so players with several
/// toggles active can see which one ended. Sending it goes through <see cref="IStatusEffectApplicationService"/>
/// (<c>SendAuraDeactivationNotice</c>, <c>SendStanceDeactivationNotice</c>, <c>ReplaceStances</c>).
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
}
