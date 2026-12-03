using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.CharacterizationTests.Support;

/// <summary>
/// Master version of the branch's EquipmentStatTotalsBuilder (see MasterCopy.ps1, "master overlay"): master's
/// <see cref="EquipmentStatTotals"/> takes no constructor arguments and reads its lookups itself.
/// </summary>
internal static class EquipmentStatTotalsBuilder
{
    public static EquipmentStatTotals Build(FacadeServices facades) => new();
}
