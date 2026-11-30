using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;

namespace SWLOR.Game.Server.Tests.Domain.UI;

/// <summary>
/// The payloads and refresh events that only the logic of one domain sends live in that domain, so the logic opens its
/// windows without naming a content type; the view models that read them stay content.
/// </summary>
[TestFixture]
public class GuiPayloadHomesTests
{
    [TestCase(typeof(RecipesPayload), "SWLOR.Game.Server.Domain.Crafting")]
    [TestCase(typeof(ResearchPayload), "SWLOR.Game.Server.Domain.Crafting")]
    [TestCase(typeof(ProspectingPayload), "SWLOR.Game.Server.Domain.Crafting")]
    [TestCase(typeof(SearchPayload), "SWLOR.Game.Server.Domain.Crafting")]
    [TestCase(typeof(LinePayload), "SWLOR.Game.Server.Domain.World")]
    public void A_payload_lives_in_the_domain_that_opens_its_window(System.Type payload, string expectedNamespace)
    {
        payload.Namespace.Should().Be(expectedNamespace);
        payload.Should().BeDerivedFrom<GuiPayloadBase>();
    }

    [TestCase(typeof(HostedEventsChangedRefreshEvent))]
    [TestCase(typeof(PlayerListRefreshEvent))]
    public void A_refresh_event_lives_in_Social(System.Type refreshEvent)
    {
        refreshEvent.Namespace.Should().Be("SWLOR.Game.Server.Domain.Social");
        refreshEvent.Should().Implement<IGuiRefreshEvent>();
    }

    [Test]
    public void The_payloads_keep_their_constructors_and_members()
    {
        var recipes = new RecipesPayload(RecipesUIMode.Crafting, SkillType.Smithery);

        recipes.Mode.Should().Be(RecipesUIMode.Crafting);
        recipes.Skill.Should().Be(SkillType.Smithery);
        new PlayerListRefreshEvent(null).Subjects.Should().BeNull();
    }

    [Test]
    public void The_payloads_hold_what_they_are_built_with()
    {
        var research = new ResearchPayload("property-1", 1234u, RecipeType.Invalid);
        research.PropertyId.Should().Be("property-1");
        research.BlueprintItem.Should().Be(1234u);
        research.SelectedRecipe.Should().Be(RecipeType.Invalid);

        new ProspectingPayload(null).Session.Should().BeNull();
        new SearchPayload(null).Session.Should().BeNull();
        new LinePayload(null).Fight.Should().BeNull();
    }
}
