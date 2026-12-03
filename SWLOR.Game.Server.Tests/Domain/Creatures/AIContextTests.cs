using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Creatures;

/// <summary>
/// What an <see cref="AIContext"/> asks the four services its creator passes it: the companion target authority, enmity, the enmity attack
/// target and stealth. Each is scripted, so a call that reached a different instance would throw.
/// </summary>
[TestFixture]
public class AIContextTests
{
    private const uint Self = 100;
    private const uint Enemy = 200;
    private const uint Companion = 300;

    private ScriptedProxy _authority = null!;
    private ScriptedProxy _enmity = null!;
    private ScriptedProxy _enmityAttack = null!;
    private ScriptedProxy _stealth = null!;
    private bool _selfIsCompanion;

    private AIContext NewContext(uint self = Self, IReadOnlyList<uint>? allies = null)
    {
        var authority = ScriptedProxy.Create<ICompanionTargetAuthorityService>(out _authority);
        _authority.On("IsRegisteredCompanion", args => _selfIsCompanion && (uint)args[0]! == self);
        _authority.On("PeekAuthorizedTarget", _ => Companion);
        var enmity = ScriptedProxy.Create<IEnmityService>(out _enmity);
        _enmity.On("GetHighestEnmityTarget", _ => Enemy);
        var enmityAttack = ScriptedProxy.Create<IEnmityAttackService>(out _enmityAttack);
        _enmityAttack.On("GetHighestEnmityAttackTarget", _ => Enemy + 1);
        var stealth = ScriptedProxy.Create<IStealthService>(out _stealth);
        return new AIContext(authority, enmity, enmityAttack, stealth, self, AITriggerType.Heartbeat, 0, new AIProfile(), new AIState(), allies);
    }

    [SetUp]
    public void SetUp() => _selfIsCompanion = false;

    [Test]
    public void A_creature_that_is_not_a_companion_aims_at_its_highest_enmity_target()
    {
        var context = NewContext();

        context.CurrentEnmityTarget.Should().Be(Enemy);

        _authority.Calls.Select(call => call.Member).Should().Equal("IsRegisteredCompanion");
        _enmity.Calls.Select(call => call.Member).Should().Equal("GetHighestEnmityTarget");
        _enmityAttack.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_registered_companion_aims_at_the_target_the_authority_allows()
    {
        _selfIsCompanion = true;
        var context = NewContext();

        context.CurrentEnmityTarget.Should().Be(Companion);

        _authority.Calls.Select(call => call.Member).Should().Equal("IsRegisteredCompanion", "PeekAuthorizedTarget");
        _enmity.Calls.Should().BeEmpty();
    }

    [Test]
    public void The_enmity_target_is_read_once()
    {
        var context = NewContext();

        _ = context.CurrentEnmityTarget;
        _ = context.CurrentEnmityTarget;

        _enmity.Calls.Should().ContainSingle();
    }

    [Test]
    public void The_attackable_target_comes_from_the_enmity_attack_service_for_a_creature_that_is_not_a_companion()
    {
        var context = NewContext();

        context.UseAttackableEnmityTarget();

        context.CurrentEnmityTarget.Should().Be(Enemy + 1);
        _enmityAttack.Calls.Select(call => call.Member).Should().Equal("GetHighestEnmityAttackTarget");
        _enmity.Calls.Should().BeEmpty("the attackable target replaces the plain enmity read");
    }

    [Test]
    public void The_attackable_target_of_a_companion_is_the_authorized_one()
    {
        _selfIsCompanion = true;
        var context = NewContext();

        context.UseAttackableEnmityTarget();

        context.CurrentEnmityTarget.Should().Be(Companion);
        _enmityAttack.Calls.Should().BeEmpty();
    }

    [Test]
    public void Hostiles_near_the_target_leave_out_the_ones_stealth_hides_from_the_creature()
    {
        using var bench = new AIBench();
        var area = bench.AddArea("area");
        var self = bench.AddCreature("self", area, 0f, 0f);
        var visible = bench.AddPlayer("visible", area, 1f, 0f);
        var hidden = bench.AddPlayer("hidden", area, 2f, 0f);
        bench.MakeEnemies(self.Id, visible.Id);
        bench.MakeEnemies(self.Id, hidden.Id);
        var context = NewContext(self.Id);
        _stealth.On("IsHiddenFrom", args => (uint)args[0]! == self.Id && (uint)args[1]! == hidden.Id);

        context.CountHostilesNearTarget(10f).Should().Be(1);

        _stealth.Calls.Select(call => (uint)call.Arguments[1]!).Should().BeEquivalentTo(new[] { visible.Id, hidden.Id });
    }
}
