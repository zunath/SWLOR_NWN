using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The weapon queue (P5-16u4, moved from <c>UsePerkFeat.QueueWeaponAbility</c> unchanged), through the real ability state store, a
/// fake engine that records the locals it sets and the delayed calls it schedules, and scripted neighbours that write each call into
/// one ordered log: the order of the steps, the locals a landed hit reads, the 30 second expiry and the attack resume.
/// </summary>
[TestFixture]
public class AbilityWeaponQueueServiceTests
{
    private const uint Activator = 811;
    private const uint Target = 812;
    private const FeatType Feat = (FeatType)9202;

    private readonly List<string> _calls = new();
    private AbilityImpactStore _store = null!;
    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private AbilityWeaponQueueService _service = null!;
    private bool _recording;
    private WeaponAbilityTraitActivation? _captured;

    [SetUp]
    public void SetUp()
    {
        _calls.Clear();
        _recording = false;
        _captured = null;
        _store = new AbilityImpactStore();
        _engine = new FakeNWScript();
        _scope = NWScriptRuntime.Override(_engine);
        _service = new AbilityWeaponQueueService(
            ScriptedService.Create<ICombatRecorderService>(_calls, (member, _) => member == "get_IsRecording" ? _recording : null),
            ScriptedService.Create<ICombatRecordAbilityService>(_calls),
            _store,
            ScriptedService.Create<IAbilityActivationStepsService>(_calls, (member, _) => member == "GetResumeAttackTarget" ? 813u : null),
            ScriptedService.Create<ICombatQueuedWeaponAbilityService>(_calls),
            ScriptedService.Create<ICombatWeaponAbilityDequeueService>(_calls),
            ScriptedService.Create<IQueuedAttackAnimationService>(_calls),
            ScriptedService.Create<IPairedRangedTraitsService>(_calls, (member, _) => member == "CaptureWeaponAbility" ? _captured : null),
            ScriptedService.Create<ICombatAbilityBonusService>(_calls, (member, args) => member == "ApplyAbilityRecastDelayModifiers" ? (float)args[2]! + 1f : null),
            ScriptedService.Create<IRecastService>(_calls));
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private static AbilityDetail Ability(bool displaysMessage = true, AbilityRecastDelayAction? recast = null) => new()
    {
        Name = "Guard Counter I",
        AbilityLevel = 4,
        DisplaysActivationMessage = displaysMessage,
        RecastDelay = recast
    };

    private static string Step(string call) => call[..call.IndexOf('(')];

    [Test]
    public void The_steps_run_in_the_order_the_use_entry_always_ran_them_and_the_locals_name_the_queued_ability()
    {
        var ability = Ability(recast: _ => 5f);

        _service.QueueWeaponAbility(Activator, Target, ability, Feat);

        _calls.Select(Step).Should().Equal(
            "get_IsRecording",
            "GetResumeAttackTarget",
            "RestoreQueuedAbilityFeedback",
            "SuppressQueuedAbilityFeedback",
            "Begin",
            "CaptureWeaponAbility",
            "ApplyRequirementEffects",
            "CommitWeaponAbility",
            "ApplyAbilityRecastDelayModifiers",
            "ApplyRecastDelay",
            "ResumeAttackAfterDelay");
        _engine.CallsTo("SetLocalString").Should().ContainSingle()
            .Which.Arguments.Take(2).Should().Equal(Activator, CombatQueuedWeaponAbilityService.ActiveAbilityIdName);
        _engine.CallsTo("SetLocalInt").Select(call => (call.Arguments[1], call.Arguments[2])).Should().Equal(
            (CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName, (int)Feat),
            (CombatQueuedWeaponAbilityService.ActiveAbilityEffectivePerkLevelName, 4));
        _calls.Single(call => Step(call) == "ApplyAbilityRecastDelayModifiers").Should().EndWith(", 5)");
        _calls.Single(call => Step(call) == "ResumeAttackAfterDelay").Should().Be($"ResumeAttackAfterDelay({Activator}, 813, {0.1f}, True)");
    }

    [Test]
    public void The_recorder_hears_of_the_queue_only_while_it_records()
    {
        _service.QueueWeaponAbility(Activator, Target, Ability(), Feat);
        _calls.Should().NotContain(call => Step(call) == "RecordAbilityQueued");

        _calls.Clear();
        _recording = true;
        _service.QueueWeaponAbility(Activator, Target, Ability(), Feat);

        _calls.Select(Step).Take(2).Should().Equal("get_IsRecording", "RecordAbilityQueued");
    }

    [Test]
    public void An_earlier_reservation_and_trait_snapshot_are_dropped_and_the_captured_traits_are_kept()
    {
        _store.TryAddQueuedWeaponAttack(Activator, new AbilityQueuedWeaponAttack { Weapon = 900 });
        _store.SetQueuedWeaponTraits(Activator, new WeaponAbilityTraitActivation(default, 1));
        _captured = new WeaponAbilityTraitActivation(default, 2);

        _service.QueueWeaponAbility(Activator, Target, Ability(), Feat);

        _store.TryGetQueuedWeaponAttack(Activator, out _).Should().BeFalse();
        _store.TryGetQueuedWeaponTraits(Activator, out var traits).Should().BeTrue();
        traits.Should().BeSameAs(_captured);
    }

    [Test]
    public void An_ability_with_no_traits_leaves_no_snapshot_and_no_recast_delay_means_zero_seconds()
    {
        _service.QueueWeaponAbility(Activator, Target, Ability(), Feat);

        _store.TryGetQueuedWeaponTraits(Activator, out _).Should().BeFalse();
        _calls.Single(call => Step(call) == "ApplyAbilityRecastDelayModifiers").Should().EndWith(", 0)");
    }

    [Test]
    public void The_queue_expires_after_thirty_seconds_by_dequeuing_only_its_own_ability_id()
    {
        var ability = Ability(displaysMessage: false);

        _service.QueueWeaponAbility(Activator, Target, ability, Feat);

        var abilityId = (string)_engine.CallsTo("SetLocalString").Single().Arguments[2]!;
        var delayed = _engine.CallsTo("DelayCommand").Single();
        delayed.Arguments[0].Should().Be(30f);
        _calls.Clear();

        ((Action)delayed.Arguments[1]!)();

        _calls.Should().Equal($"DequeueWeaponAbility({Activator}, False, {abilityId})");
    }
}
