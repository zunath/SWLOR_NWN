using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature;

/// <summary>
/// Automatically maps eligible one-handed melee combat animations to the stock two-handed clips
/// when Doublehand is owned and the offhand is empty. This is purely cosmetic: it does not
/// change weapon classification, damage, equipment rules or perk behavior.
/// </summary>
public static class Grip
{
    private const string ModeVariable = "DOUBLEHAND_MODE";

    public static void Initialize(uint player)
    {
        if (!GetIsPC(player) || GetIsDM(player)) return;
        Refresh(player, true);
    }

    /// <summary>Refresh the mapping immediately after buying or refunding Doublehand.</summary>
    public static void OnDoublehandRankChanged(uint creature) => Refresh(creature, true);

    [NWNEventHandler(ScriptName.OnModuleRespawn)]
    public static void OnRespawn() => Refresh(GetLastRespawnButtonPresser(), true);

    /// <summary>
    /// Syncs the Doublehand style on login, equipment changes and queued attack release.
    /// Only swing aliases owned by an active queued ability are deferred.
    /// No activation/deactivation animation is played.
    /// </summary>
    internal static void Refresh(uint creature, bool forceRefresh = false)
    {
        if (!GetIsObjectValid(creature)) return;
        var right = GetItemInSlot(InventorySlot.RightHand, creature);
        var left = GetItemInSlot(InventorySlot.LeftHand, creature);
        // Ordinary NPC perk lookup defaults to the maximum rank. Only use it for PCs;
        // a non-PC must explicitly possess the Doublehand trait to receive this style.
        var doublehandLevel = GetIsPC(creature) && !GetIsDM(creature) && !GetIsDMPossessed(creature)
            ? Perk.GetPerkLevel(creature, PerkType.Doublehand)
            : GetHasFeat(FeatType.DoublehandTrait, creature) ? 1 : 0;
        var desired = GetMode(doublehandLevel,
            GetIsObjectValid(right) ? GetBaseItemType(right) : null,
            GetIsObjectValid(left) && left != right);
        var applied = GetLocalInt(creature, ModeVariable);
        var queuedSwingKeys = QueuedAttackAnimation.GetActiveSwingKeys(creature);

        ApplyTransition(desired, applied, forceRefresh, (source, replacement) =>
        {
            if (!queuedSwingKeys.Contains(source))
                ReplaceObjectAnimation(creature, source, replacement);
        });
        SetLocalInt(creature, ModeVariable, desired);
    }

    /// <summary>Only Doublehand I-III with an eligible one-handed blade and empty offhand enables 2H.</summary>
    public static int GetMode(int doublehandLevel, BaseItem? rightHand, bool hasOffhand) =>
        doublehandLevel <= 0 || hasOffhand ? 0 : rightHand switch
        {
            BaseItem.Lightsaber or BaseItem.Electroblade or
            BaseItem.Longsword => 1,
            _ => 0
        };

    public static ImmutableList<string> CombatSuffixes { get; } = ImmutableList.Create(
        "slashl", "slashr", "slasho", "stab", "closeh", "closel", "reach",
        "readyl", "readyr", "parryl", "parryr");

    private static readonly ImmutableArray<string> OneHandedAnimationSources = ImmutableArray.Create("1h", "2w");

    /// <summary>
    /// Changes ready, parry and ordinary attack clips from 1h/2w to the corresponding
    /// stock 2h animation.
    /// Disabling removes only the owned mappings; it never touches dodges,
    /// plpause1, weapon holds, emotes or actual two-handed weapon styles.
    /// </summary>
    public static void ApplyTransition(int desired, int applied, bool forceRefresh, Action<string, string> replace)
    {
        if (applied == 1 && desired != 1)
            foreach (var source in OneHandedAnimationSources)
                foreach (var suffix in CombatSuffixes)
                    replace(source + suffix, "");

        if (desired == 1 && (applied != 1 || forceRefresh))
            foreach (var source in OneHandedAnimationSources)
                foreach (var suffix in CombatSuffixes)
                    replace(source + suffix, "2h" + suffix);
    }
}
