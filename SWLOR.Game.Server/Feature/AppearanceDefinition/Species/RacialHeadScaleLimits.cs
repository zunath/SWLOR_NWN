using SWLOR.Game.Server.Domain.Companions;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.Species;

/// <summary>
/// Answers the head scale port the helmet renderer calls with the species definitions' head scale range.
/// </summary>
public class RacialHeadScaleLimits : IRacialHeadScaleLimits
{
    public bool TryGetLimits(AppearanceType appearanceType, out float minimum, out float maximum)
    {
        if (RacialAppearanceRegistry.TryGet(appearanceType, out var definition))
        {
            minimum = definition.MinimumHeadScale;
            maximum = definition.MaximumHeadScale;
            return true;
        }

        minimum = 0;
        maximum = 0;
        return false;
    }
}
