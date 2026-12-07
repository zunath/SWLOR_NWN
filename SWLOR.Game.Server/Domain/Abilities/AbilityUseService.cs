using NWNXLib = NWN.Native.API.NWNXLib;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The use entry of an ability (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md): the checks,
    /// the hostile ability delay hold and the hand-over to the weapon queue or the cast, moved from <c>UsePerkFeat.TryUseAbility</c>,
    /// <c>HoldForHostileAbilityDelay</c> and <c>ResolveAbilityTarget</c> unchanged; and the automatic-targeting cast of a quick cast
    /// alias, moved from <c>QuickCastService.TryCast</c> unchanged, because the use entry's checks reach the services that hold the
    /// quick cast service (supply rule 2). Calls into the native engine and the use entry sit behind one-line <c>protected virtual</c>
    /// methods whose bodies are the original calls.
    /// </summary>
    public class AbilityUseService : IAbilityUseService
    {
        private const string HeldHostileAbilityPressName = "HELD_HOSTILE_ABILITY_PRESS";

        private readonly IAbilityCatalog _abilityCatalog;
        private readonly IPerkService _perk;
        private readonly IAbilityActivationService _abilityActivation;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IMessagingService _messaging;
        private readonly IPlayerNameService _playerName;
        private readonly IAbilityWeaponUseService _weaponUse;
        private readonly IAbilityCastStartService _castStart;
        private readonly IQuickCastService _quickCast;

        public AbilityUseService(
            IAbilityCatalog abilityCatalog,
            IPerkService perk,
            IAbilityActivationService abilityActivation,
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            IMessagingService messaging,
            IPlayerNameService playerName,
            IAbilityWeaponUseService weaponUse,
            IAbilityCastStartService castStart,
            IQuickCastService quickCast)
        {
            _abilityCatalog = abilityCatalog;
            _perk = perk;
            _abilityActivation = abilityActivation;
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _messaging = messaging;
            _playerName = playerName;
            _weaponUse = weaponUse;
            _castStart = castStart;
            _quickCast = quickCast;
        }

        private (uint Target, Location TargetLocation) ResolveAbilityTarget(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!ability.UsesActiveAttackTarget)
                return (target, targetLocation);

            var attackTarget = GetAttackTarget(activator);
            if (!GetIsObjectValid(attackTarget))
                return (OBJECT_INVALID, targetLocation);

            return (attackTarget, GetLocation(attackTarget));
        }

        public bool TryUseAbility(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            bool skipNativeEvent = false)
        {
            if (!_abilityCatalog.IsFeatRegistered(feat))
                return false;

            var ability = _abilityCatalog.GetAbilityDetail(feat);
            if (skipNativeEvent)
                EventsPlugin.SkipEvent();

            (target, targetLocation) = ResolveAbilityTarget(
                activator,
                target,
                targetLocation,
                ability);

            // Creature cannot use the feat.
            var effectivePerkLevel =
                ability.EffectiveLevelPerkType == PerkType.Invalid
                    ? 1 // If there's not an associated perk, default level to 1.
                    : _perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);

            // Weapon abilities are queued for the next time the activator's attack lands on an enemy.
            if (ability.ActivationType == AbilityActivationType.Weapon)
            {
                if (_abilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    return _weaponUse.QueueReadiedWeaponAbility(activator, target, feat, targetLocation, ability);
                }
            }
            // All other abilities are funneled through the same process.
            else
            {
                if (_abilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    if (GetIsObjectValid(target) && target != activator)
                    {
                        if (ability.DisplaysActivationMessage)
                            _messaging.SendMessageNearbyToPlayers(
                                activator,
                                receiver => $"{_playerName.GetDisplayName(receiver, activator)} readies {ability.Name} on {_playerName.GetDisplayName(receiver, target)}.");
                    }
                    else
                    {
                        if (ability.DisplaysActivationMessage)
                            _messaging.SendMessageNearbyToPlayers(
                                activator,
                                receiver => $"{_playerName.GetDisplayName(receiver, activator)} readies {ability.Name}.");
                    }

                    _castStart.ActivateAbility(activator, target, feat, ability, targetLocation);
                    return true;
                }
            }

            if (_combatRecorder.IsRecording)
                _combatRecordAbility.RecordAbilityDenied(activator, target, ability, feat, _abilityActivation.GetLastActivationDenialReason(), false);
            return false;
        }

        /// <summary>
        /// Holds a hostile ability used during the shared hostile ability delay and uses it when the
        /// delay ends, so a quick second press isn't refused. A later press replaces the held one, which
        /// is checked again when it is used. A hostile ability used outside the delay starts it.
        /// </summary>
        /// <returns>true if the ability is held, false if it can be used now.</returns>
        private bool HoldForHostileAbilityDelay(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!ability.IsHostileAbility)
                return false;

            // Every hostile press replaces a held one, including one whose delay ended a moment
            // before its timer ran.
            var press = GetLocalInt(activator, HeldHostileAbilityPressName) + 1;
            SetLocalInt(activator, HeldHostileAbilityPressName, press);

            var remaining = HostileAbilityDelay.GetRemainingSeconds(activator);
            if (remaining <= 0f)
            {
                HostileAbilityDelay.Start(activator);
                return false;
            }

            AssignCommand(activator, () => DelayCommand(remaining, () =>
            {
                if (GetLocalInt(activator, HeldHostileAbilityPressName) == press)
                    TryUseAbility(activator, target, feat, targetLocation);
            }));
            return true;
        }

        public bool TryCast(uint player, FeatType alias, out string error)
        {
            var settings = _quickCast.GetSettings(player);
            if (settings == null || !QuickCastFeatMap.IsAlias(alias))
            {
                error = "Automatic targeting is only available for your player character's abilities.";
                return false;
            }
            var feat = _quickCast.GetOriginalFeat(alias);
            if (!_abilityCatalog.IsFeatRegistered(feat) || !_quickCast.KnowsFeat(player, feat))
            {
                error = "You do not know this ability.";
                return false;
            }
            var ability = _abilityCatalog.GetAbilityDetail(feat);
            var type = ability.IsHostileAbility ? QuickCastTargetType.CurrentEnemy : QuickCastTargetType.Self;
            if (!_quickCast.IsEnabled(settings, type) || !QuickCastPolicy.IsEligible(ability, type))
            {
                error = "Automatic targeting is disabled for this ability. Check Settings > Targeting.";
                return false;
            }

            if (HasCastingBlockingEffect(player))
            {
                error = "You cannot use an ability while incapacitated.";
                return false;
            }

            var target = player;
            if (type == QuickCastTargetType.CurrentEnemy)
            {
                // Includes the attack resumed after a previous ability, before the engine restores the
                // native attack target at the start of its next round.
                target = GetQueuedAttackTarget(player);
                if (!GetIsObjectValid(target) || target == player || GetIsDead(target) || GetCurrentHitPoints(target) <= 0 ||
                    GetArea(target) != GetArea(player) || !GetIsReactionTypeHostile(target, player))
                {
                    error = "Attack a living enemy first to use current-enemy targeting.";
                    return false;
                }
            }
            error = string.Empty;
            return UseAbility(player, target, feat);
        }

        /// <summary>Reads the creature's applied effects from the native engine.</summary>
        protected virtual bool HasCastingBlockingEffect(uint player)
        {
            var creature = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(player).AsNWSCreature();
            foreach (var effect in creature.m_appliedEffects)
            {
                if (QuickCastPolicy.BlocksCasting((EffectTypeScript)effect.GetScriptEffectType(1)))
                    return true;
            }

            return false;
        }

        /// <summary>Reads the queued attack from the native engine.</summary>
        protected virtual uint GetQueuedAttackTarget(uint player) => ActionInterruption.GetQueuedAttackTarget(player);

        /// <summary>Starts the ability through the use entry.</summary>
        protected virtual bool UseAbility(uint player, uint target, FeatType feat) =>
            TryUseAbility(player, target, feat, GetLocation(target));
    }
}
