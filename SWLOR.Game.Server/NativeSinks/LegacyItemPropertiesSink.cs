using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Converts retired item-property rows in serialized GFF before the native item loader validates them and discards
/// properties that the current property tables no longer know. <see cref="LegacyItemProperties"/> installs the hook,
/// keeps the damage bonus table and does the conversion.
/// </summary>
public sealed unsafe class LegacyItemPropertiesSink : ILegacyItemPropertiesSink
{
    public int LoadItem(void* item, void* resource, void* structure, int firstFlag, int secondFlag, nint original)
        => LegacyItemProperties.LoadItem(item, resource, structure, firstFlag, secondFlag, original);
}
