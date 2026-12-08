using System.Globalization;
using System.Text;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

/// <summary>
/// A small synthetic tileset (Grass and Water terrains, a Road crosser, a raised-ground set and two groups)
/// written as .set text so tests also exercise the parser path.
/// </summary>
internal static class AreaEditorTestTileset
{
    public const int Grass = 0;
    public const int Water = 1;
    public const int WaterOneCorner = 2;
    public const int WaterTwoAdjacent = 3;
    public const int WaterTwoDiagonal = 4;
    public const int WaterThreeCorners = 5;
    public const int RoadStraight = 6;
    public const int RoadCorner = 7;
    public const int RoadTee = 8;
    public const int RoadCross = 9;
    public const int RoadEnd = 10;
    public const int CliffEdge = 11;
    public const int CliffOuterCorner = 12;
    public const int CliffInnerCorner = 13;
    public const int CliffSaddle = 14;

    /// <summary>Tile count with raised ground included.</summary>
    public const int TileCountWithCliffs = 15;

    /// <summary>Tile count without raised ground.</summary>
    public const int TileCountWithoutCliffs = 11;

    /// <summary>A 2 column by 1 row piece (a Feature): grass then water.</summary>
    public const string FeatureLabel = "Bridge2x1";

    /// <summary>A 2 by 2 block (a Group) whose north-east slot is a hole: grass, water, one-corner water, hole.</summary>
    public const string GroupLabel = "Block2x2";

    /// <summary>A crosser only the sloping cliff edge carries, the way some tilesets name their slopes.</summary>
    public const string SlopeCrosser = "Slope";

    /// <summary>Builds the tileset from the .set text.</summary>
    public static AreaEditorTileset Create(bool withCliffs = true, bool withSlopeCrosser = false)
    {
        return AreaEditorTileset.Parse("TST01", BuildSetText(withCliffs: withCliffs, withSlopeCrosser: withSlopeCrosser));
    }

    /// <summary>The 2 by 1 feature entry of <see cref="Create"/>.</summary>
    public static AreaEditorPaletteEntry Feature(AreaEditorTileset tileset)
    {
        return tileset.Entries.First(e => e.Label == FeatureLabel);
    }

    /// <summary>The 2 by 2 group entry of <see cref="Create"/>.</summary>
    public static AreaEditorPaletteEntry Group(AreaEditorTileset tileset)
    {
        return tileset.Entries.First(e => e.Label == GroupLabel);
    }

    /// <summary>A grid of default (grass) tiles.</summary>
    public static AreaEditorGrid GrassGrid(AreaEditorTileset tileset, int width = 5, int height = 5)
    {
        return AreaEditorGrid.Filled(width, height, tileset.DefaultTile.Value);
    }

    /// <summary>The .set text.</summary>
    public static string BuildSetText(
        bool withCliffs = true,
        string generalExtra = "UnlocalizedName=Test Land",
        bool withSlopeCrosser = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[GENERAL]");
        sb.AppendLine("Name=TST01");
        sb.AppendLine("Floor=Grass");
        sb.AppendLine("Default=Grass");
        if (!string.IsNullOrEmpty(generalExtra))
            sb.AppendLine(generalExtra);

        sb.AppendLine("[TERRAIN0]");
        sb.AppendLine("Name=Grass");
        sb.AppendLine("[TERRAIN1]");
        sb.AppendLine("Name=Water");
        sb.AppendLine("[CROSSER0]");
        sb.AppendLine("Name=Road");
        if (withSlopeCrosser)
        {
            sb.AppendLine("[CROSSER1]");
            sb.AppendLine("Name=" + SlopeCrosser);
        }

        var tiles = new List<string>
        {
            Tile("g_solid", "Grass", "Grass", "Grass", "Grass", icon: "TGR_Solid"),
            Tile("w_solid", "Water", "Water", "Water", "Water", icon: "TWA_Solid"),
            Tile("w_one", "Water", "Grass", "Grass", "Grass"),
            Tile("w_two_adj", "Water", "Water", "Grass", "Grass"),
            Tile("w_two_diag", "Water", "Grass", "Grass", "Water"),
            Tile("w_three", "Water", "Water", "Water", "Grass"),
            Tile("r_straight", "Grass", "Grass", "Grass", "Grass", top: "Road", bottom: "Road", icon: "TRD_Straight"),
            Tile("r_corner", "Grass", "Grass", "Grass", "Grass", top: "Road", right: "Road", icon: "TRD_Corner"),
            Tile("r_tee", "Grass", "Grass", "Grass", "Grass", top: "Road", right: "Road", bottom: "Road"),
            Tile("r_cross", "Grass", "Grass", "Grass", "Grass", top: "Road", right: "Road", bottom: "Road", left: "Road"),
            Tile("r_end", "Grass", "Grass", "Grass", "Grass", top: "Road")
        };

        if (withCliffs)
        {
            var slope = withSlopeCrosser ? SlopeCrosser : string.Empty;
            tiles.Add(Tile("c_edge", "Grass", "Grass", "Grass", "Grass", right: slope, left: slope, tlh: 1, trh: 1));
            tiles.Add(Tile("c_outer", "Grass", "Grass", "Grass", "Grass", tlh: 1));
            tiles.Add(Tile("c_inner", "Grass", "Grass", "Grass", "Grass", tlh: 1, trh: 1, blh: 1));
            tiles.Add(Tile("c_saddle", "Grass", "Grass", "Grass", "Grass", tlh: 1, brh: 1));
        }

        for (var i = 0; i < tiles.Count; i++)
        {
            sb.AppendLine("[TILE" + i.ToString(CultureInfo.InvariantCulture) + "]");
            sb.Append(tiles[i]);
        }

        sb.AppendLine("[GROUP0]");
        sb.AppendLine("Name=" + FeatureLabel);
        sb.AppendLine("Rows=1");
        sb.AppendLine("Columns=2");
        sb.AppendLine("Tile0=0");
        sb.AppendLine("Tile1=1");
        sb.AppendLine("[GROUP1]");
        sb.AppendLine("Name=" + GroupLabel);
        sb.AppendLine("Rows=2");
        sb.AppendLine("Columns=2");
        sb.AppendLine("Tile0=0");
        sb.AppendLine("Tile1=1");
        sb.AppendLine("Tile2=2");
        sb.AppendLine("Tile3=-1");
        return sb.ToString();
    }

    /// <summary>The lines of one tile of a .set file, without its section header.</summary>
    public static string Tile(
        string model, string tl, string tr, string bl, string br,
        string top = "", string right = "", string bottom = "", string left = "",
        int tlh = 0, int trh = 0, int blh = 0, int brh = 0, string icon = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Model=" + model);
        sb.AppendLine("TopLeft=" + tl);
        sb.AppendLine("TopRight=" + tr);
        sb.AppendLine("BottomLeft=" + bl);
        sb.AppendLine("BottomRight=" + br);
        sb.AppendLine("TopLeftHeight=" + tlh.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("TopRightHeight=" + trh.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("BottomLeftHeight=" + blh.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("BottomRightHeight=" + brh.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("Top=" + top);
        sb.AppendLine("Right=" + right);
        sb.AppendLine("Bottom=" + bottom);
        sb.AppendLine("Left=" + left);
        sb.AppendLine("PathNode=A");
        if (icon != null)
            sb.AppendLine("ImageMap2D=" + icon);
        return sb.ToString();
    }
}
