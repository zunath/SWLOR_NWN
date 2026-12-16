using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// An astromech has no Armor, Staff or Rifle rank: SkillBodyFrames turns those reads into Chassis and Armaments.
/// These tests fail on a new rank read that skips it, so the next astromech miss breaks the build.
/// </summary>
public class SkillBodyFrameRankReadTests
{
    private const string Body = @"SkillType\.(Armor|Staff|Rifle)\b";

    // A rank read of Armor, Staff or Rifle named in the code: a player's skill table, or a rank helper.
    private static readonly Regex DirectRead = new(
        @"\.Skills\s*\[\s*" + Body +
        @"|\.Skills\.(TryGetValue|ContainsKey|GetValueOrDefault)\(\s*" + Body +
        @"|SkillRank\([^;]*" + Body,
        RegexOptions.Compiled);

    // A player's rank read in a file that works out a weapon skill, which is Staff or Rifle for an astromech tool.
    private static readonly Regex PlayerRankRead = new(@"dbPlayer\??\.Skills(\s*\[|\.TryGetValue\()", RegexOptions.Compiled);

    // Reads whose skill already went through SkillBodyFrames on an earlier line.
    private static readonly string[] AllowedWeaponFileReads =
    {
        // defenseSkill is SkillBodyFrames.GetDefenseSkill on the line above.
        "Service/CombatPoint.cs: if (!Space.IsPlayerInSpaceMode(player)) validSkills.Add(defenseSkill, dbPlayer.Skills[defenseSkill]);"
    };

    [Test]
    public void NoCodeReadsAnArmorStaffOrRifleRankDirectly()
    {
        var hits = SourceLines()
            .Where(line => !line.File.EndsWith("Service/SkillService/SkillBodyFrames.cs"))
            .Where(line => DirectRead.IsMatch(line.Text))
            .Select(line => $"{line.File}:{line.Number}: {line.Text.Trim()}")
            .ToList();

        hits.Should().BeEmpty(
            "an astromech trains Chassis and Armaments in place of Armor, Staff and Rifle; read the rank through " +
            "SkillBodyFrames.GetTrainedSkill, GetFrameEquivalent or GetDefenseSkill");
    }

    [Test]
    public void EveryPlayerRankReadBesideAWeaponSkillGoesThroughSkillBodyFrames()
    {
        var weaponFiles = SourceLines()
            .Where(line => line.Text.Contains("GetWeaponSkill("))
            .Select(line => line.File)
            .ToHashSet();

        var hits = SourceLines()
            .Where(line => weaponFiles.Contains(line.File))
            .Where(line => PlayerRankRead.IsMatch(line.Text) && !line.Text.Contains("SkillBodyFrames."))
            .Select(line => $"{line.File}: {line.Text.Trim()}")
            .Where(hit => !AllowedWeaponFileReads.Contains(hit))
            .ToList();

        hits.Should().BeEmpty(
            "Skill.GetWeaponSkill returns Staff or Rifle for an astromech tool, whose rank is Armaments; " +
            "read it through SkillBodyFrames.GetTrainedSkill");
    }

    private static IEnumerable<(string File, int Number, string Text)> SourceLines()
    {
        var server = Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server");
        foreach (var path in Directory.EnumerateFiles(server, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(server, path).Replace('\\', '/');
            if (relative.StartsWith("obj/") || relative.StartsWith("bin/"))
                continue;

            var lines = File.ReadAllLines(path);
            for (var index = 0; index < lines.Length; index++)
            {
                if (lines[index].TrimStart().StartsWith("//"))
                    continue;

                yield return (relative, index + 1, lines[index]);
            }
        }
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);

        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
