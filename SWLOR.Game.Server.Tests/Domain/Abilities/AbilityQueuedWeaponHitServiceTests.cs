using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The hit of a queued weapon ability (P5-16u4, moved from <c>UsePerkFeat.ResolveQueuedWeaponAbilityHitCore</c> without its state
/// teardown, which is <c>CombatQueuedWeaponAbilityService.CompleteQueuedWeaponAbilityHit</c>): the checks that end a hit before
/// anything runs, the order of the impact, the teardown that runs whether or not the impact did, the handler and the registration.
/// </summary>
[TestFixture]
public class AbilityQueuedWeaponHitServiceTests
{
    private const uint Activator = 821;
    private const uint Target = 822;
    private const uint Weapon = 823;
    private const uint Projectile = 824;
    private const FeatType Feat = (FeatType)9203;
    private const string AbilityId = "queued-hit-1";

    private readonly List<string> _log = new();
    private readonly Dictionary<string, int> _ints = new();
    private readonly Dictionary<string, string> _strings = new();
    private AbilityImpactStore _store = null!;
    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private AbilityQueuedWeaponHitService _service = null!;
    private AbilityDetail? _queued;
    private bool _canTrigger;
    private bool _recording;
    private bool _player;
    private BaseItem _baseItem;
    private bool _impactThrows;
    private AbilityDetail _ability = null!;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _ints.Clear();
        _strings.Clear();
        _canTrigger = true;
        _recording = false;
        _player = true;
        _baseItem = BaseItem.Invalid;
        _impactThrows = false;
        _ability = new AbilityDetail
        {
            Name = "Guard Counter I",
            SkillType = SkillType.Katar,
            ImpactAction = (activator, target, level, _) =>
            {
                _log.Add($"Impact:{activator}:{target}:{level}");
                if (_impactThrows)
                    throw new InvalidOperationException("impact failed");
            }
        };
        _queued = _ability;
        _ints[CombatQueuedWeaponAbilityService.ActiveAbilityEffectivePerkLevelName] = 3;
        _ints[CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName] = (int)Feat;
        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = AbilityId;

        _store = new AbilityImpactStore();
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != 0x7F000000);
        _engine.SetReturnHandler("GetIsPC", _ => _player);
        _engine.SetReturnHandler("GetBaseItemType", _ => _baseItem);
        _engine.SetReturnHandler("GetLocalInt", args => _ints.GetValueOrDefault((string)args[1]!));
        _engine.SetReturnHandler("GetLocalString", args => _strings.GetValueOrDefault((string)args[1]!, string.Empty));
        _scope = NWScriptRuntime.Override(_engine);

        var queuedPart = ScriptedService.Create<ICombatQueuedWeaponAbilityService>(_log, (member, args) =>
        {
            if (member != "TryGetQueuedWeaponAbility")
                return null;
            args[1] = _queued;
            return _queued != null;
        });
        _service = new AbilityQueuedWeaponHitService(
            _store,
            queuedPart,
            ScriptedService.Create<ICombatQueriesService>(_log, (member, _) => member == "CanItemTriggerWeaponAbility" ? _canTrigger : null),
            ScriptedService.Create<IAbilityActivationStepsService>(_log),
            ScriptedService.Create<ICombatRecorderService>(_log, (member, _) => member == "get_IsRecording" ? _recording : null),
            ScriptedService.Create<ICombatRecordAbilityService>(_log),
            ScriptedService.Create<IAbilityImpactLifecycleService>(_log, (member, _) => member == "EndAbilityImpact" ? new AbilityImpactSummary() : null),
            ScriptedService.Create<ICombatAbilityActivationService>(_log),
            ScriptedService.Create<ICombatAbilityHitRidersService>(_log),
            ScriptedService.Create<IMimicryWitnessService>(_log));
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private static string Step(string call) => call.Contains('(') ? call[..call.IndexOf('(')] : call;

    private void Resolve(uint activator = Activator, uint item = Weapon, string? expectedAbilityId = null,
        AbilityQueuedWeaponAttack? reservation = null, Action? beforeImpact = null) =>
        _service.ResolveQueuedWeaponAbilityHitCore(activator, Target, item, expectedAbilityId, reservation, beforeImpact);

    private void AssertNothingRan() =>
        _log.Select(Step).Should().NotContain(new[] { "HandleStealthBreaking", "BeginAbilityImpact", "CompleteQueuedWeaponAbilityHit" });

    [Test]
    public void A_hit_runs_the_stealth_break_the_impact_its_effects_and_then_the_teardown_in_that_order()
    {
        _service.ResolveQueuedWeaponAbilityHit(Activator, Target, Weapon);

        _log.Select(Step).Where(step => step != "get_IsRecording").Should().Equal(
            "TryGetQueuedWeaponAbility",
            "CanItemTriggerWeaponAbility",
            "HandleStealthBreaking",
            "BeginAbilityAttribution",
            "BeginAbilityImpact",
            $"Impact:{Activator}:{Target}:3",
            "EndAbilityImpact",
            "ApplyAbilityActivatedEffects",
            "ApplyAbilityImpactEffects",
            "CompleteQueuedWeaponAbilityHit");
    }

    [Test]
    public void The_recorder_hears_the_impact_only_while_it_records()
    {
        _recording = true;

        Resolve();

        _log.Select(Step).Should().Contain("RecordAbilityImpact");
        _log.Clear();
        _recording = false;

        Resolve();

        _log.Select(Step).Should().NotContain("RecordAbilityImpact");
    }

    [Test]
    public void A_creature_that_is_not_a_player_tells_the_mimicry_witness_which_ability_it_used()
    {
        _player = false;

        Resolve();

        _log.Should().Contain($"OnCreatureAbilityUsed({Activator}, {Feat})");

        _log.Clear();
        _player = true;
        Resolve();

        _log.Select(Step).Should().NotContain("OnCreatureAbilityUsed");
    }

    [Test]
    public void The_teardown_and_the_abort_run_when_the_impact_throws()
    {
        _impactThrows = true;

        var resolve = () => Resolve();

        resolve.Should().Throw<InvalidOperationException>().WithMessage("impact failed");
        _log.Select(Step).Should().Contain(new[] { "AbortAbilityImpact", "CompleteQueuedWeaponAbilityHit" });
        _log.Select(Step).Should().NotContain("EndAbilityImpact");
        _log.Last().Should().Be($"CompleteQueuedWeaponAbilityHit({Activator}, {_ability})");
    }

    [Test]
    public void The_teardown_alone_runs_without_an_abort_once_the_impact_has_ended()
    {
        Resolve();

        _log.Select(Step).Should().NotContain("AbortAbilityImpact");
        _log.Last().Should().Be($"CompleteQueuedWeaponAbilityHit({Activator}, {_ability})");
    }

    [Test]
    public void The_callback_before_the_impact_runs_before_the_stealth_break()
    {
        Resolve(beforeImpact: () => _log.Add("Before"));

        _log.Select(Step).Should().ContainInOrder("CanItemTriggerWeaponAbility", "Before", "HandleStealthBreaking", "BeginAbilityImpact");
    }

    [Test]
    public void An_invalid_activator_or_another_abilitys_id_ends_the_hit_before_anything_is_read()
    {
        Resolve(activator: 0x7F000000);
        Resolve(expectedAbilityId: "another-ability");

        _log.Should().BeEmpty();
    }

    [Test]
    public void The_matching_ability_id_lets_the_hit_through()
    {
        Resolve(expectedAbilityId: AbilityId);

        _log.Select(Step).Should().Contain("CompleteQueuedWeaponAbilityHit");
    }

    [Test]
    public void A_reservation_other_than_the_expected_one_ends_the_hit()
    {
        _store.TryAddQueuedWeaponAttack(Activator, new AbilityQueuedWeaponAttack { Weapon = Weapon });

        Resolve(expectedAbilityId: AbilityId, reservation: new AbilityQueuedWeaponAttack { Weapon = Weapon });

        AssertNothingRan();
    }

    [Test]
    public void An_item_that_is_neither_the_launcher_nor_its_projectile_cannot_consume_the_reservation()
    {
        _store.TryAddQueuedWeaponAttack(Activator, new AbilityQueuedWeaponAttack { Weapon = Weapon, Projectile = Projectile });

        Resolve(item: Weapon + 100);
        AssertNothingRan();

        Resolve(item: Projectile);
        _log.Select(Step).Should().Contain("CompleteQueuedWeaponAbilityHit");
    }

    [Test]
    public void The_launcher_owns_the_impact_even_when_its_projectile_delivered_the_callback()
    {
        var traits = new WeaponAbilityTraitActivation(default, 1);
        _store.SetQueuedWeaponTraits(Activator, traits);
        var reservation = new AbilityQueuedWeaponAttack { Weapon = Weapon, Projectile = Projectile, TriggeringWeaponDamage = 12 };
        _store.TryAddQueuedWeaponAttack(Activator, reservation);

        Resolve(item: Projectile, expectedAbilityId: AbilityId, reservation: reservation);

        traits.PrimaryWeapon.Should().Be(Weapon);
        _log.Should().Contain(call => call.StartsWith($"CanItemTriggerWeaponAbility({Weapon},"));
    }

    [Test]
    public void A_hit_started_by_the_creatures_own_armor_ends_without_touching_the_queue()
    {
        _baseItem = BaseItem.Armor;

        Resolve();

        _log.Should().BeEmpty();
    }

    [Test]
    public void A_creature_with_no_queued_ability_or_a_weapon_that_cannot_trigger_it_ends_the_hit()
    {
        _queued = null;
        Resolve();
        AssertNothingRan();

        _queued = _ability;
        _canTrigger = false;
        Resolve();
        AssertNothingRan();
    }

    [Test]
    public void The_item_hit_handler_resolves_the_hit_of_the_creature_the_event_runs_on()
    {
        _engine.SetReturn("OBJECT_SELF", Activator);
        _engine.SetReturn("GetSpellTargetObject", Target);
        _engine.SetReturn("GetSpellCastItem", Weapon);

        _service.ProcessQueuedWeaponAbility();

        _log.Should().Contain($"Impact:{Activator}:{Target}:3");
        _log.Should().Contain($"CanItemTriggerWeaponAbility({Weapon}, Katar)");
    }

    [Test]
    public void The_registration_handler_gives_the_queued_part_this_service_as_its_listener()
    {
        IQueuedWeaponAbilityHitListener? registered = null;
        var queuedPart = ScriptedService.Create<ICombatQueuedWeaponAbilityService>(_log, (member, args) =>
        {
            if (member == "RegisterQueuedWeaponAbilityHitListener")
                registered = (IQueuedWeaponAbilityHitListener)args[0]!;
            return null;
        });
        var service = new AbilityQueuedWeaponHitService(_store, queuedPart, null!, null!, null!, null!, null!, null!, null!, null!);

        service.RegisterQueuedWeaponAbilityHits();

        registered.Should().BeSameAs(service);
    }
}
