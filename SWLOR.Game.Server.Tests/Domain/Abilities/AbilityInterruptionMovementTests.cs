using System.Numerics;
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
/// The movement check of a cast (P5-16u5, moved from the cast with its recursion unchanged): only a player is checked, only a
/// started cast is interrupted, a step in any axis interrupts it with the cause "moved", and the check repeats every half second
/// unless it was asked to run once.
/// </summary>
[TestFixture]
public class AbilityInterruptionMovementTests
{
    private const uint Activator = 1601;
    private const string ActivationId = "activation-1";

    private readonly List<string> _log = new();
    private readonly AbilityImpactStore _store = new();
    private readonly Vector3 _origin = new(1, 2, 3);
    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _plugin = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _pluginScope = null!;
    private AbilityInterruptionService _service = null!;
    private bool _isPlayer;
    private int _status;
    private Vector3 _position;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _isPlayer = true;
        _status = (int)ActivationStatus.Started;
        _position = _origin;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer);
        _engine.SetReturnHandler("GetLocalInt", args => _status);
        _engine.SetReturnHandler("GetPosition", args => _position);
        _engineScope = NWScriptRuntime.Override(_engine);
        _plugin = new FakePlayerPlugin();
        _pluginScope = PlayerPluginRuntime.Override(_plugin);

        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderProxy);
        recorderProxy.On("get_IsRecording", args => true);

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordProxy);
        recordProxy.On("RecordAbilityInterrupted", args =>
        {
            _log.Add($"Record:{args[2]}");
            return null;
        });

        var messaging = ScriptedProxy.Create<IMessagingService>(out var messagingProxy);
        messagingProxy.On("SendMessageNearbyToPlayers", args => null);

        var names = ScriptedProxy.Create<IPlayerNameService>(out var namesProxy);
        namesProxy.On("GetDisplayName", args => "Name");

        var activity = ScriptedProxy.Create<IActivityService>(out var activityProxy);
        activityProxy.On("ClearBusy", args => null);

        var resources = ScriptedProxy.Create<ICombatResourcesService>(out var resourcesProxy);
        resourcesProxy.On("CompleteAbilityStaminaCostContext", args => null);

        var animation = ScriptedProxy.Create<INamedAnimationService>(out var animationProxy);
        animationProxy.On("Stop", args => null);

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy
            .On("CancelActivationTargetingTelegraphs", args => null)
            .On("ClearAbilityActivationIdleSnapshots", args => null)
            .On("ResumeAttack", args => null);

        _service = new AbilityInterruptionService(
            _store, recorder, recordAbility, messaging, names, activity, resources, animation, steps);
        _store.SetActiveAbilityActivation(Activator, new AbilityActiveActivation
        {
            ActivationId = ActivationId,
            Ability = new AbilityDetail { Name = "Probe" },
            TelegraphIds = new List<string>()
        });
    }

    [TearDown]
    public void TearDown()
    {
        _pluginScope.Dispose();
        _engineScope.Dispose();
    }

    private void Delayed() =>
        ((Action)_engine.CallsTo("DelayCommand").Last().Arguments[1]!)();

    [Test]
    public void A_creature_that_is_not_a_player_is_never_checked()
    {
        _isPlayer = false;
        _position = new Vector3(9, 9, 9);

        _service.CheckForActivationInterruption(Activator, ActivationId, _origin);

        _log.Should().BeEmpty();
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [TestCase((int)ActivationStatus.Interrupted)]
    [TestCase((int)ActivationStatus.Completed)]
    public void A_cast_that_is_no_longer_started_is_left_alone_and_not_checked_again(int status)
    {
        _status = status;
        _position = new Vector3(9, 9, 9);

        _service.CheckForActivationInterruption(Activator, ActivationId, _origin);

        _log.Should().BeEmpty();
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [TestCase(1f, 0f, 0f)]
    [TestCase(0f, 1f, 0f)]
    [TestCase(0f, 0f, 1f)]
    public void A_step_in_any_axis_interrupts_the_cast_as_moved_and_ends_the_checks(float dx, float dy, float dz)
    {
        _position = _origin + new Vector3(dx, dy, dz);

        _service.CheckForActivationInterruption(Activator, ActivationId, _origin);

        _log.Should().Equal($"Record:{CombatRecordInterruptCause.Moved}");
        _store.TryGetActiveAbilityActivation(Activator, out _).Should().BeFalse("the interruption released it");
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [Test]
    public void A_caster_who_stays_still_is_checked_again_after_half_a_second_until_the_cast_ends()
    {
        _service.CheckForActivationInterruption(Activator, ActivationId, _origin);

        _log.Should().BeEmpty();
        _engine.CallsTo("DelayCommand").Should().ContainSingle().Which.Arguments[0].Should().Be(0.5f);

        _position = _origin + new Vector3(0, 2, 0);
        Delayed();

        _log.Should().Equal($"Record:{CombatRecordInterruptCause.Moved}");
        _engine.CallsTo("DelayCommand").Should().ContainSingle("a moved caster is not checked again");
    }

    [Test]
    public void A_single_check_does_not_schedule_another()
    {
        _service.CheckForActivationInterruption(Activator, ActivationId, _origin, repeat: false);

        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }
}
