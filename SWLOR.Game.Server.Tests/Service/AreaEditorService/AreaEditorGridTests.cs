using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorGridTests
{
    /// <summary>Checks the constructor validates the tile count.</summary>
    [Test]
    public void Constructor_RejectsWrongLength()
    {
        Action act = () => new AreaEditorGrid(2, 2, new AreaEditorTile[3]);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Checks the constructor copies the array so later edits to it do not leak in.</summary>
    [Test]
    public void Constructor_CopiesTheArray()
    {
        var tiles = new AreaEditorTile[4];
        var grid = new AreaEditorGrid(2, 2, tiles);

        tiles[0] = new AreaEditorTile(9, 1, 1);

        grid.Get(0, 0).Should().Be(default(AreaEditorTile));
    }

    /// <summary>Checks Contains and Get at and past each border.</summary>
    [Test]
    public void ContainsAndGet_RespectBounds()
    {
        var grid = AreaEditorGrid.Filled(3, 2, new AreaEditorTile(1, 2, 3));

        grid.Contains(0, 0).Should().BeTrue();
        grid.Contains(2, 1).Should().BeTrue();
        grid.Contains(3, 0).Should().BeFalse();
        grid.Contains(0, 2).Should().BeFalse();
        grid.Contains(-1, 0).Should().BeFalse();
        grid.Contains(0, -1).Should().BeFalse();
        grid.Get(2, 1).Should().Be(new AreaEditorTile(1, 2, 3));

        ((Action)(() => grid.Get(3, 0))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => grid.Get(0, -1))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => grid.Set(3, 1, default))).Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks the array is row-major with row 0 first.</summary>
    [Test]
    public void ToArray_IsRowMajorCopy()
    {
        var grid = AreaEditorGrid.Filled(3, 2, default);
        grid.Set(2, 0, new AreaEditorTile(5, 0, 0));
        grid.Set(0, 1, new AreaEditorTile(6, 0, 0));

        var array = grid.ToArray();

        array[2].TileId.Should().Be(5);
        array[3].TileId.Should().Be(6);

        array[0] = new AreaEditorTile(99, 0, 0);
        grid.Get(0, 0).TileId.Should().Be(0);
    }

    /// <summary>Checks a clone is independent of the original.</summary>
    [Test]
    public void Clone_IsIndependent()
    {
        var grid = AreaEditorGrid.Filled(2, 2, default);
        var clone = grid.Clone();

        clone.Set(1, 1, new AreaEditorTile(7, 0, 0));

        grid.Get(1, 1).TileId.Should().Be(0);
        clone.Get(1, 1).TileId.Should().Be(7);
        clone.Width.Should().Be(2);
        clone.Height.Should().Be(2);
    }

    /// <summary>Checks Apply writes the After tile and Reverse restores the Before tile.</summary>
    [Test]
    public void Apply_WritesAfterAndReverseRestores()
    {
        var grid = AreaEditorGrid.Filled(2, 2, default);
        var change = new AreaEditorTileChange(1, 0, default, new AreaEditorTile(4, 3, 2));

        grid.Apply(new[] { change });
        grid.Get(1, 0).Should().Be(new AreaEditorTile(4, 3, 2));

        change.Reverse().Before.Should().Be(change.After);
        change.Reverse().After.Should().Be(change.Before);

        grid.Apply(new[] { change.Reverse() });
        grid.Get(1, 0).Should().Be(default(AreaEditorTile));
    }
}
