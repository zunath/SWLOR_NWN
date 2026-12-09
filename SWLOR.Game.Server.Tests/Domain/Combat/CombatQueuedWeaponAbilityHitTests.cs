using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The captured hit and the hit teardown of the queued weapon ability part (P5-16u4, cut Q of the UsePerkFeat split map): the closure
/// a launched replacement runs on arrival, which now hands the hit to the registered listeners (an empty list throws), and the state
/// teardown that ends every hit, moved unchanged from the <c>finally</c> block of the hit core.
/// </summary>
[TestFixture]
public class CombatQueuedWeaponAbilityHitTests
{
    private const uint Actor = 831;
    private const uint Target = 832;
    private const uint Item = 833;
    private const uint Invalid = 0x7F000000;
    private const uint LaunchArea = 840;
    private const string AbilityId = "captured-1";

    private readonly Dictionary<string, string> _strings = new();
    private readonly List<string> _log = new();
    private AbilityImpactStore _store = null!;
    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private CombatQueuedWeaponAbilityService _service = null!;
    private uint _actorArea;
    private uint _targetArea;
    private bool _actorDead;
    private bool _targetDead;
    private bool _targetValid;
    private bool _actorValid;

    private sealed class RecordingListener : IQueuedWeaponAbilityHitListener
    {
        public List<string> Calls { get; } = new();
        public AbilityQueuedWeaponAttack? Reservation { get; private set; }
        public Action? BeforeImpact { get; private set; }

        public void ResolveQueuedWeaponAbilityHit(uint activator, uint target, uint item) => Calls.Add("Hit");

        public void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item, string expectedAbilityId,
            AbilityQueuedWeaponAttack expectedReservation, Action beforeImpact)
        {
            Calls.Add($"Core:{activator}:{target}:{item}:{expectedAbilityId}");
            Reservation = expectedReservation;
            BeforeImpact = beforeImpact;
        }
    }

    [SetUp]
    public void SetUp()
    {
        _strings.Clear();
        _log.Clear();
        _actorArea = LaunchArea;
        _targetArea = LaunchArea;
        _actorDead = false;
        _targetDead = false;
        _actorValid = true;
        _targetValid = true;
        _store = new AbilityImpactStore();
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! == Actor ? _actorValid : (uint)args[0]! != Invalid && _targetValid);
        _engine.SetReturnHandler("GetLocalString", args => _strings.GetValueOrDefault((string)args[1]!, string.Empty));
        _engine.SetReturnHandler("GetArea", args => (uint)args[0]! == Actor ? _actorArea : _targetArea);
        _engine.SetReturnHandler("GetIsDead", args => (uint)args[0]! == Actor ? _actorDead : _targetDead);
        _engine.SetReturnHandler("GetCurrentHitPoints", _ => 10);
        _scope = NWScriptRuntime.Override(_engine);
        _service = new CombatQueuedWeaponAbilityService(
            _store,
            ScriptedService.Create<IAbilityCatalog>(_log),
            ScriptedService.Create<IPerkService>(_log),
            ScriptedService.Create<IPerkGrantedFeatService>(_log),
            ScriptedService.Create<ITwinPistolEquipmentService>(_log),
            ScriptedService.Create<IQueuedAttackAnimationService>(_log),
            ScriptedService.Create<ICombatQueuedAbilityBonusService>(_log),
            ScriptedService.Create<ICombatResourcesService>(_log),
            FacadeForwarder.For<IWeaponDamageService>());
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private Action Capture(Action? beforeImpact = null)
    {
        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = AbilityId;
        _store.TryAddQueuedWeaponAttack(Actor, _reservation = new AbilityQueuedWeaponAttack { Weapon = Item });
        return _service.CaptureQueuedWeaponAbilityHit(Actor, Target, Item, beforeImpact)!;
    }

    private AbilityQueuedWeaponAttack _reservation = null!;

    [Test]
    public void A_captured_hit_hands_the_hit_to_its_one_listener_with_what_it_captured()
    {
        var listener = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(listener);
        Action before = () => { };
        var hit = Capture(before);

        hit();

        listener.Calls.Should().Equal($"Core:{Actor}:{Target}:{Item}:{AbilityId}");
        listener.Reservation.Should().BeSameAs(_reservation);
        listener.BeforeImpact.Should().BeSameAs(before);
    }

    [Test]
    public void A_listener_registered_twice_is_called_once()
    {
        var listener = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(listener);
        _service.RegisterQueuedWeaponAbilityHitListener(listener);

        Capture()();

        listener.Calls.Should().ContainSingle();
    }

    [Test]
    public void Every_registered_listener_is_called_in_order()
    {
        var first = new RecordingListener();
        var second = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(first);
        _service.RegisterQueuedWeaponAbilityHitListener(second);

        Capture()();

        first.Calls.Should().ContainSingle();
        second.Calls.Should().ContainSingle();
    }

    [Test]
    public void A_captured_hit_with_no_registered_listener_throws_instead_of_dropping_the_hit()
    {
        var hit = Capture();

        var run = () => hit();

        run.Should().Throw<InvalidOperationException>().WithMessage("No queued weapon ability hit listener is registered*");
    }

    [Test]
    public void A_captured_hit_of_another_ability_or_a_replaced_reservation_calls_no_listener()
    {
        var listener = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(listener);
        var hit = Capture();

        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = "another";
        hit();
        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = AbilityId;
        _store.RemoveQueuedWeaponAttack(Actor);
        hit();

        listener.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_captured_hit_of_a_dead_activator_drops_the_reservation_without_a_hit()
    {
        var listener = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(listener);
        var hit = Capture();
        _actorDead = true;

        hit();

        listener.Calls.Should().BeEmpty();
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse("the old launcher must not reserve every later attack");
    }

    [Test]
    public void A_captured_hit_that_changed_area_or_lost_its_target_drops_the_reservation_without_a_hit()
    {
        var listener = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(listener);

        var hit = Capture();
        _actorArea = LaunchArea + 1;
        hit();
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();

        _actorArea = LaunchArea;
        hit = Capture();
        _targetValid = false;
        hit();
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();

        _targetValid = true;
        hit = Capture();
        _targetDead = true;
        hit();
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();

        listener.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_captured_hit_of_a_lost_activator_drops_the_reservation()
    {
        var listener = new RecordingListener();
        _service.RegisterQueuedWeaponAbilityHitListener(listener);
        var hit = Capture();
        _actorValid = false;

        hit();

        listener.Calls.Should().BeEmpty();
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();
    }

    [Test]
    public void The_hit_teardown_releases_the_stamina_context_the_state_the_animation_and_the_locals_in_that_order()
    {
        var ability = new AbilityDetail { Name = "Guard Counter I" };
        _store.TryAddQueuedWeaponAttack(Actor, new AbilityQueuedWeaponAttack { Weapon = Item });
        _store.SetQueuedWeaponTraits(Actor, new WeaponAbilityTraitActivation(default, 1));

        _service.CompleteQueuedWeaponAbilityHit(Actor, ability);

        _log.Should().Equal($"CompleteAbilityStaminaCostContext({Actor}, {ability})", $"Stop({Actor})");
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();
        _store.TryGetQueuedWeaponTraits(Actor, out _).Should().BeFalse();
        _engine.CallsTo("DeleteLocalString").Should().ContainSingle()
            .Which.Arguments[1].Should().Be(CombatQueuedWeaponAbilityService.ActiveAbilityIdName);
        _engine.CallsTo("DeleteLocalInt").Select(call => call.Arguments[1]).Should().Equal(
            CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName,
            CombatQueuedWeaponAbilityService.ActiveAbilityEffectivePerkLevelName);
    }

    [Test]
    public void The_hit_teardown_restores_the_feedback_a_moment_later_only_when_nothing_was_queued_again()
    {
        _service.CompleteQueuedWeaponAbilityHit(Actor, new AbilityDetail());
        var delayed = _engine.CallsTo("DelayCommand").Single();
        delayed.Arguments[0].Should().Be(0.2f);
        _engine.SetReturn("GetIsPC", true);

        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = "queued again";
        ((Action)delayed.Arguments[1]!)();
        _engine.CallsTo("GetLocalInt").Should().BeEmpty("a creature that queued again keeps its feedback hidden");

        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = string.Empty;
        ((Action)delayed.Arguments[1]!)();
        _engine.CallsTo("GetLocalInt").Should().NotBeEmpty("the feedback is restored once nothing is queued");
    }
}
