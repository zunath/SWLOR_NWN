using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The dying part of the death service: a fatal blow that can be survived is survived, any other leaves the player dead. The engine is
/// a recording fake and the one seam, the call into the damage taken part, is answered by the test.
/// </summary>
[TestFixture]
public class DeathDyingServiceTests : DeathPartsTestBase
{
    [Test]
    public void OnPlayerDying_KillsThePlayerWhenNothingPreventsIt()
    {
        _dying.OnPlayerDying();

        _dying.Calls.Should().Equal("TryPreventFatalDamage:1001:0:True");
        _engine.CallsTo("EffectDeath").Should().HaveCount(1);
        _engine.CallsTo("ApplyEffectToObject").Should().HaveCount(1);
        _engine.CallsTo("ApplyEffectToObject")[0].Arguments[2].Should().Be(Player);
    }

    [Test]
    public void OnPlayerDying_DoesNothingWhenFatalDamageIsPrevented()
    {
        _dying.PreventFatal = true;

        _dying.OnPlayerDying();

        _dying.Calls.Should().Equal("TryPreventFatalDamage:1001:0:True");
        _engine.CountOf("EffectDeath").Should().Be(0);
        _engine.CountOf("ApplyEffectToObject").Should().Be(0);
    }

    [Test]
    public void OnPlayerDying_AsksAboutThePlayerWhoIsDyingEachTime()
    {
        _engine.SetReturn("GetLastPlayerDying", Hostile);

        _dying.OnPlayerDying();

        _dying.Calls.Should().Equal("TryPreventFatalDamage:2002:0:True");
        _engine.CallsTo("ApplyEffectToObject")[0].Arguments[2].Should().Be(Hostile);
    }
}
