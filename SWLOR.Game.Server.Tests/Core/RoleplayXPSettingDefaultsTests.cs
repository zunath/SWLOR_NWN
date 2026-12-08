using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// The roleplay XP setting fallbacks live in Core so the settings read no Character constant: the settings parse to them
/// when swlor.env leaves a value blank or unreadable, and the Character constants master's code reads alias them.
/// </summary>
[TestFixture]
[NonParallelizable]
public class RoleplayXPSettingDefaultsTests
{
    private static readonly string[] Names =
    {
        "SWLOR_RPXP_OOC_DAILY_ALLOWANCE", "SWLOR_RPXP_OOC_DM_ALLOWANCE", "SWLOR_RPXP_OOC_EVENT_ALLOWANCE",
        "SWLOR_RPXP_OOC_PENALTY_PERCENT", "SWLOR_RPXP_OOC_DETECTION_FILE",
    };

    private string?[] _previous = null!;

    [SetUp]
    public void SetUp()
    {
        _previous = Names.Select(Environment.GetEnvironmentVariable).ToArray();
        foreach (var name in Names)
            Environment.SetEnvironmentVariable(name, null);
    }

    [TearDown]
    public void TearDown()
    {
        for (var index = 0; index < Names.Length; index++)
            Environment.SetEnvironmentVariable(Names[index], _previous[index]);
    }

    private static ApplicationSettings Read(string? value = null)
    {
        foreach (var name in Names)
            Environment.SetEnvironmentVariable(name, value);
        return (ApplicationSettings)Activator.CreateInstance(typeof(ApplicationSettings), nonPublic: true)!;
    }

    [Test]
    public void WithNothingSet_EachSettingParsesToItsCoreDefault()
    {
        var settings = Read();

        settings.RoleplayXPDailyOOCAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultDailyAllowance);
        settings.RoleplayXPDMPresentOOCAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultDMPresentAllowance);
        settings.RoleplayXPEventAreaOOCAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultEventAreaAllowance);
        settings.RoleplayXPOOCPenaltyPercent.Should().Be(RoleplayXPSettingDefaults.DefaultPenaltyPercentPerMessage);
        settings.RoleplayXPOOCDetectionFile.Should().Be(RoleplayXPSettingDefaults.DefaultFilePath);
    }

    [Test]
    public void WithNothingSet_EachSettingParsesToTheCharacterConstantItReadBefore()
    {
        var settings = Read();

        settings.RoleplayXPDailyOOCAllowance.Should().Be(OOCAllowance.DefaultDailyAllowance);
        settings.RoleplayXPDMPresentOOCAllowance.Should().Be(OOCAllowance.DefaultDMPresentAllowance);
        settings.RoleplayXPEventAreaOOCAllowance.Should().Be(OOCAllowance.DefaultEventAreaAllowance);
        settings.RoleplayXPOOCPenaltyPercent.Should().Be(OOCAllowance.DefaultPenaltyPercentPerMessage);
        settings.RoleplayXPOOCDetectionFile.Should().Be(OOCDetectionLoader.DefaultFilePath);
    }

    [TestCase("")]
    [TestCase("  ")]
    [TestCase("not a number")]
    public void ABlankOrUnreadableValue_ParsesToTheCoreDefault(string value)
    {
        var settings = Read(value);

        settings.RoleplayXPDailyOOCAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultDailyAllowance);
        settings.RoleplayXPDMPresentOOCAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultDMPresentAllowance);
        settings.RoleplayXPEventAreaOOCAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultEventAreaAllowance);
        settings.RoleplayXPOOCPenaltyPercent.Should().Be(RoleplayXPSettingDefaults.DefaultPenaltyPercentPerMessage);
    }

    [Test]
    public void TheCharacterConstantsAliasTheCoreDefaults()
    {
        OOCAllowance.DefaultDailyAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultDailyAllowance);
        OOCAllowance.DefaultDMPresentAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultDMPresentAllowance);
        OOCAllowance.DefaultEventAreaAllowance.Should().Be(RoleplayXPSettingDefaults.DefaultEventAreaAllowance);
        OOCAllowance.DefaultPenaltyPercentPerMessage.Should().Be(RoleplayXPSettingDefaults.DefaultPenaltyPercentPerMessage);
        OOCDetectionLoader.DefaultFilePath.Should().Be(RoleplayXPSettingDefaults.DefaultFilePath);
    }

    [Test]
    public void EachDefaultIsAValueTheSettingsKeepAsGiven()
    {
        // The settings clamp nothing they fall back to: a default the parser would reject or trim would change on the way in.
        RoleplayXPSettingDefaults.DefaultDailyAllowance.Should().BeGreaterThanOrEqualTo(0);
        RoleplayXPSettingDefaults.DefaultDMPresentAllowance.Should().BeGreaterThanOrEqualTo(0);
        (RoleplayXPSettingDefaults.DefaultEventAreaAllowance ?? 0).Should().BeGreaterThanOrEqualTo(0);
        RoleplayXPSettingDefaults.DefaultPenaltyPercentPerMessage.Should().BeInRange(0, 100);
        RoleplayXPSettingDefaults.DefaultFilePath.Should().NotBeNullOrWhiteSpace();
        RoleplayXPSettingDefaults.DefaultFilePath.Should().Be(RoleplayXPSettingDefaults.DefaultFilePath.Trim());
    }
}
