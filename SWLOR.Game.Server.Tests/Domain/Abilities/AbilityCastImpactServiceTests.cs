using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The impact of a completed cast (P5-16u5), through the part's public members over scripted neighbours: the cancellation of an
/// activation, the impact run now (with the attack resume and the enmity reaction) and the impact that waits for its own delay,
/// including every way the wait ends without a hit.
/// </summary>
[TestFixture]
public class AbilityCastImpactServiceTests
{
    private const uint Activator = 1501;
    private const uint Target = 1502;
    private const uint ResumeTarget = 1503;
    private const uint Invalid = 0x7F000000;
    private const string ActivationId = "activation-1";
    private const FeatType Feat = FeatType.Flash1;

    private readonly List<string> _log = new();
    private readonly WeaponAbilityTraitActivation _traits = new(new PairedRangedAbilityTraitsSnapshot(Guid.Empty, true, false, 0, 4), 0);
    private readonly List<string> _telegraphIds = new() { "telegraph-1" };
    private readonly IReadOnlyList<TelegraphGeometry> _geometry = new List<TelegraphGeometry>();
    private readonly AbilityImpactStore _store = new();
    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private AbilityCastImpactService _service = null!;
    private bool _recording;
    private bool _isPlayer;
    private bool _targetStillValid;
    private int _status;
    private int _hitPoints;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _store.RemoveActiveAbilityActivation(Activator);
        _recording = false;
        _isPlayer = false;
        _targetStillValid = true;
        _status = (int)ActivationStatus.Started;
        _hitPoints = 50;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != Invalid);
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer);
        _engine.SetReturnHandler("GetLocalInt", args => _status);
        _engine.SetReturnHandler("GetCurrentHitPoints", args => _hitPoints);
        _engineScope = NWScriptRuntime.Override(_engine);

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy
            .On("ClearActiveAbilityActivation", args => Log($"ClearActive:{args[1]}"))
            .On("CancelActivationTargetingTelegraphs", args => Log($"CancelTelegraphs:{string.Join(",", (List<string>)args[0]!)}"))
            .On("ResumeAttack", args => Log($"Resume:{args[1]}"))
            .On("ClearAbilityActivationIdleSnapshots", args => Log("ClearIdle"))
            .On("ResumeAttackAfterDelay", args => Log($"ResumeAfterDelay:{args[1]}:{args[2]}"))
            .On("IsDelayedImpactTargetValid", args => _targetStillValid);

        var impactRun = ScriptedProxy.Create<IAbilityImpactRunService>(out var impactRunProxy);
        impactRunProxy.On("ExecuteAbilityImpact", args =>
        {
            _log.Add($"Impact:{args[1]}:{(ReferenceEquals(args[6], _traits) ? "traits" : "other")}:{(ReferenceEquals(args[5], _geometry) ? "geometry" : "other")}");
            return null;
        });

        var enmity = ScriptedProxy.Create<IEnmityAttackService>(out var enmityProxy);
        enmityProxy.On("AttackHighestEnmityTarget", args => Log($"Enmity:{args[0]}"));

        var resources = ScriptedProxy.Create<ICombatResourcesService>(out var resourcesProxy);
        resourcesProxy.On("CompleteAbilityStaminaCostContext", args => Log("CompleteStamina"));

        var recast = ScriptedProxy.Create<IRecastService>(out var recastProxy);
        recastProxy.On("ApplyRecastDelay", args => Log($"Recast:{args[2]}"));

        var activity = ScriptedProxy.Create<IActivityService>(out var activityProxy);
        activityProxy
            .On("SetBusy", args => Log($"SetBusy:{args[1]}"))
            .On("ClearBusy", args => Log("ClearBusy"));

        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderProxy);
        recorderProxy.On("get_IsRecording", args => _recording);

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordProxy);
        recordProxy.On("RecordAbilityInterrupted", args => Log($"RecordInterrupted:{args[2]}"));

        var melee = ScriptedProxy.Create<IMeleeTechniqueService>(out var meleeProxy);
        meleeProxy.On("ApplyMissRecast", args => null);

        _service = new AbilityCastImpactService(steps, impactRun, enmity, _store, resources, recast, activity, recorder, recordAbility, melee);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private object? Log(string entry)
    {
        _log.Add(entry);
        return null;
    }

    private static Location Place() => EngineStructures.Create<Location>(1);

    private static AbilityDetail Ability(float impactDelay = 0f) => new() { Name = "Probe", ImpactDelay = impactDelay };

    private void Resolve(AbilityDetail ability, uint target = Target) =>
        _service.ResolveActivationImpact(
            Activator, target, Feat, ability, Place(), _traits, ActivationId, 12f, ResumeTarget, _telegraphIds, _geometry);

    private AbilityActiveActivation Active(AbilityDetail ability, string id = ActivationId)
    {
        var activation = new AbilityActiveActivation { ActivationId = id, Ability = ability, TelegraphIds = _telegraphIds, ResumeAttackTarget = ResumeTarget };
        _store.SetActiveAbilityActivation(Activator, activation);
        return activation;
    }

    private void RunDelayed(float seconds) =>
        ((Action)_engine.CallsTo("DelayCommand").Last(call => (float)call.Arguments[0]! == seconds).Arguments[1]!)();

    [TestCase(false)]
    [TestCase(true)]
    public void Cancelling_an_activation_clears_its_state_marker_and_telegraphs_and_resumes_only_when_asked(bool resume)
    {
        _service.CancelActivation(Activator, ActivationId, _telegraphIds, ResumeTarget, resume);

        var expected = new List<string> { $"ClearActive:{ActivationId}", "CancelTelegraphs:telegraph-1" };
        if (resume)
            expected.Add($"Resume:{ResumeTarget}");
        _log.Should().Equal(expected);
        _engine.CallsTo("DeleteLocalInt").Should().ContainSingle().Which.Arguments.Should().Equal(Activator, ActivationId);
    }

    [Test]
    public void An_impact_without_a_delay_runs_at_once_resumes_the_attack_makes_the_target_react_and_starts_the_recast_last()
    {
        Resolve(Ability());

        _log.Should().Equal(
            $"ClearActive:{ActivationId}",
            "CancelTelegraphs:telegraph-1",
            $"Impact:{Target}:traits:geometry",
            $"ResumeAfterDelay:{ResumeTarget}:0.1",
            $"Enmity:{Target}",
            "Recast:12");
    }

    [TestCase(Invalid)]
    [TestCase(Activator)]
    public void A_target_that_is_gone_or_is_the_caster_does_not_react(uint target)
    {
        Resolve(Ability(), target);

        _log.Should().NotContain(entry => entry.StartsWith("Enmity", StringComparison.Ordinal));
    }

    [Test]
    public void An_npc_with_an_authored_clip_resumes_its_attack_after_the_clip_so_the_reset_cannot_erase_it()
    {
        var ability = Ability();
        ability.AuthoredAnimation = new AnimationClip("gesture", 1f);

        Resolve(ability);

        _log.Should().NotContain($"ResumeAfterDelay:{ResumeTarget}:0.1", "the resume is queued after the clip, not run now");
        var assigned = _engine.CallsTo("AssignCommand").Single(call => (uint)call.Arguments[0]! == Activator);
        ((Action)assigned.Arguments[1]!)();
        var queued = _engine.CallsTo("ActionDoCommand").Should().ContainSingle().Subject;
        ((Action)queued.Arguments[0]!)();
        _log.Should().Contain($"ResumeAfterDelay:{ResumeTarget}:0.1");
    }

    [Test]
    public void A_player_with_an_authored_clip_resumes_at_once()
    {
        _isPlayer = true;
        var ability = Ability();
        ability.AuthoredAnimation = new AnimationClip("gesture", 1f);

        Resolve(ability);

        _log.Should().Contain($"ResumeAfterDelay:{ResumeTarget}:0.1");
    }

    [Test]
    public void An_impact_with_a_delay_whose_activation_was_released_ends_without_a_hit_and_resumes_the_attack()
    {
        Resolve(Ability(1.5f));

        _log.Should().Equal(
            "ClearIdle", "CancelTelegraphs:telegraph-1", "CompleteStamina", $"Resume:{ResumeTarget}");
        _engine.CallsTo("DeleteLocalInt").Should().ContainSingle();
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [Test]
    public void An_activation_with_another_id_counts_as_released()
    {
        var ability = Ability(1.5f);
        Active(ability, "another");

        Resolve(ability);

        _log.Should().StartWith("ClearIdle");
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [Test]
    public void An_impact_with_a_delay_starts_its_recast_first_marks_the_caster_busy_and_hits_after_its_delay()
    {
        var ability = Ability(1.5f);
        var activation = Active(ability);

        Resolve(ability);

        activation.IsAwaitingImpact.Should().BeTrue();
        _log.Should().Equal("Recast:12", $"SetBusy:{ActivityStatusType.AbilityActivation}");
        _log.Clear();

        RunDelayed(1.5f);

        _log.Should().Equal(
            $"ClearActive:{ActivationId}",
            "CancelTelegraphs:telegraph-1",
            $"Impact:{Target}:traits:geometry",
            $"ResumeAfterDelay:{ResumeTarget}:0.1",
            $"Enmity:{Target}",
            "ClearBusy");
    }

    [Test]
    public void A_delayed_impact_whose_activation_was_released_meanwhile_only_clears_its_marker()
    {
        var ability = Ability(1.5f);
        Active(ability);
        Resolve(ability);
        _store.RemoveActiveAbilityActivation(Activator);
        _log.Clear();

        RunDelayed(1.5f);

        _log.Should().BeEmpty();
        _engine.CallsTo("DeleteLocalInt").Should().HaveCount(1);
    }

    [Test]
    public void A_delayed_impact_whose_marker_is_no_longer_started_only_clears_its_marker()
    {
        var ability = Ability(1.5f);
        Active(ability);
        Resolve(ability);
        _status = (int)ActivationStatus.Interrupted;
        _log.Clear();

        RunDelayed(1.5f);

        _log.Should().BeEmpty();
    }

    [TestCase(50, CombatRecordInterruptCause.Other)]
    [TestCase(0, CombatRecordInterruptCause.Died)]
    public void A_delayed_impact_whose_target_is_no_longer_valid_ends_without_a_hit_and_still_frees_the_caster(int hitPoints, CombatRecordInterruptCause cause)
    {
        var ability = Ability(1.5f);
        Active(ability);
        Resolve(ability);
        _targetStillValid = false;
        _recording = true;
        _hitPoints = hitPoints;
        _log.Clear();

        RunDelayed(1.5f);

        _log.Should().Equal(
            $"RecordInterrupted:{cause}",
            "ClearIdle",
            $"ClearActive:{ActivationId}",
            "CancelTelegraphs:telegraph-1",
            "CompleteStamina",
            $"ResumeAfterDelay:{ResumeTarget}:0.1",
            "ClearBusy");
    }

    [Test]
    public void A_delayed_impact_that_misses_its_target_records_nothing_when_nothing_is_recording()
    {
        var ability = Ability(1.5f);
        Active(ability);
        Resolve(ability);
        _targetStillValid = false;
        _log.Clear();

        RunDelayed(1.5f);

        _log.Should().NotContain(entry => entry.StartsWith("RecordInterrupted", StringComparison.Ordinal));
        _log.Should().EndWith(new[] { "ClearBusy" });
    }
}
