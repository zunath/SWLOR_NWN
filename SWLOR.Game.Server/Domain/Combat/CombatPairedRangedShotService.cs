using System.Collections.Generic;
using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The companion pistol's shot, moved from <c>Native/PairedRangedAttackCycle.ResolveCompanion</c>, and the application of
    /// an ordinary ranged result with the same native mitigation stages as its launcher (<c>Native/ResolvedCombatDamage.Apply</c>,
    /// now <see cref="ApplyResolvedDamage"/>). The bodies are the originals with the services they reached through
    /// <c>GameServices</c> injected.
    /// </summary>
    public unsafe class CombatPairedRangedShotService : ICombatPairedRangedShotService
    {
        private readonly ICombatAttackRollService _attackRoll;
        private readonly ICombatWeaponDamageRollService _weaponDamageRoll;
        private readonly ILeadershipWeaponHitRecording _abilityAura;
        private readonly ILootService _loot;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatPointService _combatPoint;
        private readonly ITwinPistolMasteryService _twinPistolMastery;
        private readonly ICombatPairedRangedPresentationService _pairedRangedPresentation;
        private readonly ICombatAttackWeaponService _attackWeapon;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatPairedRangedShotService(
            ICombatAttackRollService attackRoll,
            ICombatWeaponDamageRollService weaponDamageRoll,
            ILeadershipWeaponHitRecording abilityAura,
            ILootService loot,
            ICombatRecorderService combatRecorder,
            ICombatPointService combatPoint,
            ITwinPistolMasteryService twinPistolMastery,
            ICombatPairedRangedPresentationService pairedRangedPresentation,
            ICombatAttackWeaponService attackWeapon,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _attackRoll = attackRoll;
            _weaponDamageRoll = weaponDamageRoll;
            _abilityAura = abilityAura;
            _loot = loot;
            _combatRecorder = combatRecorder;
            _combatPoint = combatPoint;
            _twinPistolMastery = twinPistolMastery;
            _pairedRangedPresentation = pairedRangedPresentation;
            _attackWeapon = attackWeapon;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        public void ResolveCompanion(CNWSCreature creature, CNWSObject target, WeaponShotProfile profile)
        {
            var actor = creature.m_idSelf;
            var round = creature.m_pcCombatRound;
            var data = round.GetAttack(round.m_nCurrentAttack);
            var original = WeaponAttackAnimation.Roll.Read(data);
            var threat = data.m_bCriticalThreat;
            var threatRoll = data.m_nThreatRoll;
            var toHitRoll = data.m_nToHitRoll;
            var toHitModifier = data.m_nToHitMod;
            var missedBy = data.m_nMissedBy;
            using var selectedWeapon = _attackWeapon.SelectProfile(actor, profile);
            try
            {
                data.m_bRangedAttack = 1;
                data.m_nWeaponAttackType = 1;
                data.m_nAttackResult = 4;
                data.m_bCriticalThreat = 0;
                data.m_nThreatRoll = 0;
                for (var index = 0; index < 32; index++) data.m_nDamage[index] = 0;
                _attackRoll.ResolveWeaponRoll((void*)creature.Pointer, (void*)target.Pointer);
                var landed = ResolveAttackRoll.IsSuccessfulAttackResult(data.m_nAttackResult);
                _pairedRangedPresentation.OnCompanionLaunch(actor, target.m_idSelf, landed);
                if (!landed) return;
                var queued = _queuedWeaponAbility.HasQueuedWeaponAbility(actor, SkillType.TwinPistol, round.m_nCurrentAttack);
                var impactActions = new List<Action<int>>();
                var convertedDamage = new List<Action>();
                Func<int> resolveDamageTaken = null;
                _weaponDamageRoll.ResolveWeaponDamage((void*)creature.m_pStats.Pointer, (void*)target.Pointer, 0,
                    data.m_nAttackResult == 3 ? 1 : 0, convertedDamageScheduler: convertedDamage.Add,
                    weaponImpactScheduler: impactActions.Add,
                    damageTakenResolverCapture: resolution => resolveDamageTaken = resolution);
                var targetId = target.m_idSelf;
                var weaponId = profile.Weapon;
                var launchArea = GetArea(actor);
                var travel = PairedRangedPresentation.FlightSeconds(GetDistanceBetween(actor, targetId));
                if (queued)
                {
                    var applyQueuedHit = UsePerkFeat.CaptureQueuedWeaponAbilityHit(actor, targetId, weaponId, () =>
                    {
                        _abilityAura.RecordLeadershipWeaponHit(actor, targetId);
                        _loot.RecordWeaponHitFindBonuses(actor, targetId);
                    });
                    if (applyQueuedHit != null)
                        AssignCommand(GetModule(), () => DelayCommand(travel, applyQueuedHit));
                    return;
                }
                var shot = _attackWeapon.GetRoll(actor, target.m_idSelf, round.m_nCurrentAttack);
                if (shot != null && (shot.Damage > 0 || impactActions.Count > 0 || convertedDamage.Count > 0))
                {
                    var damage = shot.Damage;
                    var damageType = shot.DamageType;
                    var skill = profile.Skill;
                    var attribution = _combatRecorder.CaptureAttackAttribution(actor);
                    AssignCommand(GetModule(), () => DelayCommand(travel, () =>
                    {
                        // Area-exit cleanup cannot cancel a shot already in flight, so both sides must still be where it launched.
                        if (!GetIsObjectValid(actor) || !GetIsObjectValid(targetId) || GetIsDead(targetId) ||
                            GetArea(actor) != launchArea || GetArea(targetId) != launchArea) return;
                        using var recorderScope = _combatRecorder.BeginAttribution(attribution);
                        var resolvedDamage = resolveDamageTaken?.Invoke() ?? damage;
                        shot.Damage = resolvedDamage;
                        _combatPoint.RecordWeaponAttackPoint(actor, targetId, weaponId, skill);
                        _abilityAura.RecordLeadershipWeaponHit(actor, targetId);
                        _loot.RecordWeaponHitFindBonuses(actor, targetId);
                        _twinPistolMastery.RecordOrdinaryHit(actor, targetId, true);
                        foreach (var applyImpact in impactActions) applyImpact(resolvedDamage);
                        ApplyResolvedDamage(actor, targetId, resolvedDamage, damageType);
                        foreach (var applyConvertedDamage in convertedDamage) applyConvertedDamage();
                    }));
                }
            }
            finally
            {
                original.Write(data);
                data.m_bCriticalThreat = threat;
                data.m_nThreatRoll = threatRoll;
                data.m_nToHitRoll = toHitRoll;
                data.m_nToHitMod = toHitModifier;
                data.m_nMissedBy = missedBy;
            }
        }

        private void ApplyResolvedDamage(uint source, uint target, int damage, CombatDamageType damageType)
        {
            if (damage <= 0 || !GetIsObjectValid(target)) return;
            var attribution = _combatRecorder.CaptureScope();
            AssignCommand(source, () =>
            {
                if (!GetIsObjectValid(target) || GetIsDead(target)) return;
                using var recorderScope = _combatRecorder.BeginAttribution(attribution);
                // Match NWNX Damage::DealDamage's final combat-effect payload. The ordinary
                // resolver has already applied immunity, resistance, reduction and Guard.
                // Borrow the VM-owned effect; its managed owner retains destruction responsibility.
                var effect = EffectDamage(damage, damageType.GetNWScriptDamageType());
                if (damageType.IsPhysicalDamageType())
                {
                    var nativeEffect = CGameEffect.FromPointer((void*)effect.Handle);
                    nativeEffect.SetNumIntegers(39);
                    for (var index = 0; index < 32; index++) nativeEffect.SetInteger(index, -1);
                    nativeEffect.SetInteger(12, damage);
                    nativeEffect.SetInteger(33, 1000);
                    nativeEffect.SetInteger(36, 1);
                    nativeEffect.SetInteger(37, 1);
                }
                // Elemental attack data receives native immunity/resistance after the custom
                // resolver. Its normal typed effect retains that final stage exactly once.
                ApplyEffectToObject(DurationType.Instant, effect, target);
            });
        }
    }
}
