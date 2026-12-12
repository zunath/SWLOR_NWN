using System.Text.RegularExpressions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition;
using SWLOR.Game.Server.Feature.AppearanceDefinition.RacialAppearance;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class HelmetTintTests
{
    [TestCase("helm_114", true, true, 1114)]
    [TestCase("HELM_114", true, true, 1114)]
    [TestCase("helm_034", true, true, 1034)]
    [TestCase("helm_114", false, true, 121)]
    [TestCase("helm_114", true, false, 121)]
    [TestCase("helm_000", true, true, 121)]
    [TestCase("helm_1140", true, true, 121)]
    [TestCase("helmet_114", true, true, 121)]
    [TestCase(null, true, true, 121)]
    public void HelmetRenderingRestoresTheCanonicalHeadWhenHiddenUnequippedOrUnsupported(
        string model, bool visible, bool parts, int expected)
    {
        Assert.That(HelmetModelRenderer.ResolveHead(model, 121, visible, parts), Is.EqualTo(expected));
    }

    [TestCase(1000, false)]
    [TestCase(1001, true)]
    [TestCase(1999, true)]
    [TestCase(2000, false)]
    [TestCase(306, false)]
    public void OnlyTheReservedHelmetRangeIsTreatedAsARenderHead(int head, bool rendered)
    {
        Assert.That(HelmetModelRenderer.IsRenderedHead((ushort)head), Is.EqualTo(rendered));
    }

    // Saved before the base head size was stored (head-size range 0.85-1.15). Every save carried at least one
    // helmet scale (male human 1.05, female human 0.85, Cathar 1.2), so one always comes off.
    [TestCase(1.05f, 1.05f, 1f)]
    [TestCase(0.85f, 0.85f, 1f)]
    [TestCase(1.2f, 1.2f, 1f)]
    [TestCase(1.008f, 1.05f, 0.96f)]
    [TestCase(0.765f, 0.85f, 0.9f)]
    // A chosen size that is a power of the helmet scale is kept: 1.05 under a 1.05 helmet saves 1.1025.
    [TestCase(1.1025f, 1.05f, 1.05f)]
    [TestCase(0.7225f, 0.85f, 0.85f)]
    // More comes off only while the head is outside the range a chosen size can have (the production Sith
    // Lord respawned three more times on the old code).
    [TestCase(1.3736f, 1.05f, 1.1301f)]
    [TestCase(1.44f, 1.2f, 1f)]
    [TestCase(0.522f, 0.85f, 0.85f)]
    // A helmet scale of 1 leaves nothing to remove.
    [TestCase(1.1f, 1f, 1.1f)]
    public void ASavedProjectedHeadRecoversWithoutLosingAChosenHeadSize(float saved, float helmetScale, float expected)
    {
        Assert.That(HelmetModelRenderer.RecoverSavedHeadScale(saved, helmetScale, 0.85f, 1.15f),
            Is.EqualTo(expected).Within(0.0005f));
    }

    // Any number of saves recovers, not only the first few dozen.
    [TestCase(1.2f, 50, 1f)]
    [TestCase(1.2f, 33, 1f)]
    [TestCase(1.05f, 200, 1.1025f)]
    [TestCase(0.85f, 50, 0.85f)]
    [TestCase(0.85f, 33, 0.85f)]
    [TestCase(0.8f, 120, 0.8f * 1.25f)]
    public void AHeadSavedManyTimesRecoversIntoTheAllowedRange(float helmetScale, int saves, float expected)
    {
        var saved = (float)Math.Pow(helmetScale, saves);
        var recovered = HelmetModelRenderer.RecoverSavedHeadScale(saved, helmetScale, 0.85f, 1.15f);
        Assert.That(recovered, Is.InRange(0.85f, 1.15f));
        Assert.That(recovered, Is.EqualTo(expected).Within(0.001f));
    }

    // Degenerate input never yields NaN, infinity or a head outside the allowed range.
    [TestCase(1.3f, 1f, 1.15f)]
    [TestCase(0.5f, 1f, 0.85f)]
    [TestCase(1.3f, 0f, 1.15f)]
    [TestCase(1.1f, -1.05f, 1.1f)]
    [TestCase(1.1f, float.NaN, 1.1f)]
    [TestCase(1.1f, float.PositiveInfinity, 1.1f)]
    [TestCase(float.NaN, 1.05f, 1f)]
    [TestCase(float.PositiveInfinity, 1.05f, 1f)]
    [TestCase(0f, 1.05f, 1f)]
    [TestCase(-2f, 1.05f, 1f)]
    [TestCase(float.MaxValue, 1.05f, 1.1f)]
    [TestCase(float.Epsilon, 0.85f, 0.9f)]
    public void DegenerateSavedHeadsRecoverToAValidSize(float saved, float helmetScale, float expected)
    {
        var recovered = HelmetModelRenderer.RecoverSavedHeadScale(saved, helmetScale, 0.85f, 1.15f);
        Assert.That(float.IsFinite(recovered), Is.True);
        Assert.That(recovered, Is.InRange(0.85f, 1.15f));
        Assert.That(recovered, Is.EqualTo(expected).Within(0.1f));
    }

    [TestCase(float.NaN, 1.15f)]
    [TestCase(1.2f, 1.1f)]
    [TestCase(0f, 1.15f)]
    public void AnInvalidHeadSizeRangeFallsBackToTheEditorRange(float minimum, float maximum)
    {
        var recovered = HelmetModelRenderer.RecoverSavedHeadScale(1.2f * 1.2f * 1.2f, 1.2f, minimum, maximum);
        Assert.That(recovered, Is.EqualTo(1f).Within(0.001f));
    }

    [TestCase('m', "H", 1114, "pmh0_head1114")]
    [TestCase('f', "h", 1114, "pfh0_head1114")]
    [TestCase('m', "E", 1002, "pme0_head1002")]
    public void RenderHeadModelsUsePhenotypeZeroForTheWearersRaceAndGender(char gender, string race, int head, string expected)
    {
        Assert.That(HelmetModelRenderer.GetHeadModel(gender, race, (ushort)head), Is.EqualTo(expected));
    }

    [Test]
    public void EveryTintableHelmetShipsRenderHeadsForEveryPlayableSpecies()
    {
        var root = FindRepositoryRoot();
        var appearanceRows = File.ReadAllLines(Path.Combine(root, "SWLOR_Haks", "sw_2da", "appearance.2da"))
            .Select(line => Regex.Matches(line, "\"[^\"]*\"|\\S+").Select(match => match.Value).ToArray())
            .ToList();
        var header = appearanceRows[2];
        var raceColumn = Array.IndexOf(header, "RACE") + 1;
        var rows = appearanceRows.Skip(3).Where(columns => columns.Length > raceColumn && int.TryParse(columns[0], out _))
            .ToDictionary(columns => int.Parse(columns[0]), columns => columns[raceColumn].ToLowerInvariant());
        // An astromech's helmet-slot modules are never drawn (ArmorDisplay), so its body needs no helmet heads.
        var races = RacialAppearanceRegistry.GetAppearanceTypes()
            .Where(type => type != AppearanceType.Astromech)
            .Select(type => rows[(int)type])
            .Distinct()
            .ToList();
        Assert.That(races, Does.Contain("h"));

        var helmets = File.ReadAllLines(Path.Combine(root, "SWLOR_Haks", "sw_2da", "tintmap.2da"))
            .Select(line => Regex.Split(line.Trim(), @"\s+"))
            .Where(columns => columns.Length == 4 && Regex.IsMatch(columns[1], @"^helm_\d{3}$"))
            .Select(columns => columns[1])
            .Distinct()
            .ToList();
        Assert.That(helmets, Is.Not.Empty);

        var models = Directory.EnumerateDirectories(Path.Combine(root, "SWLOR_Haks"), "sw_*")
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            .Where(path => Path.GetExtension(path) is ".mdl" or ".lod")
            .ToDictionary(Path.GetFileName, path => path, StringComparer.OrdinalIgnoreCase);
        foreach (var helmet in helmets)
        {
            var head = HelmetModelRenderer.ResolveHead(helmet, 0, true, true);
            foreach (var race in races)
            foreach (var gender in new[] { 'm', 'f' })
            {
                var model = HelmetModelRenderer.GetHeadModel(gender, race, head);
                Assert.That(ModelResource.Exists(model,
                    (name, type) => models.ContainsKey(name + (type == ResType.LOD ? ".lod" : ".mdl")),
                    name => File.ReadAllText(models[name + ".lod"])), Is.True,
                    $"{helmet} needs valid geometry for {model}; add race '{race}' to BODY_RACES in GenerateHelmetRgbModels.py");
            }
        }
    }

    [TestCase("helm_114", 1u, 2u, true)]
    [TestCase("HELM_114", 1u, 2u, true)]
    [TestCase("helm_114", 1u, 1u, true)]
    [TestCase("pfh0_head103", 2u, 2u, true)]
    [TestCase("pfh0_chest249", 1u, 2u, true)]
    public void RobeRgbAvailabilityIgnoresNonRobeAttachments(string model, uint item, uint creature, bool supported)
    {
        var selection = new TintMapMaterialSelection(model,
            new TintMapMaterialDefinition(model, model, new[] { TintMapLayerType.Cloth1 }),
            item, creature, true, AppearanceArmor.Invalid);
        Assert.That(RobeModelRenderer.SupportsRgb(selection), Is.EqualTo(supported));
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate SWLOR_NWN repository root.");
    }
}
