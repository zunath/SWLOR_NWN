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
    public void Items_PlacingLinesComeFirst()
    {
        for (var index = 0; index < AreaEditorToolMenu.Items.Count; index++)
        {
            AreaEditorToolMenu.Places(AreaEditorToolMenu.Items[index].Tool).Should().Be(
                index < AreaEditorToolMenu.PlaceCount, $"line {index} is {AreaEditorToolMenu.Items[index].Label}");
        }
    }

    /// <summary>Checks a placing line alone is pressed while its pictures are what a click places.</summary>
    [Test]
    public void IsPressed_WhilePlacing_OnlyTheLineShown()
    {
        var state = new AreaEditorToolState();
        AreaEditorToolMenu.Click(state, Line("Features"));

        Pressed(state).Should().Equal("Features");
    }

    /// <summary>
    /// Checks an editing tool leaves the pictures up: its line is pressed beside the placing line, and the
    /// window still shows that line's pictures.
    /// </summary>
    [Test]
    public void Click_EditingTool_KeepsThePicturesShown()
    {
        var state = new AreaEditorToolState();
        AreaEditorToolMenu.Click(state, Line("Features"));

        AreaEditorToolMenu.Click(state, Line("Raise"));

        state.Tool.Should().Be(AreaEditorTool.Raise);
        state.PlaceTool.Should().Be(AreaEditorTool.Tile);
        AreaEditorToolMenu.Items[AreaEditorToolMenu.ShownIndex(state)].Label.Should().Be("Features");
        Pressed(state).Should().Equal("Features", "Raise");
    }

    /// <summary>Checks a second click on the editing tool in use puts it away, back to placing.</summary>
    [Test]
    public void Click_EditingToolAgain_GoesBackToPlacing()
    {
        var state = new AreaEditorToolState();
        AreaEditorToolMenu.Click(state, Line("Roads and Walls"));
        AreaEditorToolMenu.Click(state, Line("Erase"));

        AreaEditorToolMenu.Click(state, Line("Erase"));

        state.Tool.Should().Be(AreaEditorTool.Crosser);
        Pressed(state).Should().Equal("Roads and Walls");
    }

    /// <summary>Checks one editing tool replaces another, and a placing line replaces both.</summary>
    [Test]
    public void Click_AnotherLine_ReplacesTheToolInUse()
    {
        var state = new AreaEditorToolState();
        AreaEditorToolMenu.Click(state, Line("Raise"));

        AreaEditorToolMenu.Click(state, Line("Lower"));
        Pressed(state).Should().Equal("Terrain", "Lower");

        AreaEditorToolMenu.Click(state, Line("Groups"));
        state.Tool.Should().Be(AreaEditorTool.Tile);
        state.TileKind.Should().Be(AreaEditorPaletteKind.Group);
        Pressed(state).Should().Equal("Groups");
    }

    /// <summary>Checks a click on the placing line already shown stays on it, where a tool would be put away.</summary>
    [Test]
    public void Click_PlacingLineAgain_StaysOnIt()
    {
        var state = new AreaEditorToolState();

        AreaEditorToolMenu.Click(state, Line("Terrain"));

        state.Tool.Should().Be(AreaEditorTool.Terrain);
        Pressed(state).Should().Equal("Terrain");
    }

    /// <summary>Checks a search looks in every placing line once, and lists the long list of single tiles last.</summary>
    [Test]
    public void SearchOrder_HoldsEveryPlacingLineWithTilesLast()
    {
        AreaEditorToolMenu.SearchOrder.Should().BeEquivalentTo(AreaEditorToolMenu.Items.Take(AreaEditorToolMenu.PlaceCount));
        AreaEditorToolMenu.SearchOrder.Select(item => item.Label)
            .Should().Equal("Terrain", "Roads and Walls", "Features", "Groups", "Tiles");
    }

    private static AreaEditorToolMenuItem Line(string label)
    {
        return AreaEditorToolMenu.Items.Single(item => item.Label == label);
    }

    private static string[] Pressed(AreaEditorToolState state)
    {
        return Enumerable.Range(0, AreaEditorToolMenu.Items.Count)
            .Where(index => AreaEditorToolMenu.IsPressed(index, state))
            .Select(index => AreaEditorToolMenu.Items[index].Label)
            .ToArray();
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
