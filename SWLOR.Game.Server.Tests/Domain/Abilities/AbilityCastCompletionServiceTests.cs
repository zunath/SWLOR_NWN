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
/// The completion of a cast (P5-16u5), through the part's public member over scripted neighbours: every way a finished activation
/// is cancelled (interrupted already, the caster died, a channel ending, a companion's target no longer authorized, a requirement
/// that now fails) and the hand-over of the impact when none applies.
/// </summary>
[TestFixture]
public class AbilityCastCompletionServiceTests
{
    private const uint Activator = 1401;
    private const uint Target = 1402;
    private const uint ResumeTarget = 1403;
    private const string ActivationId = "activation-1";
    private const FeatType Feat = FeatType.Flash1;

    private readonly List<string> _log = new();
    private readonly WeaponAbilityTraitActivation _traits = new(new PairedRangedAbilityTraitsSnapshot(Guid.Empty, true, false, 0, 4), 0);
    private readonly List<string> _telegraphIds = new() { "telegraph-1" };
    private readonly IReadOnlyList<TelegraphGeometry> _geometry = new List<TelegraphGeometry>();
    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private AbilityCastCompletionService _service = null!;
    private bool _recording;
    private int _status;
    private int _hitPoints;
    private bool _isCompanion;
    private bool _companionAuthorized;
    private bool _canUse;
    private int _perkLevel;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _recording = false;
        _status = (int)ActivationStatus.Started;
        _hitPoints = 50;
        _isCompanion = false;
        _companionAuthorized = true;
        _canUse = true;
        _perkLevel = 3;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetLocalInt", args => _status);
        _engine.SetReturnHandler("GetCurrentHitPoints", args => _hitPoints);
        _engineScope = NWScriptRuntime.Override(_engine);

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy
            .On("ClearActiveAbilityActivation", args => Log($"ClearActive:{args[1]}"))
            .On("ClearAbilityActivationIdleSnapshots", args => Log("ClearIdle"))
            .On("ApplyRequirementEffects", args => Log("ApplyRequirements"))
            .On("HandleStealthBreaking", args => Log("StealthBreak"));

        var activity = ScriptedProxy.Create<IActivityService>(out var activityProxy);
        activityProxy.On("ClearBusy", args => Log("ClearBusy"));

        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderProxy);
        recorderProxy.On("get_IsRecording", args => _recording);

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordProxy);
        recordProxy
            .On("RecordAbilityInterrupted", args => Log($"RecordInterrupted:{args[2]}"))
            .On("RecordAbilityDenied", args => Log($"RecordDenied:{args[4]}:{args[5]}"));

        var animation = ScriptedProxy.Create<INamedAnimationService>(out var animationProxy);
        animationProxy.On("Stop", args => Log($"StopAnimation:{args[0]}"));

        var companions = ScriptedProxy.Create<ICompanionTargetQuery>(out var companionProxy);
        companionProxy
            .On("IsRegisteredCompanion", args => _isCompanion)
            .On("IsHostileAbilityTargetAuthorized", args => _companionAuthorized);

        var perk = ScriptedProxy.Create<IPerkService>(out var perkProxy);
        perkProxy.On("GetPerkLevel", args => _perkLevel);

        var activation = ScriptedProxy.Create<IAbilityActivationService>(out var activationProxy);
        activationProxy
            .On("CanUseAbility", args =>
            {
                _log.Add($"CanUse:{args[3]}");
                return _canUse;
            })
            .On("GetLastActivationDenialReason", args => "Not any more.");

        var impact = ScriptedProxy.Create<IAbilityCastImpactService>(out var impactProxy);
        impactProxy
            .On("CancelActivation", args => Log($"Cancel:{args[1]}:{args[3]}:{args[4]}:{string.Join(",", (List<string>)args[2]!)}"))
            .On("ResolveActivationImpact", args =>
            {
                _log.Add(
                    $"Impact:{args[6]}:{args[7]}:{args[8]}:{(ReferenceEquals(args[5], _traits) ? "traits" : "other")}:{(ReferenceEquals(args[10], _geometry) ? "geometry" : "other")}");
                return null;
            });

        _service = new AbilityCastCompletionService(steps, activity, recorder, recordAbility, animation, companions, perk, activation, impact);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private object? Log(string entry)
    {
        _log.Add(entry);
        return null;
    }

    private static Location Place() => EngineStructures.Create<Location>(1);

    private static AbilityDetail Ability() => new() { Name = "Probe", EffectiveLevelPerkType = PerkType.Invalid };

    private void Complete(AbilityDetail ability) =>
        _service.CompleteActivation(
            Activator, Target, Feat, ability, Place(), _traits, ActivationId, 12f, ResumeTarget, _telegraphIds, _geometry);

    [Test]
    public void An_activation_already_interrupted_is_only_cleared_and_never_frees_a_new_activation_s_busy_state()
    {
        _status = (int)ActivationStatus.Interrupted;

        Complete(Ability());

        _log.Should().Equal($"ClearActive:{ActivationId}");
        _engine.CallsTo("DeleteLocalInt").Should().ContainSingle().Which.Arguments.Should().Equal(Activator, ActivationId);
    }

    [Test]
    public void A_cast_that_passes_every_check_pays_breaks_stealth_and_hands_its_impact_over()
    {
        Complete(Ability());

        _log.Should().Equal(
            "ClearBusy",
            "CanUse:1",
            "ApplyRequirements",
            "StealthBreak",
            $"Impact:{ActivationId}:12:{ResumeTarget}:traits:geometry");
    }

    [Test]
    public void The_effective_level_comes_from_the_perk_the_ability_names()
    {
        var ability = Ability();
        ability.EffectiveLevelPerkType = Enum.GetValues<PerkType>().First(perk => perk != PerkType.Invalid);

        Complete(ability);

        _log.Should().Contain("CanUse:3");
    }

    [Test]
    public void A_caster_who_died_during_the_cast_cancels_it_without_resuming_an_attack()
    {
        _hitPoints = 0;
        _recording = true;

        Complete(Ability());

        _log.Should().Equal(
            "ClearBusy",
            $"RecordInterrupted:{CombatRecordInterruptCause.Died}",
            "ClearIdle",
            $"Cancel:{ActivationId}:{ResumeTarget}:False:telegraph-1");
    }

    [Test]
    public void A_caster_with_an_authored_animation_who_died_stops_it()
    {
        _hitPoints = 0;
        var ability = Ability();
        ability.AuthoredAnimation = new AnimationClip("gesture", 1f);

        Complete(ability);

        _log.Should().Equal(
            "ClearBusy",
            $"StopAnimation:{Activator}",
            "ClearIdle",
            $"Cancel:{ActivationId}:{ResumeTarget}:False:telegraph-1");
    }

    [Test]
    public void A_channel_ending_releases_the_caster_and_resumes_the_attack_without_a_second_impact()
    {
        var ability = Ability();
        ability.IsChanneled = true;

        Complete(ability);

        _log.Should().Equal("ClearBusy", "ClearIdle", $"Cancel:{ActivationId}:{ResumeTarget}:True:telegraph-1");
    }

    [Test]
    public void A_companion_whose_hostile_target_is_no_longer_authorized_cancels_the_cast_and_resumes()
    {
        _isCompanion = true;
        _companionAuthorized = false;
        _recording = true;
        var ability = Ability();
        ability.IsHostileAbility = true;

        Complete(ability);

        _log.Should().Equal(
            "ClearBusy",
            $"RecordInterrupted:{CombatRecordInterruptCause.Other}",
            "ClearIdle",
            $"Cancel:{ActivationId}:{ResumeTarget}:True:telegraph-1");
    }

    [TestCase(false, true)]
    [TestCase(true, true)]
    public void A_hostile_ability_of_a_companion_with_an_authorized_target_or_of_anyone_else_goes_on(bool isCompanion, bool authorized)
    {
        _isCompanion = isCompanion;
        _companionAuthorized = authorized;
        var ability = Ability();
        ability.IsHostileAbility = true;

        Complete(ability);

        _log.Should().Contain("ApplyRequirements");
    }

    [Test]
    public void A_hostile_ability_of_a_creature_that_is_not_a_companion_is_not_checked_for_authority()
    {
        _isCompanion = false;
        _companionAuthorized = false;
        var ability = Ability();
        ability.IsHostileAbility = true;

        Complete(ability);

        _log.Should().Contain("ApplyRequirements");
    }

    [Test]
    public void A_requirement_that_fails_by_completion_cancels_the_cast_with_the_denial_recorded_and_resumes()
    {
        _canUse = false;
        _recording = true;

        Complete(Ability());

        _log.Should().Equal(
            "ClearBusy",
            "CanUse:1",
            "RecordDenied:Not any more.:True",
            "ClearIdle",
            $"Cancel:{ActivationId}:{ResumeTarget}:True:telegraph-1");
    }

    [Test]
    public void A_denial_is_not_recorded_when_nothing_is_recording()
    {
        _canUse = false;

        Complete(Ability());

        _log.Should().NotContain(entry => entry.StartsWith("RecordDenied", StringComparison.Ordinal));
        _log.Should().Contain($"Cancel:{ActivationId}:{ResumeTarget}:True:telegraph-1");
    }
}
