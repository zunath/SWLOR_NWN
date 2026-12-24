using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service.AbilityService;

public class AbilityIncapacitationPolicyTests
{
    [TestCase(EffectTypeScript.Dazed)]
    [TestCase(EffectTypeScript.Stunned)]
    [TestCase(EffectTypeScript.Sleep)]
    [TestCase(EffectTypeScript.Paralyze)]
    [TestCase(EffectTypeScript.CutsceneParalyze)]
    [TestCase(EffectTypeScript.Petrify)]
    [TestCase(EffectTypeScript.Knockdown)]
    public void IncapacitatingNativeEffects_BlockAbilityUse(EffectTypeScript effectType)
    {
        AbilityIncapacitationPolicy.BlocksAbilityUse(effectType).Should().BeTrue();
        // Quick cast must never offer an ability the gate would then refuse.
        QuickCastPolicy.BlocksCasting(effectType).Should().BeTrue();
    }

    [TestCase(EffectTypeScript.Confused)]
    [TestCase(EffectTypeScript.Frightened)]
    [TestCase(EffectTypeScript.Slow)]
    [TestCase(EffectTypeScript.Entangle)]
    [TestCase(EffectTypeScript.CutsceneImmobilize)]
    [TestCase(EffectTypeScript.MovementSpeedDecrease)]
    [TestCase(EffectTypeScript.Blindness)]
    [TestCase(EffectTypeScript.Invalideffect)]
    public void EffectsThatLeaveTheCreatureActing_DoNotBlockAbilityUse(EffectTypeScript effectType) =>
        AbilityIncapacitationPolicy.BlocksAbilityUse(effectType).Should().BeFalse();

    [Test]
    public void DazedStunnedAndKnockdownStatuses_AreIncapacitating()
    {
        // Ability.IsIncapacitated also checks this category, so a status the engine's native effect
        // missed (immunity) still stops abilities.
        new DazedStatusEffect().Categories.Should().HaveFlag(StatusEffectCategory.Incapacitating);
        new StunnedStatusEffect().Categories.Should().HaveFlag(StatusEffectCategory.Incapacitating);
        new KnockdownStatusEffect().Categories.Should().HaveFlag(StatusEffectCategory.Incapacitating);
    }
}
