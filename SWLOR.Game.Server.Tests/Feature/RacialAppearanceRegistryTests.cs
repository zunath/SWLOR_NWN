using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.Species;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The species table: it lists the playable species in the order they were added and finds the same definition for each every time.
/// </summary>
[TestFixture]
public class RacialAppearanceRegistryTests
{
    [Test]
    public void The_species_are_listed_in_the_order_they_were_added()
    {
        RacialAppearanceRegistry.EnsureLoaded();

        RacialAppearanceRegistry.GetAppearanceTypes().Should().Equal(
            AppearanceType.Human, AppearanceType.Bothan, AppearanceType.Chiss, AppearanceType.Zabrak, AppearanceType.Twilek,
            AppearanceType.Mirialan, AppearanceType.Echani, AppearanceType.KelDor, AppearanceType.Cyborg, AppearanceType.Cathar,
            AppearanceType.Rodian, AppearanceType.Trandoshan, AppearanceType.Togruta, AppearanceType.Wookiee, AppearanceType.MonCalamari,
            AppearanceType.Ugnaught, AppearanceType.Droid, AppearanceType.Nautolan, AppearanceType.Ewok);
    }

    [Test]
    public void Each_species_finds_its_definition_and_the_same_one_every_time()
    {
        foreach (var species in RacialAppearanceRegistry.GetAppearanceTypes())
        {
            RacialAppearanceRegistry.TryGet(species, out var first).Should().BeTrue();
            RacialAppearanceRegistry.TryGet(species, out var second).Should().BeTrue();
            first.Should().NotBeNull().And.BeSameAs(second);
        }

        RacialAppearanceRegistry.TryGet(AppearanceType.Human, out var human);
        human.Should().BeOfType<HumanRacialAppearanceDefinition>();
        RacialAppearanceRegistry.TryGet(AppearanceType.Ewok, out var ewok);
        ewok.Should().BeOfType<EwokRacialAppearanceDefinition>();
    }

    [Test]
    public void An_appearance_that_is_not_a_playable_species_finds_nothing()
    {
        RacialAppearanceRegistry.TryGet(AppearanceType.Invalid, out var definition).Should().BeFalse();
        definition.Should().BeNull();
    }
}
