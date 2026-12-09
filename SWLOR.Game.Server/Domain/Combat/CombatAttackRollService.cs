using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWNX;
using ObjectType = NWN.Native.API.ObjectType;
using static SWLOR.Game.Server.Native.ResolveAttackRoll;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The native weapon attack roll, moved from <c>Native/ResolveAttackRoll.ResolveWeaponRoll</c>: the eligibility check, the
    /// queued ability and technique, the shot, the automatic hit of a non-creature target, and the roll against a creature,
    /// which is <see cref="ICombatCreatureAttackRollService"/>. <c>ResolveAttackRollSink</c> and the paired ranged shot call
    /// it. The body is the original with the services it reached through <c>GameServices</c> injected.
    /// </summary>
    public unsafe class CombatAttackRollService : ICombatAttackRollService
    {
        private readonly IWeaponAttackEligibilityService _weaponAttackEligibility;
        private readonly ISkillWeaponService _skillWeapon;
        private readonly ICombatQueriesService _queries;
        private readonly IMeleeTechniqueService _meleeTechnique;
        private readonly IPairedRangedTraitsService _pairedRangedTraits;
        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly ICombatCreatureAttackRollService _creatureAttackRoll;
        private readonly ICombatForceConversionStanceService _forceConversion;
        private readonly ICombatAttackWeaponService _attackWeapon;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatAttackRollService(
            IWeaponAttackEligibilityService weaponAttackEligibility,
            ISkillWeaponService skillWeapon,
            ICombatQueriesService queries,
            IMeleeTechniqueService meleeTechnique,
            IPairedRangedTraitsService pairedRangedTraits,
            IStatusEffectCombatEventService statusEffectCombatEvent,
            ICombatCreatureAttackRollService creatureAttackRoll,
            ICombatForceConversionStanceService forceConversion,
            ICombatAttackWeaponService attackWeapon,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _weaponAttackEligibility = weaponAttackEligibility;
            _skillWeapon = skillWeapon;
            _queries = queries;
            _meleeTechnique = meleeTechnique;
            _pairedRangedTraits = pairedRangedTraits;
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _creatureAttackRoll = creatureAttackRoll;
            _forceConversion = forceConversion;
            _attackWeapon = attackWeapon;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        public void ResolveWeaponRoll(void* thisPtr, void* pTarget)
        {
            ServerManager.Executor.ExecuteInScriptContext(() =>
            {

                /*
                 * Custom attack logic for SWLOR. Most default NWN logic does not apply.
                 *
                 * The following default NWN functions don't exist in this engine.
                 * - Miss on 1
                 * - Hit on 20
                 * - Parry
                 * - Coup de Grace
                 * - Sneak Attack (/Death Attack)
                 *
                 * Armor Class doesn't exist, and non-creature objects are hit automatically.
                 * Critical hits use SWLOR's weapon skill plus a small PER vs VIT bonus and StatType modifiers.
                 * Crit immunity applies as normal.
                 */

                var attacker = CNWSCreature.FromPointer(thisPtr);
                var area = attacker.GetArea();

                ProfilerPlugin.PushPerfScope("RunScript",
                    "Script", "NATIVE:OnResolveAttackRoll",
                    "Area", area.m_sTag.ToString(),
                    "ObjectType", "Creature");

                Log.Write(LogGroup.Attack, "Running OnResolveAttackRoll");
                var targetObject = CNWSObject.FromPointer(pTarget);
                if (targetObject == null)
                {
                    ProfilerPlugin.PopPerfScope();
                    return;
                }

                var attackerStats = attacker.m_pStats;

                var pCombatRound = attacker.m_pcCombatRound;

                Log.Write(LogGroup.Attack, "Attacker: " + attacker.GetFirstName().GetSimple(0) + ", defender " + targetObject.GetFirstName().GetSimple(0));

                var pAttackData = pCombatRound.GetAttack(pCombatRound.m_nCurrentAttack);
                // This API accepts WeaponAttackType, not a boolean off-hand flag.
                var weapon = _attackWeapon.GetWeapon(attacker.m_idSelf,
                    _attackWeapon.GetAttackWeapon(attacker, pCombatRound.GetWeaponAttackType()));
                // Committed ranged projectiles retain their original resolution semantics.
                if (pAttackData.m_bRangedAttack == 0 && !_weaponAttackEligibility.IsAllowed(
                        attacker.m_idSelf, weapon?.m_idSelf ?? OBJECT_INVALID, WeaponAttackPhase.Resolve))
                {
                    pAttackData.m_nAttackResult = AttackResultMiss;
                    pAttackData.m_nMissedBy = DefaultMissedBy;
                    pAttackData.m_nToHitMod = DefaultToHitMod;
                    pAttackData.m_nToHitRoll = DefaultToHitRoll;
                    ProfilerPlugin.PopPerfScope();
                    return;
                }
                _queuedWeaponAbility.BeginWeaponAttackRoll(attacker.m_idSelf);
                var weaponSkillType = weapon == null
                    ? SkillType.Invalid
                    : _skillWeapon.GetWeaponSkill(attacker.m_idSelf, weapon.m_idSelf);
                _forceConversion.PrepareForceConversionStanceAttack(attacker, targetObject, weaponSkillType);
                var abilitySkillType = _queuedWeaponAbility.TryGetQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, out var queuedAbility, attacker.m_pcCombatRound.m_nCurrentAttack)
                    ? _queries.GetAbilitySkillType(attacker.m_idSelf, queuedAbility)
                    : weaponSkillType;
                var techniqueAccuracy = _meleeTechnique.PrepareOrdinaryAttempt(
                    attacker.m_idSelf, targetObject.m_idSelf, weaponSkillType, queuedAbility != null,
                    pCombatRound.m_nCurrentAttack);
                var shot = _attackWeapon.BeginRoll(attacker.m_idSelf,
                    weapon?.m_idSelf ?? OBJECT_INVALID, targetObject.m_idSelf, pCombatRound.m_nCurrentAttack);
                shot.Ordinary = queuedAbility == null;
                if (shot.Ordinary)
                    shot.Bonuses = _pairedRangedTraits.RecordOrdinaryAttempt(attacker.m_idSelf, targetObject.m_idSelf, shot.Id);

                if (targetObject.m_nObjectType != (int)ObjectType.Creature)
                {
                    // Automatically hit non-creature targets.  Do not apply criticals.
                    Log.Write(LogGroup.Attack, "Placeable target.  Auto hit.");
                    pAttackData.m_nAttackResult = AttackResultAutomaticHit;
                    if (_queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, pCombatRound.m_nCurrentAttack))
                    {
                        _queuedWeaponAbility.ReserveQueuedWeaponAbilityAttack(
                            attacker.m_idSelf, pCombatRound.m_nCurrentAttack, weapon?.m_idSelf ?? OBJECT_INVALID);
                    }
                    else
                    {
                        _statusEffectCombatEvent.NotifyAttackAttemptStatusEffects(
                            attacker.m_idSelf,
                            weaponSkillType);
                    }
                    ProfilerPlugin.PopPerfScope();
                    return;
                }

                _creatureAttackRoll.ResolveCreatureTargetRoll(pTarget, attacker, targetObject, attackerStats, pCombatRound, pAttackData,
                    weapon, weaponSkillType, abilitySkillType, queuedAbility, techniqueAccuracy, shot);

                ProfilerPlugin.PopPerfScope();
            });
        }
    }
}
