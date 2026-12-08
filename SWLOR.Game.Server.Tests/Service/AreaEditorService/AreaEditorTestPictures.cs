using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

/// <summary>Small pictures for the Area Editor drawing tests.</summary>
internal static class AreaEditorTestPictures
{
    public static readonly (byte R, byte G, byte B) Red = (200, 0, 0);
    public static readonly (byte R, byte G, byte B) Green = (0, 200, 0);
    public static readonly (byte R, byte G, byte B) Blue = (0, 0, 200);
    public static readonly (byte R, byte G, byte B) White = (240, 240, 240);

    /// <summary>One colour all over: looks the same however it is turned.</summary>
    public static AreaEditorTilePicture Plain((byte R, byte G, byte B) color)
    {
        return Quadrants(color, color, color, color);
    }

    /// <summary>A picture of four quadrants, each one colour.</summary>
    public static AreaEditorTilePicture Quadrants(
        (byte R, byte G, byte B) northWest,
        (byte R, byte G, byte B) northEast,
        (byte R, byte G, byte B) southWest,
        (byte R, byte G, byte B) southEast)
    {
        return AreaEditorTilePicture.FromRgba(2, 2, Rgba(northWest, northEast, southWest, southEast));
    }

    /// <summary>Red, green, blue and white quadrants: differs at every turn.</summary>
    public static AreaEditorTilePicture FourColours()
    {
        return Quadrants(Red, Green, Blue, White);
    }

    /// <summary>RGBA bytes, four per pixel, rows from the top.</summary>
    public static byte[] Rgba(params (byte R, byte G, byte B)[] pixels)
    {
        var data = new byte[pixels.Length * 4];
        for (var index = 0; index < pixels.Length; index++)
        {
            data[index * 4] = pixels[index].R;
            data[index * 4 + 1] = pixels[index].G;
            data[index * 4 + 2] = pixels[index].B;
            data[index * 4 + 3] = 255;
        }

        return data;
    }
}
