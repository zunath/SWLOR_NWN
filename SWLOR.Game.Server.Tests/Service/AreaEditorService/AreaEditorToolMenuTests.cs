using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorToolMenuTests
{
    /// <summary>Checks every tool can be reached from the menu, so none is lost by having no button.</summary>
    [Test]
    public void Items_CoverEveryTool()
    {
        AreaEditorToolMenu.Items.Select(item => item.Tool).Distinct()
            .Should().BeEquivalentTo(Enum.GetValues<AreaEditorTool>());
    }

    /// <summary>Checks tiles, features and groups each have a line of their own under the Tile tool.</summary>
    [Test]
    public void Items_GiveEachKindOfTileItsOwnLine()
    {
        AreaEditorToolMenu.Items.Where(item => item.Tool == AreaEditorTool.Tile).Select(item => item.Kind)
            .Should().BeEquivalentTo(Enum.GetValues<AreaEditorPaletteKind>());
    }

    /// <summary>Checks the lines that place something come first and are the ones with pictures to choose.</summary>
    [Test]
    public void Items_PlacingLinesComeFirstAndOfferChoices()
    {
        for (var index = 0; index < AreaEditorToolMenu.Items.Count; index++)
        {
            AreaEditorToolMenu.Items[index].HasChoices.Should().Be(
                index < AreaEditorToolMenu.PlaceCount, $"line {index} is {AreaEditorToolMenu.Items[index].Label}");
        }
    }

    /// <summary>Checks each line is found again from its tool and kind, so the menu shows the tool in use.</summary>
    [Test]
    public void IndexOf_FindsEveryLine()
    {
        for (var index = 0; index < AreaEditorToolMenu.Items.Count; index++)
        {
            var item = AreaEditorToolMenu.Items[index];
            AreaEditorToolMenu.IndexOf(item.Tool, item.Kind).Should().Be(index);
        }
    }

    /// <summary>Checks a tool other than Tile is found whatever kind the Tile tool was last left on.</summary>
    [Test]
    public void IndexOf_IgnoresTheKindForOtherTools()
    {
        var erase = AreaEditorToolMenu.Items.Single(item => item.Tool == AreaEditorTool.Erase);

        AreaEditorToolMenu.Items[AreaEditorToolMenu.IndexOf(AreaEditorTool.Erase, AreaEditorPaletteKind.Group)]
            .Should().BeSameAs(erase);
    }

    /// <summary>Checks no line can be used outside a custom area, and the reason says so.</summary>
    [Test]
    public void WhyUnavailable_WithoutATileset_NamesTheMissingArea()
    {
        foreach (var item in AreaEditorToolMenu.Items)
            AreaEditorToolMenu.WhyUnavailable(item, null).Should().Be(AreaEditorToolMenu.NoAreaReason);

        AreaEditorToolMenu.FirstAvailable(null).Should().BeNull();
    }

    /// <summary>Checks a tileset with terrains, roads, features, groups and raised ground offers every line.</summary>
    [Test]
    public void IsAvailable_FullTileset_OffersEveryLine()
    {
        var tileset = AreaEditorTestTileset.Create();

        foreach (var item in AreaEditorToolMenu.Items)
            AreaEditorToolMenu.IsAvailable(item, tileset).Should().BeTrue(item.Label);

        AreaEditorToolMenu.FirstAvailable(tileset).Tool.Should().Be(AreaEditorTool.Terrain);
    }

    /// <summary>Checks Raise and Lower are the lines a tileset without raised ground does not offer.</summary>
    [Test]
    public void IsAvailable_TilesetWithoutRaisedGround_LeavesOutRaiseAndLower()
    {
        var tileset = AreaEditorTestTileset.Create(withCliffs: false);

        var missing = AreaEditorToolMenu.Items.Where(item => !AreaEditorToolMenu.IsAvailable(item, tileset));

        missing.Select(item => item.Tool).Should().BeEquivalentTo(new[] { AreaEditorTool.Raise, AreaEditorTool.Lower });
        missing.Select(item => AreaEditorToolMenu.WhyUnavailable(item, tileset)).Distinct()
            .Should().Equal("This tileset has no ground height to change.");
    }
}
