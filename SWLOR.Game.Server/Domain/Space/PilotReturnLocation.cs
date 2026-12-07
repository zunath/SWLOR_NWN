using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Space;

/// <summary>
/// The pilot seat a player returns to when they leave space: stored on the player when they enter the pilot seat, read when
/// they log in aboard, and forgotten once they have left.
/// </summary>
public static class PilotReturnLocation
{
    private const string LocationVariable = "SPACE_INSTANCE_LOCATION";
    private const string LocationSetVariable = "SPACE_INSTANCE_LOCATION_SET";

    /// <summary>Forgets the pilot seat a player returns to when they leave space.</summary>
    public static void Clear(uint player)
    {
        DeleteLocalLocation(player, LocationVariable);
        DeleteLocalBool(player, LocationSetVariable);
    }

    /// <summary>
    /// Reads the seat and forgets it. A player who is no longer piloting (for example, their ship was destroyed) or whose
    /// ship interior is gone has no seat to return to.
    /// </summary>
    public static bool TryTake(uint player, bool wasPiloting, out Location location)
    {
        var hasReturnLocation = GetLocalBool(player, LocationSetVariable);
        location = GetLocalLocation(player, LocationVariable);
        Clear(player);

        return wasPiloting && hasReturnLocation && GetIsObjectValid(GetAreaFromLocation(location));
    }
}
