using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LanguageService;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Tests.Feature;

[TestFixture]
public class EchaniLanguageTests
{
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
    public void EnsureMastered_MastersAMissingOrPartialLanguageOnce()
    {
        // Skill.CacheData reads the module, so register only the skill under test.
        var skills = (Dictionary<SkillType, SkillAttribute>)typeof(Skill)
            .GetField("_allSkills", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        skills[SkillType.Echani] = SkillType.Echani.GetAttribute<SkillType, SkillAttribute>();
        var missing = new Player("echani-missing");
        Language.EnsureMastered(missing, SkillType.Echani).Should().BeTrue();
        missing.Skills[SkillType.Echani].Rank.Should().Be(20);
        missing.Skills[SkillType.Echani].XP.Should().Be(Skill.GetRequiredXP(20) - 1);
        Language.EnsureMastered(missing, SkillType.Echani).Should().BeFalse("a mastered language needs no save");

        var partial = new Player("echani-partial");
        partial.Skills[SkillType.Echani] = new PlayerSkill { Rank = 4 };
        Language.EnsureMastered(partial, SkillType.Echani).Should().BeTrue();
        partial.Skills[SkillType.Echani].Rank.Should().Be(20);
    }

    [Test]
    public void TranslateSnippetForListener_ReadsAMissingSkillEntryAsRankZero()
    {
        // A player saved before a language existed can stay online through a reload, so the entry is
        // absent for the speaker and the listener. The translator needs the engine, so read the source.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        var source = File.ReadAllText(Path.Combine(
            directory!.FullName, "SWLOR.Game.Server", "Service", "Language.cs"));

        source.Should().Contain("dbSpeaker.Skills.TryGetValue(language, out var speakerSkill) ? speakerSkill.Rank : 0");
        source.Should().Contain("dbListener.Skills.TryGetValue(language, out var listenerSkill) ? listenerSkill.Rank : 0");
        source.Should().NotContain("Skills[language].Rank");
        source.Should().Contain("dbListener.Skills[language] = new PlayerSkill();", "the overheard-speech XP needs an entry to go to");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "SWLOR_Haks", "sw_2da")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("SWLOR_Haks/sw_2da was not found.");
    }
}
