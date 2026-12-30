using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AstromechService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// What character creation shows an astromech: its portraits, the droid voice sets and the species description.
/// Character creation lists a portrait or voice set only when its gender column equals the chosen gender: 0 or 1.
/// It never offers 2 (both) or 4 (none), so anything meant for both genders needs a row for each.
/// </summary>
public class AstromechCharacterCreationTests
{
    private const string Male = "0";
    private const string Female = "1";
    private const int CustomTlkOffset = 16777216;

    private static readonly string[] DroidVoiceSets = { "Astromech", "AssassinDroid", "Droid", "MedicalDroid", "TankDroid", "HK47" };

    // The humanoid weapon skills, which the description names as a group.
    private static readonly SkillType[] WeaponSkills =
    {
        SkillType.Vibroblade, SkillType.Vibroknife, SkillType.Lightsaber, SkillType.HeavyVibroblade, SkillType.Spear,
        SkillType.TwinBlade, SkillType.Saberstaff, SkillType.Katar, SkillType.Staff, SkillType.Pistol, SkillType.Rifle,
        SkillType.Throwing, SkillType.Unarmed, SkillType.TwinPistol
    };

    [Test]
    public void EveryAstromechPortraitIsOfferedToBothGenders()
    {
        var portraits = Path.Combine(HaksRoot(), "sw_2da", "portraits.2da");
        var columns = Columns(portraits);
        var astromech = Rows(portraits)
            .Where(row => row.Length > columns["Race"] && row[columns["Race"]] == ((int)RacialType.Astromech).ToString())
            .ToList();

        astromech.Should().OnlyContain(row => row[columns["Plot"]] == "0", "a plot portrait is hidden from character creation");
        astromech.Select(row => row[columns["Sex"]]).Distinct().Should().BeEquivalentTo(new[] { Male, Female });
        var male = astromech.Where(row => row[columns["Sex"]] == Male).Select(row => row[columns["BaseResRef"]]).ToList();
        var female = astromech.Where(row => row[columns["Sex"]] == Female).Select(row => row[columns["BaseResRef"]]).ToList();
        male.Should().OnlyHaveUniqueItems().And.HaveCount(AstromechBody.DesignCount);
        female.Should().Equal(male, "a female astromech is offered the same portraits as a male one");
    }

    [Test]
    public void OnlyAstromechPortraitsCountAsAstromechPortraits()
    {
        var portraits = Path.Combine(HaksRoot(), "sw_2da", "portraits.2da");
        var columns = Columns(portraits);
        foreach (var row in Rows(portraits).Where(row => row.Length > columns["Race"] && row[columns["BaseResRef"]] != "****"))
        {
            var isAstromechRace = row[columns["Race"]] == ((int)RacialType.Astromech).ToString();
            Astromech.IsAstromechPortrait("po_" + row[columns["BaseResRef"]]).Should().Be(isAstromechRace,
                $"row {row[0]} (po_{row[columns["BaseResRef"]]}) keeps or loses its portrait at first login by this check");
        }

        Astromech.IsAstromechPortrait(Astromech.DefaultPortrait).Should().BeTrue();
        Astromech.IsAstromechPortrait("PO_ASTRO03_").Should().BeTrue();
        Astromech.IsAstromechPortrait("po_hu_m_01_").Should().BeFalse();
        Astromech.IsAstromechPortrait(string.Empty).Should().BeFalse();
        Astromech.IsAstromechPortrait(null).Should().BeFalse();
    }

    [Test]
    public void TheDroidVoiceSetsAreOfferedToBothGenders()
    {
        var soundsets = Path.Combine(HaksRoot(), "sw_2da", "soundset.2da");
        var columns = Columns(soundsets);
        var rows = Rows(soundsets).Where(row => row.Length > columns["TYPE"]).ToList();

        foreach (var label in DroidVoiceSets)
        {
            var male = rows.Single(row => row[columns["LABEL"]] == label);
            var female = rows.Single(row => row[columns["LABEL"]] == label + "F");
            male[columns["GENDER"]].Should().Be(Male, $"character creation offers {label} to male characters");
            female[columns["GENDER"]].Should().Be(Female, $"character creation offers {label} to female characters");
            male[columns["TYPE"]].Should().Be("0", "character creation lists only player voice sets");
            female[columns["TYPE"]].Should().Be("0", "character creation lists only player voice sets");
            female[columns["RESREF"]].Should().Be(male[columns["RESREF"]], "both rows are one voice");
            female[columns["STRREF"]].Should().Be(male[columns["STRREF"]], "both rows carry one name");
            int.Parse(female[0]).Should().BeGreaterThan(int.Parse(male[0]), "the pickers list the first row of a voice");
        }

        rows.Single(row => row[columns["LABEL"]] == "Astromech")[0].Should().Be(Astromech.SoundSetId.ToString());
    }

    [Test]
    public void OnlyTheVoicesRepeatedForTheOtherGenderShareSoundsAndName()
    {
        // The server lists a voice once when a later row repeats its sounds and name. No other rows may match,
        // or a voice players already use would leave the pickers.
        var soundsets = Path.Combine(HaksRoot(), "sw_2da", "soundset.2da");
        var columns = Columns(soundsets);
        var repeats = Rows(soundsets)
            .Where(row => row.Length > columns["TYPE"] && row[columns["RESREF"]] != "****" && row[columns["STRREF"]] != "****")
            .GroupBy(row => (row[columns["RESREF"]].ToLowerInvariant(), row[columns["STRREF"]]))
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Skip(1).Select(row => row[columns["LABEL"]]))
            .ToList();

        repeats.Should().BeEquivalentTo(DroidVoiceSets.Select(label => label + "F"));
    }

    [Test]
    public void ANewCharacterKeepsAnAstromechPortraitAndTheListedRowOfItsVoice()
    {
        var root = Directory.GetParent(HaksRoot()).FullName;
        var initialization = File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", "Feature", "PlayerInitialization.cs"));
        var cache = File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", "Service", "Cache.cs"));

        initialization.Should().Contain("Astromech.IsAstromechPortrait(portrait) ? portrait : Astromech.DefaultPortrait");
        initialization.Should().Contain("SetSoundset(player, Astromech.SoundSetId);");
        Regex.IsMatch(initialization, @"var listedVoice = Cache\.GetListedSoundSetId\(voice\);\s+if \(listedVoice != voice\)\s+SetSoundset\(player, listedVoice\);")
            .Should().BeTrue("a voice picked under its second row is stored as the row the pickers list");
        cache.Should().Contain("Astromech.IsAstromechPortrait(\"po_\" + baseResref)");
        cache.Should().Contain("listedSoundSetIds[row] = listedRow;");
    }

    [Test]
    public void TheSpeciesDescriptionNamesTheSkillsAnAstromechTrainsLosesAndKeeps()
    {
        var description = SpeciesDescription();
        var restrictions = Enum.GetValues(typeof(SkillType)).Cast<SkillType>()
            .Where(skill => skill != SkillType.Invalid)
            .Select(skill => (skill, details: skill.GetAttribute<SkillType, SkillAttribute>()))
            .Where(entry => entry.details != null)
            .ToList();

        foreach (var (_, details) in restrictions.Where(entry => entry.details.BodyFrameRestriction == BodyFrameRestriction.AstromechOnly))
            description.Should().Contain(details.Name, "the description names every skill of the astromech's own");

        var closed = restrictions.Where(entry => entry.details.BodyFrameRestriction == BodyFrameRestriction.HumanoidOnly).ToList();
        closed.Select(entry => entry.skill).Should().Contain(WeaponSkills);
        description.Should().Contain("the humanoid weapon skills");
        foreach (var (_, details) in closed.Where(entry => !WeaponSkills.Contains(entry.skill)))
            description.Should().Contain(details.Name, "the description names every other skill closed to an astromech");

        foreach (var kept in new[] { SkillType.Devices, SkillType.Piloting, SkillType.Espionage, SkillType.Leadership })
        {
            SkillBodyFrames.IsOpenTo(kept, BodyFrame.Astromech).Should().BeTrue();
            description.Should().Contain(kept.GetAttribute<SkillType, SkillAttribute>().Name);
        }
    }

    private static string SpeciesDescription()
    {
        var racialTypes = Path.Combine(HaksRoot(), "sw_2da", "racialtypes.2da");
        var columns = Columns(racialTypes);
        var row = Rows(racialTypes).Single(tokens => tokens[0] == ((int)RacialType.Astromech).ToString());
        var id = int.Parse(row[columns["Description"]]) - CustomTlkOffset;

        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(HaksRoot(), "sw_tlk", "sw_tlk.tlk.json")));
        return document.RootElement.GetProperty("entries").EnumerateArray()
            .Single(entry => entry.GetProperty("id").GetInt32() == id)
            .GetProperty("text").GetString();
    }

    private static List<string[]> Rows(string path)
    {
        return File.ReadAllLines(path).Skip(3)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(Tokens)
            .ToList();
    }

    private static Dictionary<string, int> Columns(string path)
    {
        var names = Tokens(File.ReadAllLines(path)[2]);
        return names.Select((name, index) => (name, index)).ToDictionary(entry => entry.name, entry => entry.index + 1);
    }

    private static string[] Tokens(string line)
    {
        return Regex.Matches(line, "\"[^\"]*\"|\\S+")
            .Select(match => match.Value.Trim('"'))
            .ToArray();
    }

    private static string HaksRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return Path.Combine(directory.FullName, "SWLOR_Haks");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
