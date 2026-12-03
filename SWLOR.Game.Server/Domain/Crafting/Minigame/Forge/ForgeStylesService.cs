using System.Collections.Frozen;
using System.Collections.Immutable;
using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The crafter's Plasma Forge styles: which they own, which is active and how the Plasma Forge window switches between them.
/// Smithery is not split by activity, so a crafter may own both and toggles in the window. A style is a status effect that carries
/// the style's stat adjustments, so at most one is active and the engine reads it like any other stat. The selection is also kept
/// on the player record (<see cref="CraftingStyleSelection"/>), which applies the effect again after a death or a login.
/// </summary>
public class ForgeStylesService : IForgeStylesService
{
    private readonly ICraftStyleEffectsService _craftStyleEffects;
    private readonly IPerkService _perk;
    private readonly IStatusEffectService _statusEffect;
    private readonly IStatusEffectApplicationService _statusEffectApplication;

    public ForgeStylesService(
        ICraftStyleEffectsService craftStyleEffects,
        IPerkService perk,
        IStatusEffectService statusEffect,
        IStatusEffectApplicationService statusEffectApplication)
    {
        _craftStyleEffects = craftStyleEffects;
        _perk = perk;
        _statusEffect = statusEffect;
        _statusEffectApplication = statusEffectApplication;
    }

    private static readonly ImmutableList<ForgeStyle> AllItems = ImmutableList.Create<ForgeStyle>(ForgeStyle.HotForging, ForgeStyle.ColdWorking);

    /// <summary>Every style, in the order the window lists them.</summary>
    public static IReadOnlyList<ForgeStyle> All => AllItems;

    /// <summary>The skill whose craft window offers these styles.</summary>
    public const SkillType Skill = SkillType.Smithery;

    /// <summary>The styles as <see cref="CraftingStyleSelection"/> knows them.</summary>
    public static IReadOnlyList<CraftingStyleDefinition> Definitions =>
        All.Select(style => new CraftingStyleDefinition(Skill, PerkOf(style), StatusEffectKeyOf(style))).ToList();

    private static readonly FrozenDictionary<ForgeStyle, FrozenDictionary<StatType, int>> StyleStats =
        new Dictionary<ForgeStyle, FrozenDictionary<StatType, int>>
        {
            [ForgeStyle.HotForging] = Stats(
                ForgePerkRules.HotForgingRangeShift, ForgePerkRules.HotForgingPressPercent, ForgePerkRules.HotForgingHonePercent),
            [ForgeStyle.ColdWorking] = Stats(
                ForgePerkRules.ColdWorkingRangeShift, ForgePerkRules.ColdWorkingPressPercent, ForgePerkRules.ColdWorkingHonePercent)
        }.ToFrozenDictionary();

    /// <summary>The stat adjustments of a style with the given range shift and Hydro-Press and Vibro-Hone percents; a zero grants nothing.</summary>
    private static FrozenDictionary<StatType, int> Stats(int rangeShift, int pressPercent, int honePercent)
    {
        var stats = new Dictionary<StatType, int>();
        if (rangeShift != 0)
            stats[StatType.ForgeRangeShift] = rangeShift;
        if (pressPercent != 0)
            stats[StatType.ForgePressOutputPercent] = pressPercent;
        if (honePercent != 0)
            stats[StatType.ForgeHoneOutputPercent] = honePercent;

        return stats.ToFrozenDictionary();
    }

    /// <summary>The stat adjustments a style's status effect carries.</summary>
    public static IReadOnlyDictionary<StatType, int> StatsOf(ForgeStyle style) =>
        StyleStats.TryGetValue(style, out var stats) ? stats : new Dictionary<StatType, int>();

    public static string Name(ForgeStyle style) => style switch
    {
        ForgeStyle.HotForging => "Hot Forging",
        ForgeStyle.ColdWorking => "Cold Working",
        _ => "None"
    };

    /// <summary>What the style does, as the window and the perk's description say it.</summary>
    public static string Description(ForgeStyle style) => style switch
    {
        ForgeStyle.HotForging =>
            Describe(ForgePerkRules.HotForgingRangeShift, ForgePerkRules.HotForgingPressPercent, ForgePerkRules.HotForgingHonePercent),
        ForgeStyle.ColdWorking =>
            Describe(ForgePerkRules.ColdWorkingRangeShift, ForgePerkRules.ColdWorkingPressPercent, ForgePerkRules.ColdWorkingHonePercent),
        _ => "No style: the Plasma Forge plays by its usual rules."
    };

    /// <summary>
    /// A style in words: the range move first, then the Hydro-Press and Vibro-Hone changes, leaving out whatever is zero, such as
    /// "The working range moves down 5 Thermal. Vibro-Hone gains 5% more Finish."
    /// </summary>
    public static string Describe(int rangeShift, int pressPercent, int honePercent)
    {
        var changes = new List<string>();
        if (pressPercent != 0)
            changes.Add($"Hydro-Press gains {Math.Abs(pressPercent)}% {(pressPercent > 0 ? "more" : "less")} Shape");
        if (honePercent != 0)
            changes.Add($"Vibro-Hone gains {Math.Abs(honePercent)}% {(honePercent > 0 ? "more" : "less")} Finish");

        var sentences = new List<string>();
        if (rangeShift != 0)
            sentences.Add($"The working range moves {(rangeShift > 0 ? "up" : "down")} {Math.Abs(rangeShift)} Thermal.");
        if (changes.Count > 0)
            sentences.Add(string.Join(" and ", changes) + ".");

        return string.Join(" ", sentences);
    }

    public static PerkType PerkOf(ForgeStyle style) => style switch
    {
        ForgeStyle.HotForging => PerkType.HotForgingStyle,
        ForgeStyle.ColdWorking => PerkType.ColdWorkingStyle,
        _ => PerkType.Invalid
    };

    public static StatusEffectKey StatusEffectKeyOf(ForgeStyle style) => style switch
    {
        ForgeStyle.HotForging => StatusEffectKey.HotForging,
        ForgeStyle.ColdWorking => StatusEffectKey.ColdWorking,
        _ => StatusEffectKey.Invalid
    };

    private Type StatusEffectTypeOf(ForgeStyle style) => _statusEffect.GetStatusEffectType(StatusEffectKeyOf(style));

    public bool IsOwned(uint player, ForgeStyle style) =>
        style != ForgeStyle.None && _perk.GetPerkLevel(player, PerkOf(style)) > 0;

    /// <summary>The styles the player has bought.</summary>
    public IReadOnlyList<ForgeStyle> Owned(uint player) => All.Where(style => IsOwned(player, style)).ToList();

    /// <summary>The active style, or <see cref="ForgeStyle.None"/>.</summary>
    public ForgeStyle Active(uint player) =>
        All.FirstOrDefault(style => _statusEffect.HasEffect(StatusEffectTypeOf(style), player));

    /// <summary>
    /// Makes <paramref name="style"/> the only active style and records it as the crafter's selection. A style the player does not own,
    /// or <see cref="ForgeStyle.None"/>, clears them all.
    /// </summary>
    public void Select(uint player, ForgeStyle style)
    {
        if (!IsOwned(player, style))
            style = ForgeStyle.None;

        Remove(player, All.Where(other => other != style));

        if (style != ForgeStyle.None && !_statusEffect.HasEffect(StatusEffectTypeOf(style), player))
            _statusEffectApplication.ApplyPermanentStatusEffect(StatusEffectTypeOf(style), player, player);

        _craftStyleEffects.Record(player, Skill, PerkOf(style));
    }

    /// <summary>Removes an active style the player no longer owns, such as after refunding its perk, and forgets it as their selection.</summary>
    public void RemoveUnowned(uint player)
    {
        var unowned = All.Where(style => !IsOwned(player, style)).ToList();
        Remove(player, unowned);

        foreach (var style in unowned)
            _craftStyleEffects.ClearIfSelected(player, Skill, PerkOf(style));
    }

    /// <inheritdoc />
    public void Restore(uint player) => _craftStyleEffects.Restore(player);

    private void Remove(uint player, IEnumerable<ForgeStyle> styles)
    {
        foreach (var style in styles.ToList())
        {
            if (_statusEffect.HasEffect(StatusEffectTypeOf(style), player))
                _statusEffect.RemoveStatusEffect(StatusEffectTypeOf(style), player);
        }
    }
}
