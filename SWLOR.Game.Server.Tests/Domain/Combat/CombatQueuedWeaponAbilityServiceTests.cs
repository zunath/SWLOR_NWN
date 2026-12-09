using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The queued weapon ability part (P5-16u3), through its public members over the real ability state store, a fake engine that
/// answers creature locals from a table, and scripted neighbours that write each call into one ordered log: the queries the attack
/// parts read per swing, the attack roll reservation, the clearing, the feedback it hides and the handlers that clear the queue.
/// </summary>
[TestFixture]
public class CombatQueuedWeaponAbilityServiceTests
{
    private const uint Actor = 701;
    private const uint Other = 702;
    private const uint Weapon = 710;
    private const uint Ammunition = 711;
    private const uint Invalid = 0x7F000000;
    private const FeatType Feat = (FeatType)9101;
    private const string AbilityId = "queued-1";

    private readonly Dictionary<(uint, string), int> _ints = new();
    private readonly Dictionary<(uint, string), string> _strings = new();
    private readonly Dictionary<FeatType, AbilityDetail> _abilities = new();
    private readonly List<string> _log = new();
    private AbilityImpactStore _store = null!;
    private FakeNWScript _engine = null!;
    private FakeFeedbackPlugin _feedback = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _feedbackScope = null!;
    private CombatQueuedWeaponAbilityService _service = null!;
    private bool _hasFeat;
    private int _perkLevel;
    private bool _enforceReplacement;
    private bool _currentFeat;
    private bool _pairActive;
    private bool _isPlayer;
    private string _ammunition = "0";

    [SetUp]
    public void SetUp()
    {
        _store = new AbilityImpactStore();
        _ints.Clear();
        _strings.Clear();
        _abilities.Clear();
        _log.Clear();
        _hasFeat = true;
        _perkLevel = 1;
        _enforceReplacement = false;
        _currentFeat = true;
        _pairActive = false;
        _isPlayer = true;
        _ammunition = "0";

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != Invalid);
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer);
        _engine.SetReturnHandler("GetHasFeat", args => _hasFeat);
        _engine.SetReturnHandler("GetLocalInt", args => _ints.GetValueOrDefault(((uint)args[0]!, (string)args[1]!)));
        _engine.SetReturnHandler("GetLocalString", args => _strings.GetValueOrDefault(((uint)args[0]!, (string)args[1]!), string.Empty));
        _engine.SetReturnHandler("Get2DAString", args => _ammunition);
        _engine.SetReturnHandler("GetBaseItemType", args => BaseItem.Invalid);
        _engine.SetReturnHandler("GetItemInSlot", args => (InventorySlot)args[0]! == InventorySlot.RightHand ? Weapon : Ammunition);
        _engineScope = NWScriptRuntime.Override(_engine);
        _feedback = new FakeFeedbackPlugin();
        _feedbackScope = FeedbackPluginRuntime.Override(_feedback);

        var catalog = ScriptedProxy.Create<IAbilityCatalog>(out var catalogProxy);
        catalogProxy
            .On("IsFeatRegistered", args => _abilities.ContainsKey((FeatType)args[0]!))
            .On("GetAbilityDetail", args => _abilities[(FeatType)args[0]!]);

        var perk = ScriptedProxy.Create<IPerkService>(out var perkProxy);
        perkProxy.On("GetPerkLevel", args => _perkLevel);

        var granted = ScriptedProxy.Create<IPerkGrantedFeatService>(out var grantedProxy);
        grantedProxy
            .On("ShouldEnforceActiveAbilityFeatReplacement", args => _enforceReplacement)
            .On("IsCurrentActiveAbilityFeat", args => _currentFeat);

        var pistol = ScriptedProxy.Create<ITwinPistolEquipmentService>(out var pistolProxy);
        pistolProxy.On("IsActivePair", args => _pairActive);

        var animation = ScriptedProxy.Create<IQueuedAttackAnimationService>(out var animationProxy);
        animationProxy.On("Stop", args => Log($"StopAnimation:{args[0]}"));

        var bonus = ScriptedProxy.Create<ICombatQueuedAbilityBonusService>(out var bonusProxy);
        bonusProxy
            .On("ClearQueuedWeaponAbilityActivationBonuses", args => Log($"ClearActivationBonuses:{args[0]}"))
            .On("ClearQueuedWeaponAbilityAttemptBonuses", args => Log($"ClearAttemptBonuses:{args[0]}"));

        var resources = ScriptedProxy.Create<ICombatResourcesService>(out var resourcesProxy);
        resourcesProxy.On("CompleteAbilityStaminaCostContext", args => Log($"CompleteStamina:{args[0]}"));

        _service = new CombatQueuedWeaponAbilityService(_store, catalog, perk, granted, pistol, animation, bonus, resources, FacadeForwarder.For<IWeaponDamageService>());
    }

    [TearDown]
    public void TearDown()
    {
        _feedbackScope.Dispose();
        _engineScope.Dispose();
    }

    private object? Log(string text)
    {
        _log.Add(text);
        return null;
    }

    private AbilityDetail Ability(AbilityActivationType type = AbilityActivationType.Weapon, SkillType skill = SkillType.Force,
        PerkType perk = PerkType.Invalid, int level = 1)
    {
        var ability = new AbilityDetail { ActivationType = type, SkillType = skill, EffectiveLevelPerkType = perk, AbilityLevel = level };
        _abilities[Feat] = ability;
        return ability;
    }

    private void Queue(AbilityDetail? ability = null)
    {
        ability ??= Ability();
        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName)] = (int)Feat;
        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityEffectivePerkLevelName)] = ability.AbilityLevel;
        _strings[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityIdName)] = AbilityId;
    }

    private int Calls(string member) => _engine.CallsTo(member).Count;

    [Test]
    public void The_queued_local_names_are_the_creature_variables_the_ability_code_reads()
    {
        CombatQueuedWeaponAbilityService.ActiveAbilityIdName.Should().Be("ACTIVE_ABILITY_ID");
        CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName.Should().Be("ACTIVE_ABILITY_FEAT_ID");
        CombatQueuedWeaponAbilityService.ActiveAbilityEffectivePerkLevelName.Should().Be("ACTIVE_ABILITY_EFFECTIVE_PERK_LEVEL");
        CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackSuppressedName
            .Should().Be("ACTIVE_ABILITY_WEAPON_INEFFECTIVE_FEEDBACK_SUPPRESSED");
        CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName
            .Should().Be("ACTIVE_ABILITY_WEAPON_INEFFECTIVE_FEEDBACK_WAS_HIDDEN");
    }

    [Test]
    public void A_weapon_ability_is_queued_when_the_creature_holds_its_feat_id()
    {
        _service.IsWeaponAbilityQueued(Actor, Feat).Should().BeFalse();

        Queue();

        _service.IsWeaponAbilityQueued(Actor, Feat).Should().BeTrue();
        _service.IsWeaponAbilityQueued(Actor, (FeatType)1).Should().BeFalse();
    }

    [Test]
    public void No_ability_is_queued_for_an_invalid_creature_or_one_without_an_ability_id()
    {
        _service.TryGetQueuedWeaponAbility(Invalid, out var invalid).Should().BeFalse();
        invalid.Should().BeNull();
        _service.TryGetQueuedWeaponAbility(Actor, out var none).Should().BeFalse();
        none.Should().BeNull();
        _service.HasQueuedWeaponAbility(Actor).Should().BeFalse();
        _engine.CallsTo("DeleteLocalString").Should().BeEmpty("nothing was queued, so nothing is cleared");
    }

    [Test]
    public void A_queued_ability_that_is_still_available_is_returned()
    {
        var ability = Ability();
        Queue(ability);

        _service.TryGetQueuedWeaponAbility(Actor, out var found).Should().BeTrue();
        found.Should().BeSameAs(ability);
        _service.HasQueuedWeaponAbility(Actor).Should().BeTrue();
        _log.Should().BeEmpty("nothing was cleared");
    }

    [Test]
    public void A_queued_feat_without_an_ability_is_cleared_and_not_returned()
    {
        Queue();
        _abilities.Clear();

        _service.TryGetQueuedWeaponAbility(Actor, out var found).Should().BeFalse();

        found.Should().BeNull();
        _log.Should().Contain($"StopAnimation:{Actor}");
        _engine.CallsTo("DeleteLocalString").Should().ContainSingle();
    }

    [Test]
    public void A_queued_ability_that_is_not_a_weapon_ability_is_cleared()
    {
        Queue(Ability(AbilityActivationType.Casted));

        _service.TryGetQueuedWeaponAbility(Actor, out var found).Should().BeFalse();

        found.Should().BeNull();
        _log.Should().Contain($"ClearActivationBonuses:{Actor}");
    }

    [Test]
    public void A_queued_ability_is_cleared_when_the_creature_lost_the_feat()
    {
        Queue();
        _hasFeat = false;

        _service.TryGetQueuedWeaponAbility(Actor, out _).Should().BeFalse();

        _log.Should().Contain($"StopAnimation:{Actor}");
    }

    [TestCase(0, 1, false)]
    [TestCase(1, 2, false)]
    [TestCase(3, 2, true)]
    public void A_queued_ability_needs_the_perk_level_of_its_rank(int perkLevel, int abilityLevel, bool available)
    {
        Queue(Ability(perk: (PerkType)1, level: abilityLevel));
        _perkLevel = perkLevel;

        _service.TryGetQueuedWeaponAbility(Actor, out var found).Should().Be(available);

        (found != null).Should().Be(available);
    }

    [TestCase(false, false, true)]
    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    public void A_queued_ability_replaced_by_another_active_feat_is_cleared(bool enforce, bool current, bool available)
    {
        Queue(Ability(perk: (PerkType)1));
        _perkLevel = 1;
        _enforceReplacement = enforce;
        _currentFeat = current;

        _service.TryGetQueuedWeaponAbility(Actor, out _).Should().Be(available);
    }

    [Test]
    public void A_weapon_skill_can_only_deliver_an_ability_its_skill_allows()
    {
        Queue(Ability(skill: SkillType.TwinPistol));

        _service.TryGetQueuedWeaponAbility(Actor, SkillType.TwinPistol, out var delivered).Should().BeTrue();
        delivered.Should().NotBeNull();
        _service.HasQueuedWeaponAbility(Actor, SkillType.TwinPistol).Should().BeTrue();
        _service.TryGetQueuedWeaponAbility(Actor, SkillType.Force, out var refused).Should().BeFalse("a non-weapon skill cannot deliver a weapon skill's ability");
        refused.Should().BeNull();
        _service.HasQueuedWeaponAbility(Actor, SkillType.Force).Should().BeFalse();
    }

    [Test]
    public void An_attack_index_asks_the_reservation_when_there_is_one()
    {
        Queue(Ability(skill: SkillType.TwinPistol));

        _service.HasQueuedWeaponAbility(Actor, SkillType.TwinPistol, 3).Should().BeTrue("no reservation exists yet");

        _service.ReserveQueuedWeaponAbilityAttack(Actor, 2, Weapon);

        _service.HasQueuedWeaponAbility(Actor, SkillType.TwinPistol, 2).Should().BeTrue();
        _service.HasQueuedWeaponAbility(Actor, SkillType.TwinPistol, 3).Should().BeFalse("another swing of the batch cannot take the reservation");
        _service.BeginWeaponAttackRoll(Actor);
        _service.HasQueuedWeaponAbility(Actor, SkillType.TwinPistol, 2).Should().BeFalse("the reservation of an earlier roll ends with the next attack");
        _service.HasQueuedWeaponAbility(Actor, SkillType.TwinPistol).Should().BeTrue("the queue itself is not the reservation");
    }

    [Test]
    public void Reserving_an_attack_freezes_the_weapon_and_its_ammunition()
    {
        _ammunition = "3";

        _service.ReserveQueuedWeaponAbilityAttack(Actor, 4, Weapon);

        _store.TryGetQueuedWeaponAttack(Actor, out var reservation).Should().BeTrue();
        reservation.AttackIndex.Should().Be(4);
        reservation.Weapon.Should().Be(Weapon);
        reservation.Projectile.Should().Be(Ammunition);
        reservation.TriggeringWeaponDamage.Should().BeNull("a single weapon has no cross-trained launcher");
        reservation.IsCurrentAttack.Should().BeTrue();
        _engine.CallsTo("GetItemInSlot").Select(call => call.Arguments[0]).Should().Contain(InventorySlot.Bullets);
    }

    [TestCase("1", InventorySlot.Arrows)]
    [TestCase("2", InventorySlot.Bolts)]
    [TestCase("3", InventorySlot.Bullets)]
    public void A_ranged_launcher_reserves_the_stack_in_its_ammunition_slot(string ammunitionType, InventorySlot slot)
    {
        _ammunition = ammunitionType;

        _service.ReserveQueuedWeaponAbilityAttack(Actor, 0, Weapon);

        _store.TryGetQueuedWeaponAttack(Actor, out var reservation).Should().BeTrue();
        reservation.Projectile.Should().Be(Ammunition);
        _engine.CallsTo("GetItemInSlot").Select(call => call.Arguments[0]).Should().Contain(slot);
    }

    [Test]
    public void A_melee_weapon_and_an_invalid_weapon_reserve_no_projectile()
    {
        _ammunition = "0";
        _service.ReserveQueuedWeaponAbilityAttack(Actor, 0, Weapon);
        _store.TryGetQueuedWeaponAttack(Actor, out var melee).Should().BeTrue();
        melee.Projectile.Should().Be(Invalid);

        _service.ReserveQueuedWeaponAbilityAttack(Other, 0, Invalid);
        _store.TryGetQueuedWeaponAttack(Other, out var none).Should().BeTrue();
        none.Projectile.Should().Be(Invalid);
        none.Weapon.Should().Be(Invalid);
    }

    [Test]
    public void A_second_reservation_of_a_batch_does_not_replace_the_first()
    {
        _service.ReserveQueuedWeaponAbilityAttack(Actor, 0, Weapon);
        _service.ReserveQueuedWeaponAbilityAttack(Actor, 1, Weapon + 1);

        _store.TryGetQueuedWeaponAttack(Actor, out var reservation).Should().BeTrue();
        reservation.AttackIndex.Should().Be(0);
        reservation.Weapon.Should().Be(Weapon);
    }

    [Test]
    public void The_next_attack_roll_ends_only_the_reservation_of_its_own_creature()
    {
        _service.ReserveQueuedWeaponAbilityAttack(Actor, 0, Weapon);

        _service.BeginWeaponAttackRoll(Other);
        _store.TryGetQueuedWeaponAttack(Actor, out var untouched).Should().BeTrue();
        untouched.IsCurrentAttack.Should().BeTrue();

        _service.BeginWeaponAttackRoll(Actor);
        untouched.IsCurrentAttack.Should().BeFalse();
    }

    [Test]
    public void Clearing_a_queued_ability_drops_its_state_in_order_and_deletes_its_locals()
    {
        Queue();
        _store.SetQueuedWeaponTraits(Actor, new WeaponAbilityTraitActivation(
            new PairedRangedAbilityTraitsSnapshot(Guid.Empty, true, false, 0, 1), 0));
        _store.TryAddQueuedWeaponAttack(Actor, new AbilityQueuedWeaponAttack { Weapon = Weapon });
        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackSuppressedName)] = 1;
        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName)] = 1;

        _service.ClearQueuedAbility(Actor);

        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();
        _store.TryGetQueuedWeaponTraits(Actor, out _).Should().BeFalse();
        _log.Should().Equal($"StopAnimation:{Actor}", $"ClearActivationBonuses:{Actor}", $"ClearAttemptBonuses:{Actor}", $"CompleteStamina:{Actor}");
        _feedback.CallsTo("SetFeedbackMessageHidden").Should().ContainSingle()
            .Which.Arguments.Should().Equal(FeedbackMessageTypes.CombatWeaponNotEffective, true, (uint?)Actor);
        _engine.CallsTo("DeleteLocalString").Should().ContainSingle().Which.Arguments.Should().Equal(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityIdName);
        _engine.CallsTo("DeleteLocalInt").Select(call => call.Arguments[1]).Should().Contain(
            CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName,
            CombatQueuedWeaponAbilityService.ActiveAbilityEffectivePerkLevelName);
    }

    [Test]
    public void Clearing_with_no_registered_feat_skips_the_stamina_context()
    {
        _service.ClearQueuedAbility(Actor);

        _log.Should().Equal($"StopAnimation:{Actor}", $"ClearActivationBonuses:{Actor}", $"ClearAttemptBonuses:{Actor}");
    }

    [Test]
    public void The_login_step_clears_the_queue_of_the_player_it_is_given()
    {
        Queue();

        _service.ClearTemporaryQueuedVariablesFor(Actor);

        _log.Should().Contain($"CompleteStamina:{Actor}");
        _engine.CallsTo("DeleteLocalString").Should().ContainSingle();
    }

    [Test]
    public void The_login_handler_clears_the_entering_player()
    {
        Queue();
        _engine.SetReturn("GetEnteringObject", Actor);

        _service.ClearTemporaryQueuedVariables();

        _log.Should().Contain($"StopAnimation:{Actor}");
    }

    [Test]
    public void Resting_and_changing_equipment_clear_the_queue_of_the_acting_creature()
    {
        _engine.SetReturn("OBJECT_SELF", Actor);

        _service.ClearTemporaryQueuedVariablesOnRest();
        _service.ClearTemporaryQueuedVariablesOnEquip();

        _log.Count(entry => entry == $"StopAnimation:{Actor}").Should().Be(2);
    }

    [Test]
    public void A_destroyed_creature_forgets_its_snapshot_and_reservation_without_clearing_its_locals()
    {
        _engine.SetReturn("OBJECT_SELF", Actor);
        _store.SetQueuedWeaponTraits(Actor, new WeaponAbilityTraitActivation(
            new PairedRangedAbilityTraitsSnapshot(Guid.Empty, true, false, 0, 1), 0));
        _store.TryAddQueuedWeaponAttack(Actor, new AbilityQueuedWeaponAttack());

        _service.ForgetDestroyedQueuedWeaponAbility();

        _store.TryGetQueuedWeaponTraits(Actor, out _).Should().BeFalse();
        _store.TryGetQueuedWeaponAttack(Actor, out _).Should().BeFalse();
        _log.Should().BeEmpty("the object is not touched");
    }

    [Test]
    public void The_weapon_ability_feedback_is_hidden_for_a_player_and_remembered()
    {
        _feedback.SetReturn("GetFeedbackMessageHidden", true);

        _service.SuppressQueuedAbilityFeedback(Actor);

        _engine.CallsTo("SetLocalInt").Select(call => (string)call.Arguments[1]!).Should().Equal(
            CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackSuppressedName,
            CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName);
        _engine.CallsTo("SetLocalInt")[1].Arguments[2].Should().Be(1, "it was already hidden");
        _feedback.CallsTo("SetFeedbackMessageHidden").Should().ContainSingle()
            .Which.Arguments.Should().Equal(FeedbackMessageTypes.CombatWeaponNotEffective, true, (uint?)Actor);
    }

    [Test]
    public void The_weapon_ability_feedback_is_left_alone_for_a_creature_that_is_not_a_player()
    {
        _isPlayer = false;

        _service.SuppressQueuedAbilityFeedback(Actor);
        _service.RestoreQueuedAbilityFeedback(Actor);

        _engine.CallsTo("SetLocalInt").Should().BeEmpty();
        _feedback.CallsTo("SetFeedbackMessageHidden").Should().BeEmpty();
    }

    [Test]
    public void Restoring_the_feedback_needs_a_suppression_to_undo_and_restores_what_was_hidden_before()
    {
        _service.RestoreQueuedAbilityFeedback(Actor);
        _feedback.CallsTo("SetFeedbackMessageHidden").Should().BeEmpty("nothing was suppressed");

        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackSuppressedName)] = 1;
        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName)] = 0;

        _service.RestoreQueuedAbilityFeedback(Actor);

        _feedback.CallsTo("SetFeedbackMessageHidden").Should().ContainSingle()
            .Which.Arguments.Should().Equal(FeedbackMessageTypes.CombatWeaponNotEffective, false, (uint?)Actor);
        _engine.CallsTo("DeleteLocalInt").Should().HaveCount(2);
    }

    [Test]
    public void The_feedback_comes_back_after_a_hit_only_when_no_ability_is_queued()
    {
        _ints[(Actor, CombatQueuedWeaponAbilityService.ActiveAbilityWeaponIneffectiveFeedbackSuppressedName)] = 1;
        Queue();

        _service.RestoreQueuedAbilityFeedbackIfNoQueuedAbility(Actor);
        _feedback.CallsTo("SetFeedbackMessageHidden").Should().BeEmpty("a second ability is queued");

        _strings.Clear();
        _service.RestoreQueuedAbilityFeedbackIfNoQueuedAbility(Actor);
        _feedback.CallsTo("SetFeedbackMessageHidden").Should().ContainSingle();
    }

    [Test]
    public void The_part_clears_through_the_port_the_death_service_takes()
    {
        IQueuedWeaponAbilityClearing port = _service;

        port.ClearQueuedAbility(Actor);

        _log.Should().Contain($"StopAnimation:{Actor}");
    }
}
