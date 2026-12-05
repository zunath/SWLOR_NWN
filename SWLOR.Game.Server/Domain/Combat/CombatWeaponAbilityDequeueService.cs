using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Removes a creature's queued weapon ability and tells the creature and nearby players (part of the UsePerkFeat split,
    /// Readmes/MaintainabilityRefactorUsePerkFeatSplit.md), moved from <c>UsePerkFeat</c> unchanged.
    /// </summary>
    public class CombatWeaponAbilityDequeueService : ICombatWeaponAbilityDequeueService
    {
        private readonly IAbilityCatalog _abilityCatalog;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;
        private readonly IMessagingService _messaging;
        private readonly IPlayerNameService _playerName;
        private readonly IPlayerFeedbackService _playerFeedback;

        public CombatWeaponAbilityDequeueService(
            IAbilityCatalog abilityCatalog,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility,
            IMessagingService messaging,
            IPlayerNameService playerName,
            IPlayerFeedbackService playerFeedback)
        {
            _abilityCatalog = abilityCatalog;
            _queuedWeaponAbility = queuedWeaponAbility;
            _messaging = messaging;
            _playerName = playerName;
            _playerFeedback = playerFeedback;
        }

        public void DequeueWeaponAbility(uint target, bool sendMessage = true, string expectedAbilityId = null)
        {
            var abilityId = GetLocalString(target, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId))
                return;

            if (!string.IsNullOrWhiteSpace(expectedAbilityId) && abilityId != expectedAbilityId)
                return;

            var featId = GetLocalInt(target, ActiveAbilityFeatIdName);
            if (featId == 0)
            {
                _queuedWeaponAbility.ClearQueuedAbility(target);
                return;
            }

            var featType = (FeatType)featId;
            if (!_abilityCatalog.IsFeatRegistered(featType))
            {
                _queuedWeaponAbility.ClearQueuedAbility(target);
                return;
            }

            var abilityDetail = _abilityCatalog.GetAbilityDetail(featType);
            _queuedWeaponAbility.ClearQueuedAbility(target);

            // Readiness changes inform the actor and nearby players. The nearby helper includes the actor once.
            if (sendMessage)
                _messaging.SendMessageNearbyToPlayers(
                    target,
                    receiver => $"{_playerName.GetDisplayName(receiver, target)} no longer has weapon ability {abilityDetail.Name} readied.");
            else
                _playerFeedback.SendDiagnosticToPlayer(target, $"Your weapon ability {abilityDetail.Name} is no longer queued.");
        }
    }
}
