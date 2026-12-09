using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What a creature holds in its hands, as the combat rules ask it. <c>HasUnarmedGrip</c> reads no service and is static on
    /// <see cref="EquipmentPredicatesService"/>; static callers reach the container's instance of this interface through
    /// <c>GameServices.EquipmentPredicates</c>.
    /// </summary>
    public interface IEquipmentPredicatesService
    {
        /// <summary>One-handed melee weapons except spears and Power Gloves, pistols and throwing weapons.</summary>
        bool IsSingleWeaponType(BaseItem type);

        /// <summary>A single weapon in the main hand and an empty off hand.</summary>
        bool HasSingleWeapon(uint creature);

        bool HasMainHandLightsaber(uint creature);

        bool HasMainHandStaff(uint creature);

        bool HasMainHandSpear(uint creature);

        bool HasPistol(uint creature);

        bool HasTwinPistol(uint creature);

        bool HasRifle(uint creature);

        bool HasThrowing(uint creature);

        bool HasMainHandKatar(uint creature);

        bool HasDualWieldKatar(uint creature);

        bool HasDualWield(uint creature);

        /// <summary>
        /// Returns the second striking end of a double weapon, the real glove of a Power Glove pair, or a separate
        /// left-hand item.
        /// </summary>
        uint GetOffhandAttackWeapon(uint creature);

        bool HasMainHandVibroknife(uint creature);

        bool HasMainHandVibroblade(uint creature);

        bool HasMainHandSaberstaff(uint creature);

        bool HasMainHandTwinBlade(uint creature);

        bool HasMainHandHeavyVibroblade(uint creature);

        bool HasOffHandShield(uint creature);
    }
}
