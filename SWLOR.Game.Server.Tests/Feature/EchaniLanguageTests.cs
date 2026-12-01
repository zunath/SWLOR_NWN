using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LanguageService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

[TestFixture]
public class EchaniLanguageTests
{
    private const int ReleasedPlayerVersion = 26;

    [Test]
    public void Echani_IsASpeakableLanguage()
    {
        var details = SkillType.Echani.GetAttribute<SkillType, SkillAttribute>();
        details.Category.Should().Be(SkillCategoryType.Languages);
        details.Name.Should().Be("Echani");
        details.MaxRank.Should().Be(20);
        details.IsActive.Should().BeTrue();
        details.ContributesToSkillCap.Should().BeFalse();

        Language.GetName(SkillType.Echani).Should().Be("Echani");
        Language.Languages.Should().ContainSingle(command => command.Skill == SkillType.Echani)
            .Which.ChatNames.Should().Contain("echani");
    }

    [Test]
    public void EchaniTranslator_ScramblesLettersAndKeepsEverythingElse()
    {
        var translated = new TranslatorEchani().Translate("Hello there, friend! 42");

        translated.Should().Be("Shainni dshailai, thlaaimr! 42");
        new TranslatorEchani().Translate("hello").Should().NotBe(new TranslatorArkanian().Translate("hello"));
    }

    [Test]
    public void EchaniSkillRow_NamesTheLanguageInTheTalkTable()
    {
        var root = FindRepositoryRoot();
        var row = File.ReadAllLines(Path.Combine(root, "SWLOR_Haks", "sw_2da", "iprp_skill.2da"))
            .Select(line => line.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries))
            .Single(columns => columns.Length >= 3 && columns[0] == ((int)SkillType.Echani).ToString());
        row[2].Should().Be("Echani");

        var tlkId = int.Parse(row[1]) - 16777216;
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "SWLOR_Haks", "sw_tlk", "sw_tlk.tlk.json")));
        var entries = document.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("id").GetInt32(), entry => entry.GetProperty("text").GetString());
        entries[tlkId].Should().Be("Echani");
        entries.Values.Should().Contain(text => text!.StartsWith("Starting Languages: Galactic Basic, Echani\nCharacter Types")
                                                && text.Contains("The Echani are a matriarchal"));
    }

    [Test]
    public void Upgrade_MastersEchaniForExistingEchaniCharactersOnly()
    {
        var echani = Record();
        CharacterMigrations.Upgrade(SavedCharacterFile.Create(ReleasedPlayerVersion, race: (int)RacialType.Echani), echani)
            .Should().NotBeNull();
        echani.Skills[SkillType.Echani].Rank.Should().Be(20);
        echani.Skills[SkillType.Echani].XP.Should().Be(Skill.GetRequiredXP(20) - 1);

        var human = Record();
        CharacterMigrations.Upgrade(SavedCharacterFile.Create(ReleasedPlayerVersion, race: (int)RacialType.Human), human)
            .Should().NotBeNull();
        human.Skills.Should().NotContainKey(SkillType.Echani);
    }

    [Test]
    public void Upgrade_LeavesARecordThatAlreadyHasTheUpgradeAlone()
    {
        var record = Record();
        record.Version = CharacterMigrations.LatestVersion;
        record.Skills[SkillType.Echani] = new PlayerSkill { Rank = 3 };

        CharacterMigrations.Upgrade(SavedCharacterFile.Create(ReleasedPlayerVersion, race: (int)RacialType.Echani), record);

        record.Skills[SkillType.Echani].Rank.Should().Be(3, "a retried file must not change a record that already has the upgrade");
    }

    private static Player Record() => new("echani-language-test") { Version = ReleasedPlayerVersion };

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "SWLOR_Haks", "sw_2da")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("SWLOR_Haks/sw_2da was not found.");
    }
}
