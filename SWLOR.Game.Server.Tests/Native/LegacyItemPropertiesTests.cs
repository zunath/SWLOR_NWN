using System.IO;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Tests.Native;

/// <summary>
/// The damage bonus formula that moved from <c>SaberRecalibration</c> into <see cref="LegacyItemProperties"/>, the class whose
/// item load hook reads it.
/// </summary>
[TestFixture]
public class LegacyItemPropertiesTests
{
    [TestCase(0, 5, 5)]
    [TestCase(1, 4, 3)]
    [TestCase(2, 6, 7)]
    [TestCase(3, 8, 14)]
    [TestCase(0, 0, 0)]
    [TestCase(-1, 4, 0)]
    [TestCase(1, -2, 0)]
    [TestCase(int.MaxValue, int.MaxValue, int.MaxValue)]
    public void CalculateLegacyDamageBonus_UsesTheNativeFlatValueOrMeanRoll(int dice, int die, int expected)
    {
        LegacyItemProperties.CalculateLegacyDamageBonus(dice, die).Should().Be(expected);
    }

    [TestCase(0, 5)]
    [TestCase(1, 4)]
    [TestCase(2, 6)]
    [TestCase(-1, 4)]
    public void The_saber_recalibration_answers_with_the_same_value(int dice, int die)
    {
        SaberRecalibration.CalculateLegacyDamageBonus(dice, die)
            .Should().Be(LegacyItemProperties.CalculateLegacyDamageBonus(dice, die));
    }

    [Test]
    public void The_native_class_no_longer_names_the_migration_content()
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server", "Native", "LegacyItemProperties.cs"));

        source.Should().NotContain("SaberRecalibration").And.NotContain("Feature.MigrationDefinition");
        source.Should().Contain("Math.Min(100, CalculateLegacyDamageBonus(dice, die))");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
