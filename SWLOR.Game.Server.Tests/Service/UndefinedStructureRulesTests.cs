using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service.PropertyService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A property whose saved structures include a StructureType the running build does not define (as after a rollback that kept the
/// database) loads its other structures, keeps a place for the undefined one under every placement limit (so bringing it back never
/// takes the property over one), counts it apart in the load diagnostics, and keeps its record exactly as saved.
/// </summary>
[TestFixture]
public class UndefinedStructureRulesTests
{
    private const StructureType Undefined = (StructureType)999999;

    /// <summary>The build's catalog, built the way Property caches it: every active, defined structure type.</summary>
    private static readonly IReadOnlyDictionary<StructureType, StructureAttribute> Catalog =
        Enum.GetValues<StructureType>()
            .Select(type => (Type: type, Detail: type.GetAttribute<StructureType, StructureAttribute>()))
            .Where(x => x.Detail.IsActive)
            .ToDictionary(x => x.Type, x => x.Detail);

    private static StructureType FirstOf(StructureCategoryType category) =>
        Catalog.First(x => x.Key != StructureType.Invalid &&
                           x.Value.Category == category &&
                           x.Value.LayoutType == PropertyLayoutType.Invalid).Key;

    private static WorldProperty Structure(string id, StructureType type) => new()
    {
        Id = id,
        CustomName = id,
        PropertyType = PropertyType.Structure,
        ParentPropertyId = "apartment-1",
        StructureType = type,
        ItemStorageCount = 5,
        Positions = new Dictionary<PropertyLocationType, PropertyLocation>
        {
            [PropertyLocationType.StaticPosition] = new() { X = 1.5f, Y = 2.5f, Z = 0.25f, Orientation = 90f }
        }
    };

    private static List<WorldProperty> SavedStructures() => new()
    {
        Structure("table", FirstOf(StructureCategoryType.Structure)),
        Structure("lost-decor", Undefined),
        Structure("terminal", FirstOf(StructureCategoryType.ResearchDevice)),
        Structure("chair", FirstOf(StructureCategoryType.Structure)),
    };

    [Test]
    public void UndefinedType_IsNotInTheCatalog()
    {
        Enum.IsDefined(Undefined).Should().BeFalse();
        Catalog.Should().NotContainKey(Undefined);
    }

    [Test]
    public void SplitDefined_LoadsTheOtherStructuresInOrderAndSetsTheUndefinedOneAside()
    {
        var saved = SavedStructures();

        var defined = UndefinedStructureRules.SplitDefined(saved, Catalog, out var undefined);

        defined.Select(x => x.Id).Should().Equal("table", "terminal", "chair");
        undefined.Select(x => x.Id).Should().Equal("lost-decor");
    }

    [Test]
    public void SplitDefined_LeavesEverySavedRecordUnchanged()
    {
        var saved = SavedStructures();
        var before = JsonConvert.SerializeObject(saved);

        UndefinedStructureRules.SplitDefined(saved, Catalog, out _);
        UndefinedStructureRules.CountFixtures(saved, Catalog, StructureCategoryType.Structure);
        UndefinedStructureRules.CountFixtures(saved, Catalog, StructureCategoryType.ResearchDevice);

        JsonConvert.SerializeObject(saved).Should().Be(before);
    }

    [Test]
    public void UndefinedType_SurvivesTheDatabaseRoundTrip()
    {
        // The database stores the enum as its number, so a build that defines the type again reads it back intact.
        var json = JsonConvert.SerializeObject(Structure("lost-decor", Undefined));

        json.Should().Contain("\"StructureType\":999999");
        JsonConvert.DeserializeObject<WorldProperty>(json)!.StructureType.Should().Be(Undefined);
    }

    [Test]
    public void CountFixtures_KeepsAPlaceForTheUndefinedStructureUnderEveryLimit()
    {
        // Its category is unknown on this build, so it holds a place under both limits; restoring it never exceeds either.
        var saved = SavedStructures();

        UndefinedStructureRules.CountFixtures(saved, Catalog, StructureCategoryType.Structure).Should().Be(3);
        UndefinedStructureRules.CountFixtures(saved, Catalog, StructureCategoryType.ResearchDevice).Should().Be(2);
    }

    [Test]
    public void CountFixtures_OnlyUndefinedStructures_CountsEachOnce()
    {
        var saved = new List<WorldProperty> { Structure("a", Undefined), Structure("b", (StructureType)999998) };

        UndefinedStructureRules.CountFixtures(saved, Catalog, StructureCategoryType.Structure).Should().Be(2);
        UndefinedStructureRules.SplitDefined(saved, Catalog, out var undefined).Should().BeEmpty();
        undefined.Should().HaveCount(2);
    }

    [Test]
    public void CityBuildingLimit_KeepsAPlaceForTheUndefinedStructure()
    {
        CityBuildingRules.CountsAsBuilding(Undefined).Should().BeFalse();
        var saved = SavedStructures();
        saved.Add(Structure("city-hall", StructureType.CityHall));

        UndefinedStructureRules.CountCityBuildings(saved, Catalog).Should().Be(2);
    }

    [Test]
    public void DescribeSkipped_NamesEachRecordAndItsTypeNumber()
    {
        var saved = SavedStructures();
        UndefinedStructureRules.SplitDefined(saved, Catalog, out var undefined);

        var line = UndefinedStructureRules.DescribeSkipped("apartment-1", undefined);

        line.Should().Contain("apartment-1").And.Contain("1 saved structure(s)").And.Contain("lost-decor (StructureType 999999)");
    }

    [Test]
    public void PropertyService_UsesTheGuardedLookupsOnEveryLoadAndLimitPath()
    {
        var source = ReadSource("SWLOR.Game.Server", "Service", "Property.cs");

        // The instanced loader spawns only defined structures and logs the rest once per load.
        ExtractMethod(source, "private static int ProcessPropertyLoadJob(PropertyLoadJob job, int budget)")
            .Should().Contain("job.Structures = GetSpawnableStructures(job.PropertyId, out var skipped);");
        ExtractMethod(source, "private static List<WorldProperty> GetSpawnableStructures(string propertyId, out int skipped)")
            .Should().Contain("UndefinedStructureRules.SplitDefined(").And.Contain("UndefinedStructureRules.DescribeSkipped(");

        // Every world spawn (instance, outdoor queue, area properties) skips an undefined type instead of throwing.
        ExtractMethod(source, "private static void SpawnIntoWorld(WorldProperty property, uint area)")
            .Should().Contain("if (!TryGetStructureByType(property.StructureType, out var furniture))");

        // The limit counts never index the catalog with a saved type.
        ExtractMethod(source, "public static string DescribeFurniture(WorldProperty property)")
            .Should().Contain("UndefinedStructureRules.CountFixtures(");
        var place = ExtractMethod(source, "public static void PlaceStructure()");
        place.Should().Contain("if (!TryGetStructureByType(structureType, out var structureDetail))");
        place.Should().Contain("UndefinedStructureRules.CountFixtures(structures, _activeStructures, StructureCategoryType.Structure)");
        place.Should().Contain("UndefinedStructureRules.CountFixtures(structures, _activeStructures, StructureCategoryType.ResearchDevice)");
        place.Should().Contain("UndefinedStructureRules.CountCityBuildings(structures, _activeStructures)");
        place.Should().NotContain("GetStructureByType(x.StructureType)");

        // The load diagnostics count skipped children apart from the ones the load spawns.
        var diagnostics = ExtractMethod(source, "public static List<PropertyLoadDiagnostic> GetPropertyLoadDiagnostics()");
        diagnostics.Should().Contain("skippedChildCount = job.SkippedStructureCount;");
        diagnostics.Should().Contain("UndefinedStructureRules.SplitDefined(");
        diagnostics.Should().Contain("SkippedChildCount = skippedChildCount");

        ExtractMethod(source, "public static void ApplyStructureWorldName(uint placeable, WorldProperty structure)")
            .Should().Contain("TryGetStructureByType(structure.StructureType, out var detail)");
    }

    [Test]
    public void ManageStructures_NeverEditsOrRetrievesAnUndefinedStructure()
    {
        var source = ReadSource("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "ManageStructuresViewModel.cs");

        ExtractMethod(source, "private WorldProperty GetStructure()")
            .Should().Contain("Property.TryGetStructureByType(structure.StructureType, out _)");

        // Selecting an available structure after an unavailable one clears the warning.
        var load = ExtractMethod(source, "private void LoadStructure()");
        load.Should().Contain("Instructions = UnavailableStructureMessage;");
        load.Should().Contain("if (Instructions == UnavailableStructureMessage)");
        // A page change or search clears the selection, and with it the warning.
        load.Should().Contain("Nothing selected (a page change or search clears the selection)");
        // The unavailable row stays selected while its warning shows: only an empty selection is reset.
        var warning = load.IndexOf("Instructions = UnavailableStructureMessage;", StringComparison.Ordinal);
        var reset = load.IndexOf("SelectedStructureIndex = -1;", StringComparison.Ordinal);
        var otherwise = load.IndexOf("else", warning, StringComparison.Ordinal);
        otherwise.Should().BeGreaterThan(warning).And.BeLessThan(reset, "the reset sits in the branch with no saved record");
        ExtractMethod(source, "private void ClearStructureHighlight()").Should().Contain("if (!GetIsObjectValid(placeable))");
    }

    internal static string ReadSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { FindRepositoryRoot().FullName }.Concat(parts).ToArray())).Replace("\r\n", "\n");

    internal static string ExtractMethod(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"signature '{signature}' should exist");

        var bodyStart = source.IndexOf('{', start);
        var depth = 0;
        for (var i = bodyStart; i < source.Length; i++)
        {
            if (source[i] == '{')
                depth++;
            else if (source[i] == '}' && --depth == 0)
                return source.Substring(bodyStart, i - bodyStart + 1);
        }

        throw new InvalidOperationException($"Unbalanced body for '{signature}'.");
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return directory;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Repository root not found.");
    }
}
