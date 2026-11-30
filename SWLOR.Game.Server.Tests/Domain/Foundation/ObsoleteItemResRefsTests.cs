using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Tests.Domain.Foundation;

/// <summary>
/// The retired item blueprints are shared by the item migration and the saved-object reader, so both read one table: a
/// retired blueprint is dropped, a converted one maps to its replacement, and the lookups ignore case and blanks.
/// </summary>
[TestFixture]
public class ObsoleteItemResRefsTests
{
    [TestCase("id_adhgren3")]
    [TestCase("ID_ADHGREN3")]
    [TestCase("recipe_staffupg1")]
    [TestCase("recipe_saberupg1")]
    public void RetiredBlueprintsAreObsolete(string resref)
    {
        ObsoleteItemResRefs.IsObsoleteResRef(resref).Should().BeTrue();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("saber_upg1")]
    [TestCase("saber_upg2")]
    public void CurrentBlankAndConvertedBlueprintsAreNotObsolete(string? resref)
    {
        ObsoleteItemResRefs.IsObsoleteResRef(resref!).Should().BeFalse();
    }

    [TestCase("saber_upg1", "saber_upg2")]
    [TestCase("SABERSTAFF_UPG1", "staff_upg2")]
    public void ConvertedBlueprintsMapToTheirReplacement(string resref, string replacement)
    {
        ObsoleteItemResRefs.TryGetConversionResRef(resref, out var result).Should().BeTrue();
        result.Should().Be(replacement);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("id_adhgren3")]
    public void BlankAndUnconvertedBlueprintsHaveNoReplacement(string? resref)
    {
        ObsoleteItemResRefs.TryGetConversionResRef(resref!, out var result).Should().BeFalse();
        result.Should().BeNull();
    }
}
