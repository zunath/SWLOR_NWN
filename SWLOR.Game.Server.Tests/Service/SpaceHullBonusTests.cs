using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StatusEffectService;

namespace SWLOR.Game.Server.Tests.Service;

public class SpaceHullBonusTests
{
    private static ShipHullEntry Hull(string name) => RevampShipCatalog.Hulls.Single(hull => hull.Name == name);

    // The role's 120 hull plus the built-in hull of a rank-0 pilot (2/3 of the 10-point step x 1.1 = 7), then the percents.
    [TestCase("Republic Foray", 127)]
    [TestCase("Sith Foray", 140)]
    [TestCase("Mandalorian Raider", 171)]
    [TestCase("Raider Marauder", 152)]
    public void UnfittedFrigatesIncludeRoleManufacturerAndSignatureHull(string name, int expected)
    {
        var ship = ShipStatCalculator.Calculate(Hull(name), Array.Empty<ShipFittedModule>(), 10, 0, 0);
        ship.MaxHull.Should().Be(expected);
    }

    [Test]
    public void BomberStripsOnlyTheAvailableShieldAndPreservesBypassDamage()
    {
        var bomber = Hull("Republic Bomber");
        bomber.TorpedoDamagePercent.Should().Be(20);
        Hull("Sith Bomber").TorpedoDamagePercent.Should().Be(30);
        Hull("Sith Bomber").TorpedoCriticalBonus.Should().Be(5);
        Hull("Chela Bomber").TorpedoResistanceIgnorePercent.Should().Be(25);
        foreach (var initialShield in new[] { 0, 5, 100 })
        {
            double shield = initialShield, hull = 400;
            SpaceCombatMath.ApplyToPools(ref shield, ref hull, 120, true, 1, bomber.TorpedoShieldStripPercent);
            shield.Should().Be(Math.Max(0, initialShield - 12));
            hull.Should().Be(280);
        }
    }

    [Test]
    public void ExtraResistanceProtectsOnlyTheShieldPortionOfTheHit()
    {
        var bonus = Hull("Republic Gunship").ShieldResistance;
        double shield = 40, hull = 100;
        var extra = SpaceCombatMath.AdditionalShieldResistanceMultiplier(10, bonus);
        SpaceCombatMath.ApplyToPools(ref shield, ref hull, 90, false, 1, 0, extra);
        shield.Should().Be(0);
        hull.Should().BeApproximately(55.0, 1e-8);
        SpaceCombatMath.AdditionalShieldResistanceMultiplier(95, bonus).Should().Be(0);
    }

    [Test]
    public void RemoteRepairsStackOnlyTheBonusesThatApplyToTheirTargetAndPool()
    {
        var tender = Hull("Czerka Repair Tender");
        tender.RepairBonus(true, true).Should().Be(40);
        tender.RepairBonus(true, false).Should().Be(25);
        tender.RepairBonus(false, true).Should().Be(0);
        var jedi = Hull("Jedi Transport");
        jedi.RepairBonus(false, true).Should().Be(30);
        jedi.RepairBonus(true, true).Should().Be(55);
        jedi.CleanseRepairSlow.Should().BeTrue();
        Hull("Chiss Caretaker").RepairRange(40).Should().Be(70);
        Hull("Chiss Trireme").WeaponRange(40).Should().Be(46);
    }

    [Test]
    public void ClearingAnUnrelatedWebPreservesTheEclipsePenaltyUntilItsOwnExpiry()
    {
        var now = DateTime.UtcNow;
        var status = new ShipStatus();
        status.EvasionWebs[20] = (Hull("Eclipse Interceptor").WebEvasionPenalty, now.AddSeconds(5));
        status.EvasionWebs.Remove(40);
        var reloaded = JsonConvert.DeserializeObject<ShipStatus>(JsonConvert.SerializeObject(status))!;
        reloaded.GetWebEvasionPenalty(now).Should().Be(10);
        reloaded.GetWebEvasionPenalty(now.AddSeconds(5)).Should().Be(0);
    }

    [Test]
    public void FittedSlotRetainsItsDeadlineAcrossSaveAndBecomesReadyAtExpiry()
    {
        var now = DateTime.UtcNow;
        var module = new ShipStatus.ShipStatusModule();
        module.StartRecast(now, now.AddSeconds(8));
        var reloaded = JsonConvert.DeserializeObject<ShipStatus.ShipStatusModule>(JsonConvert.SerializeObject(module))!;
        reloaded.RecastStartedAt.Should().Be(now);
        reloaded.IsRecasting(now.AddSeconds(7)).Should().BeTrue();
        reloaded.IsRecasting(now.AddSeconds(8)).Should().BeFalse();
        new ShipStatus.ShipStatusModule { RecastTime = now.AddSeconds(8) }.IsRecasting(now).Should().BeTrue();
    }

    [TestCase("Terminus Corsair", 6, 0)]
    [TestCase("Crusader Corvette", 0, 6)]
    public void CommandRangeShipAurasTakeTheCommandShipRangeAndStrength(string name, int speed, int explosive)
    {
        var hull = Hull(name);
        hull.CommandRangePercent.Should().Be(50);
        hull.AuraStrengthPercent.Should().Be(20);
        var aura = hull.AllyAura(150f);
        aura.Range.Should().Be(150f);
        aura.Speed.Should().Be(speed);
        aura.Explosive.Should().Be(explosive);
        aura.Reduction.Should().Be(0);
    }

    [Test]
    public void FixedRadiusShipAuraKeepsItsRadiusAndValue()
    {
        var aura = Hull("Republic Quartermaster").AllyAura(150f);
        aura.Range.Should().Be(30f);
        aura.Reduction.Should().Be(5);
    }

    [Test]
    public void ARechargingWeaponKeepsItsReachForRangeChecks()
    {
        // The ability range check (Ability.cs) and NPC spacing read GetLongestWeaponRange before the fire check runs.
        // Dropping a recharging one-press weapon there made a ship whose only weapon was recharging report a 0 m range
        // instead of "Your weapon is still recharging."
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        var source = File.ReadAllText(Path.Combine(directory!.FullName, "SWLOR.Game.Server", "Service", "SpaceAbilities.cs"));
        var longest = source.Substring(source.IndexOf("public static float GetLongestWeaponRange(", StringComparison.Ordinal));
        longest = longest.Substring(0, longest.IndexOf("public static string GetFireError(", StringComparison.Ordinal));
        longest.Should().Contain("countRecharging: true");
        source.Should().Contain("(countRecharging || !IsRecharging(weapon))");
        SpaceAbilities.RechargingError.Should().Be("Your weapon is still recharging.");
    }

    [Test]
    public void OnlyBossPresetShipsShrugOffDaze()
    {
        var bosses = RevampNpcShipCatalog.Ships.Where(ShipNpcRules.IsDazeImmune).ToList();
        bosses.Should().NotBeEmpty();
        bosses.Should().OnlyContain(ship => ship.Difficulty == "Boss");
        RevampNpcShipCatalog.Ships.Where(ship => ship.Difficulty != "Boss").Should().NotContain(ship => ShipNpcRules.IsDazeImmune(ship));
        ShipNpcRules.IsDazeImmune(null).Should().BeFalse();
    }

    [Test]
    public void SaturationRefreshKeepsItsOwnSixSecondPulseAlongsideThreeSecondShrapnel()
    {
        var now = DateTime.UtcNow;
        var shrapnel = new FragmentationStatusEffect(7, 3);
        shrapnel.ApplyEffect(1, 2, 10, 30, now);
        var zone = new SaturationStrikeFragmentationStatusEffect();
        zone.ApplyEffect(1, 2, 5, 30, now.AddSeconds(2));
        var refreshed = zone.Clone();
        refreshed.Should().BeOfType<SaturationStrikeFragmentationStatusEffect>();
        refreshed.Frequency.Should().Be(6);
        shrapnel.Frequency.Should().Be(3);
        SaturationStrikeFragmentationStatusEffect.DurationSeconds.Should().Be(30);
        StatusEffect.GetRefreshTickAnchor(refreshed, new IStatusEffect[] { shrapnel, zone }, 1).Should().Be(zone.LastTickTime);
        StatusEffect.GetRefreshTickAnchor(refreshed, new[] { shrapnel }, 1).Should().BeNull();
    }
}
