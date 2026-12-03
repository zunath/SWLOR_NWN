using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Creatures;

/// <summary>
/// The target selectors that read enmity and stealth, over the services <see cref="AITargetService"/> was given. The module is the
/// <see cref="AIBench"/> model; enmity and stealth are scripted.
/// </summary>
[TestFixture]
public class AITargetServiceTests
{
    private AIBench _bench = null!;
    private ScriptedProxy _enmity = null!;
    private ScriptedProxy _stealth = null!;
    private AITargetService _service = null!;
    private IEnmityService _enmityService = null!;
    private IStealthService _stealthService = null!;
    private ICompanionTargetAuthorityService _authority = null!;
    private IEnmityAttackService _enmityAttack = null!;
    private uint _area;
    private AISim _self = null!;
    private readonly HashSet<uint> _hiddenFromSelf = new();
    private readonly Dictionary<uint, Dictionary<uint, int>> _enmityTowards = new();
    private readonly Dictionary<uint, uint> _highestEnmityTarget = new();

    [SetUp]
    public void SetUp()
    {
        _bench = new AIBench();
        _hiddenFromSelf.Clear();
        _enmityTowards.Clear();
        _highestEnmityTarget.Clear();
        _area = _bench.AddArea("area");
        _self = _bench.AddCreature("self", _area, 0f, 0f);

        _enmityService = ScriptedProxy.Create<IEnmityService>(out _enmity);
        _enmity.On("GetEnmityTowardsAllEnemies", args =>
            _enmityTowards.TryGetValue((uint)args[0]!, out var table) ? new Dictionary<uint, int>(table) : new Dictionary<uint, int>());
        _enmity.On("GetHighestEnmityTarget", args =>
            _highestEnmityTarget.TryGetValue((uint)args[0]!, out var target) ? target : AIBench.Invalid);
        _stealthService = ScriptedProxy.Create<IStealthService>(out _stealth);
        _stealth.On("IsHiddenFrom", args => (uint)args[0]! == _self.Id && _hiddenFromSelf.Contains((uint)args[1]!));
        _authority = ScriptedProxy.Create<ICompanionTargetAuthorityService>(out var authority);
        authority.On("IsRegisteredCompanion", _ => false);
        _enmityAttack = ScriptedProxy.Create<IEnmityAttackService>(out _);
        _service = new AITargetService(_enmityService, _stealthService);
    }

    [TearDown]
    public void TearDown() => _bench.Dispose();

    private AIContext NewContext(IReadOnlyList<uint>? allies = null) =>
        new(_authority, _enmityService, _enmityAttack, _stealthService, _self.Id, AITriggerType.CombatRound, AIBench.Invalid, new AIProfile(), new AIState(), allies ?? []);

    [Test]
    public void A_cluster_is_not_centered_on_an_enemy_the_creature_cannot_see()
    {
        var hidden = _bench.AddPlayer("hidden", _area, 2f, 0f);
        _bench.MakeEnemies(_self.Id, hidden.Id);
        _hiddenFromSelf.Add(hidden.Id);
        _highestEnmityTarget[_self.Id] = hidden.Id;

        _service.HostileCluster(10f, 1)(NewContext()).Should().Be(AIBench.Invalid);

        _stealth.Calls.Should().Contain(call => (uint)call.Arguments[0]! == _self.Id && (uint)call.Arguments[1]! == hidden.Id);
    }

    [Test]
    public void A_cluster_centers_on_the_enmity_target_when_enough_visible_hostiles_stand_around_it()
    {
        var first = _bench.AddPlayer("first", _area, 2f, 0f);
        var second = _bench.AddPlayer("second", _area, 3f, 0f);
        _bench.MakeEnemies(_self.Id, first.Id);
        _bench.MakeEnemies(_self.Id, second.Id);
        _highestEnmityTarget[_self.Id] = first.Id;

        _service.HostileCluster(10f, 2)(NewContext()).Should().Be(first.Id);
        _service.HostileCluster(10f, 3)(NewContext()).Should().Be(AIBench.Invalid);
    }

    [Test]
    public void An_ally_attacker_is_the_enemy_an_ally_has_the_most_enmity_toward()
    {
        var ally = _bench.AddCreature("ally", _area, 1f, 0f);
        var minor = _bench.AddPlayer("minor", _area, 3f, 0f);
        var major = _bench.AddPlayer("major", _area, 4f, 0f);
        _bench.MakeEnemies(_self.Id, minor.Id);
        _bench.MakeEnemies(_self.Id, major.Id);
        _enmityTowards[ally.Id] = new Dictionary<uint, int> { [minor.Id] = 5, [major.Id] = 50 };
        _highestEnmityTarget[_self.Id] = minor.Id;

        _service.AllyAttacker()(NewContext([_self.Id, ally.Id])).Should().Be(major.Id);
    }

    [Test]
    public void An_ally_attacker_skips_an_enemy_that_already_aims_at_the_creature_and_falls_back_to_its_own_target()
    {
        var ally = _bench.AddCreature("ally", _area, 1f, 0f);
        var enemy = _bench.AddPlayer("enemy", _area, 3f, 0f);
        _bench.MakeEnemies(_self.Id, enemy.Id);
        _enmityTowards[ally.Id] = new Dictionary<uint, int> { [enemy.Id] = 50 };
        _highestEnmityTarget[enemy.Id] = _self.Id;
        _highestEnmityTarget[_self.Id] = AIBench.Invalid;

        _service.AllyAttacker()(NewContext([ally.Id])).Should().Be(AIBench.Invalid);
    }

    [Test]
    public void The_default_selector_of_a_friendly_ability_that_needs_no_target_is_the_creature_itself()
    {
        _service.InferDefault(FeatType.Invalid, new AbilityDetail())(NewContext()).Should().Be(_self.Id);
    }

    [Test]
    public void The_default_selector_of_a_hostile_single_target_ability_is_the_enmity_target()
    {
        _highestEnmityTarget[_self.Id] = 777;

        _service.InferDefault(FeatType.Invalid, new AbilityDetail { IsHostileAbility = true })(NewContext()).Should().Be(777);
    }

    [Test]
    public void The_enmity_target_within_range_and_in_sight_is_selected()
    {
        var near = _bench.AddPlayer("near", _area, 3f, 0f);
        var far = _bench.AddPlayer("far", _area, 30f, 0f);
        _highestEnmityTarget[_self.Id] = near.Id;
        AITargetService.HighestEnmityWithinRange(10f)(NewContext()).Should().Be(near.Id);
        AITargetService.HighestEnmityWithinRange(0f)(NewContext()).Should().Be(AIBench.Invalid, "no range selects nothing");

        _highestEnmityTarget[_self.Id] = far.Id;
        AITargetService.HighestEnmityWithinRange(10f)(NewContext()).Should().Be(AIBench.Invalid, "the target is beyond the range");

        _highestEnmityTarget[_self.Id] = near.Id;
        _bench.BlockSight(_self.Id, near.Id);
        AITargetService.HighestEnmityWithinRange(10f)(NewContext()).Should().Be(AIBench.Invalid, "the target is out of sight");
    }

    [Test]
    public void The_creature_itself_is_selected_while_an_enemy_is_within_range()
    {
        var near = _bench.AddPlayer("near", _area, 3f, 0f);
        _highestEnmityTarget[_self.Id] = near.Id;

        AITargetService.SelfWithEnemyWithinRange(10f)(NewContext()).Should().Be(_self.Id);
        AITargetService.SelfWithEnemyWithinRange(1f)(NewContext()).Should().Be(AIBench.Invalid);
    }

    [Test]
    public void The_lowest_health_ally_is_chosen_from_the_context_allies()
    {
        var hurt = _bench.AddCreature("hurt", _area, 1f, 0f);
        hurt.HitPoints = 20;
        var fine = _bench.AddCreature("fine", _area, 2f, 0f);
        fine.HitPoints = 80;

        AITargetService.LowestHealthAlly(false, 10f)(NewContext([hurt.Id, fine.Id])).Should().Be(hurt.Id);
    }

    [Test]
    public void A_self_centered_hostile_area_is_aimed_at_the_creature_when_a_hostile_stands_in_it()
    {
        var enemy = _bench.AddPlayer("enemy", _area, 2f, 0f);
        _bench.MakeEnemies(_self.Id, enemy.Id);
        _highestEnmityTarget[_self.Id] = enemy.Id;
        var area = new AbilityDetail
        {
            IsHostileAbility = true,
            IsAreaAbility = true,
            Targeting = new AbilityTargetingDetail(Spell.Invalid, AbilityTargetingShapeType.Sphere, 8f, 0f,
                AbilityTargetingFlags.OriginOnSelf | AbilityTargetingFlags.HarmsEnemies, null)
        };

        _service.InferDefault(FeatType.Invalid, area)(NewContext()).Should().Be(_self.Id);

        var tooSmall = new AbilityDetail
        {
            IsHostileAbility = true,
            IsAreaAbility = true,
            Targeting = new AbilityTargetingDetail(Spell.Invalid, AbilityTargetingShapeType.Sphere, 0.5f, 0f,
                AbilityTargetingFlags.OriginOnSelf | AbilityTargetingFlags.HarmsEnemies, null)
        };
        _service.InferDefault(FeatType.Invalid, tooSmall)(NewContext()).Should().Be(AIBench.Invalid);
    }

    [Test]
    public void The_members_that_need_no_service_stay_static()
    {
        AITargetService.Self()(NewContext()).Should().Be(_self.Id);
        _highestEnmityTarget[_self.Id] = 555;
        AITargetService.HighestEnmity()(NewContext()).Should().Be(555);
    }
}
