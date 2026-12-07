using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The use step of a weapon ability (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md), moved
    /// from the weapon block of <c>UsePerkFeat.TryUseAbility</c> unchanged.
    /// </summary>
    public class AbilityWeaponUseService : IAbilityWeaponUseService
    {
        private readonly ICombatQueuedAbilityBonusService _combatQueuedAbilityBonus;
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly IMessagingService _messaging;
        private readonly IPlayerNameService _playerName;
        private readonly IAbilityWeaponQueueService _weaponQueue;
        private readonly ICombatAbilityActivationService _combatAbilityActivation;

        public AbilityWeaponUseService(
            ICombatQueuedAbilityBonusService combatQueuedAbilityBonus,
            IAbilityActivationStepsService activationSteps,
            IMessagingService messaging,
            IPlayerNameService playerName,
            IAbilityWeaponQueueService weaponQueue,
            ICombatAbilityActivationService combatAbilityActivation)
        {
            _combatQueuedAbilityBonus = combatQueuedAbilityBonus;
            _activationSteps = activationSteps;
            _messaging = messaging;
            _playerName = playerName;
            _weaponQueue = weaponQueue;
            _combatAbilityActivation = combatAbilityActivation;
        }

        public bool QueueReadiedWeaponAbility(uint activator, uint target, FeatType feat, Location targetLocation, AbilityDetail ability)
        {
            _combatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(activator);
            var executeQueue = ability.ActivationAction == null ||
                               ability.ActivationAction.Invoke(
                                   activator,
                                   target,
                                   ability.AbilityLevel,
                                   targetLocation);
            if (!executeQueue)
            {
                _combatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(activator);
                _combatQueuedAbilityBonus.ClearQueuedWeaponAbilityAttemptBonuses(activator);
                _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                return true;
            }

            if(ability.DisplaysActivationMessage)
                _messaging.SendMessageNearbyToPlayers(
                    activator,
                    receiver => $"{_playerName.GetDisplayName(receiver, activator)} queues {ability.Name} for the next attack.");
            _weaponQueue.QueueWeaponAbility(activator, target, ability, feat);
            _combatAbilityActivation.TrackQueuedWeaponAbilityUse(activator, ability);
            return true;
        }
    }
}
