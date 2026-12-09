using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Space;

/// <summary>
/// The ship module feat of a high or a low slot: two pure formulas, static so the per-tick NPC ship lambdas that call them capture
/// nothing and stay cached.
/// </summary>
public static class ShipModuleSlotFeats
{
    /// <summary>The feat of a high slot (1-10).</summary>
    public static FeatType High(int slot)
    {
        var featId = (int)(FeatType.ShipModule1) - 1 + slot;
        return (FeatType)featId;
    }

    /// <summary>The feat of a low slot (1-10), after the ten high slot feats.</summary>
    public static FeatType Low(int slot)
    {
        slot += 10; // Offset by 10 for low modules.
        var featId = (int)(FeatType.ShipModule1) - 1 + slot;
        return (FeatType)featId;
    }
}
