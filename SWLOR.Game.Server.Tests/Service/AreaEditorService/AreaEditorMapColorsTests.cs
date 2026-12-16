using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorMapColorsTests
{
    private static int Sum((byte R, byte G, byte B) color)
    {
        return color.R + color.G + color.B;
    }

    /// <summary>Checks keyword families land on their intended hue.</summary>
    [Test]
    public void GetTerrainColor_KeywordsPickTheRightFamily()
    {
        var grass = AreaEditorMapColors.GetTerrainColor("Grass");
        grass.G.Should().BeGreaterThan(grass.R);
        grass.G.Should().BeGreaterThan(grass.B);

        var water = AreaEditorMapColors.GetTerrainColor("Deep_Water");
        water.B.Should().BeGreaterThan(water.R);
        water.B.Should().BeGreaterThan(water.G);

        var lava = AreaEditorMapColors.GetTerrainColor("Lava");
        lava.R.Should().BeGreaterThan(lava.G);
        lava.R.Should().BeGreaterThan(lava.B);

        var snow = AreaEditorMapColors.GetTerrainColor("Snow");
        Sum(snow).Should().BeGreaterThan(660);

        var wall = AreaEditorMapColors.GetTerrainColor("Wall");
        Sum(wall).Should().BeLessThan(150);

        var sand = AreaEditorMapColors.GetTerrainColor("Desert Sand");
        sand.R.Should().BeGreaterThan(sand.B);

        var dirt = AreaEditorMapColors.GetTerrainColor("Dirt");
        dirt.R.Should().BeGreaterThan(dirt.B);

        AreaEditorMapColors.GetTerrainColor("Road").Should().NotBe(AreaEditorMapColors.GetTerrainColor("Grass"));
        AreaEditorMapColors.GetTerrainColor("Rocky Cliff").Should().Be(AreaEditorMapColors.GetTerrainColor("Stone"));
    }

    /// <summary>Checks matching ignores case.</summary>
    [Test]
    public void GetTerrainColor_IsCaseInsensitive()
    {
        AreaEditorMapColors.GetTerrainColor("GRASS").Should().Be(AreaEditorMapColors.GetTerrainColor("grass"));
        AreaEditorMapColors.GetTerrainColor("Zorblax").Should().Be(AreaEditorMapColors.GetTerrainColor("zORBLAX"));
    }

    /// <summary>Checks the fallback colour is stable (FNV-1a, not the randomized string hash) and varies by name.</summary>
    [Test]
    public void GetTerrainColor_UnknownNamesGetADeterministicColour()
    {
        AreaEditorMapColors.GetTerrainColor("Zorblax").Should().Be(AreaEditorMapColors.GetTerrainColor("Zorblax"));
        AreaEditorMapColors.GetTerrainColor("Zorblax").Should().NotBe(AreaEditorMapColors.GetTerrainColor("Quuxfrob"));

        // FNV-1a of "a" is 0xE40C292C; modulo 360 gives hue 340, so red 153, green 76 or 77, blue 102.
        var a = AreaEditorMapColors.GetTerrainColor("a");
        a.R.Should().Be(153);
        a.G.Should().BeInRange((byte)76, (byte)77);
        a.B.Should().Be(102);
    }

    /// <summary>Checks an unknown tile id is dark grey.</summary>
    [Test]
    public void GetCellColor_UnknownTileIsDarkGrey()
    {
        var tileset = AreaEditorTestTileset.Create();

        AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(999, 0, 0)).Should().Be(((byte)40, (byte)40, (byte)40));
        AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(-1, 0, 0)).Should().Be(((byte)40, (byte)40, (byte)40));
        AreaEditorMapColors.GetCellColor(null, new AreaEditorTile(0, 0, 0)).Should().Be(((byte)40, (byte)40, (byte)40));
    }

    /// <summary>Checks a cell averages its corners, tints by crossers and lightens by height up to four levels.</summary>
    [Test]
    public void GetCellColor_AveragesCornersBlendsCrossersAndLightensByHeight()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grass = AreaEditorMapColors.GetTerrainColor("Grass");
        var water = AreaEditorMapColors.GetTerrainColor("Water");

        AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0)).Should().Be(grass);
        AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.Water, 0, 0)).Should().Be(water);

        var mixed = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.WaterTwoAdjacent, 0, 0));
        mixed.B.Should().BeInRange(Math.Min(grass.B, water.B), Math.Max(grass.B, water.B));
        mixed.Should().NotBe(grass);
        mixed.Should().NotBe(water);

        var road = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 0, 0));
        var roadColor = AreaEditorMapColors.GetTerrainColor("Road");
        road.Should().NotBe(grass);
        Math.Abs(road.R - roadColor.R).Should().BeLessThan(Math.Abs(grass.R - roadColor.R));

        var low = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0));
        var raised = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 2));
        var four = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 4));
        var seven = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 7));
        Sum(raised).Should().BeGreaterThan(Sum(low));
        Sum(four).Should().BeGreaterThan(Sum(raised));
        seven.Should().Be(four);
    }
}
