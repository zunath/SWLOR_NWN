using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The status effect keys: every key names the effect class of the same name, the key table and the three status services answer the
/// same <see cref="Type"/> object, and <see cref="StatusEffectKey.Invalid"/> names nothing.
/// </summary>
[TestFixture]
public class StatusEffectKeyTests : StatusEffectServiceTestBase
{
    private static readonly StatusEffectKeyTable Table = new();

    public static IEnumerable<StatusEffectKey> Keys() => Enum.GetValues<StatusEffectKey>().Where(key => key != StatusEffectKey.Invalid);

    [Test]
    public void TheEnumHasSeventyFourKeysNumberedFromOneInOrdinalOrder()
    {
        var keys = Keys().ToList();

        keys.Should().HaveCount(74);
        ((int)StatusEffectKey.Invalid).Should().Be(0);
        keys.Select(key => (int)key).Should().Equal(Enumerable.Range(1, 74));
        keys.Select(key => key.ToString()).Should().Equal(keys.Select(key => key.ToString()).OrderBy(name => name, StringComparer.Ordinal));
    }

    [TestCaseSource(nameof(Keys))]
    public void EveryKeyMapsToTheClassOfTheSameNameThatTheCatalogRegisters(StatusEffectKey key)
    {
        var type = Table.GetStatusEffectType(key);

        type.Should().NotBeNull();
        type!.Name.Should().Be($"{key}StatusEffect");
        type.Namespace.Should().Be(typeof(StatusEffectKeyTable).Namespace);
        typeof(IStatusEffect).IsAssignableFrom(type).Should().BeTrue();
        Catalog.DefaultDefinitionTypes().Should().Contain(type);
    }

    [Test]
    public void NoTwoKeysShareAClass()
    {
        Keys().Select(key => Table.GetStatusEffectType(key)).Distinct().Should().HaveCount(74);
    }

    [TestCaseSource(nameof(Keys))]
    public void TheCatalogTheServiceAndTheApplicationAnswerTheTableTypeObject(StatusEffectKey key)
    {
        var expected = Table.GetStatusEffectType(key);

        Catalog.GetStatusEffectType(key).Should().BeSameAs(expected);
        Service.GetStatusEffectType(key).Should().BeSameAs(expected);
        Application.GetStatusEffectType(key).Should().BeSameAs(expected);
    }

    [Test]
    public void InvalidResolvesToNullEverywhere()
    {
        Table.GetStatusEffectType(StatusEffectKey.Invalid).Should().BeNull();
        Catalog.GetStatusEffectType(StatusEffectKey.Invalid).Should().BeNull();
        Service.GetStatusEffectType(StatusEffectKey.Invalid).Should().BeNull();
        Application.GetStatusEffectType(StatusEffectKey.Invalid).Should().BeNull();
    }

    [Test]
    public void AValueOutsideTheEnumThrows()
    {
        var act = () => Table.GetStatusEffectType((StatusEffectKey)9999);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void TheCatalogAnswersAKeyBeforeItsCacheIsFilled()
    {
        Catalog.GetStatusEffectType(StatusEffectKey.Bleed).Should().Be(typeof(BleedStatusEffect));
    }

    [TestCaseSource(nameof(Keys))]
    public void CreateStatusEffectBuildsTheClassTheKeyNamesWithoutTheCatalogCache(StatusEffectKey key)
    {
        var effect = Application.CreateStatusEffect(key);

        effect.Should().BeOfType(Table.GetStatusEffectType(key));
    }

    [Test]
    public void CreateStatusEffectBuildsANewInstanceEachTime()
    {
        var first = Application.CreateStatusEffect(StatusEffectKey.Bleed);
        var second = Application.CreateStatusEffect(StatusEffectKey.Bleed);

        first.Should().NotBeSameAs(second);
    }

    [Test]
    public void CreateStatusEffectForInvalidThrows()
    {
        var act = () => Application.CreateStatusEffect(StatusEffectKey.Invalid);

        act.Should().Throw<ArgumentNullException>();
    }
}
