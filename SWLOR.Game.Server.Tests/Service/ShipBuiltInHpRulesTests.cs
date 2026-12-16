using System.IO;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Feature.ShipModuleDefinition;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A hull's built-in hull and shield (Design Bible "Starships (Revamp)", built-in hull and shield): Hull Plating and
/// Shield Booster give 2/3 of the HP step and the hull holds the rest at the pilot's Piloting rank.
/// </summary>
public class ShipBuiltInHpRulesTests
{
    private static ShipModuleStep Step(string tag) => RevampModuleCatalog.Steps.Single(x => x.Tag == tag);

    private static ShipHullEntry Hull(string name) => RevampShipCatalog.Hulls.Single(x => x.Name == name);

    private static ShipFittedModule Fit(ShipModulePowerType row, int slot, string tag) =>
        new() { Row = row, Slot = slot, Step = Step(tag) };

    /// <summary>
    /// The hull's standard fit HP modules: a Hull Plating for each built-in hull third and a Shield Booster for each
    /// built-in shield third, as the role's standard fit carries them (model.FIT).
    /// </summary>
    private static ShipFittedModule[] StandardHpModules(ShipHullEntry hull, int rank) =>
        Enumerable.Range(1, hull.BuiltInHullThirds).Select(slot => Fit(ShipModulePowerType.Low, slot, $"sm_plate_{rank:00}"))
            .Concat(Enumerable.Range(1, hull.BuiltInShieldThirds).Select(slot => Fit(ShipModulePowerType.Mid, slot, $"sm_shbst_{rank:00}")))
            .ToArray();

    /// <summary>Module or built-in points on a hull of this size, rounded as ShipStatCalculator rounds them.</summary>
    private static double Scaled(double points, ShipSize size) => Math.Round(points * ShipStatCalculator.ModuleSizeMultiplier(size));

    /// <summary>A max hull or shield: the bare hull plus its points, then the hull's percent.</summary>
    private static int Total(int bare, int percent, double points) => (int)Math.Round((bare + points) * (1 + percent / 100.0));

    /// <summary>The max hull or shield before the hull took a third of its modules' HP: every module a full HP step.</summary>
    private static int Before(int bare, int percent, int modules, int rank, ShipSize size) =>
        Total(bare, percent, modules * Scaled(ShipHpSteps.ByRank[rank], size));

    [Test]
    public void StandardFit_KeepsItsTotal_AtTierOneThreeAndFive_ForEveryRole()
    {
        RevampShipCatalog.Hulls.Select(x => x.Role).Distinct().Should().HaveCount(14);
        foreach (var hull in RevampShipCatalog.Hulls)
        {
            (hull.BuiltInHullThirds + hull.BuiltInShieldThirds).Should().BePositive(hull.Name);
            hull.BuiltInHullThirds.Should().BeLessThanOrEqualTo(hull.Low, hull.Name);
            hull.BuiltInShieldThirds.Should().BeLessThanOrEqualTo(hull.Mid, hull.Name);
            foreach (var rank in new[] { 5, 25, 45 })
            {
                // Crewed, so the plating and boosters in station slots count in full; the pilot flies at the modules' rank.
                var ship = ShipStatCalculator.Calculate(hull, StandardHpModules(hull, rank), 10, 10, rank, _ => 1.0);
                var where = $"{hull.Name} at rank {rank}";
                // Each module's 2/3 is rounded to a whole number, then again after the size multiplier, and the hull's percent
                // grows that: up to 2 points of drift per module (0.3% of an Advanced Command Ship's shield at rank 45).
                ship.MaxHull.Should().BeCloseTo(Before(hull.Hull, hull.HullPercent, hull.BuiltInHullThirds, rank, hull.Size),
                    (uint)(2 * hull.BuiltInHullThirds), where);
                ship.MaxShield.Should().BeCloseTo(Before(hull.Shield, hull.ShieldPercent, hull.BuiltInShieldThirds, rank, hull.Size),
                    (uint)(2 * hull.BuiltInShieldThirds), where);
            }
        }
    }

    [Test]
    public void BuiltInThirds_FollowTheRolesStandardFit()
    {
        Hull("Striker").BuiltInHullThirds.Should().Be(1);
        Hull("Striker").BuiltInShieldThirds.Should().Be(2);
        Hull("Republic Gunship").BuiltInHullThirds.Should().Be(1);
        Hull("Republic Gunship").BuiltInShieldThirds.Should().Be(1);
        Hull("Republic Foray").BuiltInHullThirds.Should().Be(2);
        Hull("Republic Foray").BuiltInShieldThirds.Should().Be(2);
        Hull("Republic Thranta").BuiltInHullThirds.Should().Be(3);
        Hull("Republic Thranta").BuiltInShieldThirds.Should().Be(3);
        Hull("Freight Train").BuiltInHullThirds.Should().Be(2, "a Heavy Freighter fits two Hull Platings");
        Hull("Freight Train").BuiltInShieldThirds.Should().Be(1, "and one Shield Booster");
        Hull("Republic Hammerhead").BuiltInShieldThirds.Should().Be(4, "a Command Ship fits four Shield Boosters");
        Hull("Cutlass").BuiltInShieldThirds.Should().Be(2, "the Cutlass's extra Mid slot is its own, not its role's");
        Hull("Cutlass").ShieldPercent.Should().Be(20, "Corellian -5, Advanced +10 and its +15% max shield signature");
    }

    [Test]
    public void HullPlatingAndShieldBooster_GiveTwoThirdsOfTheHpStep()
    {
        foreach (var (rank, step) in ShipHpSteps.ByRank)
        {
            Step($"sm_plate_{rank:00}").Hull.Should().Be((int)Math.Round(step * 2 / 3.0, MidpointRounding.ToEven), $"rank {rank}");
            Step($"sm_shbst_{rank:00}").Shield.Should().Be((int)Math.Round(step * 2 / 3.0, MidpointRounding.ToEven), $"rank {rank}");
        }

        // The capital HP modules stay 1.5x a Hull Plating or Shield Booster: the full HP step.
        Step("sm_reinf_45").Hull.Should().Be(ShipHpSteps.ByRank[45]);
        Step("sm_redsh_45").Shield.Should().Be(ShipHpSteps.ByRank[45]);
    }

    [Test]
    public void Repairers_ShieldRepairsTwoAndAHalfPercent_HullKeepsEightyPercentOfThree()
    {
        Step("sm_shrep_45").Repair.Should().Be(10, "2.5% of the 395-point step");
        Step("sm_hrep_45").Repair.Should().Be(10, "80% of 3% of the 395-point step, unchanged");
        Step("sm_shrep_20").Repair.Should().Be(5);
        Step("sm_hrep_20").Repair.Should().Be(5);
    }

    [TestCase(0, 0)]
    [TestCase(4, 0)]
    [TestCase(5, 5)]
    [TestCase(44, 40)]
    [TestCase(45, 45)]
    [TestCase(47, 45)]
    [TestCase(50, 45)]
    [TestCase(-3, 0)]
    public void StepRank_RoundsDownToFive_AndStopsAtFortyFive(int pilotingRank, int stepRank)
    {
        ShipBuiltInHpRules.StepRank(pilotingRank).Should().Be(stepRank);
    }

    [Test]
    public void PilotsAboveRankFortyFive_GetTheRankFortyFivePool()
    {
        var hull = Hull("Striker");
        var at45 = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 45);
        var at50 = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 50);

        at50.MaxHull.Should().Be(at45.MaxHull);
        at50.MaxShield.Should().Be(at45.MaxShield);
        // A bare Striker: 30 hull + a third of the 395 step, 30 shield + two thirds of it, then its maker's percents.
        at45.MaxHull.Should().Be(Total(30, hull.HullPercent, 132));
        at45.MaxShield.Should().Be(Total(30, hull.ShieldPercent, 263));
    }

    [Test]
    public void PilotChange_MovesMaxHullAndShield_AndClampsTheCurrentValues()
    {
        var hull = Hull("Striker");
        var fit = StandardHpModules(hull, 45);
        var status = new ShipStatus();
        // One Hull Plating (263) and two Shield Boosters at rank 45 on a Small hull.
        int MaxHull(int builtIn) => Total(hull.Hull, hull.HullPercent, 263 + builtIn);
        int MaxShield(int builtIn) => Total(hull.Shield, hull.ShieldPercent, 2 * 263 + builtIn);

        ShipStatCalculator.Apply(ShipStatCalculator.Calculate(hull, fit, 10, 10, 45), status, true);
        var veteranHull = status.MaxHull;
        var veteranShield = status.MaxShield;
        veteranHull.Should().Be(MaxHull(132));
        veteranShield.Should().Be(MaxShield(263));
        status.Hull.Should().Be(veteranHull);
        status.Shield.Should().Be(veteranShield);

        // A rank-12 pilot takes the helm: the built-in pool drops to the rank 10 step and the ship keeps no more than it can hold.
        ShipStatCalculator.Apply(ShipStatCalculator.Calculate(hull, fit, 10, 10, 12), status, false);
        status.MaxHull.Should().Be(MaxHull(32));
        status.MaxShield.Should().Be(MaxShield(63));
        status.Hull.Should().Be(status.MaxHull);
        status.Shield.Should().Be(status.MaxShield);

        // The veteran takes the helm back: the maximums return, and the ship does not refill.
        ShipStatCalculator.Apply(ShipStatCalculator.Calculate(hull, fit, 10, 10, 45), status, false);
        status.MaxHull.Should().Be(veteranHull);
        status.MaxShield.Should().Be(veteranShield);
        status.Hull.Should().Be(MaxHull(32));
    }

    [Test]
    public void CapitalFitWithReinforcedPlatingAndRedundantShields_HoldsTheBuiltInPoolPlusTwoThirdsOfItsModules()
    {
        var hull = Hull("Republic Thranta");
        var fit = new[]
        {
            Fit(ShipModulePowerType.Low, 1, "sm_reinf_45"), Fit(ShipModulePowerType.Low, 2, "sm_plate_45"), Fit(ShipModulePowerType.Low, 3, "sm_plate_45"),
            Fit(ShipModulePowerType.Mid, 1, "sm_redsh_45"), Fit(ShipModulePowerType.Mid, 2, "sm_shbst_45"), Fit(ShipModulePowerType.Mid, 3, "sm_shbst_45"),
        };
        var ship = ShipStatCalculator.Calculate(hull, fit, 10, 10, 45, _ => 1.0);

        // Built in: a full step (three thirds) x 1.1. Modules: the capital module's full step and two 263s, each x 1.1.
        var points = Scaled(395, ShipSize.Capital) + Scaled(395, ShipSize.Capital) + 2 * Scaled(263, ShipSize.Capital);
        ship.MaxHull.Should().Be(Total(hull.Hull, hull.HullPercent, points));
        ship.MaxShield.Should().Be(Total(hull.Shield, hull.ShieldPercent, points));

        // Before, the same fit held 1.5 + 1 + 1 steps of module HP and nothing built in: a third of each module's HP moved
        // into the hull, so a Reinforced Plating in place of a Plating adds a third of a step where it added half of one.
        var before = Total(hull.Hull, hull.HullPercent, Scaled(Math.Round(395 * 1.5, MidpointRounding.ToEven), ShipSize.Capital) +
                                                        2 * Scaled(395, ShipSize.Capital));
        ship.MaxHull.Should().BeCloseTo(before - Total(0, hull.HullPercent, Scaled(395 / 6.0, ShipSize.Capital)), 2);
    }

    [Test]
    public void EveryRecalculation_TakesThePilotsPilotingRank()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent!;
        var server = Path.Combine(root.FullName, "SWLOR.Game.Server");

        File.ReadAllText(Path.Combine(server, "Service", "SpaceRevamp.cs"))
            .Should().Contain("Skill.GetCreatureSkillRank(pilot, SkillType.Piloting)");
        // Launch, a helm change, destruction and the fitting window all recalculate from the creature at the helm.
        File.ReadAllText(Path.Combine(server, "Service", "Space.cs")).Should().Contain("RecalculateShipStats(launchStatus, player, false,");
        File.ReadAllText(Path.Combine(server, "Service", "SpaceCrewStations.cs")).Should().Contain("RecalculateShipStats(status, pilot, false,");
        File.ReadAllText(Path.Combine(server, "Service", "SpaceDeath.cs")).Should().Contain("RecalculateShipStats(dbPlayerShip.Status, creature)");
        File.ReadAllText(Path.Combine(server, "Feature", "GuiDefinition", "ViewModel", "ShipManagementViewModel.cs"))
            .Should().Contain("Space.RecalculateShipStats(dbShip.Status, Player)");
    }

    [Test]
    public void APilotingRankGainedOrLostInFlight_RecalculatesTheShipAtTheHelm()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent!;
        var server = Path.Combine(root.FullName, "SWLOR.Game.Server");

        // Skill signals both events on the player whose rank changed.
        var skill = File.ReadAllText(Path.Combine(server, "Service", "Skill.cs"));
        skill.Should().Contain("EventsPlugin.SignalEvent(\"SWLOR_GAIN_SKILL_POINT\", player);");
        skill.Should().Contain("EventsPlugin.SignalEvent(\"SWLOR_SKILL_LOST_BY_DECAY\", player);");

        // Both run the helm-change recalculation (station effectiveness, no fill, HUD refresh) on that player.
        var stations = File.ReadAllText(Path.Combine(server, "Service", "SpaceCrewStations.cs"));
        // The pilot holds no seat, so their own ship is the one they work (SpaceCrewStationTests covers crew members).
        Handler(stations, "ScriptName.OnSWLORGainSkillPoint").Should().Contain("RecalculateCrewedShip(SpaceCrew.GetWorkedShip(OBJECT_SELF));");
        Handler(stations, "ScriptName.OnSWLORSkillLostByDecay").Should().Contain("RecalculateCrewedShip(SpaceCrew.GetWorkedShip(OBJECT_SELF));");

        var recalculation = Handler(stations, "private static void RecalculateCrewedShip(uint pilot)");
        recalculation.Should().Contain("!IsPlayerInSpaceMode(pilot)");
        recalculation.Should().Contain("RecalculateShipStats(status, pilot, false,");
        recalculation.Should().Contain("GetStationSlotEffectiveness(pilot, status, slot)");
        recalculation.Should().Contain("ExecuteScript(\"pc_target_upd\", pilot);");
    }

    [Test]
    public void ShipManagement_ShowsAndBillsADockedShipForThePlayerAtTheWindow_AndSavesOnlyAPaidRepair()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent!;
        var server = Path.Combine(root.FullName, "SWLOR.Game.Server");
        var viewModel = File.ReadAllText(Path.Combine(server, "Feature", "GuiDefinition", "ViewModel", "ShipManagementViewModel.cs"));

        // A docked ship's maximums come from the player at the window, worked out without saving; a ship in space keeps its pilot's.
        var vitals = Handler(viewModel, "private (int Hull, int MaxHull, int Shield, int MaxShield) GetVitalsForPlayer(PlayerShip ship)");
        vitals.Should().Contain("property.Positions.ContainsKey(PropertyLocationType.CurrentPosition)");
        vitals.Should().Contain("Space.GetShipMaximumsFor(status, Player)");
        vitals.Should().NotContain("DB.Set");
        File.ReadAllText(Path.Combine(server, "Service", "SpaceRevamp.cs"))
            .Should().Contain("public static (int MaxHull, int MaxShield) GetShipMaximumsFor(ShipStatus status, uint pilot)");

        // The bars, the repair button and the bill all read those vitals.
        Handler(viewModel, "private int CalculateRepairBill(PlayerShip ship)").Should().Contain("var vitals = GetVitalsForPlayer(ship);")
            .And.Contain("vitals.MaxShield - vitals.Shield").And.Contain("vitals.MaxHull - vitals.Hull");
        viewModel.Should().Contain("ShieldsTooltip = $\"Shields: {vitals.Shield} / {vitals.MaxShield}\";");
        viewModel.Should().Contain("HullTooltip = $\"Hull: {vitals.Hull} / {vitals.MaxHull}\";");
        viewModel.Should().Contain("IsRepairEnabled = (vitals.Shield < vitals.MaxShield ||");

        // A paid repair saves the ship worked out for the payer before it fills it.
        var repair = Handler(viewModel, "private void CompleteRepair(uint player, string shipId, int price)");
        repair.IndexOf("Space.RecalculateShipStats(dbShip.Status, player);", StringComparison.Ordinal)
            .Should().BeGreaterThan(0).And.BeLessThan(repair.IndexOf("dbShip.Status.Shield = dbShip.Status.MaxShield;", StringComparison.Ordinal));
    }

    private static string Handler(string source, string marker)
    {
        var start = source.IndexOf(marker, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, marker);
        var end = source.IndexOf("\n        }", start, StringComparison.Ordinal);
        return source.Substring(start, end - start);
    }
}
