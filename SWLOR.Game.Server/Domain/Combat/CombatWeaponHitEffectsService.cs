using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWNX;
using ObjectType = NWN.Native.API.ObjectType;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What a landed native weapon roll triggers, moved from <c>Native/DamageRollHitEffects</c>: the ordinary-hit traits of its
    /// shot, the combat point, the on-hit effects and the damage-dealt event, now or at a projectile's impact. The bodies are
    /// the originals with the services they reached through <c>GameServices</c> injected.
    /// </summary>
    public class CombatWeaponHitEffectsService : ICombatWeaponHitEffectsService
    {
        private readonly IPairedRangedTraitsService _pairedRangedTraits;
        private readonly IOrdinaryAttackTraitsService _ordinaryAttackTraits;
        private readonly ITwinPistolMasteryService _twinPistolMastery;
        private readonly ICombatPointService _point;
        private readonly ICombatResourcesService _resources;
        private readonly ICombatFeedbackService _feedback;
        private readonly ICombatCriticalHitEffectsService _criticalHitEffects;
        private readonly ICombatRecorderService _recorder;
        private readonly ICombatHitEffectsService _hitEffects;
        private readonly ICombatAttackWeaponService _attackWeapon;

        public CombatWeaponHitEffectsService(
            IPairedRangedTraitsService pairedRangedTraits,
            IOrdinaryAttackTraitsService ordinaryAttackTraits,
            ITwinPistolMasteryService twinPistolMastery,
            ICombatPointService point,
            ICombatResourcesService resources,
            ICombatFeedbackService feedback,
            ICombatCriticalHitEffectsService criticalHitEffects,
            ICombatRecorderService recorder,
            ICombatHitEffectsService hitEffects,
            ICombatAttackWeaponService attackWeapon)
        {
            _pairedRangedTraits = pairedRangedTraits;
            _ordinaryAttackTraits = ordinaryAttackTraits;
            _twinPistolMastery = twinPistolMastery;
            _point = point;
            _resources = resources;
            _feedback = feedback;
            _criticalHitEffects = criticalHitEffects;
            _recorder = recorder;
            _hitEffects = hitEffects;
            _attackWeapon = attackWeapon;
        }

        public void CompleteShot(CNWSCreature attacker, CNWSObject defender, WeaponRollShot shot,
            WeaponDamageProfile damageProfile, SkillType weaponSkillType, bool isLandedAttack, int totalDamage,
            Action<Action<int>> weaponImpactScheduler)
        {
            shot.Damage = totalDamage;
            shot.DamageType = damageProfile.DamageType;
            if (shot.Ordinary && !shot.Completed && isLandedAttack)
            {
                var attackerId = attacker.m_idSelf;
                var defenderId = defender.m_idSelf;
                var rollId = shot.Id;
                var nativeTwinPistol = weaponSkillType == SkillType.TwinPistol &&
                                       !_attackWeapon.IsSimulated(attackerId);
                void RecordOrdinaryHit(int _)
                {
                    _pairedRangedTraits.RecordOrdinaryHit(attackerId, defenderId, rollId);
                    _ordinaryAttackTraits.RecordHit(attackerId, defenderId, rollId);
                    if (nativeTwinPistol)
                        _twinPistolMastery.RecordOrdinaryHit(attackerId, defenderId, false);
                }
                if (weaponImpactScheduler == null) RecordOrdinaryHit(totalDamage);
                else weaponImpactScheduler(RecordOrdinaryHit);
            }
            shot.Completed = true;
        }

        public void ApplyLandedHitEffects(CNWSCreature attacker, CNWSObject defender, CNWSItem weapon,
            CNWSCombatAttackData pAttackData, WeaponDamageProfile damageProfile, SkillType weaponSkillType,
            int effectiveCritical, int totalDamage, Action<Action<int>> weaponImpactScheduler)
        {
            var attackerId = attacker.m_idSelf;
            var defenderId = defender.m_idSelf;
            var weaponId = weapon?.m_idSelf ?? OBJECT_INVALID;
            var creatureTarget = defender.m_nObjectType == (int)ObjectType.Creature;
            var damageableTarget = defender.m_bPlotObject == 0;
            var rolledType = damageProfile.DamageType;
            var nativeDamageApplication = weaponImpactScheduler == null;

            // A bare-handed swing with no arms item or natural weapon has no item on-hit
            // event to award its combat point, so it is credited to Unarmed here.
            if (weapon == null && pAttackData.m_bRangedAttack == 0 && creatureTarget)
                _point.RecordWeaponAttackPoint(attackerId, defenderId, OBJECT_INVALID, SkillType.Unarmed);

            void ApplyWeaponHitEffects(int rolledDamage)
            {
                if (!GetIsObjectValid(attackerId) || !GetIsObjectValid(defenderId)) return;
                using var damageDerivedHealing = _resources.BeginDamageDerivedHealing(attackerId, defenderId);
                if (creatureTarget)
                {
                    if (rolledDamage > 0)
                        _feedback.SendTemporaryHitPointDamageFeedback(attackerId, defenderId, rolledDamage);
                    _criticalHitEffects.ApplyCriticalHitEffects(attackerId, defenderId, rolledDamage, effectiveCritical, true, weaponSkillType);
                }
                if (rolledDamage > 0 && damageableTarget)
                {
                    // Native weapon damage needs a pending registration; managed projectile
                    // effects restore the captured attribution around their actual application.
                    if (nativeDamageApplication && _recorder.IsRecording)
                        _recorder.ExpectWeaponDamage(attackerId, defenderId, rolledDamage, weaponSkillType);
                    PublishDamageDealtEvent(attackerId, defenderId, weaponId, rolledDamage, weaponSkillType, rolledType);
                }
            }
            if (weaponImpactScheduler == null) ApplyWeaponHitEffects(totalDamage);
            else weaponImpactScheduler(ApplyWeaponHitEffects);
        }

        private void PublishDamageDealtEvent(uint attacker, uint defender, uint weapon, int damage, SkillType skillType, CombatDamageType damageType)
        {
            _hitEffects.ApplyDamageDealtEffects(attacker, defender, damage, skillType, damageType);

            EventsPlugin.PushEventData("DEFENDER", ObjectToString(defender));
            EventsPlugin.PushEventData("WEAPON", ObjectToString(weapon));
            EventsPlugin.PushEventData("DAMAGE", damage.ToString());
            EventsPlugin.PushEventData("DAMAGE_TYPE", ((int)damageType).ToString());

            EventsPlugin.SignalEvent("SWLOR_ON_DAMAGE", attacker);
        }
    }
}
