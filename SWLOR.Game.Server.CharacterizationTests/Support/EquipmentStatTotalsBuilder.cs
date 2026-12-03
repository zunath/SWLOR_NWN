using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.CharacterizationTests.Support;

/// <summary>
/// Builds an <see cref="EquipmentStatTotals"/> the way the server does: with the attack weapon and resistance type ports
/// that its item and resistance services answer. Master's totals take no constructor arguments, so the parity run swaps in
/// the master version of this file (tools/Refactor/MasterOverlay, see MasterCopy.ps1).
/// </summary>
internal static class EquipmentStatTotalsBuilder
{
    public static EquipmentStatTotals Build(FacadeServices facades) =>
        new(facades.Get<IAttackWeaponTypes>(), facades.Get<IResistanceTypes>());
}
