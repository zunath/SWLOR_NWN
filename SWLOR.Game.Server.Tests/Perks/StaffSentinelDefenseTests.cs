using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.PerkDefinition;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.StatService;

namespace SWLOR.Game.Server.Tests.Perks;

/// <summary>
/// Guarding Step and Sweeping Guard raise Physical Defense only, as their descriptions and the Design Bible say
/// ("Defense" in perk text is Physical Defense; Force Defense is always named).
/// </summary>
public class StaffSentinelDefenseTests
{
    [Test]
    public void GuardingStep_GrantsTheBibleEvasionAndPhysicalDefenseWithNoForceDefense()
    {
        var level = StaffPerks()[PerkType.GuardingStep].PerkLevels[1];
        var stats = level.StatBonuses.ToDictionary(bonus => bonus.Stat, bonus => bonus.Calculate(0));

        level.Description.Should().Be(
            "Using a Staff Sentinel ability grants +25% Evasion and +20% Defense for 30 seconds. This can trigger once every 60 seconds.");
        stats[StatType.AbilityUsedPerkCategorySelfEvasionPercentAdjustment].Should().Be(25);
        stats[StatType.AbilityUsedPerkCategorySelfDefensePercentAdjustment].Should().Be(20);
        stats[StatType.AbilityUsedPerkCategorySelfDefenseDurationSeconds].Should().Be(30);
        stats[StatType.AbilityUsedPerkCategorySelfDefenseCooldownSeconds].Should().Be(60);
        stats.Keys.Should().NotContain(stat => stat.ToString().Contains("ForceDefense"));
    }

    [Test]
    public void GuardingStepStatusEffect_RaisesEvasionAndPhysicalDefenseOnly()
    {
        foreach (var effect in new[] { new GuardingStepStatusEffect(), new GuardingStepStatusEffect(25, 20) })
        {
            effect.StatGroup.Stats.Where(stat => stat.Value != 0).Should().BeEquivalentTo(new Dictionary<StatType, int>
            {
                [StatType.EvasionPercentAdjustment] = 25,
                [StatType.PhysicalDefensePercentAdjustment] = 20,
            });
        }

        new GuardingStepStatusEffect().Clone().StatGroup.Stats
            .GetValueOrDefault(StatType.ForceDefensePercentAdjustment).Should().Be(0);
    }

    [Test]
    public void SweepingGuard_GrantsPhysicalDefenseOnlyAndLeavesNoUnusedStatusEffect()
    {
        var description = StaffPerks()[PerkType.SweepingGuard].PerkLevels[1].Description;
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot().FullName,
            "SWLOR.Game.Server",
            "Feature",
            "AbilityDefinition",
            "Staff",
            "SweepingGuardAbilityDefinition.cs"));

        description.Should().Be("Deals weapon DMG + 16 to enemies within 5m and grants +20% Defense for 30 seconds.");
        source.Should().Contain("SelfDefensePercent = 20,");
        source.Should().NotContain("SelfForceDefensePercent");
        typeof(GuardingStepStatusEffect).Assembly
            .GetType("SWLOR.Game.Server.Feature.StatusEffectDefinition.SweepingGuardStatusEffect")
            .Should().BeNull("Sweeping Guard applies its Defense through its weapon ability profile");
    }

    // BuildPerks reads feat icons through NWScript, so collect the builder's perks without that step.
    private static Dictionary<PerkType, PerkDetail> StaffPerks()
    {
        var definition = new StaffPerkDefinition();
        foreach (var method in typeof(StaffPerkDefinition)
                     .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                     .Where(method => method.ReturnType == typeof(void) && method.GetParameters().Length == 0 &&
                                      !method.Name.Contains('<')))
            method.Invoke(definition, null);
        var builder = typeof(StaffPerkDefinition).GetField("_builder", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(definition)!;
        return (Dictionary<PerkType, PerkDetail>)typeof(PerkBuilder)
            .GetField("_perks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(builder)!;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory ?? throw new DirectoryNotFoundException("Could not find SWLOR.Game.Server.sln.");
    }
}
