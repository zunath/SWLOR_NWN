using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Tests.Domain.Character.TemporaryHitPointWorld;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// A pool replaced in the frame it was granted cannot take back the room the engine has not released yet, so the part that does
/// not fit waits in a pending marker and lands once the engine lets go, unless a later grant, the cap or a dispel changes that.
/// </summary>
[TestFixture]
public class TemporaryHitPointDeferredGrantTests
{
    private TemporaryHitPointWorld _world = null!;

    private ITemporaryHitPointEffectsService TemporaryHitPointEffects => _world.TemporaryHitPointEffects;

    [SetUp]
    public void SetUp()
    {
        _world = new TemporaryHitPointWorld();
        // 12,767 of room under the engine limit and a cap of 10,000.
        _world.SetHitPoints(Target, 20000);
    }

    [TearDown]
    public void TearDown() => _world.Dispose();

    private int Replace(float duration = 60f)
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, 60f).Should().Be(9000);
        return TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, duration);
    }

    [Test]
    public void ARecastKeepsThePartTheEngineCannotHoldYetPending()
    {
        Replace().Should().Be(9000, "the whole recast is promised");

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(3767, "only the room the engine has released is filled now");
        _world.Effects(Target).Should().Contain(("TEMPORARY_HP_A_PENDING", 0, 60f));
        _world.Locals.Int(Target, "TEMPORARY_HP_A_DEFERRED").Should().Be(5233);
        _world.Locals.Int(Target, "TEMPORARY_HP_DEFERRED_TOTAL").Should().Be(5233);
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "A").Should().Be(9000);
    }

    [Test]
    public void ThePendingPartLandsOnceTheEngineReleasesItsRoom()
    {
        Replace();
        _world.EndFrame();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(9000);
        _world.Effects(Target).Select(effect => effect.Tag).Should().NotContain("TEMPORARY_HP_A_PENDING");
        _world.Locals.Has(Target, "TEMPORARY_HP_A_DEFERRED").Should().BeFalse();
        _world.Locals.Has(Target, "TEMPORARY_HP_DEFERRED_TOTAL").Should().BeFalse();
    }

    [Test]
    public void ARecastTooShortToWaitIsGrantedOnlyWhatFitsNow()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, 60f);

        TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, 0.1f).Should().Be(3767);

        _world.Effects(Target).Select(effect => effect.Tag).Should().NotContain("TEMPORARY_HP_A_PENDING");
        _world.Locals.Has(Target, "TEMPORARY_HP_A_DEFERRED").Should().BeFalse();
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "A").Should().Be(3767);
    }

    [Test]
    public void ALaterGrantOfTheKeyCancelsThePendingPartOfTheEarlierOne()
    {
        Replace();
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, 60f);
        _world.EndFrame();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(9000, "the stale pending part must not land on top of the new grant");
        _world.Locals.Has(Target, "TEMPORARY_HP_A_DEFERRED").Should().BeFalse();
        _world.Locals.Has(Target, "TEMPORARY_HP_DEFERRED_TOTAL").Should().BeFalse();
    }

    [Test]
    public void ARemovedKeyNeverReceivesItsPendingPart()
    {
        Replace();

        TemporaryHitPointEffects.Remove(Target, "A");
        _world.EndFrame();
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(0);
        _world.Effects(Target).Should().BeEmpty();
        _world.Locals.Has(Target, "TEMPORARY_HP_DEFERRED_TOTAL").Should().BeFalse();
    }

    [Test]
    public void PendingRoomIsReservedAgainstOtherGrants()
    {
        Replace();

        // The cap is 10,000 and 3,767 landed plus 5,233 reserved, so only 1,000 is left for another key.
        TemporaryHitPointEffects.ApplyFlat(Target, "B", 4000, 60f).Should().Be(1000);
    }

    [Test]
    public void ReleasingOnePendingPartKeepsTheRoomReservedForAnother()
    {
        Replace();
        TemporaryHitPointEffects.ApplyFlat(Target, "B", 4000, 60f).Should().Be(1000);
        _world.Locals.Int(Target, "TEMPORARY_HP_DEFERRED_TOTAL").Should().Be(6233);

        TemporaryHitPointEffects.Remove(Target, "A");

        _world.Locals.Int(Target, "TEMPORARY_HP_DEFERRED_TOTAL").Should().Be(1000);
        _world.Locals.Has(Target, "TEMPORARY_HP_A_DEFERRED").Should().BeFalse();
    }

    [Test]
    public void APendingPartWaitsAgainWhileTheEngineStillHoldsTheOldPool()
    {
        Replace();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(3767, "the engine has not released anything yet");
        _world.Locals.Int(Target, "TEMPORARY_HP_A_DEFERRED").Should().Be(5233, "the reservation is made again");
        _world.Effects(Target).Select(effect => effect.Tag).Should().Contain("TEMPORARY_HP_A_PENDING");
        _world.QueuedCommands.Should().BeGreaterThan(0);

        _world.EndFrame();
        _world.RunDelayed();
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(9000);
        _world.Locals.Has(Target, "TEMPORARY_HP_A_DEFERRED").Should().BeFalse();
    }

    [Test]
    public void APendingPartIsTrimmedWhenTheCapFellWhileItWaited()
    {
        var tracker = new PoolTrackerStatusEffect("A");
        _world.AddStatusEffect(tracker);
        _world.Recording = true;
        Replace();
        _world.Records.Clear();
        _world.SetHitPoints(Target, 10000);
        _world.EndFrame();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(5000, "the cap is now 5,000");
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "A").Should().Be(5000);
        _world.Records.Should().Equal($"Trimmed {Target} A 4000 5000");
        tracker.Trims.Should().Equal((Target, 5000));
    }

    [Test]
    public void APendingPartThatTheCapNoLongerAllowsLeavesNoPoolWhenNothingElseLanded()
    {
        var tracker = new PoolTrackerStatusEffect("A");
        _world.AddStatusEffect(tracker);
        Replace();
        _world.StripEffects(Target, "TEMPORARY_HP_A");
        _world.SetHitPoints(Target, 0);
        _world.EndFrame();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(0);
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "A").Should().Be(0);
        tracker.Trims.Should().Equal((Target, 0));
        _world.Effects(Target).Select(effect => effect.Tag).Should().NotContain("TEMPORARY_HP_A_PENDING");
    }

    [Test]
    public void APendingPartIsDroppedWhenItsMarkerWasDispelled()
    {
        Replace();
        _world.StripEffects(Target, "TEMPORARY_HP_A_PENDING");
        _world.EndFrame();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(3767);
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "A").Should().Be(3767, "the grant is restated as what landed");
        TemporaryHitPointEffectsService.GetGrantGeneration(Target, "A").Should().Be(3, "companions tracking the pool are told it changed");
    }

    [Test]
    public void APoolThatNeverLandedLosesItsSourceAndOwner()
    {
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "A", 9000, 60f);
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "A", 9000, 60f);
        _world.StripEffects(Target, "TEMPORARY_HP_A");
        _world.StripEffects(Target, "TEMPORARY_HP_A_PENDING");
        _world.EndFrame();

        _world.RunDelayed();

        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "A", Source).Should().BeFalse();
        _world.Locals.Has(Target, "TEMPORARY_HP_A_SOURCE").Should().BeFalse();
    }

    [Test]
    public void APoolStillPendingCountsAsActiveForItsSource()
    {
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "A", 9000, 60f);
        TemporaryHitPointEffects.ApplyFlatFromSource(Source, Target, "A", 9000, 60f);
        _world.StripEffects(Target, "TEMPORARY_HP_A");

        TemporaryHitPointEffectsService.IsActivePoolFromSource(Target, "A", Source).Should().BeTrue("riders tied to the pool survive until it lands");
    }

    [Test]
    public void APendingPartIsIgnoredWhenItsCreatureIsGone()
    {
        Replace();
        _world.EndFrame();
        _world.Invalidate(Target);

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(3767);
    }

    [Test]
    public void ADeferredGrantIsRecordedWithTheAmountPromised()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, 60f);
        _world.Recording = true;

        TemporaryHitPointEffects.ApplyFlat(Target, "A", 9000, 60f);

        _world.Records.Should().Equal($"Removing {Target}", $"Granted {SWLOR.NWN.API.NWScript.NWScript.OBJECT_INVALID} {Target} A 9000 60");
    }
}
