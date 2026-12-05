using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The start of a cast (P5-16u5), through the part's public member over scripted neighbours: the delay (fixed, reduced, adjusted),
/// the recast, what it records as the active cast and the activation marker, the movement check, and the values it hands to the
/// commit part.
/// </summary>
[TestFixture]
public class AbilityCastStartServiceTests
{
    private const uint Activator = 1201;
    private const uint Target = 1202;
    private const uint ResumeTarget = 1203;
    private const FeatType Feat = FeatType.Flash1;

    private readonly List<string> _log = new();
    private readonly AbilityImpactStore _store = new();
    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private AbilityCastStartService _service = null!;
    private int _reductionPercent;
    private int _flatAdjustment;
    private object[]? _commit;
    private readonly WeaponAbilityTraitActivation _traits = new(new PairedRangedAbilityTraitsSnapshot(Guid.Empty, true, false, 0, 4), 0);
    private readonly IReadOnlyList<TelegraphGeometry> _geometry = new List<TelegraphGeometry>();

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _reductionPercent = 0;
        _flatAdjustment = 0;
        _commit = null;
        _engine = new FakeNWScript();
        _ = new LocalVariables(_engine);
        _engine.SetReturn("GetPosition", new Vector3(1, 2, 3));
        _engineScope = NWScriptRuntime.Override(_engine);

        var timing = ScriptedProxy.Create<ICombatAttackTimingService>(out var timingProxy);
        timingProxy.On("ConsumeNextAbilityDelayReductionPercent", args =>
        {
            _log.Add("ConsumeReduction");
            return _reductionPercent;
        });

        var stat = ScriptedProxy.Create<IStatService>(out var statProxy);
        statProxy.On("GetStatAdjustment", args => _flatAdjustment);

        var bonus = ScriptedProxy.Create<ICombatAbilityBonusService>(out var bonusProxy);
        bonusProxy.On("ApplyAbilityRecastDelayModifiers", args =>
        {
            _log.Add($"RecastModifiers:{args[2]}");
            return (float)args[2]! + 1f;
        });

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy.On("GetResumeAttackTarget", args => ResumeTarget);

        var presentation = ScriptedProxy.Create<IAbilityCastPresentationService>(out var presentationProxy);
        presentationProxy.On("ProcessAnimationAndVisualEffects", args =>
        {
            _log.Add($"Present:{args[4]}");
            return new List<string> { "telegraph-1" };
        });

        var telegraph = ScriptedProxy.Create<ITelegraphService>(out var telegraphProxy);
        telegraphProxy.On("CaptureGeometry", args => _geometry);

        var paired = ScriptedProxy.Create<IPairedRangedTraitsService>(out var pairedProxy);
        pairedProxy.On("CaptureWeaponAbility", args => _traits);

        var interruption = ScriptedProxy.Create<IAbilityInterruptionService>(out var interruptionProxy);
        interruptionProxy.On("CheckForActivationInterruption", args =>
        {
            _log.Add($"MovementCheck:{args[2]}");
            return null;
        });

        var commit = ScriptedProxy.Create<IAbilityCastCommitService>(out var commitProxy);
        commitProxy.On("CommitActivation", args =>
        {
            _log.Add("Commit");
            _commit = args!;
            return null;
        });

        _service = new AbilityCastStartService(timing, stat, bonus, steps, presentation, telegraph, paired, _store, interruption, commit);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private static Location Place() => EngineStructures.Create<Location>(1);

    private static AbilityDetail Ability(float delay, bool fixedDelay = false) => new()
    {
        Name = "Probe",
        HasFixedActivationDelay = fixedDelay,
        ActivationDelay = (_, _, _) => delay,
        RecastDelay = _ => 10f
    };

    private void Activate(AbilityDetail ability) => _service.ActivateAbility(Activator, Target, Feat, ability, Place());

    [Test]
    public void A_fixed_delay_is_the_ability_s_own_and_consumes_no_reduction()
    {
        Activate(Ability(2f, fixedDelay: true));

        _log.Should().NotContain("ConsumeReduction");
        _commit![7].Should().Be(2f);
    }

    [Test]
    public void A_full_reduction_makes_the_cast_instant_without_asking_the_ability_for_its_delay()
    {
        _reductionPercent = 100;
        var asked = false;
        var ability = Ability(5f);
        ability.ActivationDelay = (_, _, _) =>
        {
            asked = true;
            return 5f;
        };

        Activate(ability);

        asked.Should().BeFalse();
        _commit![7].Should().Be(0f);
        _log.Should().NotContain(entry => entry.StartsWith("MovementCheck", StringComparison.Ordinal), "an instant cast has no stationary period");
    }

    [Test]
    public void A_partial_reduction_scales_the_delay_after_the_flat_adjustment()
    {
        _reductionPercent = 25;
        _flatAdjustment = 1;

        Activate(Ability(3f));

        ((float)_commit![7]).Should().BeApproximately(3f, 0.0001f, "(3 + 1) * 0.75");
    }

    [Test]
    public void A_flat_adjustment_cannot_make_the_delay_negative()
    {
        _flatAdjustment = -10;

        Activate(Ability(2f));

        _commit![7].Should().Be(0f);
    }

    [Test]
    public void An_ability_with_no_delay_action_has_no_delay()
    {
        var ability = Ability(0f);
        ability.ActivationDelay = null;

        Activate(ability);

        _commit![7].Should().Be(0f);
    }

    [Test]
    public void The_cast_records_its_activation_marks_it_started_and_hands_its_values_to_the_commit_part_in_order()
    {
        var ability = Ability(2f);

        Activate(ability);

        _log.Should().Equal("ConsumeReduction", "RecastModifiers:10", "Present:2", $"MovementCheck:{new Vector3(1, 2, 3)}", "Commit");
        _store.TryGetActiveAbilityActivation(Activator, out var active).Should().BeTrue();
        active.Ability.Should().BeSameAs(ability);
        active.TelegraphIds.Should().Equal("telegraph-1");
        active.ResumeAttackTarget.Should().Be(ResumeTarget);
        active.WeaponTraits.Should().BeSameAs(_traits);
        _engine.CallsTo("SetLocalInt").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Activator, active.ActivationId, (int)ActivationStatus.Started);

        _commit.Should().HaveCount(13);
        _commit![0].Should().Be(Activator);
        _commit[1].Should().Be(Target);
        _commit[2].Should().Be(Feat);
        _commit[3].Should().BeSameAs(ability);
        _commit[5].Should().BeSameAs(_traits);
        _commit[6].Should().Be(active.ActivationId);
        _commit[7].Should().Be(2f);
        _commit[8].Should().Be(11f, "the recast the bonus service answered");
        _commit[9].Should().Be(new Vector3(1, 2, 3));
        _commit[10].Should().Be(ResumeTarget);
        _commit[11].Should().BeSameAs(active.TelegraphIds);
        _commit[12].Should().BeSameAs(_geometry);
    }

    [Test]
    public void An_ability_with_no_recast_action_asks_for_a_recast_of_zero()
    {
        var ability = Ability(0f);
        ability.RecastDelay = null;

        Activate(ability);

        _log.Should().Contain("RecastModifiers:0");
    }
}
