using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Companions;

/// <summary>
/// The head scale range a species allows. The range is racial appearance content, so the helmet renderer reaches it
/// through this port.
/// </summary>
public interface IRacialHeadScaleLimits
{
    /// <summary>Reads the smallest and largest head scale <paramref name="appearanceType"/> allows, or false when the species has no definition.</summary>
    bool TryGetLimits(AppearanceType appearanceType, out float minimum, out float maximum);
}
