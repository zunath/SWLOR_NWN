using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Which identity a player shows: the active disguise, the identity key known names are stored under and whether the account name
    /// is scrambled. A part of the disguises that takes only the database, so the player names and the descriptors read a player's
    /// identity without reaching the disguise service, which takes them.
    /// </summary>
    public interface IDisguiseIdentityService
    {
        string BuildIdentityKey(string disguiseId);

        bool IsDisguiseIdentityKey(string identityKey);

        string GetIdentityKey(uint player);

        bool ShouldScrambleAccountName(uint player);

        PlayerDisguise GetActiveDisguise(uint player);

        PlayerDisguise GetActiveDisguise(Player dbPlayer);
    }
}
