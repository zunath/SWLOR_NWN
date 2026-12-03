using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Which base item types are weapons that attack, as the equipment totals of the player records ask (a weapon's Accuracy belongs to
    /// that weapon, so worn gear does not count it). Character owns the interface and <c>IItemService</c> in Items extends it (supply
    /// rule 2 of MaintainabilityRefactorDomainOrder.md), so the totals need nothing from Items above them.
    /// </summary>
    public interface IAttackWeaponTypes
    {
        /// <summary>Includes every weapon profile read by combat, including natural weapons and unarmed gear.</summary>
        bool IsAttackWeaponType(BaseItem baseItem);
    }
}
