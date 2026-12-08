using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The guard tracking part of <c>Combat</c>: the Embattled attackers of each defender with Embattled's refresh and stack count,
/// the Guarded links with the guard's Guarding status, and the recent hits on a guarded, covered or warded ally. The clock is
/// held still, the engine answers whether a creature is valid or dead, and the status effect services are scripted stand-ins
/// that build the real Embattled effect through the factory.
/// </summary>
[TestFixture]
public class CombatGuardTrackingServiceTests
{
    private const uint Defender = 22;
    private const uint First = 33;
    private const uint Second = 34;
    private const uint Third = 35;
    private const uint Guard = 40;
    private const uint Ally = 41;
    private const uint OtherAlly = 42;
    private const uint Gone = 44;

    private readonly List<IDisposable> _scopes = new();
    private readonly List<string> _log = new();
    private DateTime _now;
    private Dictionary<(uint, StatType), int> _stats = null!;
    private HashSet<uint> _dead = null!;
    private Dictionary<uint, IStatusEffect> _embattled = null!;
    private Dictionary<uint, IGuardedStatusEffect> _guarded = null!;
    private HashSet<uint> _perfectAegis = null!;
    private bool _restarts;
    private CombatGuardTrackingService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        _scopes.Add(Clock.OverrideForTests(() => _now));
        _log.Clear();
        _stats = new();
        _dead = new();
        _embattled = new();
        _guarded = new();
        _perfectAegis = new();
        _restarts = true;

        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or NWScript.OBJECT_INVALID or Gone));
        engine.SetReturnHandler("GetIsDead", args => _dead.Contains((uint)args[0]!));
        _scopes.Add(NWScriptRuntime.Override(engine));

        var stat = ScriptedProxy.Create<IStatService>(out var statCalls);
        statCalls.On(nameof(IStatService.GetStatAdjustment), args => _stats.GetValueOrDefault(((uint)args[0]!, (StatType)args[1]!)));

        var statusEffect = ScriptedProxy.Create<IStatusEffectService>(out var statusCalls);
        statusCalls.ScriptKeys();
        statusCalls
            .On(nameof(IStatusEffectService.GetStatusEffect), args => args.Length == 1
                ? _guarded.GetValueOrDefault((uint)args[0]!)
                : (Type)args[1]! == typeof(EmbattledStatusEffect) ? _embattled.GetValueOrDefault((uint)args[0]!) : null)
            .On(nameof(IStatusEffectService.HasStatusEffect), args =>
                (Type)args[1]! == typeof(PerfectAegisStatusEffect) && _perfectAegis.Contains((uint)args[0]!))
            .On(nameof(IStatusEffectService.RemoveStatusEffect), args =>
            {
                var type = (Type)args[1]!;
                _log.Add(args.Length >= 5 && args[2] is uint source
                    ? $"Remove {args[0]} {type.Name} from {source} {args[3]}"
                    : $"Remove {args[0]} {type.Name} {args[2]}");
                if (type == typeof(EmbattledStatusEffect))
                    _embattled.Remove((uint)args[0]!);
                return null;
            });

        var duration = ScriptedProxy.Create<IStatusEffectDurationService>(out var durationCalls);
        durationCalls.On(nameof(IStatusEffectDurationService.RestartStatusEffectDuration), args =>
        {
            _log.Add($"Restart {args[0]} {((Type)args[1]!).Name} {args[2]} {args[3]}");
            return _restarts;
        });

        var application = ScriptedProxy.Create<IStatusEffectApplicationService>(out var applicationCalls);
        applicationCalls.ScriptFactory();
        applicationCalls.On(nameof(IStatusEffectApplicationService.ApplyStatusEffect), args =>
        {
            if (args[2] is EmbattledStatusEffect pressure)
            {
                _embattled[(uint)args[1]!] = pressure;
                _log.Add($"Apply {args[0]}>{args[1]} Embattled {pressure.Stacks} " +
                         $"{pressure.StatGroup.Stats.GetValueOrDefault(StatType.PhysicalDefensePercentAdjustment)} " +
                         $"{pressure.StatGroup.Stats.GetValueOrDefault(StatType.ForceDefensePercentAdjustment)} " +
                         $"{pressure.StatGroup.Stats.GetValueOrDefault(StatType.MobilityResistance)} {args[3]}");
            }
            else
            {
                _log.Add($"Apply {args[0]}>{args[1]} {((Type)args[2]!).Name} {args[3]}");
            }

            return true;
        });

        _service = new CombatGuardTrackingService(stat, statusEffect, duration, application);
    }

    [TearDown]
    public void TearDown()
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
            _scopes[i].Dispose();
        _scopes.Clear();
    }

    private void GiveTrait(uint creature, int maxStacks = 5, int highStackThreshold = 3, int highStackMobility = 10)
    {
        _stats[(creature, StatType.EmbattledStackDefensePercent)] = 2;
        _stats[(creature, StatType.EmbattledStackForceDefensePercent)] = 3;
        _stats[(creature, StatType.EmbattledMaxStacks)] = maxStacks;
        _stats[(creature, StatType.EmbattledHighStackThreshold)] = highStackThreshold;
        _stats[(creature, StatType.EmbattledHighStackMobilityResistance)] = highStackMobility;
    }

    [Test]
    public void ADefenderWithoutTheTraitGetsNoEmbattled()
    {
        _service.RefreshEmbattled(Defender, First);

        _log.Should().BeEmpty();
        _embattled.Should().BeEmpty();
    }

    [Test]
    public void TheFirstPressuringAttackerAppliesOneStackForTheSixSecondWindow()
    {
        GiveTrait(Defender);

        _service.RefreshEmbattled(Defender, First);

        _log.Should().Equal(
            $"Remove {Defender} EmbattledStatusEffect False",
            $"Apply {Defender}>{Defender} Embattled 1 2 3 0 6");
        _service.GetEmbattledStackCount(Defender).Should().Be(1);
    }

    [Test]
    public void AnotherHitFromTheSameAttackerRestartsTheWindowInPlace()
    {
        GiveTrait(Defender);
        _service.RefreshEmbattled(Defender, First);
        _log.Clear();

        _now = _now.AddSeconds(2);
        _service.RefreshEmbattled(Defender, First);

        _log.Should().Equal($"Restart {Defender} EmbattledStatusEffect {Defender} 6");
    }

    [Test]
    public void AWindowThatCannotRestartIsReplacedWithAFreshEffect()
    {
        GiveTrait(Defender);
        _service.RefreshEmbattled(Defender, First);
        _log.Clear();
        _restarts = false;

        _service.RefreshEmbattled(Defender, First);

        _log.Should().Equal(
            $"Restart {Defender} EmbattledStatusEffect {Defender} 6",
            $"Remove {Defender} EmbattledStatusEffect False",
            $"Apply {Defender}>{Defender} Embattled 1 2 3 0 6");
    }

    [Test]
    public void EachDistinctAttackerAddsAStackUpToTheMaximumWithMobilityFromTheHighStackThreshold()
    {
        GiveTrait(Defender, maxStacks: 3, highStackThreshold: 3);

        _service.RefreshEmbattled(Defender, First);
        _service.RefreshEmbattled(Defender, Second);
        _log.Clear();
        _service.RefreshEmbattled(Defender, Third);
        _log.Should().Equal(
            $"Remove {Defender} EmbattledStatusEffect False",
            $"Apply {Defender}>{Defender} Embattled 3 6 9 10 6");

        _log.Clear();
        _service.RefreshEmbattled(Defender, Guard);
        _log.Should().Equal(new[] { $"Restart {Defender} EmbattledStatusEffect {Defender} 6" }, "a fourth attacker is clamped to the three-stack maximum");
        _service.GetEmbattledStackCount(Defender).Should().Be(3);
    }

    [Test]
    public void AnAttackerOlderThanTheWindowStopsCounting()
    {
        GiveTrait(Defender);
        _service.RefreshEmbattled(Defender, First);
        _now = _now.AddSeconds(4);
        _service.RefreshEmbattled(Defender, Second);
        _service.GetEmbattledStackCount(Defender).Should().Be(2);
        _log.Clear();

        _now = _now.AddSeconds(3);
        _service.RefreshEmbattled(Defender, Second);

        _log.Should().Equal(
            $"Remove {Defender} EmbattledStatusEffect False",
            $"Apply {Defender}>{Defender} Embattled 1 2 3 0 6");
    }

    [Test]
    public void AnInvalidAttackerStillCountsAsOneStack()
    {
        GiveTrait(Defender);

        _service.RefreshEmbattled(Defender, Gone);

        _log.Should().Equal(
            $"Remove {Defender} EmbattledStatusEffect False",
            $"Apply {Defender}>{Defender} Embattled 1 2 3 0 6");
    }

    [Test]
    public void ADeadOrInvalidDefenderForgetsItsAttackers()
    {
        GiveTrait(Defender);
        _service.RefreshEmbattled(Defender, First);
        _service.RefreshEmbattled(Defender, Second);

        _dead.Add(Defender);
        _log.Clear();
        _service.RefreshEmbattled(Defender, Third);
        _log.Should().BeEmpty("a dead defender reads no stat and applies nothing");

        _dead.Clear();
        _embattled.Clear();
        _service.RefreshEmbattled(Defender, Third);
        _log.Should().Equal(
            $"Remove {Defender} EmbattledStatusEffect False",
            $"Apply {Defender}>{Defender} Embattled 1 2 3 0 6");

        _log.Clear();
        _service.RefreshEmbattled(Gone, First);
        _log.Should().BeEmpty();
    }

    [Test]
    public void TheStackCountIsTheEffectsOwnOrFiveUnderPerfectAegis()
    {
        _service.GetEmbattledStackCount(Defender).Should().Be(0);

        _embattled[Defender] = new EmbattledStatusEffect(2, 4, 4, 0);
        _service.GetEmbattledStackCount(Defender).Should().Be(2);

        _perfectAegis.Add(Defender);
        _service.GetEmbattledStackCount(Defender).Should().Be(CombatGuardTrackingService.TreatedAsEmbattledStacks);
        CombatGuardTrackingService.TreatedAsEmbattledStacks.Should().Be(5);
    }

    [Test]
    public void TrackingAGuardedLinkRemembersBothSidesAndPutsGuardingOnTheGuard()
    {
        _service.HasGuardedTarget(Guard).Should().BeFalse();
        _service.GetGuardingSource(Ally).Should().Be(NWScript.OBJECT_INVALID);

        _service.TrackGuardedTarget(Guard, Ally);

        _service.HasGuardedTarget(Guard).Should().BeTrue();
        _service.GetGuardingSource(Ally).Should().Be(Guard);
        _log.Should().Equal($"Apply {Guard}>{Guard} GuardingStatusEffect 0");
    }

    [Test]
    public void UntrackingTheLastLinkTakesGuardingOffAValidGuardOnly()
    {
        _service.TrackGuardedTarget(Guard, Ally);
        _service.TrackGuardedTarget(Guard, OtherAlly);
        _log.Clear();

        _service.UntrackGuardedTarget(Guard, Ally);
        _log.Should().BeEmpty("the guard still holds a link");
        _service.HasGuardedTarget(Guard).Should().BeTrue();
        _service.GetGuardingSource(Ally).Should().Be(NWScript.OBJECT_INVALID);

        _service.UntrackGuardedTarget(Guard, OtherAlly);
        _log.Should().Equal($"Remove {Guard} GuardingStatusEffect from {Guard} False");
        _service.HasGuardedTarget(Guard).Should().BeFalse();

        _service.TrackGuardedTarget(Gone, Ally);
        _log.Clear();
        _service.UntrackGuardedTarget(Gone, Ally);
        _log.Should().BeEmpty("an invalid guard keeps no Guarding to take off");
        _service.HasGuardedTarget(Gone).Should().BeFalse();
    }

    [Test]
    public void UntrackingAnotherGuardsLinkKeepsTheTargetsGuard()
    {
        _service.TrackGuardedTarget(Guard, Ally);
        _service.TrackGuardedTarget(Defender, Ally);

        _service.UntrackGuardedTarget(Guard, Ally);

        _service.GetGuardingSource(Ally).Should().Be(Defender, "the newer guard's link stays");
        _service.HasGuardedTarget(Defender).Should().BeTrue();
    }

    [Test]
    public void TheActiveGuardedTargetIsTheFirstLinkWhoseEffectIsTheGuardsAndActive()
    {
        _service.GetActiveGuardedTarget(Guard).Should().Be(NWScript.OBJECT_INVALID);
        _service.TrackGuardedTarget(Guard, Ally);
        _service.TrackGuardedTarget(Guard, OtherAlly);

        _service.GetActiveGuardedTarget(Guard).Should().Be(NWScript.OBJECT_INVALID, "no target has the effect");
        _service.IsActiveGuardedBySource(Ally, Guard).Should().BeFalse();

        _guarded[Ally] = Guarded(Defender, active: true, out _);
        _guarded[OtherAlly] = Guarded(Guard, active: false, out _);
        _service.IsActiveGuardedBySource(Ally, Guard).Should().BeFalse("the effect is another guard's");
        _service.IsActiveGuardedBySource(OtherAlly, Guard).Should().BeFalse("the protection is not active");
        _service.GetActiveGuardedTarget(Guard).Should().Be(NWScript.OBJECT_INVALID);

        _guarded[OtherAlly] = Guarded(Guard, active: true, out _);
        _service.IsActiveGuardedBySource(OtherAlly, Guard).Should().BeTrue();
        _service.GetActiveGuardedTarget(Guard).Should().Be(OtherAlly);
    }

    [Test]
    public void RefreshingTheGuardsBenefitsSharesItWhereActiveAndTakesItBackWhereNot()
    {
        _service.RefreshGuardBenefitsFromSource(Guard);
        _service.TrackGuardedTarget(Guard, Ally);
        _service.TrackGuardedTarget(Guard, OtherAlly);
        _service.TrackGuardedTarget(Guard, Defender);
        _guarded[Ally] = Guarded(Guard, active: true, out var active);
        _guarded[OtherAlly] = Guarded(Guard, active: false, out var lapsed);
        _guarded[Defender] = Guarded(First, active: true, out var others);

        _service.RefreshGuardBenefitsFromSource(Guard);

        active.Calls.Select(call => call.Member).Should().Contain(nameof(IGuardedStatusEffect.RefreshGuardBenefit))
            .And.NotContain(nameof(IGuardedStatusEffect.ClearGuardBenefit));
        lapsed.Calls.Select(call => call.Member).Should().Contain(nameof(IGuardedStatusEffect.ClearGuardBenefit))
            .And.NotContain(nameof(IGuardedStatusEffect.RefreshGuardBenefit));
        others.Calls.Select(call => call.Member).Should().NotContain(new[]
        {
            nameof(IGuardedStatusEffect.RefreshGuardBenefit), nameof(IGuardedStatusEffect.ClearGuardBenefit)
        }, "another guard's effect is left alone");
    }

    [Test]
    public void ARecentGuardedAllyHitIsReadWithinItsWindowAndForgottenAfter()
    {
        AssertRecentHits(_service.NoteGuardedAllyHit, _service.HasRecentGuardedAllyHit);
    }

    [Test]
    public void ARecentIronGuardCoverHitIsReadWithinItsWindowAndForgottenAfter()
    {
        AssertRecentHits(_service.NoteIronGuardCoverHit, _service.HasRecentIronGuardCoverHit);
    }

    [Test]
    public void ARecentWardHitIsReadWithinItsWindowAndForgottenAfter()
    {
        AssertRecentHits(_service.NoteWardHit, _service.HasRecentWardHit);
    }

    [Test]
    public void TheThreeRecentHitTablesAreKeptApart()
    {
        _service.NoteGuardedAllyHit(Guard, First);
        _service.NoteIronGuardCoverHit(Guard, Second);
        _service.NoteWardHit(Guard, Third);

        _service.HasRecentGuardedAllyHit(Guard, First, 6).Should().BeTrue();
        _service.HasRecentGuardedAllyHit(Guard, Second, 6).Should().BeFalse();
        _service.HasRecentIronGuardCoverHit(Guard, Second, 6).Should().BeTrue();
        _service.HasRecentIronGuardCoverHit(Guard, Third, 6).Should().BeFalse();
        _service.HasRecentWardHit(Guard, Third, 6).Should().BeTrue();
        _service.HasRecentWardHit(Guard, First, 6).Should().BeFalse();
    }

    [Test]
    public void TheContainerSharesOneInstanceAsTheServiceAndTheOnlyEmbattledPressureListener()
    {
        using var facades = new FacadeContainer();

        var listeners = facades.Get<IEnumerable<IEmbattledPressureListener>>().ToArray();

        listeners.Should().ContainSingle().Which.Should().BeSameAs(facades.Get<ICombatGuardTrackingService>());
        facades.Get<ICombatGuardTrackingService>().Should().BeOfType<CombatGuardTrackingService>();
    }

    [Test]
    public void OnlyTheGuardedAndEmbattledEffectsImplementTheirCapabilities()
    {
        var types = typeof(CombatGuardTrackingService).Assembly.GetTypes().Where(type => type.IsClass && !type.IsAbstract).ToArray();

        types.Where(typeof(IGuardedStatusEffect).IsAssignableFrom).Should().Equal(typeof(GuardedStatusEffect));
        types.Where(typeof(IEmbattledStatusEffect).IsAssignableFrom).Should().Equal(typeof(EmbattledStatusEffect));
    }

    [Test]
    public void TheEmbattledEffectComparesItsStacksAndLiveStats()
    {
        IEmbattledStatusEffect pressure = new EmbattledStatusEffect(2, 4, 6, 10);

        pressure.Stacks.Should().Be(2);
        pressure.HasValues(2, 4, 6, 10).Should().BeTrue();
        pressure.HasValues(3, 4, 6, 10).Should().BeFalse();
        pressure.HasValues(2, 5, 6, 10).Should().BeFalse();
        pressure.HasValues(2, 4, 7, 10).Should().BeFalse();
        pressure.HasValues(2, 4, 6, 0).Should().BeFalse();

        ((EmbattledStatusEffect)pressure).StatGroup.Stats.Remove(StatType.PhysicalDefensePercentAdjustment);
        pressure.HasValues(2, 4, 6, 10).Should().BeFalse("a consumed stat no longer matches, so a fresh application restores it");
    }

    private void AssertRecentHits(Action<uint, uint> note, Func<uint, uint, int, bool> hasRecent)
    {
        hasRecent(Guard, First, 6).Should().BeFalse();
        note(Guard, First);
        hasRecent(Gone, First, 6).Should().BeFalse("an invalid source");
        hasRecent(Guard, Gone, 6).Should().BeFalse("an invalid attacker");
        hasRecent(Guard, First, 0).Should().BeFalse("no window");
        hasRecent(Guard, Second, 6).Should().BeFalse("another attacker");
        hasRecent(Ally, First, 6).Should().BeFalse("another source");

        _now = _now.AddSeconds(6);
        hasRecent(Guard, First, 6).Should().BeTrue();
        _now = _now.AddSeconds(1);
        hasRecent(Guard, First, 6).Should().BeFalse();
        _now = _now.AddSeconds(-1);
        hasRecent(Guard, First, 6).Should().BeFalse("the stale entry was purged by the read that found it old");

        note(Guard, First);
        hasRecent(Guard, First, 6).Should().BeTrue("a new hit is remembered again");
    }

    private static IGuardedStatusEffect Guarded(uint source, bool active, out ScriptedProxy calls)
    {
        var effect = ScriptedProxy.Create<IGuardedStatusEffect>(out calls);
        calls
            .On("get_" + nameof(IStatusEffect.Source), _ => source)
            .On(nameof(IGuardedStatusEffect.IsProtectionActive), _ => active)
            .On(nameof(IGuardedStatusEffect.RefreshGuardBenefit), _ => null)
            .On(nameof(IGuardedStatusEffect.ClearGuardBenefit), _ => null);
        return effect;
    }
}
