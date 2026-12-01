using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>Keeps saved item stacks intact while a player file is being loaded; <see cref="SavedPlayerInventory"/> holds the comparison.</summary>
public sealed unsafe class SavedPlayerInventorySink : ISavedPlayerInventorySink
{
    public int CompareItem(void* item, void* other, nint original)
        => SavedPlayerInventory.CompareItem(item, other, original);
}
