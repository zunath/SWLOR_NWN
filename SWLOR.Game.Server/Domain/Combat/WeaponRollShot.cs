using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// One attack roll of a native weapon, kept between the attack roll and the damage roll (and a projectile's impact): the weapon,
    /// the target and attack index it was rolled for, whether it is an ordinary attempt, and the damage it came to. Moved from
    /// <c>RangedWeaponAttackContext.Roll</c>; <see cref="ICombatAttackWeaponService.BeginRoll"/> gives it its id.
    /// </summary>
    public sealed class WeaponRollShot
    {
        public long Id { get; init; }
        public uint Weapon { get; init; }
        public uint Target { get; init; }
        public int AttackIndex { get; init; }
        public bool Ordinary { get; set; }
        public bool Completed { get; set; }
        public PairedRangedOrdinarySnapshot Bonuses { get; set; }
        public int Damage { get; set; }
        public CombatDamageType DamageType { get; set; }
    }
}
