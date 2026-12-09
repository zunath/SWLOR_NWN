using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using static SWLOR.Game.Server.Tests.Domain.Character.TemporaryHitPointWorld;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// Granting, replacing and removing keyed temporary hit point pools: what is granted under the 50 percent cap and the engine's
/// reported hit point limit, and what a grant records about its key, source and owner.
/// </summary>
[TestFixture]
public class TemporaryHitPointGrantTests
{
    private TemporaryHitPointWorld _world = null!;

    private ITemporaryHitPointEffectsService TemporaryHitPointEffects => _world.TemporaryHitPointEffects;

    [SetUp]
    public void SetUp() => _world = new TemporaryHitPointWorld();

    [TearDown]
    public void TearDown() => _world.Dispose();

    [Test]
    public void AGrantIsTaggedWithItsKeyAndRememberedAsTheLatestGrant()
    {
        var granted = TemporaryHitPointEffects.ApplyFlat(Target, "Shield", 200, 60f);

        granted.Should().Be(200);
        _world.Effects(Target).Should().ContainSingle().Which.Should().Be(("TEMPORARY_HP_Shield", 200, 60f));
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "Shield").Should().Be(200);
        TemporaryHitPointEffectsService.GetGrantGeneration(Target, "Shield").Should().Be(1);
        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(200);
    }

    [Test]
    public void PoolsFromDifferentKeysStackAndTheSameKeyReplacesItself()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 200, 60f);
        TemporaryHitPointEffects.ApplyFlat(Target, "B", 150, 60f);
        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(350);
        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(200);
        TemporaryHitPointEffectsService.GetRemaining(Target, "B").Should().Be(150);

        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(100, "a recast replaces the pool instead of adding to it");
        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(250);
        TemporaryHitPointEffectsService.GetGrantGeneration(Target, "A").Should().Be(2);
        TemporaryHitPointEffectsService.GetGrantGeneration(Target, "B").Should().Be(1);
    }

    [Test]
    public void TheTotalOfAllPoolsIsCappedAtHalfOfMaximumHitPoints()
    {
        TemporaryHitPointEffectsService.GetMaximumTotal(Target).Should().Be(500);
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 400, 60f).Should().Be(400);

        TemporaryHitPointEffects.ApplyFlat(Target, "B", 300, 60f).Should().Be(100, "only 100 of room is left under the cap");
        TemporaryHitPointEffects.ApplyFlat(Target, "C", 50, 60f).Should().Be(0);

        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(500);
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "C").Should().Be(0, "a refused grant leaves no granted amount behind");
        _world.Effects(Target).Select(effect => effect.Tag).Should().NotContain("TEMPORARY_HP_C");
    }

    [Test]
    public void RecastingAPoolIsNotHeldBackByThePoolItReplaces()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 400, 60f);

        TemporaryHitPointEffects.ApplyFlat(Target, "A", 450, 60f).Should().Be(450);

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(450);
    }

    [Test]
    public void AGrantIsTrimmedToTheRoomLeftBeforeTheReportedHitPointLimit()
    {
        _world.SetHitPoints(Target, 32000);

        var granted = TemporaryHitPointEffects.ApplyFlat(Target, "Huge", 5000, 60f);

        granted.Should().Be(767, "32,767 less the 32,000 hit points");
        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(767);
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "Huge").Should().Be(767);
    }

    [Test]
    public void ACreatureAtTheLimitGetsNothing()
    {
        _world.SetHitPoints(Target, 32767);

        TemporaryHitPointEffects.ApplyFlat(Target, "Huge", 100, 60f).Should().Be(0);

        _world.Effects(Target).Should().BeEmpty();
    }

    [Test]
    public void ACreatureHealedAboveItsMaximumIsMeasuredFromItsCurrentHitPoints()
    {
        _world.SetHitPoints(Target, 1000, current: 2000);

        TemporaryHitPointEffects.GetCapacity(Target).Should().Be(30767);
    }

    [Test]
    public void ThePoolsTheEngineHasNotReleasedYetStillTakeUpRoom()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);
        TemporaryHitPointEffects.Remove(Target, "A");

        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(0);
        TemporaryHitPointEffects.GetCapacity(Target).Should().Be(31667, "the engine still holds the removed 100 until the frame ends");

        _world.EndFrame();

        TemporaryHitPointEffects.GetCapacity(Target).Should().Be(31767);
    }

    [Test]
    public void TheEngineTotalIsReadThroughTheSixteenBitWrap()
    {
        _world.SetHitPoints(Target, 20000);
        _world.SetEngineTotal(Target, 13000);

        TemporaryHitPointEffects.GetCapacity(Target).Should().Be(0, "20,000 and 13,000 report as a negative 16-bit value");
    }

    [Test]
    public void AVitalityPenaltyHoldsBackRoomForTheHitPointsItWillRestore()
    {
        _world.SetHitPoints(Target, 1000, hitDice: 10);
        _world.AddStatusEffect(new VitalityPenaltyStatusEffect(-4));

        TemporaryHitPointEffects.GetCapacity(Target).Should().Be(31747, "10 hit dice times 2 for a penalty of 4");
    }

    [Test]
    public void AVitalityBonusHoldsNothingBack()
    {
        _world.AddStatusEffect(new VitalityPenaltyStatusEffect(5));

        TemporaryHitPointEffects.GetCapacity(Target).Should().Be(31767);
    }

    [Test]
    public void FlatPlusPercentAddsThePercentOfMaximumHitPointsToTheFlatAmount()
    {
        TemporaryHitPointEffects.ApplyFlatPlusPercent(Target, "Mixed", 50, 10, 60f).Should().Be(150);

        TemporaryHitPointEffectsService.GetRemaining(Target, "Mixed").Should().Be(150);
    }

    [Test]
    public void FlatPlusPercentGrantsAtLeastOne()
    {
        TemporaryHitPointEffects.ApplyFlatPlusPercent(Target, "Mixed", -500, 0, 60f).Should().Be(1);
    }

    [Test]
    public void RemainingCountsOnlyTemporaryHitPointEffectsAndNeverNegatively()
    {
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "TEMPORARY_HP_A", 40, 10f);
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "TEMPORARY_HP_B", -5, 10f);
        _world.AddEffect(Target, EffectTypeScript.RunScript, "TEMPORARY_HP_A", 99, 10f);

        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(40);
        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(40);
        TemporaryHitPointEffectsService.GetRemaining(Target, "B").Should().Be(0);
    }

    [Test]
    public void AGrantWithoutAKeyIsRefused()
    {
        foreach (var key in new[] { null!, string.Empty, "  " })
        {
            var apply = () => TemporaryHitPointEffects.ApplyFlat(Target, key, 100, 60f);
            apply.Should().Throw<ArgumentException>().WithMessage("*ability key*");
        }

        var remove = () => TemporaryHitPointEffects.Remove(Target, " ");
        remove.Should().Throw<ArgumentException>();
        var remaining = () => TemporaryHitPointEffectsService.GetRemaining(Target, string.Empty);
        remaining.Should().Throw<ArgumentException>();
        var active = () => TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, string.Empty, Source);
        active.Should().Throw<ArgumentException>();
    }

    [Test]
    public void TheGrantersPoolIsActiveOnlyWhileItsNativeEffectExists()
    {
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "Barrier", 100, 60f).Should().Be(100);

        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "Barrier", Source).Should().BeTrue();
        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "Barrier", Bystander).Should().BeFalse();
        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "Barrier", SWLOR.NWN.API.NWScript.NWScript.OBJECT_INVALID).Should().BeFalse();

        _world.StripEffects(Target, "TEMPORARY_HP_Barrier");

        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "Barrier", Source).Should().BeFalse("the pool was used up");
    }

    [Test]
    public void ARecastWithoutASourceForgetsTheEarlierSource()
    {
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "Barrier", 100, 60f);

        TemporaryHitPointEffects.ApplyFlat(Target, "Barrier", 100, 60f);

        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "Barrier", Source).Should().BeFalse();
    }

    [Test]
    public void ARefusedGrantRecordsNoSource()
    {
        _world.SetHitPoints(Target, 32767);

        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "Barrier", 100, 60f).Should().Be(0);

        _world.Locals.Has(Target, "TEMPORARY_HP_Barrier_SOURCE").Should().BeFalse();
    }

    [Test]
    public void AnOwnedPoolIsRemovedOnlyByItsLatestOwner()
    {
        TemporaryHitPointEffects.ApplyFlatOwned(Target, "Aura", 100, 60f, "first").Should().Be(100);

        TemporaryHitPointEffects.RemoveIfCurrent(Target, "Aura", "second");
        TemporaryHitPointEffectsService.GetRemaining(Target, "Aura").Should().Be(100);

        TemporaryHitPointEffects.ApplyFlatOwned(Target, "Aura", 80, 60f, "second");
        TemporaryHitPointEffects.RemoveIfCurrent(Target, "Aura", "first");
        TemporaryHitPointEffectsService.GetRemaining(Target, "Aura").Should().Be(80, "the older owner no longer owns the pool");

        TemporaryHitPointEffects.RemoveIfCurrent(Target, "Aura", "second");
        TemporaryHitPointEffectsService.GetRemaining(Target, "Aura").Should().Be(0);
    }

    [Test]
    public void AnOwnedGrantThatFitsNothingLeavesNoOwner()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "Fill", 500, 60f);

        TemporaryHitPointEffects.ApplyFlatOwned(Target, "Aura", 100, 60f, "second").Should().Be(0);

        _world.Locals.Has(Target, "TEMPORARY_HP_Aura_OWNER").Should().BeFalse();
    }

    [Test]
    public void AnOwnedGrantReplacesTheSourceOfTheKey()
    {
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "Aura", 100, 60f);

        TemporaryHitPointEffects.ApplyFlatOwned(Target, "Aura", 100, 60f, "owner");

        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "Aura", Source).Should().BeFalse();
    }

    [Test]
    public void OwnedPoolsNeedAnOwner()
    {
        var apply = () => TemporaryHitPointEffects.ApplyFlatOwned(Target, "Aura", 100, 60f, " ");
        apply.Should().Throw<ArgumentException>().WithMessage("*status-effect owner*");
        var remove = () => TemporaryHitPointEffects.RemoveIfCurrent(Target, "Aura", string.Empty);
        remove.Should().Throw<ArgumentException>();
    }

    [Test]
    public void RemovingAPoolClearsItsMarksAndBarrierGlow()
    {
        TemporaryHitPointEffects.ApplyFlatWithBarrierVisual(Target, "Shield", 100, 30f);
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "Shield", 100, 30f);
        _world.Locals.Has(Target, "TEMPORARY_HP_Shield_GRANTED").Should().BeTrue();

        TemporaryHitPointEffects.Remove(Target, "Shield");

        _world.Effects(Target).Should().BeEmpty();
        _world.Locals.Has(Target, "TEMPORARY_HP_Shield_GRANTED").Should().BeFalse();
        _world.Locals.Has(Target, "TEMPORARY_HP_Shield_SOURCE").Should().BeFalse();
        TemporaryHitPointEffectsService.GetGrantGeneration(Target, "Shield").Should().Be(3, "two grants and the removal");
    }

    [Test]
    public void ABarrierGrantAddsOneGlowThatARecastRefreshes()
    {
        TemporaryHitPointEffects.ApplyFlatWithBarrierVisual(Target, "Shield", 100, 30f).Should().Be(100);
        TemporaryHitPointEffects.ApplyFlatWithBarrierVisual(Target, "Shield", 120, 30f).Should().Be(120);

        _world.Effects(Target).Select(effect => effect.Tag).Should()
            .BeEquivalentTo("TEMPORARY_HP_Shield", "TEMPORARY_HP_Shield_BARRIER_VFX");
    }

    [Test]
    public void ABarrierGrantThatFitsNothingShowsNoGlow()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "Fill", 500, 60f);

        TemporaryHitPointEffects.ApplyFlatWithBarrierVisual(Target, "Shield", 100, 30f).Should().Be(0);

        _world.Effects(Target).Select(effect => effect.Tag).Should().NotContain("TEMPORARY_HP_Shield_BARRIER_VFX");
    }

    [Test]
    public void ABarrierGrantShowsNoGlowWithoutAVisualOrADuration()
    {
        TemporaryHitPointEffects.ApplyFlatWithBarrierVisual(Target, "None", 100, 30f, VisualEffect.None);
        TemporaryHitPointEffects.ApplyFlatWithBarrierVisual(Target, "Instant", 100, 0f);

        _world.Effects(Target).Select(effect => effect.Tag).Should()
            .BeEquivalentTo("TEMPORARY_HP_None", "TEMPORARY_HP_Instant");
    }

    [TestCase("TEMPORARY_HP_Shield", "Shield")]
    [TestCase("OTHER_TAG", "OTHER_TAG")]
    [TestCase(null, null)]
    public void TheKeyIsReadBackFromAnEffectTag(string? tag, string? expected)
    {
        TemporaryHitPointEffectsService.GetEffectKey(tag!).Should().Be(expected);
    }

    [Test]
    public void AGrantIsRecordedWhenTheCombatRecorderIsOn()
    {
        _world.Recording = true;

        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "Shield", 200, 45f);

        _world.Records.Should().Equal($"Removing {Target}", $"Granted {Source} {Target} Shield 200 45");
    }

    [Test]
    public void AGrantIsNotRecordedWhenTheCombatRecorderIsOff()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "Shield", 200, 45f);
        TemporaryHitPointEffects.Remove(Target, "Shield");

        _world.Records.Should().BeEmpty();
    }

    [Test]
    public void RemovingAPoolIsRecordedWhenTheCombatRecorderIsOn()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "Shield", 200, 45f);
        _world.Recording = true;

        TemporaryHitPointEffects.Remove(Target, "Shield");

        _world.Records.Should().Equal($"Removing {Target}");
    }
}
