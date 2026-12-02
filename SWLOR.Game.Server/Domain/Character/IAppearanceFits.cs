using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Character;

/// <summary>
/// The fits that seat what a creature holds: the power glove pair, the horn and the held pistol or rifle. The fit rules are
/// content, so the services that apply them after an equip, a colour refresh or a performance reach them through this port.
/// </summary>
public interface IAppearanceFits
{
    /// <summary>Seats the creature's power glove pair, and mirrors the main glove's transform onto the companion hand.</summary>
    void ApplyPowerGloveFit(uint creature);

    /// <summary>Seats the horn the creature holds in its hand.</summary>
    void ApplyHornFit(uint creature);

    /// <summary>Seats the pistol or rifle the creature holds for its body and hand.</summary>
    void ApplyWeaponHandFit(uint creature);

    /// <summary>The value the companion glove takes for <paramref name="transform"/> in <paramref name="scope"/>, mirrored from the main glove with each hand's own fit offset kept.</summary>
    float GetMirroredPowerGloveTransform(uint main, uint companion, ObjectVisualTransform transform,
        ObjectVisualTransformDataScopeType scope);
}
