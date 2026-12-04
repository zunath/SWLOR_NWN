using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The commit of a cast (P5-16u5), through the part's public member over scripted neighbours: the activation action and the stance
/// toggle-off, the record, the timing bar, the channel's up-front impact, the synchronous interruption check and the scheduled
/// completion.
/// </summary>
[TestFixture]
public class AbilityCastCommitServiceTests
{
    private const uint Activator = 1301;
    private const uint Target = 1302;
    private const uint ResumeTarget = 1303;
    private const string ActivationId = "activation-1";
    private const FeatType Feat = FeatType.Flash1;

    private readonly List<string> _log = new();
    private readonly WeaponAbilityTraitActivation _traits = new(new PairedRangedAbilityTraitsSnapshot(Guid.Empty, true, false, 0, 4), 0);
    private readonly List<string> _telegraphIds = new() { "telegraph-1" };
    private readonly IReadOnlyList<TelegraphGeometry> _geometry = new List<TelegraphGeometry>();
    private readonly Vector3 _position = new(4, 5, 6);
    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _plugin = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _pluginScope = null!;
    private AbilityCastCommitService _service = null!;
    private bool _recording;
    private bool _isPlayer;
    private bool _toggleDeactivation;
    private int _status;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _recording = false;
        _isPlayer = false;
        _toggleDeactivation = false;
        _status = (int)ActivationStatus.Started;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer);
        _engine.SetReturnHandler("GetLocalInt", args => _status);
        _engineScope = NWScriptRuntime.Override(_engine);
        _plugin = new FakePlayerPlugin();
        _pluginScope = PlayerPluginRuntime.Override(_plugin);

        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderProxy);
        recorderProxy.On("get_IsRecording", args => _recording);

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordProxy);
        recordProxy
            .On("TakeToggleDeactivation", args => _toggleDeactivation)
            .On("RecordAbilityCast", args => Log($"RecordCast:{args[5]}:{args[6]}"));

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy
            .On("ClearAbilityActivationIdleSnapshots", args => Log("ClearIdle"))
            .On("ClearActiveAbilityActivation", args => Log($"ClearActive:{args[1]}"))
            .On("CancelActivationTargetingTelegraphs", args => Log($"CancelTelegraphs:{string.Join(",", (List<string>)args[0]!)}"))
            .On("ResumeAttack", args => Log($"Resume:{args[1]}"))
            .On("ApplyRequirementEffects", args => Log("ApplyRequirements"))
            .On("HandleStealthBreaking", args => Log("StealthBreak"));

        var melee = ScriptedProxy.Create<IMeleeTechniqueService>(out var meleeProxy);
        meleeProxy.On("HoldSetupForCast", args => Log($"HoldSetup:{args[3]}"));

        var impactRun = ScriptedProxy.Create<IAbilityImpactRunService>(out var impactRunProxy);
        impactRunProxy.On("ExecuteAbilityImpact", args =>
        {
            _log.Add($"Impact:{(ReferenceEquals(args[6], _traits) ? "traits" : "other")}");
            return null;
        });

        var recast = ScriptedProxy.Create<IRecastService>(out var recastProxy);
        recastProxy.On("ApplyRecastDelay", args => Log($"Recast:{args[2]}"));

        var activity = ScriptedProxy.Create<IActivityService>(out var activityProxy);
        activityProxy.On("SetBusy", args => Log($"SetBusy:{args[1]}"));

        var interruption = ScriptedProxy.Create<IAbilityInterruptionService>(out var interruptionProxy);
        interruptionProxy.On("CheckForActivationInterruption", args => Log($"MovementCheck:{args[2]}:{args[3]}"));

        var completion = ScriptedProxy.Create<IAbilityCastCompletionService>(out var completionProxy);
        completionProxy.On("CompleteActivation", args =>
        {
            _log.Add($"Complete:{args[6]}:{args[7]}:{args[8]}");
            return null;
        });

        _service = new AbilityCastCommitService(recorder, recordAbility, steps, melee, impactRun, recast, activity, interruption, completion);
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

    private static Location Place() => EngineStructures.Create<Location>(1);

    private static AbilityDetail Ability(Func<bool?>? action = null) => new()
    {
        Name = "Probe",
        ActivationAction = action == null ? null : (_, _, _, _) => action() ?? false
    };

    private void Commit(AbilityDetail ability, float activationDelay = 2f, float recastDelay = 12f) =>
        _service.CommitActivation(
            Activator, Target, Feat, ability, Place(), _traits, ActivationId, activationDelay, recastDelay, _position,
            ResumeTarget, _telegraphIds, _geometry);

    private void RunSchedule(float delay) =>
        ((Action)_engine.CallsTo("DelayCommand").Last(call => (float)call.Arguments[0]! == delay).Arguments[1]!)();

    [Test]
    public void An_ability_with_no_activation_action_holds_its_setup_marks_the_caster_busy_and_schedules_the_completion()
    {
        Commit(Ability());

        _log.Should().Equal($"HoldSetup:{ActivationId}", $"SetBusy:{ActivityStatusType.AbilityActivation}");
        _engine.CallsTo("DelayCommand").Should().ContainSingle().Which.Arguments[0].Should().Be(2f);

        RunSchedule(2f);

        _log.Should().Equal(
            $"HoldSetup:{ActivationId}",
            $"SetBusy:{ActivityStatusType.AbilityActivation}",
            $"MovementCheck:{_position}:False",
            $"Complete:{ActivationId}:12:{ResumeTarget}");
    }

    [Test]
    public void An_instant_cast_completes_without_a_movement_recheck()
    {
        Commit(Ability(), activationDelay: 0f);

        RunSchedule(0f);

        _log.Should().NotContain(entry => entry.StartsWith("MovementCheck", StringComparison.Ordinal));
        _log.Should().Contain($"Complete:{ActivationId}:12:{ResumeTarget}");
    }

    [Test]
    public void A_recorded_cast_is_written_with_its_delay()
    {
        _recording = true;

        Commit(Ability(), activationDelay: 1.5f);

        _log.Should().Contain("RecordCast:1.5:False").And.NotContain(entry => entry.StartsWith("ClearIdle", StringComparison.Ordinal));
    }

    [TestCase(true, 2f, 1)]
    [TestCase(true, 0f, 0)]
    [TestCase(false, 2f, 0)]
    public void Only_a_player_with_a_delay_gets_a_timing_bar(bool isPlayer, float delay, int expectedBars)
    {
        _isPlayer = isPlayer;

        Commit(Ability(), activationDelay: delay);

        _plugin.CallsTo("StartGuiTimingBar").Should().HaveCount(expectedBars);
        if (expectedBars == 1)
            _plugin.CallsTo("StartGuiTimingBar").Single().Arguments.Take(3).Should().Equal(Activator, 2f, string.Empty);
    }

    [Test]
    public void An_action_that_declines_ends_the_activation_and_resumes_the_attack_with_nothing_scheduled()
    {
        Commit(Ability(() => false));

        _log.Should().Equal(
            "ClearIdle", $"ClearActive:{ActivationId}", "CancelTelegraphs:telegraph-1", $"Resume:{ResumeTarget}");
        _engine.CallsTo("DeleteLocalInt").Should().ContainSingle().Which.Arguments.Should().Equal(Activator, ActivationId);
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [Test]
    public void A_stance_toggled_off_is_still_recorded_as_a_use()
    {
        _recording = true;
        _toggleDeactivation = true;

        Commit(Ability(() => false), activationDelay: 0f);

        _log.Should().StartWith("RecordCast:0:True");
    }

    [Test]
    public void A_declined_action_that_is_not_a_toggle_off_records_nothing()
    {
        _recording = true;
        _toggleDeactivation = false;

        Commit(Ability(() => false));

        _log.Should().NotContain(entry => entry.StartsWith("RecordCast", StringComparison.Ordinal));
    }

    [Test]
    public void A_channel_pays_hits_and_starts_its_recast_before_the_caster_is_marked_busy()
    {
        var ability = Ability();
        ability.IsChanneled = true;

        Commit(ability, recastDelay: 7f);

        _log.Should().Equal(
            $"HoldSetup:{ActivationId}", "ApplyRequirements", "StealthBreak", "Impact:traits", "Recast:7", $"SetBusy:{ActivityStatusType.AbilityActivation}");
    }

    [Test]
    public void A_synchronous_interruption_leaves_only_its_marker_to_clear_and_schedules_nothing()
    {
        var ability = Ability(() =>
        {
            _status = (int)ActivationStatus.Interrupted;
            return true;
        });

        Commit(ability);

        _log.Should().Equal($"HoldSetup:{ActivationId}", $"ClearActive:{ActivationId}");
        _engine.CallsTo("DeleteLocalInt").Should().ContainSingle();
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }
}
