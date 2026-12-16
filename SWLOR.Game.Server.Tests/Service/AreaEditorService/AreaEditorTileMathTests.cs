using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTileMathTests
{
    private const int Width = 5;
    private const int Height = 4;

    /// <summary>Checks cells are 10 units square starting at the origin.</summary>
    [Test]
    public void CellAt_MapsWorldPositionToCell()
    {
        AreaEditorTileMath.CellAt(0f, 0f, Width, Height).Should().Be((0, 0));
        AreaEditorTileMath.CellAt(9.99f, 9.99f, Width, Height).Should().Be((0, 0));
        AreaEditorTileMath.CellAt(10f, 0f, Width, Height).Should().Be((1, 0));
        AreaEditorTileMath.CellAt(25f, 35f, Width, Height).Should().Be((2, 3));
    }

    /// <summary>Checks points outside the grid clamp to the nearest cell.</summary>
    [Test]
    public void CellAt_ClampsIntoTheGrid()
    {
        AreaEditorTileMath.CellAt(-5f, -50f, Width, Height).Should().Be((0, 0));
        AreaEditorTileMath.CellAt(1000f, 1000f, Width, Height).Should().Be((4, 3));
        AreaEditorTileMath.CellAt(50f, 40f, Width, Height).Should().Be((4, 3));
    }

    /// <summary>Checks vertices round to the nearest grid corner.</summary>
    [Test]
    public void NearestVertex_RoundsAndClamps()
    {
        AreaEditorTileMath.NearestVertex(14f, 26f, Width, Height).Should().Be((1, 3));
        AreaEditorTileMath.NearestVertex(16f, 24f, Width, Height).Should().Be((2, 2));
        AreaEditorTileMath.NearestVertex(0f, 0f, Width, Height).Should().Be((0, 0));
        AreaEditorTileMath.NearestVertex(50f, 40f, Width, Height).Should().Be((5, 4));
        AreaEditorTileMath.NearestVertex(-3f, 500f, Width, Height).Should().Be((0, 4));
        AreaEditorTileMath.NearestVertex(1000f, -10f, Width, Height).Should().Be((5, 0));
    }

    /// <summary>Checks the edge nearest a point inside a cell, including a tie at the centre.</summary>
    [Test]
    public void NearestEdge_PicksTheClosestSideOfTheCell()
    {
        // Cell (2,1) spans x 20..30, y 10..20.
        AreaEditorTileMath.NearestEdge(21f, 15f, Width, Height).Should().Be((2, 1, true));
        AreaEditorTileMath.NearestEdge(29f, 15f, Width, Height).Should().Be((3, 1, true));
        AreaEditorTileMath.NearestEdge(25f, 11f, Width, Height).Should().Be((2, 1, false));
        AreaEditorTileMath.NearestEdge(25f, 19f, Width, Height).Should().Be((2, 2, false));
        AreaEditorTileMath.NearestEdge(25f, 15f, Width, Height).Should().Be((2, 1, true));
    }

    /// <summary>Checks edges at and beyond the grid border are still valid edges.</summary>
    [Test]
    public void NearestEdge_StaysWithinValidEdgeRanges()
    {
        AreaEditorTileMath.NearestEdge(0.5f, 5f, Width, Height).Should().Be((0, 0, true));
        AreaEditorTileMath.NearestEdge(1000f, 5f, Width, Height).Should().Be((5, 0, true));
        AreaEditorTileMath.NearestEdge(25f, 1000f, Width, Height).Should().Be((2, 4, false));
        AreaEditorTileMath.NearestEdge(25f, -1000f, Width, Height).Should().Be((2, 0, false));

        foreach (var x in new[] { -20f, 0f, 3f, 25f, 49f, 50f, 90f })
        foreach (var y in new[] { -20f, 0f, 3f, 25f, 39f, 40f, 90f })
        {
            var (edgeColumn, edgeRow, vertical) = AreaEditorTileMath.NearestEdge(x, y, Width, Height);
            if (vertical)
            {
                edgeColumn.Should().BeInRange(0, Width);
                edgeRow.Should().BeInRange(0, Height - 1);
            }
            else
            {
                edgeColumn.Should().BeInRange(0, Width - 1);
                edgeRow.Should().BeInRange(0, Height);
            }
        }
    }

    /// <summary>Checks a cell's four corner vertices.</summary>
    [Test]
    public void CellCornerVertices_ReturnsTheFourCorners()
    {
        AreaEditorTileMath.CellCornerVertices(2, 3).Should().BeEquivalentTo(new[] { (2, 3), (3, 3), (2, 4), (3, 4) });
    }
}
