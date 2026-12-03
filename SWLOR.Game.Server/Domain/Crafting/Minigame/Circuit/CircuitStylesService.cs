using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// The crafter's Circuit styles: which they own, which is active and how the craft window switches between them. A style is a
/// status effect that carries the style's stat adjustments, so at most one is active and the engine reads it like any other stat.
/// The selection is also kept on the player record (<see cref="CraftingStyleSelection"/>), which applies the effect again after a
/// death or a login.
/// </summary>
public class CircuitStylesService : ICircuitStylesService
{
    private readonly ICraftStyleEffectsService _craftStyleEffects;
    private readonly IPerkService _perk;
    private readonly IStatusEffectService _statusEffect;
    private readonly IStatusEffectApplicationService _statusEffectApplication;

    public CircuitStylesService(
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

    private static readonly ImmutableList<CircuitStyle> AllItems = ImmutableList.Create<CircuitStyle>(CircuitStyle.Overclock, CircuitStyle.SafeMode);

    /// <summary>Every style, in the order the window lists them.</summary>
    public static IReadOnlyList<CircuitStyle> All => AllItems;

    /// <summary>The skill whose craft window offers these styles.</summary>
    public const SkillType Skill = SkillType.Engineering;

    /// <summary>The styles as <see cref="CraftingStyleSelection"/> knows them.</summary>
    public static IReadOnlyList<CraftingStyleDefinition> Definitions =>
        All.Select(style => new CraftingStyleDefinition(Skill, PerkOf(style), StatusEffectKeyOf(style))).ToList();

    private static readonly FrozenDictionary<CircuitStyle, FrozenDictionary<StatType, int>> StyleStats =
        new Dictionary<CircuitStyle, FrozenDictionary<StatType, int>>
        {
            [CircuitStyle.Overclock] = new Dictionary<StatType, int>
            {
                [StatType.CircuitExtraLoadPerBuildAction] = CircuitPerkRules.OverclockExtraLoad
            }.ToFrozenDictionary(),
            [CircuitStyle.SafeMode] = new Dictionary<StatType, int>
            {
                [StatType.CircuitOverloadGrace] = CircuitPerkRules.SafeModeOverloadGrace,
                [StatType.CircuitLoadBoostPercent] = CircuitPerkRules.SafeModeLoadBoostPercent
            }.ToFrozenDictionary()
        }.ToFrozenDictionary();

    /// <summary>The stat adjustments a style's status effect carries.</summary>
    public static IReadOnlyDictionary<StatType, int> StatsOf(CircuitStyle style) =>
        StyleStats.TryGetValue(style, out var stats) ? stats : new Dictionary<StatType, int>();

    public static string Name(CircuitStyle style) => style switch
    {
        CircuitStyle.Overclock => "Overclock",
        CircuitStyle.SafeMode => "Safe Mode",
        _ => "None"
    };

    /// <summary>What the style does, as the window and the perk's description say it.</summary>
    public static string Description(CircuitStyle style) => style switch
    {
        CircuitStyle.Overclock =>
            $"Wire and Tune add {CircuitPerkRules.OverclockExtraLoad} extra Load.",
        CircuitStyle.SafeMode =>
            $"Actions cannot overload while Load is no more than {CircuitPerkRules.SafeModeOverloadGrace} over the line, and each Load point adds {-CircuitPerkRules.SafeModeLoadBoostPercent} fewer {CircuitPerkRules.PointWord(-CircuitPerkRules.SafeModeLoadBoostPercent)} of output.",
        _ => "No style: the Circuit plays by its usual rules."
    };

    public static PerkType PerkOf(CircuitStyle style) => style switch
    {
        CircuitStyle.Overclock => PerkType.OverclockStyle,
        CircuitStyle.SafeMode => PerkType.SafeModeStyle,
        _ => PerkType.Invalid
    };

    public static StatusEffectKey StatusEffectKeyOf(CircuitStyle style) => style switch
    {
        CircuitStyle.Overclock => StatusEffectKey.Overclock,
        CircuitStyle.SafeMode => StatusEffectKey.SafeMode,
        _ => StatusEffectKey.Invalid
    };

    private Type StatusEffectTypeOf(CircuitStyle style) => _statusEffect.GetStatusEffectType(StatusEffectKeyOf(style));

    public bool IsOwned(uint player, CircuitStyle style) =>
        style != CircuitStyle.None && _perk.GetPerkLevel(player, PerkOf(style)) > 0;

    /// <summary>The styles the player has bought.</summary>
    public IReadOnlyList<CircuitStyle> Owned(uint player) => All.Where(style => IsOwned(player, style)).ToList();

    /// <summary>The active style, or <see cref="CircuitStyle.None"/>.</summary>
    public CircuitStyle Active(uint player) =>
        All.FirstOrDefault(style => _statusEffect.HasEffect(StatusEffectTypeOf(style), player));

    /// <summary>
    /// Makes <paramref name="style"/> the only active style and records it as the crafter's selection. A style the player does not own,
    /// or <see cref="CircuitStyle.None"/>, clears them all.
    /// </summary>
    public void Select(uint player, CircuitStyle style)
    {
        if (!IsOwned(player, style))
            style = CircuitStyle.None;

        Remove(player, All.Where(other => other != style));

        if (style != CircuitStyle.None && !_statusEffect.HasEffect(StatusEffectTypeOf(style), player))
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

    private void Remove(uint player, IEnumerable<CircuitStyle> styles)
    {
        foreach (var style in styles.ToList())
        {
            if (_statusEffect.HasEffect(StatusEffectTypeOf(style), player))
                _statusEffect.RemoveStatusEffect(StatusEffectTypeOf(style), player);
        }
    }
}
