using FluentAssertions;
using Nwn.Authoring.Areas.Tiles;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTileEnginePaintTests
{
    private static string Corner(AreaEditorTileset tileset, AreaEditorTile tile, TileCorner corner)
    {
        return TileAdjacency.WorldCornerTerrain(tileset.Definition.Tiles[tile.TileId], tile.Orientation, corner);
    }

    private static string Edge(AreaEditorTileset tileset, AreaEditorTile tile, TileEdge edge)
    {
        return TileAdjacency.WorldEdgeCrosser(tileset.Definition.Tiles[tile.TileId], tile.Orientation, edge);
    }

    /// <summary>Checks painting one vertex rewrites the four cells around it to tiles whose shared corner is that terrain.</summary>
    [Test]
    public void PaintTerrain_SingleVertex_ChangesTheFourSurroundingCells()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var result = AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (2, 2) }, "Water");

        result.Accepted.Should().BeTrue();
        result.Changes.Select(c => (c.Col, c.Row)).Should().BeEquivalentTo(new[] { (1, 1), (2, 1), (1, 2), (2, 2) });
        foreach (var change in result.Changes)
        {
            change.Before.Should().Be(tileset.DefaultTile.Value);
            change.After.TileId.Should().Be(AreaEditorTestTileset.WaterOneCorner);
        }

        var byCell = result.Changes.ToDictionary(c => (c.Col, c.Row), c => c.After);
        Corner(tileset, byCell[(1, 1)], TileCorner.NorthEast).Should().Be("Water");
        Corner(tileset, byCell[(2, 1)], TileCorner.NorthWest).Should().Be("Water");
        Corner(tileset, byCell[(1, 2)], TileCorner.SouthEast).Should().Be("Water");
        Corner(tileset, byCell[(2, 2)], TileCorner.SouthWest).Should().Be("Water");
        foreach (var tile in byCell.Values)
        {
            new[] { TileCorner.NorthEast, TileCorner.NorthWest, TileCorner.SouthEast, TileCorner.SouthWest }
                .Count(corner => Corner(tileset, tile, corner) == "Water").Should().Be(1);
        }
    }

    /// <summary>Checks painting never mutates the grid passed in.</summary>
    [Test]
    public void PaintTerrain_DoesNotMutateTheGrid()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var before = grid.ToArray();

        AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (2, 2) }, "Water");

        grid.ToArray().Should().Equal(before);
    }

    /// <summary>Checks painting the same vertex again is accepted and changes nothing.</summary>
    [Test]
    public void PaintTerrain_Twice_SecondPaintChangesNothing()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Apply(AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (2, 2) }, "Water").Changes);

        var again = AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (2, 2) }, "Water");

        again.Accepted.Should().BeTrue();
        again.Changes.Should().BeEmpty();
    }

    /// <summary>Checks later vertices see the cells earlier vertices changed.</summary>
    [Test]
    public void PaintTerrain_MultipleVertices_BuildsOnEarlierResults()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var result = AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (2, 2), (3, 2) }, "Water");

        result.Accepted.Should().BeTrue();
        var shared = result.Changes.Single(c => c.Col == 2 && c.Row == 1).After;
        Corner(tileset, shared, TileCorner.NorthWest).Should().Be("Water");
        Corner(tileset, shared, TileCorner.NorthEast).Should().Be("Water");
        Corner(tileset, shared, TileCorner.SouthWest).Should().Be("Grass");
        Corner(tileset, shared, TileCorner.SouthEast).Should().Be("Grass");
        shared.TileId.Should().Be(AreaEditorTestTileset.WaterTwoAdjacent);
    }

    /// <summary>Checks a vertex on the grid border only touches the cells that exist.</summary>
    [Test]
    public void PaintTerrain_CornerVertex_TouchesOneCell()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var result = AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (0, 0) }, "Water");

        result.Accepted.Should().BeTrue();
        result.Changes.Should().HaveCount(1);
        Corner(tileset, result.Changes[0].After, TileCorner.SouthWest).Should().Be("Water");
    }

    /// <summary>Checks unknown terrains, bad vertices and empty input are refused with the standard message.</summary>
    [Test]
    public void PaintTerrain_Refusals()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        const string message = "No tile in this tileset fits that terrain here.";

        var unknown = AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (2, 2) }, "Lava");
        unknown.Accepted.Should().BeFalse();
        unknown.Message.Should().Be(message);
        unknown.Changes.Should().BeEmpty();

        AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (99, 99), (-1, 0) }, "Water").Message.Should().Be(message);
        AreaEditorTileEngine.PaintTerrain(tileset, grid, new (int, int)[0], "Water").Accepted.Should().BeFalse();
        AreaEditorTileEngine.PaintTerrain(tileset, grid, null, "Water").Accepted.Should().BeFalse();
    }

    /// <summary>Checks a bad vertex is skipped while a good one still paints.</summary>
    [Test]
    public void PaintTerrain_SkipsOutOfRangeVerticesButPaintsTheRest()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var result = AreaEditorTileEngine.PaintTerrain(tileset, grid, new[] { (99, 99), (2, 2) }, "Water");

        result.Accepted.Should().BeTrue();
        result.Changes.Should().HaveCount(4);
    }

    /// <summary>Checks drawing a crosser on an edge changes both neighbouring cells and erasing restores them.</summary>
    [Test]
    public void PaintCrosser_DrawThenErase_RoundTrips()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var original = grid.ToArray();

        var draw = AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 2, true, "Road");

        draw.Accepted.Should().BeTrue();
        draw.Changes.Select(c => (c.Col, c.Row)).Should().BeEquivalentTo(new[] { (1, 2), (2, 2) });
        Edge(tileset, draw.Changes.Single(c => c.Col == 1).After, TileEdge.East).Should().Be("Road");
        Edge(tileset, draw.Changes.Single(c => c.Col == 2).After, TileEdge.West).Should().Be("Road");
        grid.ToArray().Should().Equal(original);

        grid.Apply(draw.Changes);
        var erase = AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 2, true, "");

        erase.Accepted.Should().BeTrue();
        grid.Apply(erase.Changes);
        grid.ToArray().Should().Equal(original);
    }

    /// <summary>Checks a horizontal edge and a border edge both draw.</summary>
    [Test]
    public void PaintCrosser_HorizontalAndBorderEdges()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var horizontal = AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 3, false, "Road");
        horizontal.Accepted.Should().BeTrue();
        Edge(tileset, horizontal.Changes.Single(c => c.Row == 2).After, TileEdge.North).Should().Be("Road");
        Edge(tileset, horizontal.Changes.Single(c => c.Row == 3).After, TileEdge.South).Should().Be("Road");

        var border = AreaEditorTileEngine.PaintCrosser(tileset, grid, 0, 0, true, "Road");
        border.Accepted.Should().BeTrue();
        border.Changes.Should().HaveCount(1);
    }

    /// <summary>Checks a second road edge in the same cell promotes it to a corner piece.</summary>
    [Test]
    public void PaintCrosser_SecondEdgeInACell_ConnectsTheRoad()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Apply(AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 2, true, "Road").Changes);

        var second = AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 2, false, "Road");

        second.Accepted.Should().BeTrue();
        var cell = second.Changes.Single(c => c.Col == 2 && c.Row == 2).After;
        cell.TileId.Should().Be(AreaEditorTestTileset.RoadCorner);
        Edge(tileset, cell, TileEdge.West).Should().Be("Road");
        Edge(tileset, cell, TileEdge.South).Should().Be("Road");
    }

    /// <summary>Checks unknown crossers and edges outside the grid are refused with the standard message.</summary>
    [Test]
    public void PaintCrosser_Refusals()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        const string message = "That cannot be drawn on this edge.";

        var unknown = AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 2, true, "Moat");
        unknown.Accepted.Should().BeFalse();
        unknown.Message.Should().Be(message);

        AreaEditorTileEngine.PaintCrosser(tileset, grid, 9, 9, true, "Road").Message.Should().Be(message);
        AreaEditorTileEngine.PaintCrosser(tileset, grid, 2, 5, true, "Road").Accepted.Should().BeFalse();
    }

    /// <summary>Checks raising and then lowering a vertex returns the grid to its start.</summary>
    [Test]
    public void AdjustElevation_RaiseThenLower_ReturnsToStart()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var original = grid.ToArray();

        var raise = AreaEditorTileEngine.AdjustElevation(tileset, grid, 2, 2, 1);

        raise.Accepted.Should().BeTrue();
        raise.Changes.Should().NotBeEmpty();
        grid.ToArray().Should().Equal(original);

        grid.Apply(raise.Changes);
        grid.ToArray().Should().NotEqual(original);

        var lower = AreaEditorTileEngine.AdjustElevation(tileset, grid, 2, 2, -1);
        lower.Accepted.Should().BeTrue();
        grid.Apply(lower.Changes);
        grid.ToArray().Should().Equal(original);
    }

    /// <summary>Checks raising and lowering a cell lifts its base height and returns to the start.</summary>
    [Test]
    public void AdjustCellElevation_RaiseThenLower_ReturnsToStart()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var original = grid.ToArray();

        var raise = AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 2, 1);

        raise.Accepted.Should().BeTrue();
        raise.Changes.Single(c => c.Col == 2 && c.Row == 2).After.Height.Should().Be(1);
        raise.Changes.Count.Should().BeGreaterThan(1, "the neighbours become cliff pieces");

        grid.Apply(raise.Changes);
        var lower = AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 2, -1);
        lower.Accepted.Should().BeTrue();
        grid.Apply(lower.Changes);
        grid.ToArray().Should().Equal(original);
    }

    /// <summary>
    /// Checks a whole-tile raise on the slope beside raised ground makes that tile level with it: the
    /// raised ground grows by one tile, and the tile first raised stays as it was.
    /// </summary>
    [Test]
    public void AdjustCellElevation_RaiseOnASlope_GrowsTheRaisedGround()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset, 7, 7);
        grid.Apply(AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 3, 1).Changes);
        var first = grid.Get(2, 3);
        CornerHeights(tileset, grid.Get(3, 3)).Should().Equal(new[] { 1, 0, 1, 0 }, "the tile east of raised ground slopes down from it");

        var raise = AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 3, 3, 1);

        raise.Accepted.Should().BeTrue();
        grid.Apply(raise.Changes);
        grid.Get(2, 3).Should().Be(first);
        CornerHeights(tileset, grid.Get(3, 3)).Should().Equal(1, 1, 1, 1);
        CornerHeights(tileset, grid.Get(4, 3)).Should().Equal(new[] { 1, 0, 1, 0 }, "the slope moved one tile east");
        CornerHeights(tileset, grid.Get(5, 3)).Should().Equal(0, 0, 0, 0);
    }

    /// <summary>
    /// Checks raised ground grows beside a road two tiles away. Moving all four corners of the slope tile
    /// up a level would build a second level whose slopes reach the road, which no tile allows, so the
    /// whole raise used to be refused there.
    /// </summary>
    [Test]
    public void AdjustCellElevation_RaiseOnASlopeNearARoad_LeavesTheRoadAlone()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset, 8, 8);
        grid.Apply(AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 3, 1).Changes);
        for (var edge = 1; edge <= 7; edge++)
            grid.Apply(AreaEditorTileEngine.PaintCrosser(tileset, grid, edge, 5, true, "Road").Changes);
        var road = Enumerable.Range(0, 8).Select(col => grid.Get(col, 5)).ToArray();
        road.Should().OnlyContain(tile => tile.TileId != AreaEditorTestTileset.Grass, "the road runs the width of row 5");

        var raise = AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 3, 3, 1);

        raise.Accepted.Should().BeTrue();
        grid.Apply(raise.Changes);
        CornerHeights(tileset, grid.Get(3, 3)).Should().Equal(1, 1, 1, 1);
        Enumerable.Range(0, 8).Select(col => grid.Get(col, 5)).Should().Equal(road);
    }

    /// <summary>Checks a whole-tile lower on that slope takes it down to the ground, the raised ground giving way.</summary>
    [Test]
    public void AdjustCellElevation_LowerOnASlope_LevelsItWithTheGround()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset, 7, 7);
        grid.Apply(AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 3, 1).Changes);
        grid.Apply(AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 3, 3, 1).Changes);

        var lower = AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 4, 3, -1);

        lower.Accepted.Should().BeTrue();
        grid.Apply(lower.Changes);
        CornerHeights(tileset, grid.Get(4, 3)).Should().Equal(0, 0, 0, 0);
        CornerHeights(tileset, grid.Get(3, 3)).Should().Equal(new[] { 1, 0, 1, 0 }, "the slope moved back one tile");
        CornerHeights(tileset, grid.Get(2, 3)).Should().Equal(1, 1, 1, 1);
    }

    /// <summary>Checks growing raised ground a tile at a time and taking it back the same way returns to the start.</summary>
    [Test]
    public void AdjustCellElevation_GrowThenShrink_ReturnsToStart()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset, 7, 7);
        var original = grid.ToArray();

        foreach (var (col, delta) in new[] { (2, 1), (3, 1), (4, 1), (4, -1), (3, -1), (2, -1) })
        {
            var result = AreaEditorTileEngine.AdjustCellElevation(tileset, grid, col, 3, delta);
            result.Accepted.Should().BeTrue($"column {col} by {delta}");
            grid.Apply(result.Changes);
        }

        grid.ToArray().Should().Equal(original);
    }

    // The height of each corner of a placed tile: north-west, north-east, south-west, south-east.
    private static int[] CornerHeights(AreaEditorTileset tileset, AreaEditorTile tile)
    {
        var definition = tileset.Definition.Tiles[tile.TileId];
        return new[] { TileCorner.NorthWest, TileCorner.NorthEast, TileCorner.SouthWest, TileCorner.SouthEast }
            .Select(corner => tile.Height + TileAdjacency.WorldCornerHeight(definition, tile.Orientation, corner))
            .ToArray();
    }

    /// <summary>Checks a tileset with no height changes refuses elevation with its own message.</summary>
    [Test]
    public void AdjustElevation_WithoutHeightTiles_IsRefused()
    {
        var tileset = AreaEditorTestTileset.Create(withCliffs: false);
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        AreaEditorTileEngine.AdjustElevation(tileset, grid, 2, 2, 1).Message.Should().Be("This tileset has no height changes.");
        AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 2, 1).Message.Should().Be("This tileset has no height changes.");
    }

    /// <summary>Checks elevation the painter refuses reports the standard message.</summary>
    [Test]
    public void AdjustElevation_PainterRefusal_IsRefused()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        const string message = "The ground cannot be raised or lowered here.";

        AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 9, 9, 1).Message.Should().Be(message);
        AreaEditorTileEngine.AdjustElevation(tileset, grid, 99, 99, 1).Message.Should().Be(message);
        AreaEditorTileEngine.AdjustCellElevation(tileset, grid, 2, 2, 0).Message.Should().Be(message);
    }
}
