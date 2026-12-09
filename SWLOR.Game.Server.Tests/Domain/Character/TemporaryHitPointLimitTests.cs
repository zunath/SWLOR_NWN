using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Tests.Domain.Character.TemporaryHitPointWorld;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// Pools are trimmed back under the cap when maximum hit points fall, and back under the engine's reported limit when they rise.
/// </summary>
[TestFixture]
public class TemporaryHitPointLimitTests
{
    private TemporaryHitPointWorld _world = null!;

    private ITemporaryHitPointEffectsService TemporaryHitPointEffects => _world.TemporaryHitPointEffects;

    [SetUp]
    public void SetUp() => _world = new TemporaryHitPointWorld();

    [TearDown]
    public void TearDown() => _world.Dispose();

    [Test]
    public void ALimitCheckIsScheduledForACreatureWithActivePools()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);

        _world.QueuedCommands.Should().Be(1);
    }

    [Test]
    public void NoLimitCheckIsScheduledForAnInvalidCreature()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);
        _world.Invalidate(Target);

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);

        _world.QueuedCommands.Should().Be(0);
    }

    [Test]
    public void NoLimitCheckIsScheduledForACreatureThatNeverHeldAPool()
    {
        TemporaryHitPointEffects.ScheduleLimitCheck(Target);

        _world.QueuedCommands.Should().Be(0);
    }

    [Test]
    public void NoLimitCheckIsScheduledOncePoolsCanNoLongerBeActive()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);
        _world.Advance(TimeSpan.FromSeconds(61));

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);

        _world.QueuedCommands.Should().Be(0);
    }

    [Test]
    public void ALimitCheckForACreatureThatLeftDoesNothing()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);
        TemporaryHitPointEffects.ScheduleLimitCheck(Target);
        _world.Invalidate(Target);
        _world.SetHitPoints(Target, 100);

        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(100);
    }

    [Test]
    public void TrimmingTakesFromThePoolsThatEndSoonestAndTellsTheirTrackers()
    {
        var shortTracker = new PoolTrackerStatusEffect("Short");
        var longTracker = new PoolTrackerStatusEffect("Long");
        var otherTracker = new PoolTrackerStatusEffect("Unrelated");
        _world.AddStatusEffect(shortTracker);
        _world.AddStatusEffect(longTracker);
        _world.AddStatusEffect(otherTracker);
        TemporaryHitPointEffects.ApplyFlat(Target, "Long", 300, 100f);
        TemporaryHitPointEffects.ApplyFlat(Target, "Short", 200, 50f);
        _world.Recording = true;
        _world.SetHitPoints(Target, 500);

        TemporaryHitPointEffects.EnforceMaximumTotal(Target);

        TemporaryHitPointEffectsService.GetRemaining(Target, "Short").Should().Be(0);
        TemporaryHitPointEffectsService.GetRemaining(Target, "Long").Should().Be(250);
        shortTracker.Trims.Should().Equal((Target, 0));
        longTracker.Trims.Should().Equal((Target, 250));
        otherTracker.Trims.Should().BeEmpty();
        _world.Records.Should().Contain($"Trimmed {Target} Short 200 0").And.Contain($"Trimmed {Target} Long 50 250");
    }

    [Test]
    public void APoolTheTrimDoesNotReachIsLeftAlone()
    {
        var tracker = new PoolTrackerStatusEffect("Long");
        _world.AddStatusEffect(tracker);
        TemporaryHitPointEffects.ApplyFlat(Target, "Long", 300, 100f);
        TemporaryHitPointEffects.ApplyFlat(Target, "Short", 100, 50f);
        _world.SetHitPoints(Target, 600);
        var grants = _world.Engine.CountOf("EffectTemporaryHitpoints");

        TemporaryHitPointEffects.EnforceMaximumTotal(Target);

        TemporaryHitPointEffectsService.GetRemaining(Target, "Short").Should().Be(0);
        TemporaryHitPointEffectsService.GetRemaining(Target, "Long").Should().Be(300);
        tracker.Trims.Should().BeEmpty();
        _world.Engine.CountOf("EffectTemporaryHitpoints").Should().Be(grants, "the surviving pool was not granted again");
    }

    [Test]
    public void NothingIsTrimmedWhileThePoolsFitUnderTheCap()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 500, 60f);
        var removals = _world.Engine.CountOf("RemoveEffectByTag");

        TemporaryHitPointEffects.EnforceMaximumTotal(Target);

        _world.Engine.CountOf("RemoveEffectByTag").Should().Be(removals);
        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(500);
    }

    [Test]
    public void PoolsOfTheSameKeyAreTrimmedTogetherAndKeepTheirLongestDuration()
    {
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "TEMPORARY_HP_A", 100, 10f);
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "TEMPORARY_HP_A", 450, 30f);
        _world.SetHitPoints(Target, 1000);

        TemporaryHitPointEffects.EnforceMaximumTotal(Target);

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(500);
        _world.Effects(Target).Should().ContainSingle().Which.Remaining.Should().Be(30f);
    }

    [Test]
    public void PoolsNotGrantedThroughTheKeyedHelperAreNotTrimmed()
    {
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "OTHER_TAG", 400, 30f);
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "TEMPORARY_HP_Permanent", 300, 0f, DurationType.Permanent);
        _world.AddEffect(Target, EffectTypeScript.TemporaryHitpoints, "TEMPORARY_HP_Timed", 300, 30f);

        TemporaryHitPointEffects.EnforceMaximumTotal(Target);

        TemporaryHitPointEffectsService.GetRemaining(Target, "Timed").Should().Be(0, "the excess comes out of the keyed timed pool");
        TemporaryHitPointEffectsService.GetRemaining(Target, "Permanent").Should().Be(300);
        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(700);
    }

    [Test]
    public void ARiseInMaximumHitPointsTrimsTheNewestPoolsFirstUnderTheReportedLimit()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "Old", 200, 60f);
        TemporaryHitPointEffects.ApplyFlat(Target, "New", 200, 60f);
        _world.Recording = true;
        _world.SetHitPoints(Target, 32500);

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "Old").Should().Be(200, "the newest pool alone brought the total back under the limit");
        _world.Records.Should().Contain($"Trimmed {Target} New 133 67");
        _world.Records.Should().NotContain(record => record.StartsWith($"Trimmed {Target} Old"));

        _world.EndFrame();
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "New").Should().Be(67);
    }

    [Test]
    public void APoolThatNoLongerFitsAtAllIsRemovedWhenMaximumHitPointsRise()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 400, 60f);
        _world.Recording = true;
        _world.SetHitPoints(Target, 32767);

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target).Should().Be(0);
        TemporaryHitPointEffectsService.GetGrantedAmount(Target, "A").Should().Be(0);
        _world.Records.Should().Contain($"Trimmed {Target} A 400 0");
    }

    [Test]
    public void PoolsThatStayUnderTheReportedLimitAreLeftAlone()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 100, 60f);
        _world.SetHitPoints(Target, 30000);
        var grants = _world.Engine.CountOf("EffectTemporaryHitpoints");

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(100);
        _world.Engine.CountOf("EffectTemporaryHitpoints").Should().Be(grants);
    }

    [Test]
    public void ALimitCheckAlsoTrimsPoolsOverTheCapAfterMaximumHitPointsFall()
    {
        TemporaryHitPointEffects.ApplyFlat(Target, "A", 500, 60f);
        _world.SetHitPoints(Target, 600);

        TemporaryHitPointEffects.ScheduleLimitCheck(Target);
        _world.RunDelayed();

        TemporaryHitPointEffectsService.GetRemaining(Target, "A").Should().Be(300);
    }
}
