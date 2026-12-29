using System.Numerics;
using Vec3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;

internal static partial class ShoulderPivot
{
    internal static Vec3 ShaderTranslation(string model, ShoulderFit fit)
    {
        var move = new Vec3(fit.X, fit.Y, fit.Z);
        if (fit.Scale == 1 && fit.ScaleX == 1 && fit.ScaleY == 1 && fit.ScaleZ == 1 &&
            fit.Pitch == 0 && fit.Roll == 0 && fit.Yaw == 0)
            return move;

        // All materials on one shoulder share the resolved source model's center.
        if (!Centers.TryGetValue(model, out var center))
            return move;

        // sw_sh_fit applies T(p) before skinning. Offset the uniform by center - T(center).
        const float radians = MathF.PI / 180f;
        var point = center * new Vec3(fit.ScaleX, fit.ScaleY, fit.ScaleZ);
        point = Vec3.Transform(point, Matrix4x4.CreateRotationX(fit.Pitch * radians));
        point = Vec3.Transform(point, Matrix4x4.CreateRotationY(fit.Roll * radians));
        point = Vec3.Transform(point, Matrix4x4.CreateRotationZ(fit.Yaw * radians));
        return move + (center - point * fit.Scale);
    }
}
