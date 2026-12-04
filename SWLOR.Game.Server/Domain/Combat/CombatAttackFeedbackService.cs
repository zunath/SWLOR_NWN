using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using static SWLOR.Game.Server.Native.ResolveAttackRoll;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The combat log of a native weapon roll, moved from <c>Native/AttackRollFeedback</c>: the attack message each side sees,
    /// and the deflection message. The bodies are the originals with the services they reached through <c>GameServices</c>
    /// injected.
    /// </summary>
    public class CombatAttackFeedbackService : ICombatAttackFeedbackService
    {
        private readonly ICombatFeedbackService _feedback;
        private readonly IPlayerNameService _playerName;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatAttackFeedbackService(
            ICombatFeedbackService feedback,
            IPlayerNameService playerName,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _feedback = feedback;
            _playerName = playerName;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        public void SendAttackFeedback(CNWSCreature attacker, CNWSCreature defender,
            CNWSCombatAttackData pAttackData, int hitRate, SkillType weaponSkillType, DeflectionSource deflectionSource)
        {
            Log.Write(LogGroup.Attack, $"Building combat log message");
            var attackerMessage = BuildAttackFeedbackMessage(
                attacker.m_idSelf,
                attacker,
                defender,
                pAttackData.m_nAttackResult,
                hitRate,
                weaponSkillType,
                deflectionSource);
            var defenderMessage = BuildAttackFeedbackMessage(
                defender.m_idSelf,
                attacker,
                defender,
                pAttackData.m_nAttackResult,
                hitRate,
                weaponSkillType,
                deflectionSource);
            attacker.SendFeedbackString(new CExoString(attackerMessage));
            defender.SendFeedbackString(new CExoString(defenderMessage));
        }

        private string BuildAttackFeedbackMessage(
            uint observer,
            CNWSCreature attacker,
            CNWSCreature defender,
            int attackResultType,
            int hitRate,
            SkillType weaponSkillType,
            DeflectionSource deflectionSource)
        {
            if (IsSuccessfulAttackResult(attackResultType) &&
                _queuedWeaponAbility.TryGetQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, out var queuedAbility, attacker.m_pcCombatRound.m_nCurrentAttack))
            {
                return _feedback.BuildAbilityCombatLogMessage(
                    observer,
                    attacker.m_idSelf,
                    defender.m_idSelf,
                    queuedAbility.Name,
                    attackResultType,
                    hitRate);
            }

            return _feedback.BuildCombatLogMessageNative(
                observer,
                attacker,
                defender,
                attackResultType,
                hitRate,
                deflectionSource);
        }

        public string BuildDeflectionFeedback(uint observer, CNWSCreature attacker, CNWSCreature defender, string deflectionName)
        {
            var attackerName = _playerName.GetColoredDisplayName(observer, attacker.m_idSelf);
            var defenderName = _playerName.GetColoredDisplayName(observer, defender.m_idSelf);

            return ColorToken.Combat($"{defenderName}'s {deflectionName} negates {attackerName}'s attack.");
        }
    }
}
