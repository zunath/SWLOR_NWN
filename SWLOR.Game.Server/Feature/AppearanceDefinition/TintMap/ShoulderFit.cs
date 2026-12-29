namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;

/// <summary>The ten native armor controls, in the order used by the editor and saved item locals.</summary>
public readonly record struct ShoulderFit(float Scale, float X, float Y, float Z,
    float Pitch, float Roll, float Yaw, float ScaleX, float ScaleY, float ScaleZ)
{
    public static readonly ShoulderFit Neutral = new(1, 0, 0, 0, 0, 0, 0, 1, 1, 1);

    public float[] Values() => new[] { Scale, X, Y, Z, Pitch, Roll, Yaw, ScaleX, ScaleY, ScaleZ };
}
