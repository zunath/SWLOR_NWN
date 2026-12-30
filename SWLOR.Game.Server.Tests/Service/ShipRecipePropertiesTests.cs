using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.ShipComponentDefinition;
using SWLOR.Game.Server.Feature.ShipModuleDefinition;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The Recipes window's [PROPERTIES] rows for space revamp ship items, whose effects are not item properties: a ship
/// component (Life Support System included) says it has no effects of its own, and a ship module shows its examine text.
/// </summary>
public class ShipRecipePropertiesTests
{
    private static readonly ShipComponentTraitType[] NoTraits = [];

    private static IEnumerable<string> ComponentResrefs() =>
        RevampComponentCatalog.Recipes.Select(x => x.Resref)
            .Concat(RevampComponentCatalog.CapitalPartRecipes.Select(x => x.Resref))
            .Distinct();

    [TestCaseSource(nameof(ComponentResrefs))]
    public void EveryComponentRecipe_ShowsTheComponentLine(string resref)
    {
        var lines = ShipRecipeProperties.Lines(resref, null, NoTraits);

        lines.Should().NotBeEmpty();
        string.Join(" ", lines).Should().Be(ShipRecipeProperties.ComponentText);
    }

    [Test]
    public void LifeSupportSystem_ShowsTheComponentLineOnEveryTierAndVariant()
    {
        var lifeSupport = RevampComponentCatalog.Recipes.Where(x => x.Family == ShipComponentFamily.LifeSupportSystem).ToList();

        lifeSupport.Should().HaveCount(15);
        foreach (var recipe in lifeSupport)
        {
            string.Join(" ", ShipRecipeProperties.Lines(recipe.Resref, null, NoTraits))
                .Should().Be(ShipRecipeProperties.ComponentText, recipe.Name);
        }
    }

    [Test]
    public void EveryModuleStep_ShowsItsDescription()
    {
        foreach (var step in RevampModuleCatalog.Steps)
        {
            var lines = ShipRecipeProperties.Lines(step.Tag, step.Description, NoTraits);

            lines.Should().NotBeEmpty(step.Name);
            string.Join(" ", lines).Should().Be(step.Description, step.Name);
        }
    }

    [Test]
    public void LaserCannonMkI_ShowsItsDamage()
    {
        var step = RevampModuleCatalog.Steps.Single(x => x.Tag == "sm_laser_00");

        string.Join(" ", ShipRecipeProperties.Lines(step.Tag, step.Description, NoTraits))
            .Should().Be("Fires 5 thermal DMG at your target every 3 seconds while on.");
    }

    [Test]
    public void ModuleTraits_FollowTheDescriptionAsTheExamineTextShowsThem()
    {
        var traits = new[] { ShipComponentTraitType.Redundant };
        var lines = ShipRecipeProperties.Lines("sm_laser_00", "Fires 5 thermal DMG at your target every 3 seconds while on.", traits);

        string.Join(" ", lines).Should().EndWith(ShipTraitRules.DescribeLines(traits).Single());
    }

    [TestCase("sm_laser_00", null)]
    [TestCase("ref_tilarium", null)]
    [TestCase("herb_v", "")]
    [TestCase(null, null)]
    public void AnythingElse_AddsNoRows(string resref, string description)
    {
        ShipRecipeProperties.Lines(resref, description, NoTraits).Should().BeEmpty();
    }

    [Test]
    public void EveryRow_FitsTheDetailColumn()
    {
        var texts = RevampModuleCatalog.Steps.Select(x => x.Description).Append(ShipRecipeProperties.ComponentText);

        foreach (var text in texts)
        {
            foreach (var line in ShipRecipeProperties.Wrap(text))
            {
                ExamineItemText.Wrap(line, ShipRecipeProperties.LineWidth)
                    .Select(run => run.Y).Distinct().Should().HaveCount(1, line);
            }
        }
    }
}
