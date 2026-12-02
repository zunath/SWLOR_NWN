using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Creatures;

/// <summary>
/// The score calculations that read enmity and status effects, over the services <see cref="AIScoreService"/> was given. The module is the
/// <see cref="AIBench"/> model; enmity, the status effects and their catalog are scripted.
/// </summary>
[TestFixture]
public class AIScoreServiceTests
{
    private AIBench _bench = null!;
    private ScriptedProxy _enmity = null!;
    private ScriptedProxy _statusEffect = null!;
    private AIScoreService _service = null!;
    private AISim _self = null!;
    private IEnmityService _enmityService = null!;
    private IStealthService _stealthService = null!;
    private ICompanionTargetAuthorityService _authority = null!;
    private IEnmityAttackService _enmityAttack = null!;
    private bool _threatSecured;
    private bool _selfHasRedundantEffect;
    private uint _enmityTarget;

    [SetUp]
    public void SetUp()
    {
        _bench = new AIBench();
        var area = _bench.AddArea("area");
        _self = _bench.AddCreature("self", area);
        _threatSecured = false;
        _selfHasRedundantEffect = false;
        _enmityTarget = AIBench.Invalid;

        _enmityService = ScriptedProxy.Create<IEnmityService>(out _enmity);
        _enmity.On("IsThreatSecured", _ => _threatSecured);
        _enmity.On("GetHighestEnmityTarget", _ => _enmityTarget);
        var statusEffect = ScriptedProxy.Create<IStatusEffectService>(out _statusEffect);
        _statusEffect.On("HasAnyActiveEffect", _ => _selfHasRedundantEffect);
        var catalog = ScriptedProxy.Create<IStatusEffectCatalogService>(out var catalogScript);
        catalogScript.On("GetStatusEffectSourceType", _ => StatusEffectSourceType.Normal);
        _authority = ScriptedProxy.Create<ICompanionTargetAuthorityService>(out var authority);
        authority.On("IsRegisteredCompanion", _ => false);
        _enmityAttack = ScriptedProxy.Create<IEnmityAttackService>(out _);
        _stealthService = ScriptedProxy.Create<IStealthService>(out _);
        _service = new AIScoreService(_enmityService, statusEffect, catalog);
    }

    [TearDown]
    public void TearDown() => _bench.Dispose();

    private AIContext NewContext(uint evaluatedTarget = AIBench.Invalid)
    {
        var context = new AIContext(_authority, _enmityService, _enmityAttack, _stealthService, _self.Id, AITriggerType.CombatRound,
            AIBench.Invalid, new AIProfile(), new AIState(), []);
        context.SetEvaluatedTarget(evaluatedTarget);
        return context;
    }

    [Test]
    public void A_taunt_scores_when_the_enmity_service_says_the_threat_has_slipped()
    {
        _threatSecured = false;

        _service.ThreatControl(3)(NewContext(evaluatedTarget: 500)).Should().Be(AIScoreBand.ThreatControl + 3);
        _enmity.Calls.Should().ContainSingle(call => call.Member == "IsThreatSecured" &&
            (uint)call.Arguments[0]! == 500 && (uint)call.Arguments[1]! == _self.Id);
    }

    [Test]
    public void A_taunt_scores_nothing_while_the_threat_is_secured_or_there_is_no_target()
    {
        _threatSecured = true;
        _service.ThreatControl(3)(NewContext(evaluatedTarget: 500)).Should().Be(0);

        _threatSecured = false;
        _service.ThreatControl(3)(NewContext()).Should().Be(0);
    }

    [Test]
    public void A_self_buff_scores_in_a_fight_unless_the_status_effect_service_reports_it_or_a_stronger_one_active()
    {
        _enmityTarget = 500;

        _service.SelfBuff<GuardingStatusEffect>(2)(NewContext()).Should().Be(AIScoreBand.Defensive + 2);

        _selfHasRedundantEffect = true;
        _service.SelfBuff<GuardingStatusEffect>(2)(NewContext()).Should().Be(0);
    }

    [Test]
    public void A_self_buff_scores_nothing_outside_a_fight()
    {
        _enmityTarget = AIBench.Invalid;

        _service.SelfBuff<GuardingStatusEffect>(2)(NewContext()).Should().Be(0);
    }

    [Test]
    public void An_ability_without_its_own_score_is_scored_by_its_kind()
    {
        _enmityTarget = 500;
        var buff = new AbilityDetail { AbilityLevel = 4 };

        _service.Ability(buff)(NewContext()).Should().Be(AIScoreBand.Defensive + 4);

        _selfHasRedundantEffect = true;
        _service.Ability(buff)(NewContext()).Should().Be(0, "the status effect service reports the buff already active");
    }

    [Test]
    public void A_hostile_single_target_ability_scores_the_damage_band_for_its_level()
    {
        var strike = new AbilityDetail { IsHostileAbility = true, AbilityLevel = 3 };

        _service.Ability(strike)(NewContext()).Should().Be(AIScoreBand.SingleTargetDamage + 3);
    }

    [Test]
    public void The_members_that_need_no_service_stay_static()
    {
        AIScoreService.Fixed(42)(NewContext()).Should().Be(42);
        AIScoreService.WithTarget(7)(NewContext()).Should().Be(0);
        AIScoreService.WithTarget(7)(NewContext(evaluatedTarget: 500)).Should().Be(7);
    }
}
