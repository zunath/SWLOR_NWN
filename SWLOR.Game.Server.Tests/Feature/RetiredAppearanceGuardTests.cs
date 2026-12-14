#nullable enable
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Feature.AppearanceDefinition.RacialAppearance;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Appearances and weapon parts removed from the haks stay retired: nothing offers them, no blueprint uses them, and
/// their 2DA rows stay empty, so their numbers are never reused for new art (<c>ItemAppearanceRules.md</c>).
/// </summary>
public class RetiredAppearanceGuardTests
{
    [Test]
    public void RetiredAppearances_AreNeverOffered()
    {
        var general = new GeneralArmorAppearanceDefinition();
        var offered = new Dictionary<RetiredArmorPart, int[]>
        {
            [RetiredArmorPart.Torso] = general.Torso, [RetiredArmorPart.Neck] = general.Neck, [RetiredArmorPart.Belt] = general.Belt,
            [RetiredArmorPart.Pelvis] = general.Pelvis, [RetiredArmorPart.Robe] = general.Robe, [RetiredArmorPart.Shoulder] = general.Shoulder,
            [RetiredArmorPart.Bicep] = general.Bicep, [RetiredArmorPart.Forearm] = general.Forearm, [RetiredArmorPart.Hand] = general.Hand,
            [RetiredArmorPart.Thigh] = general.Thigh, [RetiredArmorPart.Shin] = general.Shin, [RetiredArmorPart.Foot] = general.Foot,
        };
        foreach (var (part, styles) in offered)
            styles.Should().NotIntersectWith(RetiredAppearances.ArmorParts[part], part.ToString());
        general.Helmet.Should().NotIntersectWith(RetiredAppearances.Helmets);
        general.Cloak.Should().NotIntersectWith(RetiredAppearances.Cloaks);

        var appearances = ReadTwoDa("appearance.2da", out var header);
        var raceColumn = Array.IndexOf(header, "RACE") + 1;
        foreach (var appearance in RacialAppearanceRegistry.GetAppearanceTypes())
        {
            RacialAppearanceRegistry.TryGet(appearance, out var race).Should().BeTrue();
            var letter = appearances[(int)appearance][raceColumn].ToLowerInvariant();
            foreach (var (gender, heads) in new[] { ('m', race.MaleHeads), ('f', race.FemaleHeads) })
                if (RetiredAppearances.Heads.TryGetValue($"p{gender}{letter}", out var retired))
                    heads.Should().NotIntersectWith(retired, $"{appearance} {gender}");
            foreach (var (part, styles) in new[]
                     {
                         (RetiredArmorPart.Torso, race.Torsos), (RetiredArmorPart.Pelvis, race.Pelvis),
                         (RetiredArmorPart.Bicep, race.LeftBicep.Concat(race.RightBicep).ToArray()),
                         (RetiredArmorPart.Forearm, race.LeftForearm.Concat(race.RightForearm).ToArray()),
                         (RetiredArmorPart.Hand, race.LeftHand.Concat(race.RightHand).ToArray()),
                         (RetiredArmorPart.Thigh, race.LeftThigh.Concat(race.RightThigh).ToArray()),
                         (RetiredArmorPart.Shin, race.LeftShin.Concat(race.RightShin).ToArray()),
                         (RetiredArmorPart.Foot, race.LeftFoot.Concat(race.RightFoot).ToArray()),
                     })
                styles.Should().NotIntersectWith(RetiredAppearances.ArmorParts[part], $"{appearance} {part}");
        }
    }

    [TestCase(281)]
    [TestCase(282)]
    [TestCase(283)]
    [TestCase(286)]
    [TestCase(287)]
    [TestCase(288)]
    [TestCase(297)]
    public void RetiredAppearances_PreserveRestoredDmHelmets(int model)
    {
        RetiredAppearances.Helmets.Should().NotContain(model);
        new GeneralArmorAppearanceDefinition().Helmet.Should().NotContain(model);
        File.Exists(Path.Combine(FindRepositoryRoot(), "SWLOR_Haks", "sw_pt_helm", $"helm_{model}.mdl"))
            .Should().BeTrue();
    }

    [TestCase(299)]
    [TestCase(300)]
    public void RetiredAppearances_PreserveRestoredDmArmor(int neck)
    {
        RetiredAppearances.ArmorParts[RetiredArmorPart.Neck].Should().NotContain(neck);
        RetiredAppearances.ArmorParts[RetiredArmorPart.Torso].Should().NotContain(300);
        var general = new GeneralArmorAppearanceDefinition();
        general.Neck.Should().NotContain(neck);
        general.Torso.Should().NotContain(300);
        foreach (var appearance in RacialAppearanceRegistry.GetAppearanceTypes())
        {
            RacialAppearanceRegistry.TryGet(appearance, out var race).Should().BeTrue();
            race.Torsos.Should().NotContain(300);
        }
        var root = Path.Combine(FindRepositoryRoot(), "SWLOR_Haks");
        foreach (var prefix in new[] { "pfh0", "pmh0" })
        {
            File.Exists(Path.Combine(root, "sw_pt_neck", $"{prefix}_neck{neck}.mdl")).Should().BeTrue();
            File.Exists(Path.Combine(root, "sw_pt_chest", $"{prefix}_chest300.mdl")).Should().BeTrue();
        }
    }

    [Test]
    public void RetiredAppearances_AreRetiredInTheirTwoDas()
    {
        var files = new Dictionary<RetiredArmorPart, string>
        {
            [RetiredArmorPart.Torso] = "chest", [RetiredArmorPart.Neck] = "neck", [RetiredArmorPart.Belt] = "belt",
            [RetiredArmorPart.Pelvis] = "pelvis", [RetiredArmorPart.Robe] = "robe", [RetiredArmorPart.Shoulder] = "shoulder",
            [RetiredArmorPart.Bicep] = "bicep", [RetiredArmorPart.Forearm] = "forearm", [RetiredArmorPart.Hand] = "hand",
            [RetiredArmorPart.Thigh] = "legs", [RetiredArmorPart.Shin] = "shin", [RetiredArmorPart.Foot] = "foot",
        };
        foreach (var (part, file) in files)
        {
            var rows = ReadTwoDa($"parts_{file}.2da", out _);
            foreach (var style in RetiredAppearances.ArmorParts[part].Where(rows.ContainsKey))
                rows[style].Skip(1).Should().OnlyContain(value => value == "****", $"parts_{file}.2da row {style}");
        }
        var cloaks = ReadTwoDa("cloakmodel.2da", out _);
        foreach (var row in RetiredAppearances.Cloaks)
            cloaks[row].Skip(1).Should().OnlyContain(value => value == "****", $"cloakmodel.2da row {row}");
    }

    [Test]
    public void RetiredWeaponParts_ReplacementsAreOfferedAndRetiredPartsAreNot()
    {
        var greatsword = new GreatSwordAppearanceDefinition();
        foreach (var ((baseItem, part, retired), replacement) in RetiredWeaponParts.Replacements)
        {
            baseItem.Should().Be(BaseItem.GreatSword);
            var offered = part switch
            {
                AppearanceWeapon.Bottom => greatsword.BottomParts,
                AppearanceWeapon.Middle => greatsword.MiddleParts,
                _ => greatsword.TopParts,
            };
            offered.Should().Contain(RetiredWeaponParts.EditorId(replacement)).And.NotContain(RetiredWeaponParts.EditorId(retired));
        }
    }

    /// <summary>New copies take their parts from the blueprint, so no blueprint may bring a retired part back.</summary>
    [Test]
    public void RetiredWeaponParts_NoBlueprintUsesThem()
    {
        static int SavedPart(JsonElement root, string label) =>
            root.TryGetProperty("x" + label, out var extended) ? extended.GetProperty("value").GetInt32()
            : root.TryGetProperty(label, out var field) ? field.GetProperty("value").GetInt32() : 0;

        foreach (var path in Directory.EnumerateFiles(Path.Combine(FindRepositoryRoot(), "Module", "uti"), "*.uti.json"))
        {
            using var uti = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = uti.RootElement;
            var baseItem = (BaseItem)root.GetProperty("BaseItem").GetProperty("value").GetInt32();
            foreach (var ((type, part, retired), _) in RetiredWeaponParts.Replacements)
                if (type == baseItem)
                    SavedPart(root, "ModelPart" + ((int)part + 1)).Should().NotBe(retired, Path.GetFileName(path));
        }
    }

    /// <summary>Rows of a hak 2DA by row number; <paramref name="header"/> is the column header line.</summary>
    private static Dictionary<int, string[]> ReadTwoDa(string name, out string[] header)
    {
        static string[] Tokens(string line) => Regex.Matches(line, "\"[^\"]*\"|\\S+").Select(match => match.Value).ToArray();
        var lines = File.ReadAllLines(Path.Combine(FindRepositoryRoot(), "SWLOR_Haks", "sw_2da", name));
        header = Tokens(lines[2]);
        return lines.Skip(3).Select(Tokens)
            .Where(columns => columns.Length > 1 && int.TryParse(columns[0], out _))
            .ToDictionary(columns => int.Parse(columns[0]));
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate SWLOR_NWN repository root.");
    }
}
