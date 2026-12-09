using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The queued weapon ability of a creature (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat</c> unchanged: the creature locals that name it, the queries the attack parts read per swing,
    /// the attack roll reservation, the clearing, the feedback it hides and the handlers that clear it. The attack parts read it
    /// here because Combat cannot name content; <c>DeathService</c> clears it through <see cref="IQueuedWeaponAbilityClearing"/>.
    /// </summary>
    public class CombatQueuedWeaponAbilityService : ICombatQueuedWeaponAbilityService
    {
        // Variable names for queued abilities.
        public const string ActiveAbilityIdName = "ACTIVE_ABILITY_ID";
        public const string ActiveAbilityFeatIdName = "ACTIVE_ABILITY_FEAT_ID";
        public const string ActiveAbilityEffectivePerkLevelName = "ACTIVE_ABILITY_EFFECTIVE_PERK_LEVEL";
        public const string ActiveAbilityWeaponIneffectiveFeedbackSuppressedName = "ACTIVE_ABILITY_WEAPON_INEFFECTIVE_FEEDBACK_SUPPRESSED";
        public const string ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName = "ACTIVE_ABILITY_WEAPON_INEFFECTIVE_FEEDBACK_WAS_HIDDEN";

        // The parts that resolve a captured hit. The hit part is an Abilities service, so it registers itself from a boot handler
        // and a reload rebuilds the list the same way.
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<IQueuedWeaponAbilityHitListener> _hitListeners = new();

        private readonly IAbilityImpactState _impactState;
        private readonly IAbilityCatalog _abilityCatalog;
        private readonly IPerkService _perk;
        private readonly IPerkGrantedFeatService _perkGrantedFeat;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;
        private readonly IQueuedAttackAnimationService _queuedAttackAnimation;
        private readonly ICombatQueuedAbilityBonusService _combatQueuedAbilityBonus;
        private readonly ICombatResourcesService _combatResources;
        private readonly IWeaponDamageService _weaponDamage;

        public CombatQueuedWeaponAbilityService(
            IAbilityImpactState impactState,
            IAbilityCatalog abilityCatalog,
            IPerkService perk,
            IPerkGrantedFeatService perkGrantedFeat,
            ITwinPistolEquipmentService twinPistolEquipment,
            IQueuedAttackAnimationService queuedAttackAnimation,
            ICombatQueuedAbilityBonusService combatQueuedAbilityBonus,
            ICombatResourcesService combatResources,
            IWeaponDamageService weaponDamage)
        {
            _impactState = impactState;
            _abilityCatalog = abilityCatalog;
            _perk = perk;
            _perkGrantedFeat = perkGrantedFeat;
            _twinPistolEquipment = twinPistolEquipment;
            _queuedAttackAnimation = queuedAttackAnimation;
            _combatQueuedAbilityBonus = combatQueuedAbilityBonus;
            _combatResources = combatResources;
            _weaponDamage = weaponDamage;
        }

        /// <summary>
        /// Returns true if the given weapon-activated ability is currently queued on the
        /// creature, waiting for its next landed hit.
        /// </summary>
        public bool IsWeaponAbilityQueued(uint creature, FeatType feat)
        {
            return GetLocalInt(creature, ActiveAbilityFeatIdName) == (int)feat;
        }

        public bool HasQueuedWeaponAbility(uint activator)
        {
            return TryGetQueuedWeaponAbility(activator, out _);
        }

        public bool HasQueuedWeaponAbility(uint activator, SkillType weaponSkillType, int? attackIndex = null)
        {
            return TryGetQueuedWeaponAbility(activator, weaponSkillType, out _, attackIndex);
        }

        public bool TryGetQueuedWeaponAbility(
            uint activator,
            SkillType weaponSkillType,
            out AbilityDetail ability,
            int? attackIndex = null)
        {
            if (!TryGetQueuedWeaponAbility(activator, out ability) ||
                !CombatRules.CanWeaponSkillTriggerAbility(weaponSkillType, ability.SkillType) ||
                (attackIndex.HasValue && _impactState.TryGetQueuedWeaponAttack(activator, out var reservation) &&
                 (!reservation.IsCurrentAttack || reservation.AttackIndex != attackIndex.Value)))
            {
                ability = null;
                return false;
            }

            return true;
        }

        // Native damage for the whole batch resolves before the first item_on_hit script.
        // Only the first landed roll may replace its auto-attack with the queued ability.
        public void ReserveQueuedWeaponAbilityAttack(uint activator, int attackIndex, uint weapon)
        {
            // Cross-trained abilities retain the real main-hand launcher even when
            // the companion supplies the first landed roll. Freeze it before flight.
            var paired = _twinPistolEquipment.IsActivePair(activator);
            var damageWeapon = paired ? GetItemInSlot(InventorySlot.RightHand, activator) : weapon;
            _impactState.TryAddQueuedWeaponAttack(activator, new AbilityQueuedWeaponAttack
            {
                AttackIndex = attackIndex,
                Weapon = weapon,
                Projectile = GetAttackProjectile(activator, weapon),
                TriggeringWeaponDamage = paired ? _weaponDamage.GetEffectiveDMG(activator, damageWeapon) : null,
                TriggeringWeaponDamageType = paired ? WeaponDamageService.GetDamageType(damageWeapon) : null,
            });
        }

        private uint GetAttackProjectile(uint activator, uint weapon)
        {
            if (!GetIsObjectValid(weapon))
                return OBJECT_INVALID;

            // The engine delivers ranged item_on_hit through ammunition. Capture the equipped
            // stack now so the callback still matches when firing consumes its final round.
            var ammoType = Get2DAString("baseitems", "AmmunitionType", (int)GetBaseItemType(weapon));
            var slot = ammoType switch
            {
                "1" => InventorySlot.Arrows,
                "2" => InventorySlot.Bolts,
                "3" => InventorySlot.Bullets,
                _ => InventorySlot.Invalid
            };
            return slot == InventorySlot.Invalid ? OBJECT_INVALID : GetItemInSlot(slot, activator);
        }

        public void BeginWeaponAttackRoll(uint activator)
        {
            // NWN can request damage twice for one roll (including a zero-damage ability
            // replacement). Keep that roll reserved until the next attack actually starts.
            // This also prevents reusing the reservation when a new round resets its index.
            if (_impactState.TryGetQueuedWeaponAttack(activator, out var reservation))
                reservation.IsCurrentAttack = false;
        }

        public void RegisterQueuedWeaponAbilityHitListener(IQueuedWeaponAbilityHitListener listener)
        {
            if (!_hitListeners.Contains(listener))
                _hitListeners.Add(listener);
        }

        private void RequireHitListeners()
        {
            if (_hitListeners.Count == 0)
                throw new InvalidOperationException("No queued weapon ability hit listener is registered with the queued weapon ability.");
        }

        /// <summary>Captures one launched replacement without allowing its arrival to consume a later queue.</summary>
        public Action CaptureQueuedWeaponAbilityHit(uint activator, uint target, uint item, Action beforeImpact = null)
        {
            if (!GetIsObjectValid(activator) ||
                !_impactState.TryGetQueuedWeaponAttack(activator, out var reservation)) return null;
            var abilityId = GetLocalString(activator, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId)) return null;
            var launchArea = GetArea(activator);
            return () =>
            {
                if (!_impactState.TryGetQueuedWeaponAttack(activator, out var currentReservation) ||
                    !ReferenceEquals(currentReservation, reservation)) return;
                if (!GetIsObjectValid(activator))
                {
                    _impactState.RemoveQueuedWeaponAttack(activator);
                    return;
                }
                if (GetLocalString(activator, ActiveAbilityIdName) != abilityId) return;
                if (GetIsDead(activator) || GetCurrentHitPoints(activator) <= 0 || GetArea(activator) != launchArea ||
                    !GetIsObjectValid(target) || GetIsDead(target) || GetArea(target) != launchArea)
                {
                    // The readied ability remains available after a discarded projectile,
                    // but its old launcher must not reserve every later attack.
                    _impactState.RemoveQueuedWeaponAttack(activator);
                    return;
                }
                RequireHitListeners();
                foreach (var listener in _hitListeners)
                    listener.ResolveQueuedWeaponAbilityHitCore(activator, target, item, abilityId, reservation, beforeImpact);
            };
        }

        /// <summary>The state teardown at the end of a queued weapon ability's hit, whether or not the impact ran.</summary>
        public void CompleteQueuedWeaponAbilityHit(uint activator, AbilityDetail abilityDetail)
        {
            _combatResources.CompleteAbilityStaminaCostContext(activator, abilityDetail);
            _impactState.RemoveQueuedWeaponAttack(activator);
            _impactState.RemoveQueuedWeaponTraits(activator);
            _queuedAttackAnimation.Stop(activator);
            DeleteLocalString(activator, ActiveAbilityIdName);
            DeleteLocalInt(activator, ActiveAbilityFeatIdName);
            DeleteLocalInt(activator, ActiveAbilityEffectivePerkLevelName);
            DelayCommand(0.2f, () => RestoreQueuedAbilityFeedbackIfNoQueuedAbility(activator));
        }

        public bool TryGetQueuedWeaponAbility(uint activator, out AbilityDetail ability)
        {
            if (!GetIsObjectValid(activator))
            {
                ability = null;
                return false;
            }

            var abilityId = GetLocalString(activator, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId))
            {
                ability = null;
                return false;
            }

            var activeWeaponAbility = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!_abilityCatalog.IsFeatRegistered(activeWeaponAbility))
            {
                ClearQueuedAbility(activator);
                ability = null;
                return false;
            }

            ability = _abilityCatalog.GetAbilityDetail(activeWeaponAbility);
            if (ability.ActivationType == AbilityActivationType.Weapon &&
                IsQueuedWeaponAbilityStillAvailable(activator, activeWeaponAbility, ability))
            {
                return true;
            }

            ClearQueuedAbility(activator);
            ability = null;
            return false;
        }

        private bool IsQueuedWeaponAbilityStillAvailable(
            uint activator,
            FeatType feat,
            AbilityDetail ability)
        {
            if (!GetHasFeat(feat, activator))
                return false;

            var effectivePerkLevel =
                ability.EffectiveLevelPerkType == PerkType.Invalid
                    ? 1
                    : _perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);
            if (effectivePerkLevel <= 0 || ability.AbilityLevel > effectivePerkLevel)
                return false;

            return !_perkGrantedFeat.ShouldEnforceActiveAbilityFeatReplacement(
                       activator,
                       ability.EffectiveLevelPerkType) ||
                   _perkGrantedFeat.IsCurrentActiveAbilityFeat(
                       feat,
                       ability.EffectiveLevelPerkType,
                       effectivePerkLevel);
        }

        /// <summary>
        /// Whenever a player enters the server, any temporary variables related to ability execution
        /// will be removed from their PC.
        /// </summary>
        /// <summary>
        /// A creature destroyed before its queued weapon ability lands never reaches ClearQueuedAbility, and its
        /// object ID may be reused; drop its queued trait snapshot and reservation without touching the object.
        /// </summary>
        [NWNEventHandler(ScriptName.OnObjectDestroyed)]
        public void ForgetDestroyedQueuedWeaponAbility()
        {
            var creature = OBJECT_SELF;
            _impactState.RemoveQueuedWeaponTraits(creature);
            _impactState.RemoveQueuedWeaponAttack(creature);
        }

        [PlayerSession(PlayerReload.Restore,
            "A queued weapon ability's managed half (with the ability's callbacks) goes with the old build, so its engine half is cleared as a login clears it.",
            Step = nameof(ClearTemporaryQueuedVariablesFor))]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void ClearTemporaryQueuedVariables()
        {
            ClearTemporaryQueuedVariablesFor(GetEnteringObject());
        }

        /// <summary>
        /// The work of <see cref="ClearTemporaryQueuedVariables"/> for <paramref name="player"/>: the login's handler, and a hot reload's restore step for a player who stays online.
        /// </summary>
        public void ClearTemporaryQueuedVariablesFor(uint player)
        {

            ClearQueuedAbility(player);
        }

        /// <summary>
        /// Whenever a player starts resting, clear any queued abilities.
        /// </summary>
        [NWNEventHandler(ScriptName.OnRestStarted)]
        public void ClearTemporaryQueuedVariablesOnRest()
        {
            ClearQueuedAbility(OBJECT_SELF);
        }

        /// <summary>
        /// Whenever a player equips an item, clear any queued abilities.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSWLORItemEquipValidBefore)]
        [NWNEventHandler(ScriptName.OnItemUnequipBefore)]
        public void ClearTemporaryQueuedVariablesOnEquip()
        {
            ClearQueuedAbility(OBJECT_SELF);
        }

        /// <summary>
        /// Clears queued ability state and animation replacements, including after death.
        /// </summary>
        /// <param name="player">The player to clear</param>
        public void ClearQueuedAbility(uint player)
        {
            _impactState.RemoveQueuedWeaponAttack(player);
            _impactState.RemoveQueuedWeaponTraits(player);
            _queuedAttackAnimation.Stop(player);
            _combatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(player);
            _combatQueuedAbilityBonus.ClearQueuedWeaponAbilityAttemptBonuses(player);
            var featType = (FeatType)GetLocalInt(player, ActiveAbilityFeatIdName);
            if (_abilityCatalog.IsFeatRegistered(featType))
            {
                _combatResources.CompleteAbilityStaminaCostContext(player, _abilityCatalog.GetAbilityDetail(featType));
            }

            RestoreQueuedAbilityFeedback(player);
            DeleteLocalString(player, ActiveAbilityIdName);
            DeleteLocalInt(player, ActiveAbilityFeatIdName);
            DeleteLocalInt(player, ActiveAbilityEffectivePerkLevelName);
        }

        public void SuppressQueuedAbilityFeedback(uint player)
        {
            if (!GetIsPC(player))
                return;

            var wasHidden = FeedbackPlugin.GetFeedbackMessageHidden(FeedbackMessageTypes.CombatWeaponNotEffective, player);
            SetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackSuppressedName, 1);
            SetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName, wasHidden ? 1 : 0);
            FeedbackPlugin.SetFeedbackMessageHidden(FeedbackMessageTypes.CombatWeaponNotEffective, true, player);
        }

        public void RestoreQueuedAbilityFeedback(uint player)
        {
            if (!GetIsPC(player))
                return;

            if (GetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackSuppressedName) == 0)
                return;

            var wasHidden = GetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName) != 0;
            FeedbackPlugin.SetFeedbackMessageHidden(FeedbackMessageTypes.CombatWeaponNotEffective, wasHidden, player);
            DeleteLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackSuppressedName);
            DeleteLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName);
        }

        public void RestoreQueuedAbilityFeedbackIfNoQueuedAbility(uint player)
        {
            if (!string.IsNullOrWhiteSpace(GetLocalString(player, ActiveAbilityIdName)))
                return;

            RestoreQueuedAbilityFeedback(player);
        }
    }
}
