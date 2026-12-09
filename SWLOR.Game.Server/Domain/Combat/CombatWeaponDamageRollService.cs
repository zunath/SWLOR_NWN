using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;
using EquipmentSlot = NWN.Native.API.EquipmentSlot;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The native weapon damage roll, moved from <c>Native/GetDamageRoll.ResolveWeaponDamage</c>: the weapon and its damage
    /// profile, the Force conversion stance, the attacker's stat and attack, the landed attack check, the damage against the
    /// target (<see cref="ICombatWeaponDamageTargetService"/>) and the hit effects. <c>GetDamageRollSink</c> and the paired
    /// ranged shot call it. The body is the original with the services it reached through <c>GameServices</c> injected.
    /// </summary>
    public unsafe class CombatWeaponDamageRollService : ICombatWeaponDamageRollService
    {
        private const int AttributeNegativeThreshold = 128;
        private const int AttributeNegativeOffset = 256;

        private readonly IWeaponAttackEligibilityService _weaponAttackEligibility;
        private readonly ISkillWeaponService _skillWeapon;
        private readonly ICombatForceConversionStanceService _forceConversion;
        private readonly ICombatRatingService _rating;
        private readonly ICombatPointService _point;
        private readonly ICombatWeaponDamageTargetService _damageTarget;
        private readonly ICombatWeaponDamageStatsService _weaponDamageStats;
        private readonly ICombatWeaponHitEffectsService _weaponHitEffects;
        private readonly ICombatAttackWeaponService _attackWeapon;
        private readonly IWeaponDamageService _weaponDamage;

        public CombatWeaponDamageRollService(
            IWeaponAttackEligibilityService weaponAttackEligibility,
            ISkillWeaponService skillWeapon,
            ICombatForceConversionStanceService forceConversion,
            ICombatRatingService rating,
            ICombatPointService point,
            ICombatWeaponDamageTargetService damageTarget,
            ICombatWeaponDamageStatsService weaponDamageStats,
            ICombatWeaponHitEffectsService weaponHitEffects,
            ICombatAttackWeaponService attackWeapon,
            IWeaponDamageService weaponDamage)
        {
            _weaponAttackEligibility = weaponAttackEligibility;
            _skillWeapon = skillWeapon;
            _forceConversion = forceConversion;
            _rating = rating;
            _point = point;
            _damageTarget = damageTarget;
            _weaponDamageStats = weaponDamageStats;
            _weaponHitEffects = weaponHitEffects;
            _attackWeapon = attackWeapon;
            _weaponDamage = weaponDamage;
        }

        public int ResolveWeaponDamage(void* thisPtr, void* pTarget, int bOffHand,
            int bCritical, int bSneakAttack = 0, int bDeathAttack = 0, int bForceMax = 0,
            Action<Action> convertedDamageScheduler = null,
            Action<Action<int>> weaponImpactScheduler = null,
            Action<Func<int>> damageTakenResolverCapture = null)
        {
            return ServerManager.Executor.ExecuteInScriptContext(() =>
            {
                var attackerStats = CNWSCreatureStats.FromPointer(thisPtr);
                var attacker = CNWSCreature.FromPointer(attackerStats.m_pBaseCreature);

                var area = attacker.GetArea();
                ProfilerPlugin.PushPerfScope("RunScript",
                    "Script", "NATIVE:OnGetDamageRoll",
                    "Area", area == null ? "Unknown" : area.m_sTag.ToString(),
                    "ObjectType", "Creature");

                var defender = CNWSObject.FromPointer(pTarget);

                // Early exit for invalid targets
                if (defender == null || defender.m_idSelf == OBJECT_INVALID)
                {
                    ProfilerPlugin.PopPerfScope();
                    return 0;
                }

                var damageFlags = attackerStats.m_pBaseCreature.GetDamageFlags();
                var pCombatRound = attacker.m_pcCombatRound;
                var pAttackData = pCombatRound.GetAttack(pCombatRound.m_nCurrentAttack);
                // GetDamageRoll receives a boolean; GetCurrentAttackWeapon expects a weapon
                // attack type (2 = off-hand, 0 = infer the current attack, including natural weapons).
                var weapon = _attackWeapon.GetAttackWeapon(attacker, bOffHand != 0 ? 2 : 0);
                weapon = _attackWeapon.GetWeapon(attacker.m_idSelf, weapon);

                var attackType = attacker.GetRangeWeaponEquipped() == 1 ? (uint)AttackType.Ranged : (uint)AttackType.Melee;

                // CurrentAttackWeapon can be null on the opening swing for creature natural weapons.
                if (weapon == null)
                {
                    weapon = GetFallbackAttackWeapon(attacker);
                }

                // A restricted melee item never falls back to natural damage or triggers procs.
                // Ranged attacks already in flight are unaffected by equipment changes here.
                if (pAttackData.m_bRangedAttack == 0 && !_weaponAttackEligibility.IsAllowed(
                        attacker.m_idSelf, weapon?.m_idSelf ?? OBJECT_INVALID, WeaponAttackPhase.Resolve))
                {
                    ProfilerPlugin.PopPerfScope();
                    return 0;
                }

                LogAttackInfo(attacker, defender, attackType, weapon);

                // Extract weapon damage properties and get ability stats
                // ResolveAttack already emits distinct main-hand and off-hand rolls. Keep the
                // damage profile tied to that roll's current weapon so an elemental weapon cannot
                // re-type or absorb the other hand's DMG.
                var damageProfile = _weaponDamageStats.ExtractWeaponDamageProfile(weapon);
                var explicitProfile = _attackWeapon.GetProfile(attacker.m_idSelf);
                if (explicitProfile != null)
                {
                    damageProfile = new WeaponDamageProfile(explicitProfile.DamageType, explicitProfile.Damage);
                    // The companion's carrier is deliberately inert. Its captured shot type,
                    // rather than the real launcher's native physical flags, owns mitigation.
                    damageFlags = (uint)explicitProfile.DamageType.GetNativeDamageType();
                }
                var weaponSkillType = weapon == null
                    ? SkillType.Invalid
                    : _skillWeapon.GetWeaponSkill(attacker.m_idSelf, weapon.m_idSelf);

                // Imbuement Stance converts the wearer's hostile weapon auto-attacks to Force damage for an FP cost.
                damageProfile = _forceConversion.ApplyForceConversionStance(attacker, defender, damageProfile);

                var attackerStatType = explicitProfile?.DamageAbility ?? _weaponDamageStats.GetWeaponDamageAbilityType(attacker.m_idSelf, weapon);
                var weaponDeltaCap = _weaponDamageStats.GetWeaponDeltaCap(weapon);

                var attackerStat = _rating.GetStatValueNative(attacker, attackerStatType);

                // Handle negative attributes
                if (attackerStat > AttributeNegativeThreshold)
                    attackerStat -= AttributeNegativeOffset;

                LogDamageCalculation(attackerStat, damageProfile);

                // Apply combat mode bonuses
                if (weapon != null && damageProfile.HasItemDamage)
                    damageProfile = new WeaponDamageProfile(damageProfile.DamageType,
                        _weaponDamage.GetEffectiveDMG(attacker.m_idSelf, weapon.m_idSelf, damageProfile.Damage));
                damageProfile = _weaponDamageStats.ApplyCombatModeBonus(attacker, damageProfile);
                damageProfile = _weaponDamageStats.ApplyMightModifierDamageBonus(attacker, weapon, damageProfile);

                var critical = bCritical == 1
                    ? CombatRules.StandardCriticalRating
                    : 0;
                // Force-typed swings (e.g. Imbuement Stance) use Force Attack so the attack side lines up
                // with the Force Defense the damage is mitigated against.
                var useForceAttack = damageProfile.DamageType == CombatDamageType.Force;
                var attackerAttack = weapon == null ? 0 : _rating.GetAttackNative(attacker, (BaseItem)weapon.m_nBaseItem,
                    attackerStatType, useForceAttack, weaponSkillType);
                var totalDamage = 0;

                // The engine calls this hook for swings it later discards. On-hit riders such as
                // Guard must only fire when the attack roll actually landed against a target that
                // can take damage.
                var isLandedAttack = IsLandedAttackOnDamageableTarget(pAttackData, defender);
                var shot = _attackWeapon.GetRoll(attacker.m_idSelf, defender.m_idSelf, pCombatRound.m_nCurrentAttack);
                if (shot is { Completed: false } && weaponSkillType == SkillType.TwinPistol && isLandedAttack &&
                    !_attackWeapon.IsSimulated(attacker.m_idSelf))
                    _point.CaptureNativeWeaponAttackPoint(attacker.m_idSelf, defender.m_idSelf,
                        weapon.m_idSelf, weaponSkillType, shot.Id,
                        GetItemInSlot(InventorySlot.Bullets, attacker.m_idSelf), awardPoint: shot.Ordinary);

                var physicalDamage = _damageTarget.ProcessDamage(pTarget, attacker, damageProfile, pAttackData,
                    attackerAttack, attackerStat, critical, weaponDeltaCap, attackType, damageFlags, bOffHand, defender, weaponSkillType,
                    isLandedAttack,
                    out totalDamage,
                    out var effectiveCritical, convertedDamageScheduler, weaponImpactScheduler, damageTakenResolverCapture);

                if (shot != null)
                {
                    _weaponHitEffects.CompleteShot(attacker, defender, shot, damageProfile, weaponSkillType,
                        isLandedAttack, totalDamage, weaponImpactScheduler);
                }

                if (isLandedAttack)
                {
                    _weaponHitEffects.ApplyLandedHitEffects(attacker, defender, weapon, pAttackData, damageProfile,
                        weaponSkillType, effectiveCritical, totalDamage, weaponImpactScheduler);
                }

                ProfilerPlugin.PopPerfScope();
                return physicalDamage;
            });
        }

        private static void LogAttackInfo(CNWSCreature attacker, CNWSObject targetObject, uint attackType, CNWSItem weapon)
        {
            Log.Write(LogGroup.Attack, $"DAMAGE: Attacker: {attacker.GetFirstName().GetSimple()}, PC?: {attacker.m_bPlayerCharacter}, " +
                                      $"Defender {targetObject.GetFirstName().GetSimple()}, object type {targetObject.m_nObjectType}, " +
                                      $"Attack type: {attackType}, weapon {(weapon == null ? "None" : weapon.GetFirstName().GetSimple())}");
        }

        private static CNWSItem GetFallbackAttackWeapon(CNWSCreature attacker)
        {
            var arms = attacker.m_pInventory.GetItemInSlot((uint)EquipmentSlot.Arms);
            return arms ?? GetCreatureNaturalWeapon(attacker);
        }

        private static CNWSItem GetCreatureNaturalWeapon(CNWSCreature attacker)
        {
            var creatureRight = attacker.m_pInventory.GetItemInSlot((uint)EquipmentSlot.CreatureWeaponRight);
            if (creatureRight != null)
                return creatureRight;

            var creatureLeft = attacker.m_pInventory.GetItemInSlot((uint)EquipmentSlot.CreatureWeaponLeft);
            if (creatureLeft != null)
                return creatureLeft;

            return attacker.m_pInventory.GetItemInSlot((uint)EquipmentSlot.CreatureWeaponBite);
        }

        private static void LogDamageCalculation(int attackerStat, WeaponDamageProfile damageProfile)
        {
            Log.Write(LogGroup.Attack,
                $"DAMAGE: attacker attribute modifier: {attackerStat}, weapon damage rating {damageProfile.DamageType}: {damageProfile.Damage}");
        }

        private static bool IsLandedAttackOnDamageableTarget(void* pAttackData, CNWSObject targetObject)
        {
            if (targetObject == null || targetObject.m_bPlotObject == 1 || pAttackData == null)
                return false;

            var attackData = CNWSCombatAttackData.FromPointer(pAttackData);
            return attackData != null &&
                   ResolveAttackRoll.IsSuccessfulAttackResult(attackData.m_nAttackResult);
        }
    }
}
