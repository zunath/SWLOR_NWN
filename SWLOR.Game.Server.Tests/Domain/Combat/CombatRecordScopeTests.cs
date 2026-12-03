using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The three recorder scopes over stand-ins for what their creator passes: each ends through the service it was given, an
/// inactive (default) scope ends nothing, and none of the three source files reaches a service through the static lookup.
/// </summary>
[TestFixture]
public class CombatRecordScopeTests
{
    private static object Create(Type scope, params object?[] arguments) =>
        Activator.CreateInstance(scope, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;

    [TestCase(0)]
    [TestCase(3)]
    public void An_attribution_scope_restores_the_depth_it_was_created_at_through_its_recording(int depth)
    {
        var recording = ScriptedProxy.Create<ICombatRecording>(out var proxy);
        proxy.On(nameof(ICombatRecording.RestoreAttributionDepth), _ => null);

        var scope = (CombatRecordAttributionScope)Create(typeof(CombatRecordAttributionScope), recording, depth);
        proxy.Calls.Should().BeEmpty("nothing ends before the scope is disposed");
        scope.Dispose();

        proxy.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(depth);
    }

    [Test]
    public void A_default_attribution_scope_ends_nothing()
    {
        default(CombatRecordAttributionScope).Dispose();
    }

    [TestCase(true, 1)]
    [TestCase(false, 0)]
    public void A_healing_reaction_scope_ends_the_reaction_only_when_it_is_active(bool active, int ended)
    {
        var recording = ScriptedProxy.Create<ICombatRecording>(out var proxy);
        proxy.On(nameof(ICombatRecording.EndHealingReaction), _ => null);

        var scope = (CombatRecordHealingReactionScope)Create(typeof(CombatRecordHealingReactionScope), recording, active);
        scope.Dispose();

        proxy.Calls.Should().HaveCount(ended);
    }

    [Test]
    public void A_default_healing_reaction_scope_ends_nothing()
    {
        default(CombatRecordHealingReactionScope).Dispose();
    }

    [Test]
    public void An_ability_cost_scope_completes_the_cost_through_the_service_that_created_it()
    {
        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var proxy);
        CombatRecordAbilityCostScope? completed = null;
        proxy.On(nameof(ICombatRecordAbilityService.CompleteAbilityCost), arguments =>
        {
            completed = (CombatRecordAbilityCostScope)arguments[0]!;
            return null;
        });

        var scope = (CombatRecordAbilityCostScope)Create(
            typeof(CombatRecordAbilityCostScope), recordAbility, 7u, null, 11, 50, 30, default(CombatRecordAttributionScope));
        proxy.Calls.Should().BeEmpty("the cost completes when the scope ends");
        scope.Dispose();

        proxy.Calls.Should().ContainSingle();
        completed.Should().NotBeNull();
        completed!.Value.Should().Be(scope, "the service receives the scope it was asked to complete");
    }

    [Test]
    public void A_default_ability_cost_scope_completes_nothing()
    {
        default(CombatRecordAbilityCostScope).Dispose();
    }

    [TestCase("CombatRecordAbilityCostScope.cs")]
    [TestCase("CombatRecordAttributionScope.cs")]
    [TestCase("CombatRecordHealingReactionScope.cs")]
    public void No_scope_reaches_a_service_through_the_static_lookup(string file)
    {
        StaticHelperSource.ReadRaw(file).Should().NotContain("GameServices");
    }
}
