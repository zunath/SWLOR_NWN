using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.LootTableDefinition;
using SWLOR.Game.Server.Feature.RecipeDefinition.EngineeringRecipeDefinition;
using SWLOR.Game.Server.Feature.RecipeDefinition.FabricationRecipeDefinition;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Feature.SpawnDefinition;
using SWLOR.Game.Server.Feature.TradeDefinition;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame.Circuit;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.Game.Server.Service.TradeService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The station-only buildings (plan section 25): the Shipyard, the Asteroid Drill and the Jump Beacon, their recipes,
/// and Station Fuel.
/// </summary>
public class StationBuildingTests
{
    private static readonly StructureType[] Buildings = { StructureType.Shipyard, StructureType.AsteroidDrill, StructureType.JumpBeacon };

    // The buildings and their recipes

    [Test]
    public void EachBuildingIsAStationOnlyConsoleAtItsReservedSlot()
    {
        StationTuning.Buildings.Select(x => x.Structure).Should().Equal(Buildings);
        foreach (var building in StationTuning.Buildings)
        {
            StationBuildingRules.IsStationBuilding(building.Structure).Should().BeTrue();
            StationDeckRules.GetSlot(building.Structure).Should().Be(building.Slot);
            StationTuning.DeckSlots[building.Slot].Building.Should().Be(building.Structure);

            var attribute = typeof(StructureType).GetField(building.Structure.ToString())!
                .GetCustomAttributes(typeof(StructureAttribute), false).Cast<StructureAttribute>().Single();
            attribute.Name.Should().Be(building.Name);
            attribute.Resref.Should().Be(building.ConsoleResref);
            attribute.RestrictedPropertyTypes.Should().Be(PropertyType.City);
            attribute.LayoutType.Should().Be(PropertyLayoutType.Invalid);
            attribute.CanBeRetrieved.Should().BeTrue();

            File.Exists(Path.Combine(RepositoryRoot, "Module", "utp", $"{building.ConsoleResref}.utp.json")).Should().BeTrue(building.ConsoleResref);
            File.Exists(Path.Combine(RepositoryRoot, "Module", "utp", $"{building.ModelResref}.utp.json")).Should().BeTrue(building.ModelResref);
        }

        StationBuildingRules.IsStationBuilding(StructureType.Starport).Should().BeFalse();
        StationTuning.DeckSlots[StationDeckSlotType.StationFuel].Building.Should().Be(StructureType.Invalid);
    }

    [Test]
    public void SceneryModelsStandAtTheirScaleAndClearOfTheirConsoles()
    {
        // The drill and the comm tower are prop-sized at 1; the crane's base reaches 8 m in front of it, so at 6 m
        // the Shipyard console stood inside the crane's walkmesh and could not be used.
        var buildings = StationTuning.Buildings.ToDictionary(x => x.Structure);
        buildings[StructureType.Shipyard].ModelScale.Should().Be(1f);
        buildings[StructureType.Shipyard].ModelOffset.Should().Be(11f);
        buildings[StructureType.AsteroidDrill].ModelScale.Should().Be(3f);
        buildings[StructureType.AsteroidDrill].ModelOffset.Should().Be(6f);
        buildings[StructureType.JumpBeacon].ModelScale.Should().Be(3f);
        buildings[StructureType.JumpBeacon].ModelOffset.Should().Be(6f);

        var service = ReadServer("Service", "StationBuildings.cs");
        service.Should().Contain("Vector3(position.X, position.Y + detail.ModelOffset, position.Z)");
        service.Should().Contain("SetObjectVisualTransform(model, ObjectVisualTransform.Scale, detail.ModelScale)");
    }

    [Test]
    public void BuildingsStandOnlyOnAStationDeckAndNoBeaconInWildSpace()
    {
        StationBuildingRules.GetPlacementError(StructureType.Shipyard, isStation: false, inWildSpace: false).Should().Contain("player station");
        StationBuildingRules.GetPlacementError(StructureType.Shipyard, isStation: true, inWildSpace: true).Should().BeEmpty();
        StationBuildingRules.GetPlacementError(StructureType.AsteroidDrill, isStation: true, inWildSpace: true).Should().BeEmpty();
        StationBuildingRules.GetPlacementError(StructureType.JumpBeacon, isStation: true, inWildSpace: true).Should().Contain("Wild Space");
        StationBuildingRules.GetPlacementError(StructureType.JumpBeacon, isStation: true, inWildSpace: false).Should().BeEmpty();
        StationBuildingRules.GetPlacementError(StructureType.SmallHouseStyle1, isStation: false, inWildSpace: false).Should().BeEmpty();
    }

    [Test]
    public void EachBuildingIsAFabricationStructureRecipeAfterTheStationCore()
    {
        var recipes = new StructureRecipes().BuildRecipes();
        foreach (var building in StationTuning.Buildings)
        {
            var recipe = recipes[building.Recipe];
            recipe.Skill.Should().Be(SkillType.Fabrication);
            recipe.Category.Should().Be(RecipeCategoryType.Structure);
            recipe.Resref.Should().Be(building.ItemResref);
            recipe.Level.Should().Be(building.RecipeLevel).And.BeInRange(41, 50);
            recipe.Components.Should().BeEquivalentTo(building.Components.ToDictionary(x => x.Resref, x => x.Quantity));
            recipe.Components.Keys.Should().Contain(new[] { "r_const_parts", "r_pow_supp_unit" });

            building.ItemResref.Should().Be($"structure_{(int)building.Structure}");
            using var item = ReadModule("uti", building.ItemResref);
            Value(item.RootElement, "LocalizedName").GetProperty("0").GetString().Should().Be(building.Name);
            Value(item.RootElement, "TemplateResRef").GetString().Should().Be(building.ItemResref);
            Value(item.RootElement, "Tag").GetString().Should().Be(building.ItemResref);
            File.ReadAllText(Path.Combine(RepositoryRoot, "Module", "itp", "itempalcus.itp.json")).Should().Contain($"\"{building.ItemResref}\"");
        }

        // The Fabrication range, straight after the Station Core and far from the droid parts (9700+).
        ((int)RecipeType.Shipyard).Should().Be((int)RecipeType.StationCore + 1);
        ((int)RecipeType.AsteroidDrill).Should().Be((int)RecipeType.Shipyard + 1);
        ((int)RecipeType.JumpBeacon).Should().Be((int)RecipeType.AsteroidDrill + 1);
        ((int)RecipeType.JumpBeacon).Should().BeLessThan((int)RecipeType.MynockMeatBall).And.BeLessThan(9700);
        ((int)StructureType.Shipyard).Should().Be((int)StructureType.StationCore + 1);
        ((int)StructureType.JumpBeacon).Should().Be((int)StructureType.StationCore + 3);
    }

    // The Shipyard

    [Test]
    public void OnlyCapitalDeedsNeedAShipyard()
    {
        var recipes = new RevampStarshipRecipes().BuildRecipes();
        var hulls = RevampShipCatalog.Hulls.ToList();
        hulls.Should().Contain(x => x.Size == ShipSize.Capital);
        foreach (var hull in hulls)
        {
            var gated = recipes[hull.RecipeType].Requirements.OfType<RecipeShipyardRequirement>().Any();
            gated.Should().Be(hull.Size == ShipSize.Capital, hull.Name);
        }

        new RecipeShipyardRequirement().RequirementText.Should().Contain("Shipyard");
    }

    [TestCase(false, ShipyardAccessType.Anyone, true, 0, ShipyardRefusal.NotAtShipyard)]
    [TestCase(true, ShipyardAccessType.Citizens, false, 0, ShipyardRefusal.CitizensOnly)]
    [TestCase(true, ShipyardAccessType.Citizens, true, 0, ShipyardRefusal.None)]
    [TestCase(true, ShipyardAccessType.Citizens, true, 500, ShipyardRefusal.OwesTaxes)]
    [TestCase(true, ShipyardAccessType.Anyone, false, 0, ShipyardRefusal.None)]
    [TestCase(true, ShipyardAccessType.Anyone, false, 500, ShipyardRefusal.None)]
    public void ShipyardAccessIsCitizensByDefaultOrAnyone(bool atShipyard, ShipyardAccessType access, bool isCitizen, int owed, ShipyardRefusal expected)
    {
        StationBuildingRules.GetShipyardRefusal(atShipyard, access, isCitizen, owed).Should().Be(expected);
        if (expected == ShipyardRefusal.None)
            StationBuildingRules.DescribeShipyardRefusal(expected).Should().BeEmpty();
        else
            StationBuildingRules.DescribeShipyardRefusal(expected).Should().NotBeEmpty();
        new SWLOR.Game.Server.Entity.StationBuildingState().ShipyardAccess.Should().Be(ShipyardAccessType.Citizens);
    }

    [Test]
    public void TheShipyardFeeIsANewTaxAfterTheExchangeTariff()
    {
        ((int)PropertyTaxType.Shipyard).Should().Be((int)PropertyTaxType.Exchange + 1);
        StationBuildingRules.ClampShipyardFee(-5).Should().Be(0);
        StationBuildingRules.ClampShipyardFee(2500).Should().Be(2500);
        StationBuildingRules.ClampShipyardFee(999999).Should().Be(StationTuning.ShipyardFeeMax);

        // Edited in Manage City with the Edit Taxes permission, like the exchange tariff, and paid into the treasury.
        var viewModel = ReadServer("Feature", "GuiDefinition", "ViewModel", "ManageCityViewModel.cs");
        viewModel.Should().Contain("dbCity.Taxes[PropertyTaxType.Shipyard] = shipyardFee");
        Regex.IsMatch(viewModel, @"if \(CanEditTaxes\)\s+dbCity\.Taxes\[PropertyTaxType\.Shipyard\]").Should().BeTrue();
        ReadServer("Feature", "GuiDefinition", "ManageCityDefinition.cs").Should().Contain("model.ShipyardFee");
        ReadServer("Service", "StationBuildings.cs").Should().Contain("dbStation.Treasury += fee");
    }

    [Test]
    public void AShipyardDroidShortensBuilds()
    {
        // The droid hook is StationDroidRules (industrial droids): +0.3% per Industry point.
        StationDroidRules.TakesDroid(StationDeckSlotType.Shipyard).Should().BeTrue();
        StationDroidRules.TakesDroid(StationDeckSlotType.JumpBeacon).Should().BeFalse();
        StationDroidRules.ShipyardBuildSpeedPercent(0).Should().Be(0);
        StationDroidRules.ShipyardBuildSpeedPercent(100).Should().Be(30);
        // The droid's percent raises every Circuit Assembly gain (CircuitSetup.StationAssemblyPercent) and nothing else.
        CircuitSetup Setup(int percent) =>
            new(new CircuitParameters(6, 10, 50), 45, 89, 1296, 70, 45, 30, 30, 20, 0, null, percent);
        Setup(0).StationAssemblyPercent.Should().Be(0);
        Setup(StationDroidRules.ShipyardBuildSpeedPercent(100)).StationAssemblyPercent.Should().Be(30);
        Setup(-5).StationAssemblyPercent.Should().Be(0, "a negative percent is ignored");
        Setup(30).WireGain(0).Should().BeCloseTo((int)Math.Round(Setup(0).WireGain(0) * 1.3, MidpointRounding.AwayFromZero), 1);
        Setup(30).DischargeAssemblyGain(5).Should().BeGreaterThan(Setup(0).DischargeAssemblyGain(5));
        Setup(30).TuneGain(0).Should().Be(Setup(0).TuneGain(0), "the droid speeds up the build, not its quality");
        Setup(30).MaxAssembly.Should().Be(Setup(0).MaxAssembly);

        // Engineering crafts in the Circuit: the droid raises every Assembly gain (CircuitSetup.StationAssemblyPercent).
        ReadServer("Feature", "GuiDefinition", "ViewModel", "CircuitCraftViewModel.cs").Should().Contain("Craft.GetStationProgressBonusPercent(Player, recipe)");
        ReadServer("Service", "Craft.cs").Should().Contain("StationBuildings.GetShipyardSpeedPercent(player)")
            .And.Contain("StationBuildings.TakeShipyardFee(player, station)");
        ReadServer("Service", "CraftService", "Minigame", "CraftSessionLifecycle.cs").Should().Contain("_world.ChargeStationFee(player, recipe);");
        ReadServer("Service", "StationBuildings.cs").Should().Contain("StationDroidRules.ShipyardBuildSpeedPercent(state.DroidIndustry)")
            .And.Contain("StationDroidRules.DrillOutputPercent(state.DroidIndustry, state.DroidEfficiencyPercent)")
            .And.Contain("StationDroidRules.TakesDroid(detail.Slot)");
    }

    // The Asteroid Drill

    [Test]
    public void TheDrillMinesTheAnchorAreasAsteroidTablesInTheirSpawnShares()
    {
        var spawnTables = new SpaceResourceSpawnDefinition().BuildSpawnTables();
        var lootTables = new HarvestingLootTableDefinition().BuildLootTables();
        var areas = StationTuning.Anchors.Select(x => x.AreaResref).Distinct().ToList();
        StationTuning.DrillTables.Keys.Should().BeEquivalentTo(areas);

        foreach (var area in areas)
        {
            var git = File.ReadAllText(Path.Combine(RepositoryRoot, "Module", "git", $"{area}.git.json"));
            var tableName = Regex.Matches(git, "\"(SPACE_RESOURCES_[A-Z_]+)\"").Select(m => m.Groups[1].Value).Distinct().Single();

            var expected = spawnTables[tableName].Spawns
                .Select(s => (Table: AsteroidTable(s.Resref), s.Weight))
                .Where(x => x.Table != null)
                .ToList();
            StationTuning.DrillTables[area].Select(x => (x.LootTable, x.Weight)).Should().Equal(expected.Select(x => (x.Table, x.Weight)), area);
            StationTuning.DrillTables[area].Should().OnlyContain(x => lootTables.ContainsKey(x.LootTable));
        }
    }

    [Test]
    public void DrillTablesArePickedByWeight()
    {
        var tables = StationBuildingRules.GetDrillTables("viscaraorbit");
        tables.Should().Equal(("ASTEROID_TILARIUM", 50), ("ASTEROID_CURRIAN", 5));
        StationBuildingRules.GetDrillTotalWeight("viscaraorbit").Should().Be(55);
        StationBuildingRules.PickDrillTable("viscaraorbit", 0).Should().Be("ASTEROID_TILARIUM");
        StationBuildingRules.PickDrillTable("viscaraorbit", 49).Should().Be("ASTEROID_TILARIUM");
        StationBuildingRules.PickDrillTable("viscaraorbit", 50).Should().Be("ASTEROID_CURRIAN");
        StationBuildingRules.PickDrillTable("viscaraorbit", 55).Should().BeNull();
        StationBuildingRules.PickDrillTable("nowhere", 0).Should().BeNull();
    }

    [Test]
    public void ADroidRaisesTheDrillsOutputAndStorage()
    {
        StationDroidRules.TakesDroid(StationDeckSlotType.AsteroidDrill).Should().BeTrue();
        StationDroidRules.DrillOutputPercent(100, 0).Should().Be(50);
        StationDroidRules.DrillOutputPercent(100, 40).Should().Be(70);

        StationBuildingRules.DrillUnitsPerDay(0).Should().Be(StationTuning.DrillUnitsPerDay);
        StationBuildingRules.DrillUnitsPerDay(50).Should().Be(StationTuning.DrillUnitsPerDay * 1.5);
        StationBuildingRules.DrillUnitsPerDay(20).Should().Be(StationTuning.DrillUnitsPerDay * 1.2);
        StationBuildingRules.DrillCapacity(0).Should().Be(StationTuning.DrillUnitsPerDay * StationTuning.DrillStorageDays);
        StationBuildingRules.DrillCapacity(70).Should().BeGreaterThan(StationBuildingRules.DrillCapacity(0));
    }

    [Test]
    public void TheDrillAccruesWholeUnitsAndStopsWhenFull()
    {
        var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);

        // A drill that never ran starts counting now.
        StationBuildingRules.AccrueDrill(0, default, start, 0).Should().Be((0, start));

        // A day of output, with the partial unit carried.
        var hoursPerUnit = 24.0 / StationTuning.DrillUnitsPerDay;
        var (units, next) = StationBuildingRules.AccrueDrill(0, start, start.AddHours(24).AddMinutes(1), 0);
        units.Should().Be(StationTuning.DrillUnitsPerDay);
        next.Should().Be(start.AddHours(StationTuning.DrillUnitsPerDay * hoursPerUnit));

        // Less than a unit: nothing yet, and the clock keeps its place.
        StationBuildingRules.AccrueDrill(0, start, start.AddHours(hoursPerUnit / 2), 0).Should().Be((0, start));

        // A long absence fills the storage and no more.
        var capacity = StationBuildingRules.DrillCapacity(0);
        var later = start.AddDays(30);
        StationBuildingRules.AccrueDrill(10, start, later, 0).Should().Be((capacity - 10, later));

        // A full drill mines nothing and restarts from now, so emptying it never pays out the idle time.
        StationBuildingRules.AccrueDrill(capacity, start, later, 0).Should().Be((0, later));

        // The droid's output raises the rate.
        StationBuildingRules.AccrueDrill(0, start, start.AddHours(24).AddMinutes(1), 50).Units
            .Should().Be((int)(StationTuning.DrillUnitsPerDay * 1.5));
    }

    [Test]
    public void TheDrillsStorageIsKeptOnTheBuildingsState()
    {
        var state = new SWLOR.Game.Server.Entity.StationBuildingState();
        state.DrillStorage.Should().BeEmpty();
        state.SerializedDroid.Should().BeEmpty();
        state.BeaconAllyStationIds.Should().BeEmpty();

        var service = ReadServer("Service", "StationBuildings.cs");
        service.Should().Contain("state.DrillStorage[resref] = state.DrillStorage.GetValueOrDefault(resref) + 1");
        service.Should().Contain("Loot.GetLootTableByName(tableName)");
        service.Should().Contain("ReturnDroidToOverflow(state)");
        ReadServer("Service", "Property.cs").Should().Contain("StationBuildings.OnDeleted(property)");
    }

    [Test]
    public void TheShipyardConsoleOpensCapitalConstruction_AndALostShipyardSettlesItsHulls()
    {
        var dialog = ReadServer("Feature", "DialogDefinition", "StationBuildingDialog.cs");
        dialog.Should().Contain("page.AddResponse(\"Capital construction\"")
            .And.Contain("Gui.TogglePlayerWindow(player, GuiWindowType.CapitalConstruction, new CapitalConstructionPayload(shipyardId), Owner);");

        var service = ReadServer("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        InOrder(Section(service, "public static void OnDeleted(", "private static void ReturnDroidToOverflow("),
            "CapitalConstruction.OnShipyardDeleted(building);", "ReturnDroidToOverflow(state);");

        var construction = ReadServer("Service", "CapitalConstruction.cs");
        construction.Should().Contain("CapitalConstructionRules.Unassign(job);")
            .And.Contain("DB.Set(new OverflowItem", "a finished deed goes to its builder's /overflow");
        construction.Should().NotContain("Treasury", "the construction charges are destroyed, never paid to a treasury");
        ReadServer("Feature", "GuiDefinition", "ViewModel", "CapitalConstructionViewModel.cs")
            .Should().Contain("IGuiAcceptsPriceChange").And.Contain("GuiWindowType.PriceSelection");
    }

    // The Jump Beacon

    [TestCase(1, ShipSize.Medium)]
    [TestCase(2, ShipSize.Large)]
    [TestCase(3, ShipSize.Capital)]
    [TestCase(0, ShipSize.Medium)]
    [TestCase(9, ShipSize.Capital)]
    public void BeaconLevelCapsTheHull(int level, ShipSize expected)
    {
        StationBuildingRules.GetMaxHull(level).Should().Be(expected);
    }

    [Test]
    public void BothBeaconsMustTakeTheHull()
    {
        StationBuildingRules.TakesHull(3, 3, ShipSize.Capital).Should().BeTrue();
        StationBuildingRules.TakesHull(3, 2, ShipSize.Capital).Should().BeFalse();
        StationBuildingRules.TakesHull(1, 3, ShipSize.Large).Should().BeFalse();
        StationBuildingRules.TakesHull(1, 1, ShipSize.Small).Should().BeTrue();
        StationBuildingRules.TakesHull(1, 1, ShipSize.Medium).Should().BeTrue();
        StationBuildingRules.TakesHull(3, 3, ShipSize.Invalid).Should().BeFalse();
    }

    [Test]
    public void AJumpBurnsStationFuelByHullSize()
    {
        StationBuildingRules.GetJumpFuel(ShipSize.Small, "").Should().Be(1);
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "").Should().Be(2);
        StationBuildingRules.GetJumpFuel(ShipSize.Large, "").Should().Be(4);
        StationBuildingRules.GetJumpFuel(ShipSize.Capital, null).Should().Be(8);
        StationBuildingRules.GetJumpFuel(ShipSize.Invalid, "").Should().Be(0);

        // The Hutt Grand Barge's signature: jumps cost 50% less fuel.
        var barge = RevampShipCatalog.Hulls.Single(x => x.Name == "Hutt Grand Barge");
        barge.Signature.Should().Contain("Jump Beacon jumps cost 50% less fuel");
        StationTuning.JumpFuelDiscountPercent.Should().ContainKey(barge.Tag);
        StationBuildingRules.GetJumpFuel(barge.Size, barge.Tag).Should().Be(2);
    }

    /// <summary>
    /// Cargo burns fuel by its value and the starlane hops the jump skips (review 2026-10-30), so a jump never pays
    /// better than flying the lanes it skips (trade.py --sim, Jump Beacons). The hull's own fuel is unchanged.
    /// </summary>
    [Test]
    public void AJumpsCargoBurnsFuelByItsValueAndTheHopsSkipped()
    {
        StationTuning.JumpFuelCargoValuePerHop.Should().Be(6000);
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "", 0, 5).Should().Be(2, "an empty ship burns its hull's fuel");
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "", 12000, 0).Should().Be(2, "a jump within one system skips no lane");
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "", 1, 1).Should().Be(3, "rounded up");
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "", 6000, 1).Should().Be(3);
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "", 6001, 1).Should().Be(4);

        // The review's case: a 300-volume sealed freight load (valued 40 a volume) jumped across 5 hops.
        var freight = PirateAmbushRules.GetCargoValue(new Dictionary<CommodityType, CargoLot>(),
            new[] { new SealedFreightLot { Volume = 300 } });
        freight.Should().Be(300 * TradeTuning.SealedValuePerVolume);
        StationBuildingRules.GetJumpFuel(ShipSize.Medium, "", freight, 5).Should().Be(12);
        var barge = RevampShipCatalog.Hulls.Single(x => x.Name == "Hutt Grand Barge");
        StationBuildingRules.GetJumpFuel(barge.Size, barge.Tag, freight, 5).Should().Be(7, "(4 + 10) less 50%");

        var loaded = new JumpRequest
        {
            ShipDocked = true, CanPilot = true, OriginPermits = true, DestinationPermits = true, OriginBeaconLevel = 1,
            DestinationBeaconLevel = 1, ShipSize = ShipSize.Medium, FuelAboard = 11, CargoValue = freight, Hops = 5,
        };
        StationBuildingRules.GetJumpFuel(loaded).Should().Be(12);
        StationBuildingRules.GetJumpRefusal(loaded).Should().Be(JumpRefusal.InsufficientFuel);
        StationBuildingRules.DescribeJumpRefusal(JumpRefusal.InsufficientFuel, loaded).Should().Contain("12 Station Fuel");
        StationBuildingRules.GetJumpRefusal(new JumpRequest
        {
            ShipDocked = true, CanPilot = true, OriginPermits = true, DestinationPermits = true, OriginBeaconLevel = 1,
            DestinationBeaconLevel = 1, ShipSize = ShipSize.Medium, FuelAboard = 12, CargoValue = freight, Hops = 5,
        }).Should().Be(JumpRefusal.None);

        var service = ReadServer("Service", "StationBuildings.cs");
        service.Should().Contain("CargoValue = record == null ? 0 : StationBuildingRules.GetJumpCargoValue(record, Space.GetDockedShips(record.Id))");
        service.Should().Contain("TradeLookup.GetHops(originAnchor.Exchange, destinationAnchor.Exchange)");
        service.Should().Contain("var fuel = StationBuildingRules.GetJumpFuel(request);");
        ReadServer("Feature", "DialogDefinition", "StationBuildingDialog.cs").Should().Contain("StationBuildingRules.GetJumpFuel(request)");
    }

    [TestCase(JumpBeaconAccessType.Citizens, true, false, true)]
    [TestCase(JumpBeaconAccessType.Citizens, false, true, false)]
    [TestCase(JumpBeaconAccessType.Allies, false, true, true)]
    [TestCase(JumpBeaconAccessType.Allies, true, false, true)]
    [TestCase(JumpBeaconAccessType.Allies, false, false, false)]
    [TestCase(JumpBeaconAccessType.Anyone, false, false, true)]
    [TestCase(JumpBeaconAccessType.Invalid, false, false, false)]
    public void BeaconAccessIsCitizensAlliesOrAnyone(JumpBeaconAccessType access, bool isCitizen, bool isAlly, bool expected)
    {
        StationBuildingRules.CanUseBeacon(access, isCitizen, isAlly).Should().Be(expected);
        new SWLOR.Game.Server.Entity.StationBuildingState().BeaconAccess.Should().Be(JumpBeaconAccessType.Citizens);
    }

    private static JumpRequest Jump(
        bool docked = true, bool pilot = true, bool originWild = false, bool destinationWild = false, bool same = false,
        bool originPermits = true, bool destinationPermits = true, int originLevel = 1, int destinationLevel = 1,
        ShipSize size = ShipSize.Small, string hullTag = "", int fuel = 10) => new()
    {
        ShipDocked = docked,
        CanPilot = pilot,
        OriginInWildSpace = originWild,
        DestinationInWildSpace = destinationWild,
        SameStation = same,
        OriginPermits = originPermits,
        DestinationPermits = destinationPermits,
        OriginBeaconLevel = originLevel,
        DestinationBeaconLevel = destinationLevel,
        ShipSize = size,
        HullTag = hullTag,
        FuelAboard = fuel,
    };

    [Test]
    public void AJumpNeedsADockedShipPermissionsTheHullCapAndFuel()
    {
        StationBuildingRules.GetJumpRefusal(Jump()).Should().Be(JumpRefusal.None);
        StationBuildingRules.GetJumpRefusal(Jump(docked: false)).Should().Be(JumpRefusal.ShipNotDocked);
        StationBuildingRules.GetJumpRefusal(Jump(pilot: false)).Should().Be(JumpRefusal.CannotPilot);
        StationBuildingRules.GetJumpRefusal(Jump(same: true)).Should().Be(JumpRefusal.SameStation);
        StationBuildingRules.GetJumpRefusal(Jump(originPermits: false)).Should().Be(JumpRefusal.OriginNotPermitted);
        StationBuildingRules.GetJumpRefusal(Jump(destinationPermits: false)).Should().Be(JumpRefusal.DestinationNotPermitted);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Invalid)).Should().Be(JumpRefusal.UnknownSize);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Large)).Should().Be(JumpRefusal.HullTooLarge);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Large, originLevel: 2, destinationLevel: 2, fuel: 4)).Should().Be(JumpRefusal.None);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Large, originLevel: 2, destinationLevel: 2, fuel: 3)).Should().Be(JumpRefusal.InsufficientFuel);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Large, originLevel: 2, destinationLevel: 2, hullTag: "sd_huttgrandbarg", fuel: 2))
            .Should().Be(JumpRefusal.None);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Capital, originLevel: 3, destinationLevel: 3, fuel: 8)).Should().Be(JumpRefusal.None);
        StationBuildingRules.GetJumpRefusal(Jump(size: ShipSize.Capital, originLevel: 3, destinationLevel: 2, fuel: 8)).Should().Be(JumpRefusal.HullTooLarge);

        var refusal = Jump(size: ShipSize.Large, originLevel: 2, destinationLevel: 2, fuel: 1);
        StationBuildingRules.DescribeJumpRefusal(StationBuildingRules.GetJumpRefusal(refusal), refusal).Should().Contain("4 Station Fuel");
    }

    [Test]
    public void BeaconsNeverConnectIntoOrOutOfWildSpace()
    {
        StationBuildingRules.GetJumpRefusal(Jump(originWild: true)).Should().Be(JumpRefusal.WildSpace);
        StationBuildingRules.GetJumpRefusal(Jump(destinationWild: true)).Should().Be(JumpRefusal.WildSpace);
        StationBuildingRules.DescribeJumpRefusal(JumpRefusal.WildSpace, Jump()).Should().Contain("Wild Space");

        // Destinations leave out Wild Space stations, and the request reads an unknown anchor as Wild Space.
        var service = ReadServer("Service", "StationBuildings.cs");
        service.Should().Contain("anchor.IsWildSpace");
        service.Should().Contain("OriginInWildSpace = Station.GetAnchor(origin)?.IsWildSpace ?? true");
    }

    [Test]
    public void AJumpMovesTheShipBetweenStarportsUnderTheDockingSizeRules()
    {
        var service = ReadServer("Service", "StationBuildings.cs");
        service.Should().Contain("Space.GetStarportRefusal(record, landingArea, starportId)");
        service.Should().Contain("CargoHoldRules.RemoveUnits(record.Cargo, CommodityType.StationFuel, fuel)");
        service.Should().Contain("ship.Positions[PropertyLocationType.DockPosition]");
        service.Should().Contain("ship.Positions[PropertyLocationType.SpacePosition]");
        service.Should().Contain("PropertyChildType.RegisteredStarport");

        // A Capital hull still needs a level 2 station starport at the far end.
        ShipAccessRules.GetStarportRefusal(new StarportDockRequest
        {
            ShipSize = ShipSize.Capital, IsPlayerStarport = true, IsStationStarport = true, PlayerStarportLevel = 1,
        }).Should().Be(StarportDockRefusal.StationStarportTooSmall);
    }

    // Station upgrades

    [Test]
    public void TheJumpBeaconLevelIsACityUpgrade()
    {
        ((int)PropertyUpgradeType.JumpBeaconLevel).Should().Be(6);
        StationTuning.BeaconMaxLevel.Should().Be(3);
        StationBuildingRules.ClampBeaconLevel(5).Should().Be(3);

        // Each level above 1 adds the usual 10,000 a week, like the other building upgrades.
        StationRules.GetWeeklyUpkeep(0, 1, 1, 1, 3).Should().Be(StationRules.GetWeeklyUpkeep(0, 1, 1, 1) + 2 * CityUpkeepRules.UpgradeBasePrice);
        CityUpkeepRules.GetWeeklyUpkeep(5000, 0, 1, 1, 1).Should().Be(35000);

        ReadServer("Service", "Property.cs").Should().Contain("property.Upgrades[PropertyUpgradeType.JumpBeaconLevel] = 1");
        ReadServer("Feature", "GuiDefinition", "ManageCityDefinition.cs").Should().Contain("model.UpgradeJumpBeaconLevel()");
    }

    // Station Fuel

    [Test]
    public void StationFuelIsALegalCargoGoodMadeAtCz220()
    {
        ((int)CommodityType.StationFuel).Should().Be(24);
        var fuel = TradeLookup.GetCommodity(CommodityType.StationFuel);
        fuel.Name.Should().Be("Station Fuel");
        fuel.BasePrice.Should().Be(250);
        fuel.Volume.Should().Be(2);
        fuel.Legality.Should().Be(CommodityLegality.Legal);
        fuel.Producers.Should().Equal(TradeExchangeType.CZ220);
        fuel.Consumers.Should().BeEmpty();

        // Worth more than its inputs (Reactor Cores and Tibanna Gas), and every exchange trades it.
        fuel.BasePrice.Should().BeGreaterThan(TradeLookup.GetCommodity(CommodityType.ReactorCores).BasePrice);
        TradeCatalog.Exchanges.Should().OnlyContain(x => x.FindMarket(CommodityType.StationFuel) != null);
        TradeLookup.GetExchange(TradeExchangeType.CZ220).FindMarket(CommodityType.StationFuel).Role.Should().Be(CommodityRole.Producer);
    }

    // Wiring

    [Test]
    public void BuildingsAreWiredIntoTheCityAndCraftingSystems()
    {
        var property = ReadServer("Service", "Property.cs");
        property.Should().Contain("StationBuildingRules.GetPlacementError(");
        property.Should().Contain("UndefinedStructureRules.CountCityBuildings(structures, _activeStructures)");
        ReadServer("Service", "PropertyService", "UndefinedStructureRules.cs").Should().Contain("CityBuildingRules.CountsAsBuilding(x.StructureType)");
        ReadServer("Service", "PropertyService", "CityBuildingRules.cs").Should().Contain("StationBuildingRules.IsStationBuilding(structureType)");

        var changed = ReadServer("Service", "PropertyService", "StructureChangedAction.cs");
        foreach (var building in Buildings)
        {
            changed.Should().Contain($"Assign(StructureType.{building}, StructureChangeType.PositionChanged, StationBuildings.OnPositionChanged)");
            changed.Should().Contain($"Assign(StructureType.{building}, StructureChangeType.Retrieved, StationBuildings.OnRetrieved)");
        }

        ScriptName.OnStationBuildingUsed.Length.Should().BeLessThanOrEqualTo(16);
        ReadServer("Feature", "DialogDefinition", "StationBuildingDialog.cs").Should().Contain("GuiWindowType.Recipes");
    }

    // Files

    [Test]
    public void AnAssignedDroidsController_IsNeverKeptBesideTheBuildingsCopy()
    {
        // Login, for a controller the character file still marks as being assigned:
        StationDroidRules.WasAssigned(false, false).Should().BeFalse("a restart came before the building saved the droid: the owner keeps it");
        StationDroidRules.WasAssigned(true, false).Should().BeTrue("the building saved the droid, and the receipt was not written yet");
        StationDroidRules.WasAssigned(true, true).Should().BeTrue();
        StationDroidRules.WasAssigned(false, true).Should().BeTrue(
            "a manager recalled the droid to the overflow store, or the building was deleted, before the owner logged in");

        // Login, for a controller the character file holds as recalled by its owner:
        StationDroidRules.RecalledCopyInOverflow(false, true).Should().BeTrue("a manager or a deletion also sent it to overflow: that copy goes");
        StationDroidRules.RecalledCopyInOverflow(false, false).Should().BeFalse();
        StationDroidRules.RecalledCopyInOverflow(true, false).Should().BeFalse("the building still holds it and is cleared instead");

        new StationDroidReceipt().OwnerPlayerId.Should().BeEmpty();
        typeof(StationDroidReceipt).GetProperty(nameof(StationDroidReceipt.OwnerPlayerId))!
            .GetCustomAttributes(typeof(IndexedAttribute), false).Should().NotBeEmpty("a login finds its owner's receipts");

        var service = ReadServer("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        InOrder(Section(service, "public static bool AssignDroid(", "public static void RecallDroid("),
            "() => CharacterCheckpoint.Save(player),", "if (!marked)", "return false;", "DB.Set(state);", "SaveDroidReceipt(state);", "DestroyObject(controller);");
        InOrder(Section(service, "private static void ReturnDroidToOverflow(", "private static string OverflowDroidId("),
            "SaveDroidReceipt(state);", "DB.Set(new OverflowItem", "ClearDroid(state);");

        var settle = Section(service, "public static void SettleDroidMoves()", "private static bool HoldsAssignment(");
        settle.Should().Contain("StationDroidRules.WasAssigned(HoldsAssignment(state, assignmentId), DB.Get<StationDroidReceipt>(assignmentId) != null)");
        InOrder(settle, "StationDroidRules.RecalledCopyInOverflow(holds, DB.Get<OverflowItem>(OverflowDroidId(assignmentId)) != null)",
            "DB.Delete<OverflowItem>(OverflowDroidId(assignmentId));");
        InOrder(settle, "DelayCommand(1f, () =>", "if (!CharacterCheckpoint.Save(player))", "return;", "DB.Delete<StationDroidReceipt>(receiptId);");
    }

    [Test]
    public void ADroidChange_SettlesTheDrillAndTheShipyardAtTheOldRateFirst()
    {
        // A day at no droid, then a day at +50%: settling at the change keeps each day at its own rate. A Shipyard's
        // Capital construction reads the droid at each day's start, so its jobs are brought up to now first too.
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var (before, mid) = StationBuildingRules.AccrueDrill(0, start, start.AddHours(24), 0);
        var (after, _) = StationBuildingRules.AccrueDrill(before, mid, start.AddHours(48), 50);
        var (wholeAtNew, _) = StationBuildingRules.AccrueDrill(0, start, start.AddHours(48), 50);
        (before + after).Should().BeLessThan(wholeAtNew, "the droid never boosts the time before it was posted");

        var service = ReadServer("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        InOrder(Section(service, "public static bool AssignDroid(", "public static void RecallDroid("),
            "Space.GetPostableDroids(player).Contains(controller)", "SettleBeforeDroidChange(building, state);", "state.SerializedDroid = serialized;");
        InOrder(Section(service, "public static void RecallDroid(", "private static string OverflowDroidId("),
            "SettleBeforeDroidChange(building, state);", "ReturnDroidToOverflow(state);", "ObjectPlugin.Deserialize(state.SerializedDroid)");
        Section(service, "private static void SettleBeforeDroidChange(", "public static bool AssignDroid(")
            .Should().Contain("building.StructureType != StructureType.AsteroidDrill").And.Contain("AccrueDrill(station, state);")
            .And.Contain("CapitalConstruction.SettleShipyard(building.Id);");
    }

    private static string Section(string source, string start, string end)
    {
        var from = source.IndexOf(start, StringComparison.Ordinal);
        from.Should().BeGreaterThanOrEqualTo(0, start);
        var to = source.IndexOf(end, from, StringComparison.Ordinal);
        to.Should().BeGreaterThan(from, end);
        return source.Substring(from, to - from);
    }

    private static void InOrder(string source, params string[] parts)
    {
        var at = -1;
        foreach (var part in parts)
        {
            var next = source.IndexOf(part, at + 1, StringComparison.Ordinal);
            next.Should().BeGreaterThan(at, $"'{part}' comes next");
            at = next;
        }
    }

    [Test]
    public void BuildingMenus_ChangeTheCurrentStateNotThePagesCopy()
    {
        var dialog = ReadServer("Feature", "DialogDefinition", "StationBuildingDialog.cs").Replace("\r\n", "\n");
        dialog.Should().NotContain("DB.Set(state);", "a page's copy of the state would undo a droid recalled or posted since");
        dialog.Should().Contain("StationBuildings.UpdateState(buildingId, current => current.ShipyardAccess = next);")
            .And.Contain("StationBuildings.UpdateState(buildingId, current => current.BeaconAccess = next);")
            .And.Contain("current.BeaconAllyStationIds.Remove(otherId);\n                        if (!allied)\n                            current.BeaconAllyStationIds.Add(otherId);");

        var service = ReadServer("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        var update = service.Substring(service.IndexOf("public static bool UpdateState(string buildingId, Action<StationBuildingState> change)", StringComparison.Ordinal));
        update = update.Substring(0, update.IndexOf("/// <summary>The structure property behind a building's console", StringComparison.Ordinal));
        var reload = update.IndexOf("var state = GetState(building);", StringComparison.Ordinal);
        reload.Should().BeGreaterThan(update.IndexOf("DB.Get<WorldProperty>(buildingId)", StringComparison.Ordinal));
        update.IndexOf("change(state);", StringComparison.Ordinal).Should().BeGreaterThan(reload);
        update.IndexOf("DB.Set(state);", StringComparison.Ordinal).Should().BeGreaterThan(update.IndexOf("change(state);", StringComparison.Ordinal));
    }

    [Test]
    public void StationConsoles_AskTheCityPowers_SoADepartedMayorsRecordGrantsNothing()
    {
        var dialog = ReadServer("Feature", "DialogDefinition", "StationBuildingDialog.cs");
        dialog.Should().Contain("StationBuildings.HasStationPower(Player, station, CityPower.ChangeTaxes)")
            .And.Contain("StationBuildings.HasStationPower(Player, station, CityPower.WithdrawTreasury)");
        dialog.Should().NotContain("PropertyPermissionType.EditTaxes").And.NotContain("PropertyPermissionType.AccessTreasury",
            "a mayor who stepped down keeps these on their record until the snap election ends");

        var service = ReadServer("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        var check = service.Substring(service.IndexOf("public static bool HasStationPower(", StringComparison.Ordinal));
        check = check.Substring(0, check.IndexOf("public static bool IsCitizen(", StringComparison.Ordinal));
        check.Should().Contain("CityPowers.Can(current, GetObjectUUID(player), power)").And.NotContain("HasPropertyPermission(");
        check.IndexOf("var current = station == null ? null : DB.Get<WorldProperty>(station.Id);", StringComparison.Ordinal)
            .Should().BeInRange(0, check.IndexOf("CityPowers.Can(", StringComparison.Ordinal),
                "a menu left open since a step-down asks the station's current roles, not the snapshot it loaded");
        check.IndexOf("GetIsDM(player)", StringComparison.Ordinal).Should().BeLessThan(check.IndexOf("CityPowers.Can(", StringComparison.Ordinal),
            "staff keep the access they have through HasPropertyPermission");
    }

    [Test]
    public void NoConsoleOrServiceReadsAPermissionsTablePowerFromTheRawRecord()
    {
        // The Permissions table's powers (Edit Taxes, Access Treasury, Manage Upgrades, Manage Upkeep, Manage Edicts) are read with
        // CityPowers, which turns a departed mayor's record away. Property.HasPropertyPermission does not know roles.
        var root = Path.Combine(RepositoryRoot, "SWLOR.Game.Server");
        var pattern = new Regex(@"HasPropertyPermission\([^;]*PropertyPermissionType\.(EditTaxes|AccessTreasury|ManageUpgrades|ManageUpkeep|ManageEdicts)\b", RegexOptions.Singleline);
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => pattern.IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root, path))
            .ToList();

        offenders.Should().BeEmpty();
    }

    [Test]
    public void TheDrill_ReadsItsStockAgainWhenOreIsCollected()
    {
        var service = ReadServer("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        var collect = service.Substring(service.IndexOf("public static void CollectDrill(uint player, WorldProperty station, string buildingId)", StringComparison.Ordinal));
        collect = collect.Substring(0, collect.IndexOf("// Droids", StringComparison.Ordinal));
        var reload = collect.IndexOf("DB.Get<StationBuildingState>(StationBuildingState.KeyFor(buildingId))", StringComparison.Ordinal);
        reload.Should().BeGreaterThan(0, "two menus opened together keep separate snapshots of the stock");
        reload.Should().BeLessThan(collect.IndexOf("foreach (var (resref, units) in state.DrillStorage.ToList())", StringComparison.Ordinal));
        collect.IndexOf("AccrueDrill(station, state);", StringComparison.Ordinal).Should().BeGreaterThan(reload);

        var dialog = ReadServer("Feature", "DialogDefinition", "StationBuildingDialog.cs");
        dialog.Should().Contain("StationBuildings.CollectDrill(player, station, state.BuildingId);")
            .And.NotContain("StationBuildings.CollectDrill(player, state);", "the menu's snapshot is never handed out");
    }

    [Test]
    public void AJump_CountsTheCargoOfShipsDockedAboard()
    {
        var carrier = new PlayerShip { Id = "carrier" };
        CargoHoldRules.AddUnits(carrier.Cargo, CommodityType.Grain, 10, 600);
        var visitor = new PlayerShip { Id = "visitor", DockedToShipId = "carrier" };
        CargoHoldRules.AddUnits(visitor.Cargo, CommodityType.SithRelics, 40, 40000);
        visitor.SealedFreight.Add(new SealedFreightLot { ContractId = "c1", Volume = 30, Destination = TradeExchangeType.Tatooine });

        var own = PirateAmbushRules.GetCargoValue(carrier.Cargo, carrier.SealedFreight);
        var carried = PirateAmbushRules.GetCargoValue(visitor.Cargo, visitor.SealedFreight);
        carried.Should().BeGreaterThan(0);

        StationBuildingRules.GetJumpCargoValue(carrier, null).Should().Be(own);
        StationBuildingRules.GetJumpCargoValue(carrier, new[] { visitor }).Should().Be(own + carried,
            "a loaded ship docked aboard jumps with the carrier, so its cargo pays fuel too");
        StationBuildingRules.GetJumpCargoValue(carrier, new[] { visitor, null, carrier }).Should().Be(own + carried);
        StationBuildingRules.GetJumpCargoValue(null, new[] { visitor }).Should().Be(0);
        StationBuildingRules.GetCargoJumpFuel(own + carried, 2).Should().BeGreaterThan(StationBuildingRules.GetCargoJumpFuel(own, 2));

        ReadServer("Service", "StationBuildings.cs").Should()
            .Contain("CargoValue = record == null ? 0 : StationBuildingRules.GetJumpCargoValue(record, Space.GetDockedShips(record.Id)),");
    }

    [Test]
    public void AShipAwayAboardAHostOrAtADerelict_IsNotJumpedFromItsLastDock()
    {
        // Docking aboard a host or at a derelict keeps the ship's last dock, so the starport still lists it.
        var service = ReadServer("Service", "StationBuildings.cs");
        var docked = service.Substring(service.IndexOf("private static bool IsDockedAt(", StringComparison.Ordinal));
        docked = docked.Substring(0, docked.IndexOf("public static List<(WorldProperty Ship, PlayerShip Record)> GetJumpableShips(", StringComparison.Ordinal));
        docked.Should().Contain("!Space.IsShipLaunchPending(record.Id)", "a ship leaving its dock is no longer at it");
        docked.Should().Contain("string.IsNullOrWhiteSpace(record.PendingSaleTradeId)",
            "a ship with an interrupted cargo sale waits for its owner, or a jump would spend fuel already sold");
        ReadServer("Service", "Space.cs").Should().Contain("_pendingShipLaunches.Values.Any(x => x.ShipId == shipId)");
        docked.Should().Contain("!Space.IsDockedAtDerelict(record, out _)", "a ship at a derelict is away from its dock");
        docked.Should().Contain("!Space.IsDockedAboardHost(record, out _)", "IsDockedAboardHost covers a host and a derelict")
            .And.NotContain("string.IsNullOrWhiteSpace(record.DockedToShipId)");
        service.Should().Contain("ShipDocked = ship != null && IsDockedAt(ship, record, GetStarportInteriorIds(origin.Id)),");
        service.Should().Contain("if (ship == null || !IsDockedAt(ship, record, interiors) ||");
    }

    private static string AsteroidTable(string placeableResref)
    {
        using var utp = ReadModule("utp", placeableResref);
        if (!utp.RootElement.TryGetProperty("VarTable", out var vars))
            return null;

        foreach (var variable in vars.GetProperty("value").EnumerateArray())
        {
            if (Value(variable, "Name").GetString() == "ASTEROID_LOOT_TABLE_ID")
                return Value(variable, "Value").GetString();
        }

        return null;
    }

    private static JsonElement Value(JsonElement element, string name) => element.GetProperty(name).GetProperty("value");

    private static JsonDocument ReadModule(string kind, string resref)
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepositoryRoot, "Module", kind, $"{resref}.{kind}.json"));
        return JsonDocument.Parse(Encoding.Latin1.GetString(bytes));
    }

    private static string ReadServer(params string[] path) =>
        File.ReadAllText(Path.Combine(new[] { RepositoryRoot, "SWLOR.Game.Server" }.Concat(path).ToArray()));

    private static string RepositoryRoot
    {
        get
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
                directory = directory.Parent;
            return directory!.FullName;
        }
    }
}
