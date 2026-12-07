using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Tests.Service;

public class ToggleDeactivationNoticeTests
{
    [Test]
    public void ManualAuraDeactivation_KeepsItsExistingText()
    {
        ToggleDeactivationNotice.BuildAuraMessage("Coordinated Focus I")
            .Should().Be("Aura 'Coordinated Focus I' deactivated.");
    }

    [Test]
    public void ReplacedAura_NamesTheAuraThatEndedAndItsReplacement()
    {
        ToggleDeactivationNotice.BuildAuraMessage("Coordinated Focus I", "Field Recovery I")
            .Should().Be("Aura 'Coordinated Focus I' deactivated (replaced by 'Field Recovery I').");
    }

    [Test]
    public void ManualStanceDeactivation_KeepsItsExistingText()
    {
        ToggleDeactivationNotice.BuildStanceMessage("Berserker Stance")
            .Should().Be("Berserker Stance deactivated.");
    }

    [Test]
    public void ReplacedStance_NamesTheStanceThatEndedAndItsReplacement()
    {
        ToggleDeactivationNotice.BuildStanceMessage("Berserker Stance", "Defensive Stance")
            .Should().Be("Berserker Stance deactivated (replaced by Defensive Stance).");
    }

    [Test]
    public void AuraLimit_NamesEachAuraItPushesOut()
    {
        var method = ExtractMethod(ReadSource("Domain", "Abilities", "AbilityAuraService.cs"), "public void ApplyAura(");
        var eviction = method[method.IndexOf("while (aura.Auras.Count >= maxAuras)", StringComparison.Ordinal)..];
        eviction = eviction[..eviction.IndexOf("aura.Auras.Add(", StringComparison.Ordinal)];

        eviction.Should().Contain("_statusEffectApplication.SendAuraDeactivationNotice(activator, removeType, type);");
    }

    [Test]
    public void LeadershipRankSwap_NamesTheRankThatEnded()
    {
        ReadSource("Feature", "AbilityDefinition", "LeadershipAbilityEffects.cs")
            .Should().Contain("StatusEffectApplication.SendAuraDeactivationNotice(activator, auraType, statusEffectType);");
    }

    [Test]
    public void StanceAbilities_ReplaceOtherStancesThroughTheNotice()
    {
        var featureSources = Directory.GetFiles(
                Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server", "Feature"), "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path: path, Text: File.ReadAllText(path)));

        featureSources
            .Where(source => Regex.IsMatch(source.Text, @"StatusEffect\.RemoveOtherStanceStatuses\("))
            .Select(source => Path.GetFileName(source.Path))
            .Should().BeEmpty("a stance a player activates must name the stance it replaced");
    }

    private static string ReadSource(params string[] relativePath)
    {
        return File.ReadAllText(Path.Combine(new[] { FindRepositoryRoot(), "SWLOR.Game.Server" }.Concat(relativePath).ToArray()));
    }

    private static string ExtractMethod(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"{signature} should exist");
        var next = source.IndexOf("\n        public static ", start + signature.Length, StringComparison.Ordinal);
        return next < 0 ? source[start..] : source[start..next];
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        directory.Should().NotBeNull();
        return directory!.FullName;
    }
}
