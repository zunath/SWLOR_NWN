using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using AttackType = SWLOR.Game.Server.Enumeration.AttackType;
using RacialType = SWLOR.NWN.API.NWScript.Enum.RacialType;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// A native weapon hit landing on a creature, moved from <c>Native/DamageRollMitigation</c>: the engine's damage immunity,
    /// resistance and reduction against the attack's damage power, Guard, and the shared damage-taken pipeline, now or at a
    /// projectile's impact, plus the defender's defense (<see cref="ResolveCreatureDefense"/>) and the damage steps after the
    /// formula (<see cref="ApplyCreatureDamageTail"/>), both cut out of the creature roll. The bodies are the originals with the
    /// services they reached through <c>GameServices</c> injected.
    /// </summary>
    public class CombatWeaponDamageMitigationService : ICombatWeaponDamageMitigationService
    {
        private const int ElectricalDroidMultiplier = 2;

        private readonly ICombatGuardedHitService _guardedHit;
        private readonly ICombatDamageTakenEffectsService _damageTakenEffects;
        private readonly ICombatDamageTakenService _damageTaken;
        private readonly ICombatAbilityBonusService _abilityBonus;
        private readonly ICombatDamageReflectionService _damageReflection;
        private readonly IResistanceService _resistance;
        private readonly ICombatRatingService _rating;
        private readonly ICombatDamageModifiersService _damageModifiers;
        private readonly IPowerGloveEquipmentService _powerGloveEquipment;

        public CombatWeaponDamageMitigationService(
            ICombatGuardedHitService guardedHit,
            ICombatDamageTakenEffectsService damageTakenEffects,
            ICombatDamageTakenService damageTaken,
            ICombatAbilityBonusService abilityBonus,
            ICombatDamageReflectionService damageReflection,
            IResistanceService resistance,
            ICombatRatingService rating,
            ICombatDamageModifiersService damageModifiers,
            IPowerGloveEquipmentService powerGloveEquipment)
        {
            _guardedHit = guardedHit;
            _damageTakenEffects = damageTakenEffects;
            _damageTaken = damageTaken;
            _abilityBonus = abilityBonus;
            _damageReflection = damageReflection;
            _resistance = resistance;
            _rating = rating;
            _damageModifiers = damageModifiers;
            _powerGloveEquipment = powerGloveEquipment;
        }

        // Only managed IDs and launch values enter the delayed closure. Native wrappers are
        // reacquired at impact, after the caller has validated the projectile's target and area.
        public Func<int> CaptureDamageTakenResolution(uint attackerId, uint defenderId,
            int damage, CombatDamageType damageType, uint damageFlags, byte damagePower, uint attackType,
            bool isLandedAttack, int targetStatusDamageAdjustment, int guardedHitEnmityBonus)
        {
            var resolved = false;
            var result = 0;
            return () =>
            {
                if (resolved) return result;
                resolved = true;
                var attacker = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(attackerId)?.AsNWSCreature();
                var defender = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(defenderId)?.AsNWSCreature();
                if (attacker == null || defender == null) return result;
                result = ApplyCreatureDamageTaken(attacker, defender, damage, damageType, damageFlags, damagePower,
                    attackType, isLandedAttack, targetStatusDamageAdjustment, guardedHitEnmityBonus);
                return result;
            };
        }

        public int ApplyCreatureDamageTaken(CNWSCreature attacker, CNWSCreature target,
            int damage, CombatDamageType damageType, uint damageFlags, byte damagePower, uint attackType,
            bool isLandedAttack, int targetStatusDamageAdjustment, int guardedHitEnmityBonus)
        {
            // Native physical effects can have finite absorption budgets. Resolve those,
            // Guard reactions and the shared damage-taken pipeline at the same impact boundary.
            if (damageType.IsPhysicalDamageType())
            {
                var bRangedAttack = attackType == (uint)AttackType.Ranged ? 1 : 0;
                damage = target.DoDamageImmunity(attacker, damage, damageFlags, 0, 1);
                damage = target.DoDamageResistance(attacker, damage, damageFlags, 0, 1, 1, bRangedAttack);
                damage = target.DoDamageReduction(attacker, damage, damagePower, 0, 1, bRangedAttack);
            }

            damage = _guardedHit.ApplyGuardedHitModifiers(
                target.m_idSelf,
                attacker.m_idSelf,
                damage,
                damageType,
                isLandedAttack);
            if (isLandedAttack && damage > 0 && attackType == (uint)AttackType.Melee)
            {
                _damageTakenEffects.ApplyMeleeDamageTakenEffects(target.m_idSelf, attacker.m_idSelf);
            }

            damage = _damageTaken.ApplyDamageTakenModifiers(
                target.m_idSelf,
                damage,
                attacker.m_idSelf,
                damageType,
                targetStatusDamagePercentAdjustment: targetStatusDamageAdjustment,
                isLandedAttack: isLandedAttack,
                typedLeadershipReductionAlreadyApplied: true);
            if (isLandedAttack)
            {
                _abilityBonus.ApplyNextAttackGuardedHitEnmityBonus(
                    attacker.m_idSelf,
                    target.m_idSelf,
                    guardedHitEnmityBonus);
            }
            return damage;
        }

        /// <summary>
        /// The defense the damage is mitigated against, cut out of the creature roll: the defender's defense for the damage type,
        /// the status source modifiers, the Physical to Force conversion and the ranged defense ignore. The defender's stat and
        /// the damage power of the swing come back for the formula and the damage taken step.
        /// </summary>
        public int ResolveCreatureDefense(CNWSCreature attacker, CNWSCreature target, CombatDamageType damageType,
            int bOffHand, SkillType skillType, out int resolvedDefenderStat, out byte resolvedDamagePower)
        {
            var defenderAbility = damageType.GetDefenseAbilityType();
            var defenderStat = _rating.GetStatValueNative(target, defenderAbility);
            var damagePower = ResolveDamagePower(attacker, target, bOffHand);
            var defense = _rating.GetDefenseNative(target, damageType, defenderAbility);
            defense = _damageModifiers.ApplyStatusSourceDefenseModifiers(attacker.m_idSelf, target.m_idSelf, defense);
            defense = _damageTaken.ApplyIncomingPhysicalToForceDefenseConversion(
                target.m_idSelf,
                damageType,
                defense,
                () => _damageModifiers.ApplyStatusSourceDefenseModifiers(
                    attacker.m_idSelf,
                    target.m_idSelf,
                    _rating.GetDefenseNative(target, CombatDamageType.Force, CombatDamageType.Force.GetDefenseAbilityType())));
            defense = _damageModifiers.ApplyRangedAttackDefenseIgnore(attacker.m_idSelf, defense, skillType);
            resolvedDefenderStat = defenderStat;
            resolvedDamagePower = damagePower;
            return defense;
        }

        /// <summary>
        /// The damage steps after the formula, cut out of the creature roll: the Force share of the hit, the typed Leadership
        /// reduction, resistance, the droid electrical bonus, and the damage taken now or captured for a projectile's impact.
        /// </summary>
        public int ApplyCreatureDamageTail(CNWSCreature attacker, CNWSCreature target, CombatDamageType damageType,
            int damage, int targetStatusDamageAdjustment, Action<Action> convertedDamageScheduler,
            Action<Func<int>> damageTakenResolverCapture, uint damageFlags, byte damagePower, uint attackType,
            bool isLandedAttack, (int DMGBonus, int EnmityBonus) guardedHitBonuses)
        {
            // Saber Ward / Aegis Eternal: re-type a share of the physical hit into a real Force
            // instance (mitigated by Force resistance, shown as Force) before physical resistance.
            if (isLandedAttack)
            {
                _damageReflection.ApplyIncomingPhysicalToForceConversion(attacker.m_idSelf, target.m_idSelf, damageType, ref damage, targetStatusDamageAdjustment, convertedDamageScheduler);
            }

            // Conversion must split first so each portion receives only its own typed Leadership channel.
            damage = _damageTaken.ApplyTypedLeadershipDamageTakenModifier(target.m_idSelf, damage, damageType);

            damage = _resistance.ApplyResistanceToDamageNative(target, damageType, damage);

            // Apply droid electrical damage bonus
            if (target.m_pStats.m_nRace == (ushort)RacialType.Robot &&
                damageType.TryGetElementalResistanceType(out var elementalResistanceType) &&
                elementalResistanceType == ResistanceType.Electrical)
            {
                damage *= ElectricalDroidMultiplier;
            }

            if (damageTakenResolverCapture != null)
            {
                damageTakenResolverCapture(CaptureDamageTakenResolution(attacker.m_idSelf, target.m_idSelf,
                    damage, damageType, damageFlags, damagePower, attackType, isLandedAttack,
                    targetStatusDamageAdjustment, guardedHitBonuses.EnmityBonus));
                return damage;
            }

            return ApplyCreatureDamageTaken(attacker, target, damage, damageType, damageFlags, damagePower,
                attackType, isLandedAttack, targetStatusDamageAdjustment, guardedHitBonuses.EnmityBonus);
        }

        private byte ResolveDamagePower(CNWSCreature attacker, CNWSObject target, int offHand)
        {
            var attack = attacker.m_pcCombatRound.GetAttack(attacker.m_pcCombatRound.m_nCurrentAttack);
            var attackTypeBeforePower = attack.m_nWeaponAttackType;
            if (offHand != 0 && _powerGloveEquipment.IsActivePair(attacker.m_idSelf))
            {
                // The cosmetic left glove carries no enhancement; penetrate with the owned glove's main-hand scope.
                try
                {
                    attack.m_nWeaponAttackType = 1;
                    return attacker.CalculateDamagePower(target, 0);
                }
                finally { attack.m_nWeaponAttackType = attackTypeBeforePower; }
            }

            if (!RangedWeaponAttackContext.IsSimulated(attacker.m_idSelf))
                return attacker.CalculateDamagePower(target, offHand);

            try
            {
                // GetWeaponPower prefers the attack-data hand over its boolean argument.
                // Select the companion's native effect scope only for penetration; the
                // borrowed roll remains a ranged launcher everywhere else.
                attack.m_nWeaponAttackType = 2;
                return attacker.CalculateDamagePower(target, 1);
            }
            finally { attack.m_nWeaponAttackType = attackTypeBeforePower; }
        }
    }
}
