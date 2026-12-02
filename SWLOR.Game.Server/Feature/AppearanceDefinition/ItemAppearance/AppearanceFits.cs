using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;

/// <summary>
/// Answers the fit port the logic services call with the power glove, horn and weapon hand fit rules.
/// </summary>
public class AppearanceFits : IAppearanceFits
{
    public void ApplyPowerGloveFit(uint creature) => PowerGloveFit.Apply(creature);

    public void ApplyHornFit(uint creature) => HornFit.Apply(creature);

    public void ApplyWeaponHandFit(uint creature) => WeaponHandFit.Apply(creature);

    public float GetMirroredPowerGloveTransform(uint main, uint companion, ObjectVisualTransform transform,
        ObjectVisualTransformDataScopeType scope) => PowerGloveFit.GetMirroredTransform(main, companion, transform, scope);
}
