using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// Unit tests of how a typed name is cleaned: colors and control characters stripped, the ends trimmed and repeated spaces
/// collapsed, with the util plugin's color strip answered by a fake.
/// </summary>
[TestFixture]
public class PlayerNameRulesTests
{
    private IDisposable _scope = null!;

    [SetUp]
    public void SetUp()
    {
        var util = new FakeUtilPlugin();
        util.SetReturnHandler("StripColors", arguments => Regex.Replace((string)arguments[0]!, "<c[^>]*>|</c>", string.Empty));
        _scope = UtilPluginRuntime.Override(util);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [TestCase(null, "")]
    [TestCase("", "")]
    [TestCase("   ", "")]
    [TestCase("Kira", "Kira")]
    [TestCase("  Kira   Vos  ", "Kira Vos")]
    [TestCase("<c\u007f\u007f\u007f>Kira</c>", "Kira")]
    [TestCase("<cAAA>Kira</c>   <cBBB>Vos</c>", "Kira Vos")]
    [TestCase("Ki\u0001ra", "Kira")]
    [TestCase("Kira\t\tVos", "KiraVos")]
    [TestCase("Kira     Vos", "Kira Vos")]
    [TestCase("\u0002 Kira \u0003", "Kira")]
    public void Names_are_stripped_of_colors_control_characters_and_repeated_spaces(string? raw, string expected)
    {
        PlayerNameRules.SanitizeKnownName(raw!).Should().Be(expected);
    }

    [Test]
    public void A_blank_name_never_reaches_the_util_plugin()
    {
        var util = new FakeUtilPlugin();
        using var scope = UtilPluginRuntime.Override(util);

        PlayerNameRules.SanitizeKnownName("  ").Should().BeEmpty();

        util.CallsTo("StripColors").Should().BeEmpty();
    }
}
