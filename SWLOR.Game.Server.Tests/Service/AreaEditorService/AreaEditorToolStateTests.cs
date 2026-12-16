using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorToolStateTests
{
    /// <summary>Checks a placing tool shows its own pictures, and an editing tool leaves the pictures alone.</summary>
    [Test]
    public void Tool_OnlyAPlacingToolChangesThePicturesShown()
    {
        var state = new AreaEditorToolState();
        state.PlaceTool.Should().Be(AreaEditorTool.Terrain);

        state.Tool = AreaEditorTool.Crosser;
        state.PlaceTool.Should().Be(AreaEditorTool.Crosser);

        foreach (var tool in new[]
                 {
                     AreaEditorTool.Raise, AreaEditorTool.Lower, AreaEditorTool.Rotate, AreaEditorTool.Pick,
                     AreaEditorTool.Erase, AreaEditorTool.Copy, AreaEditorTool.Paste
                 })
        {
            state.Tool = tool;
            state.Tool.Should().Be(tool);
            state.PlaceTool.Should().Be(AreaEditorTool.Crosser, $"{tool} has no pictures of its own");
        }

        state.Tool = AreaEditorTool.Tile;
        state.PlaceTool.Should().Be(AreaEditorTool.Tile);
    }

    /// <summary>Checks two Copy clicks in one area make a rectangle from the first corner to the second.</summary>
    [Test]
    public void TakeCopyCorner_SecondClickInTheSameAreaCompletesTheRectangle()
    {
        var state = new AreaEditorToolState();

        state.TakeCopyCorner("area-a", 2, 3, out _, out _).Should().BeFalse("the first click only sets a corner");
        state.TakeCopyCorner("area-a", 5, 1, out var col, out var row).Should().BeTrue();

        (col, row).Should().Be((2, 3));
        state.TakeCopyCorner("area-a", 7, 7, out _, out _).Should().BeFalse("a finished copy leaves no corner behind");
    }

    /// <summary>
    /// Checks a corner set in one area is not used for a click in another: the click starts a new
    /// rectangle there, so tiles are never copied between corners of two different areas.
    /// </summary>
    [Test]
    public void TakeCopyCorner_ClickInAnotherAreaStartsOver()
    {
        var state = new AreaEditorToolState();
        state.TakeCopyCorner("area-a", 2, 3, out _, out _);

        state.TakeCopyCorner("area-b", 6, 6, out _, out _).Should().BeFalse("the corner belongs to the other area");
        state.TakeCopyCorner("area-b", 8, 9, out var col, out var row).Should().BeTrue();

        (col, row).Should().Be((6, 6));
    }

    /// <summary>Checks choosing an entry moves the Tile tool to that entry's list, as picking a tile from the map does.</summary>
    [Test]
    public void Entry_SettingOne_MovesToItsList()
    {
        var tileset = AreaEditorTestTileset.Create();
        var state = new AreaEditorToolState();

        state.Entry = AreaEditorTestTileset.Group(tileset);

        state.TileKind.Should().Be(AreaEditorPaletteKind.Group);
        state.Entry.Should().BeSameAs(AreaEditorTestTileset.Group(tileset));
    }

    /// <summary>
    /// Checks each list keeps its own choice: a list with no choice stamps nothing, and going back
    /// to a list finds the choice made there.
    /// </summary>
    [Test]
    public void Entry_EachListKeepsItsOwnChoice()
    {
        var tileset = AreaEditorTestTileset.Create();
        var state = new AreaEditorToolState { Entry = AreaEditorTestTileset.Feature(tileset) };

        state.TileKind = AreaEditorPaletteKind.Group;
        state.Entry.Should().BeNull("no group was chosen, so the feature must not be stamped from the Groups list");

        state.TileKind = AreaEditorPaletteKind.Feature;
        state.Entry.Should().BeSameAs(AreaEditorTestTileset.Feature(tileset));
    }

    /// <summary>Checks clearing the choice clears only the list in use.</summary>
    [Test]
    public void Entry_SettingNothing_ClearsOnlyTheListInUse()
    {
        var tileset = AreaEditorTestTileset.Create();
        var state = new AreaEditorToolState { Entry = AreaEditorTestTileset.Feature(tileset) };
        state.Entry = AreaEditorTestTileset.Group(tileset);

        state.Entry = null;

        state.TileKind.Should().Be(AreaEditorPaletteKind.Group);
        state.Entry.Should().BeNull();
        state.TileKind = AreaEditorPaletteKind.Feature;
        state.Entry.Should().BeSameAs(AreaEditorTestTileset.Feature(tileset));
    }

    /// <summary>Checks choices made in another tileset are dropped from every list, not only the one in use.</summary>
    [Test]
    public void KeepOnlyEntriesOf_DropsChoicesOfAnotherTileset()
    {
        var first = AreaEditorTestTileset.Create();
        var second = AreaEditorTestTileset.Create();
        var state = new AreaEditorToolState { Entry = AreaEditorTestTileset.Feature(first) };
        state.Entry = AreaEditorTestTileset.Group(second);

        state.KeepOnlyEntriesOf(second.Entries);

        state.Entry.Should().BeSameAs(AreaEditorTestTileset.Group(second));
        state.TileKind = AreaEditorPaletteKind.Feature;
        state.Entry.Should().BeNull("that feature belongs to the other tileset");
    }
}
