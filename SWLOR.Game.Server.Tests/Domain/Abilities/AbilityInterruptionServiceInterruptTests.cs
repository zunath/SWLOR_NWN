using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The interruption of a cast or channel (P5-16u2), through the part's public members over scripted neighbours: which activations
/// it refuses, what it releases and in which order, the damage interruption and the shorter overloads.
/// </summary>
[TestFixture]
public class AbilityInterruptionServiceInterruptTests
{
    private const uint Activator = 801;
    private const uint DamagedBy = 802;
    private const uint Observer = 803;
    private const string ActivationId = "activation-1";

    private readonly List<string> _log = new();
    private readonly AbilityImpactStore _store = new();
    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _plugin = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _pluginScope = null!;
    private AbilityInterruptionService _service = null!;
    private bool _recording;
    private int _status;
    private bool _isPlayer;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _recording = false;
        _status = (int)ActivationStatus.Started;
        _isPlayer = false;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetLocalInt", args => _status);
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer);
        _engineScope = NWScriptRuntime.Override(_engine);
        _plugin = new FakePlayerPlugin();
        _pluginScope = PlayerPluginRuntime.Override(_plugin);

        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderProxy);
        recorderProxy.On("get_IsRecording", args => _recording);

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordAbilityProxy);
        recordAbilityProxy.On("RecordAbilityInterrupted", args =>
        {
            _log.Add($"Record:{args[0]}:{args[2]}:{args[3]}");
            return null;
        });

        var messaging = ScriptedProxy.Create<IMessagingService>(out var messagingProxy);
        messagingProxy.On("SendMessageNearbyToPlayers", args =>
        {
            _log.Add($"Message:{((BuildMessageDelegate)args[1]!)(Observer)}");
            return null;
        });

        var names = ScriptedProxy.Create<IPlayerNameService>(out var namesProxy);
        namesProxy.On("GetDisplayName", args => $"Name{args[0]}for{args[1]}");

        var activity = ScriptedProxy.Create<IActivityService>(out var activityProxy);
        activityProxy.On("ClearBusy", args => Log($"ClearBusy:{args[0]}"));

        var resources = ScriptedProxy.Create<ICombatResourcesService>(out var resourcesProxy);
        resourcesProxy.On("CompleteAbilityStaminaCostContext", args => Log($"CompleteStamina:{args[0]}"));

        var animation = ScriptedProxy.Create<INamedAnimationService>(out var animationProxy);
        animationProxy.On("Stop", args => Log($"StopAnimation:{args[0]}:{args[1]}"));

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy
            .On("CancelActivationTargetingTelegraphs", args => Log($"CancelTelegraphs:{string.Join(",", (List<string>)args[0]!)}"))
            .On("ClearAbilityActivationIdleSnapshots", args => Log($"ClearIdle:{args[0]}"))
            .On("ResumeAttack", args => Log($"Resume:{args[0]}:{args[1]}:{args[2]}"));

        _service = new AbilityInterruptionService(
            _store, recorder, recordAbility, messaging, names, activity, resources, animation, steps);
    }

    [TearDown]
    public void TearDown()
    {
        _pluginScope.Dispose();
        _engineScope.Dispose();
    }

    private object? Log(string entry)
    {
        _log.Add(entry);
        return null;
    }

    private AbilityActiveActivation Start(AbilityDetail? ability = null, bool awaitingImpact = false, uint resumeTarget = DamagedBy)
    {
        var activation = new AbilityActiveActivation
        {
            ActivationId = ActivationId,
            Ability = ability ?? new AbilityDetail { Name = "Probe" },
            TelegraphIds = new List<string> { "t1", "t2" },
            ResumeAttackTarget = resumeTarget,
            IsAwaitingImpact = awaitingImpact
        };
        _store.SetActiveAbilityActivation(Activator, activation);
        return activation;
    }

    [Test]
    public void A_creature_with_no_cast_is_not_interrupted()
    {
        _service.InterruptAbilityActivation(Activator).Should().BeFalse();

        _log.Should().BeEmpty();
    }

    [Test]
    public void A_different_activation_id_leaves_the_cast_alone()
    {
        Start();

        _service.InterruptAbilityActivation(Activator, "another").Should().BeFalse();

        _store.TryGetActiveAbilityActivation(Activator, out _).Should().BeTrue();
        _log.Should().BeEmpty();
    }

    [Test]
    public void A_cast_that_is_no_longer_started_is_not_interrupted_twice()
    {
        Start();
        _status = (int)ActivationStatus.Interrupted;

        _service.InterruptAbilityActivation(Activator).Should().BeFalse();

        _log.Should().BeEmpty();
    }

    [Test]
    public void An_interrupted_cast_releases_everything_it_held_in_order()
    {
        Start();

        _service.InterruptAbilityActivation(Activator).Should().BeTrue();

        _log.Should().Equal(
            "CancelTelegraphs:t1,t2",
            $"Message:Name{Observer}for{Activator}'s ability has been interrupted.",
            $"ClearBusy:{Activator}",
            $"ClearIdle:{Activator}",
            $"Resume:{Activator}:{DamagedBy}:True");
        _engine.CallsTo("RemoveEffectByTag").Single().Arguments[0].Should().Be(Activator);
        _engine.CallsTo("SetLocalInt").Single().Arguments.Should().Equal(Activator, ActivationId, (int)ActivationStatus.Interrupted);
        _store.TryGetActiveAbilityActivation(Activator, out _).Should().BeFalse();
        _plugin.CallsTo("StopGuiTimingBar").Should().BeEmpty("a creature that is not a player has no timing bar");
    }

    [Test]
    public void A_player_cast_stops_the_timing_bar()
    {
        _isPlayer = true;
        Start();

        _service.InterruptAbilityActivation(Activator).Should().BeTrue();

        _plugin.CallsTo("StopGuiTimingBar").Should().ContainSingle();
    }

    [Test]
    public void A_recording_notes_the_interruption_with_its_cause_and_who_dealt_the_damage()
    {
        _recording = true;
        Start();

        _service.InterruptAbilityActivation(Activator, ActivationId, CombatRecordInterruptCause.Damage, DamagedBy);

        _log.Should().StartWith($"Record:{Activator}:{CombatRecordInterruptCause.Damage}:{DamagedBy}");
    }

    [Test]
    public void The_shorter_overloads_record_the_other_cause_and_no_damage_dealer()
    {
        _recording = true;
        Start();
        _service.InterruptAbilityActivation(Activator, ActivationId).Should().BeTrue();
        Start();
        _status = (int)ActivationStatus.Started;
        _service.InterruptAbilityActivation(Activator, ActivationId, CombatRecordInterruptCause.Moved).Should().BeTrue();

        _log.Where(entry => entry.StartsWith("Record:")).Should().Equal(
            $"Record:{Activator}:{CombatRecordInterruptCause.Other}:{AbilityStepsHarness.Invalid}",
            $"Record:{Activator}:{CombatRecordInterruptCause.Moved}:{AbilityStepsHarness.Invalid}");
    }

    [Test]
    public void A_channel_runs_its_interrupt_action()
    {
        var ability = new AbilityDetail { Name = "Channel", IsChanneled = true, ChannelInterruptAction = creature => _log.Add($"Channel:{creature}") };
        Start(ability);

        _service.InterruptAbilityActivation(Activator).Should().BeTrue();

        _log.Should().Contain($"Channel:{Activator}");
    }

    [Test]
    public void A_channel_without_an_interrupt_action_still_ends()
    {
        Start(new AbilityDetail { Name = "Channel", IsChanneled = true, ChannelInterruptAction = null });

        _service.InterruptAbilityActivation(Activator).Should().BeTrue();
    }

    [Test]
    public void An_impact_still_waiting_completes_its_stamina_context()
    {
        Start(awaitingImpact: true);

        _service.InterruptAbilityActivation(Activator).Should().BeTrue();

        _log.Should().Contain($"CompleteStamina:{Activator}");
    }

    [Test]
    public void An_ability_with_an_authored_animation_stops_it_and_its_queued_one()
    {
        Start(new AbilityDetail { Name = "Authored", AuthoredAnimation = new AnimationClip("clip", 1f) });

        _service.InterruptAbilityActivation(Activator).Should().BeTrue();

        _log.Should().Contain($"StopAnimation:{Activator}:True");
    }

    [Test]
    public void Damage_interrupts_a_cast_that_damage_breaks()
    {
        _recording = true;
        Start(new AbilityDetail { Name = "Fragile", IsInterruptedByDamage = true });

        _service.InterruptActivationOnDamage(Activator, DamagedBy).Should().BeTrue();

        _log.Should().StartWith($"Record:{Activator}:{CombatRecordInterruptCause.Damage}:{DamagedBy}");
    }

    [Test]
    public void Damage_leaves_a_cast_that_damage_does_not_break_alone()
    {
        Start(new AbilityDetail { Name = "Sturdy", IsInterruptedByDamage = false });

        _service.InterruptActivationOnDamage(Activator, DamagedBy).Should().BeFalse();

        _store.TryGetActiveAbilityActivation(Activator, out _).Should().BeTrue();
    }

    [Test]
    public void Damage_to_a_creature_with_no_cast_interrupts_nothing()
    {
        _service.InterruptActivationOnDamage(Activator, DamagedBy).Should().BeFalse();
    }

    [Test]
    public void The_reload_hook_interrupts_through_the_public_interruption()
    {
        Start();

        _service.QuiesceForReload(Array.Empty<uint>());

        _store.TryGetActiveAbilityActivation(Activator, out _).Should().BeFalse();
        _log.Should().Contain($"ClearBusy:{Activator}");
    }
}
