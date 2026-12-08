using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Character
{
    public interface IPlayerDescriptorService
    {
        bool EnsureUnknownDisplayName(uint player);

        string GenerateUnknownDisplayName(Player dbPlayer);

        string GetUnknownDisplayName(uint target);

        /// <summary>
        /// Same as <see cref="GetUnknownDisplayNameByPlayerId"/>, for a player record already loaded.
        /// </summary>
        string GetUnknownDisplayName(Player dbPlayer);

        string GetUnknownDisplayNameByPlayerId(string targetPlayerId);

        /// <summary>The descriptor others see for the player: the worn disguise's descriptor, or the base one when it has none.</summary>
        string GetDisplayDescriptor(uint player);
    }
}
