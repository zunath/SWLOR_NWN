using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Social;

namespace SWLOR.Game.Server.Tests.Domain.Social;

/// <summary>
/// Standing Ovation's cooldown table: a player's last ovation is kept and read back, an ovation forgets the cooldowns that have
/// run out, and a hot reload carries the table, both from this build and from a build that still kept it on the Inspired effect.
/// </summary>
[TestFixture]
public class StandingOvationServiceTests
{
    private const string FormerOwner = "SWLOR.Game.Server.Feature.StatusEffectDefinition.InspiredStatusEffect";
    private static readonly DateTime Start = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [Test]
    public void A_new_service_remembers_no_ovation()
    {
        new StandingOvationService().GetLastOvation("player-1").Should().BeNull();
    }

    [Test]
    public void RememberOvation_keeps_the_time_by_player()
    {
        var service = new StandingOvationService();

        service.RememberOvation("player-1", Start);
        service.RememberOvation("player-2", Start.AddSeconds(30));

        service.GetLastOvation("player-1").Should().Be(Start);
        service.GetLastOvation("player-2").Should().Be(Start.AddSeconds(30));
        service.GetLastOvation("player-3").Should().BeNull();
    }

    [Test]
    public void RememberOvation_forgets_the_cooldowns_that_ran_out_and_keeps_the_others()
    {
        var service = new StandingOvationService();
        var cooldown = PerformanceAudienceRules.StandingOvationCooldownSeconds;
        service.RememberOvation("expired", Start);
        service.RememberOvation("running", Start.AddSeconds(1));

        service.RememberOvation("player-1", Start.AddSeconds(cooldown));

        service.GetLastOvation("expired").Should().BeNull("its cooldown ran out when the next ovation went off");
        service.GetLastOvation("running").Should().Be(Start.AddSeconds(1), "one second of its cooldown is left");
        service.GetLastOvation("player-1").Should().Be(Start.AddSeconds(cooldown));
    }

    [Test]
    public void The_cooldowns_survive_the_reload_carry()
    {
        var oldBuild = new StandingOvationService();
        oldBuild.RememberOvation("player-1", Start);
        var carrier = new ReloadStateCarrier(typeof(StandingOvationService).Assembly);
        var fields = new[] { CooldownField() };
        var text = carrier.Write(fields, oldBuild);

        var newBuild = new StandingOvationService();
        carrier.Read(fields, newBuild, text);

        newBuild.GetLastOvation("player-1").Should().Be(Start);
        CooldownField().GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Carried);
    }

    [Test]
    public void A_build_that_kept_the_cooldowns_on_the_Inspired_effect_hands_them_to_the_service()
    {
        // The older build wrote its static table under the Inspired effect's name, with the same field name.
        var donor = new StandingOvationService();
        donor.RememberOvation("player-1", Start);
        var carrier = new ReloadStateCarrier(typeof(StandingOvationService).Assembly);
        var store = new Dictionary<string, string>
        {
            [ReloadStateCarrier.KeyPrefix + FormerOwner] = carrier.Write(new[] { CooldownField() }, donor),
        };
        var newBuild = new StandingOvationService();
        var taken = new List<string>();

        carrier.Invoking(c => c.AdoptAll(type => type == typeof(StandingOvationService) ? newBuild : null, key =>
        {
            taken.Add(key);
            return store.TryGetValue(key, out var text) ? text : null;
        })).Should().NotThrow();

        newBuild.GetLastOvation("player-1").Should().Be(Start);
        taken.Should().Contain(ReloadStateCarrier.KeyPrefix + FormerOwner);
        CooldownField().GetCustomAttribute<ReloadCarriedFromAttribute>()!.FormerOwner.Should().Be(FormerOwner);
    }

    private static FieldInfo CooldownField() =>
        typeof(StandingOvationService).GetField("_lastOvationByPlayer", BindingFlags.NonPublic | BindingFlags.Instance)!;
}
