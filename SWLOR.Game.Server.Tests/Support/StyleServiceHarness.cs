#nullable enable
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The four services a style service takes (the selected style record, the perks, the status effects and their application),
/// scripted over a few collections a test sets and reads: the perk levels a player has, the style effects they hold, the effects
/// the service applied and removed, and the selections it recorded and cleared.
/// </summary>
public sealed class StyleServiceHarness
{
    private static readonly Dictionary<StatusEffectKey, Type> EffectTypes = new()
    {
        [StatusEffectKey.Overclock] = typeof(OverclockStatusEffect),
        [StatusEffectKey.SafeMode] = typeof(SafeModeStatusEffect),
        [StatusEffectKey.HotForging] = typeof(HotForgingStatusEffect),
        [StatusEffectKey.ColdWorking] = typeof(ColdWorkingStatusEffect),
        [StatusEffectKey.StripMining] = typeof(StripMiningStatusEffect),
        [StatusEffectKey.CarefulHands] = typeof(CarefulHandsStatusEffect)
    };

    /// <summary>The perk levels the player has; a perk that is not listed is level 0.</summary>
    public Dictionary<PerkType, int> PerkLevels { get; } = new();

    /// <summary>The style status effects the player holds.</summary>
    public HashSet<Type> Held { get; } = new();

    /// <summary>The effects applied, in order.</summary>
    public List<Type> Applied { get; } = new();

    /// <summary>The effects removed, in order.</summary>
    public List<Type> Removed { get; } = new();

    /// <summary>The selections recorded on the player record, in order.</summary>
    public List<(SkillType Skill, PerkType Perk)> Recorded { get; } = new();

    /// <summary>The selections forgotten because their perk was refunded, in order.</summary>
    public List<(SkillType Skill, PerkType Perk)> Cleared { get; } = new();

    /// <summary>The players whose selected styles were applied again, in order.</summary>
    public List<uint> Restored { get; } = new();

    public ICraftStyleEffectsService CraftStyleEffects { get; }

    public IPerkService Perk { get; }

    public IStatusEffectService StatusEffect { get; }

    public IStatusEffectApplicationService StatusEffectApplication { get; }

    public StyleServiceHarness()
    {
        CraftStyleEffects = ScriptedProxy.Create<ICraftStyleEffectsService>(out var craftStyleEffects);
        craftStyleEffects.On("Record", args =>
        {
            Recorded.Add(((SkillType)args[1]!, (PerkType)args[2]!));
            return null;
        });
        craftStyleEffects.On("Restore", args =>
        {
            Restored.Add((uint)args[0]!);
            return null;
        });
        craftStyleEffects.On("ClearIfSelected", args =>
        {
            Cleared.Add(((SkillType)args[1]!, (PerkType)args[2]!));
            return null;
        });

        Perk = ScriptedProxy.Create<IPerkService>(out var perk);
        perk.On("GetPerkLevel", args => PerkLevels.TryGetValue((PerkType)args[1]!, out var level) ? level : 0);

        StatusEffect = ScriptedProxy.Create<IStatusEffectService>(out var statusEffect);
        statusEffect.On("GetStatusEffectType", args => EffectTypes[(StatusEffectKey)args[0]!]);
        statusEffect.On("HasEffect", args => Held.Contains((Type)args[0]!));
        statusEffect.On("RemoveStatusEffect", args =>
        {
            Removed.Add((Type)args[0]!);
            Held.Remove((Type)args[0]!);
            return null;
        });

        StatusEffectApplication = ScriptedProxy.Create<IStatusEffectApplicationService>(out var application);
        application.On("ApplyPermanentStatusEffect", args =>
        {
            Applied.Add((Type)args[0]!);
            Held.Add((Type)args[0]!);
            return null;
        });
    }

    /// <summary>The status effect class a key stands for in this harness.</summary>
    public static Type EffectOf(StatusEffectKey key) => EffectTypes[key];
}
