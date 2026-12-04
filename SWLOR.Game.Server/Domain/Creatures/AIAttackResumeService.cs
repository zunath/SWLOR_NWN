using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;

namespace SWLOR.Game.Server.Domain.Creatures
{
    /// <summary>
    /// Resumes a creature's attack after a cast ends or is interrupted (part of the UsePerkFeat split,
    /// Readmes/MaintainabilityRefactorUsePerkFeatSplit.md), moved from <c>UsePerkFeat</c> unchanged. It reaches companion control,
    /// which reaches the cast through the AI, so the ability activation steps call it through a registered listener
    /// (<see cref="IAbilityAttackResumeListener"/>) and never name it.
    /// </summary>
    public class AIAttackResumeService : IAIAttackResumeService
    {
        private readonly ICompanionControlService _companionControl;
        private readonly ICompanionTargetAuthorityService _companionTargetAuthority;
        private readonly IEnmityAttackService _enmityAttack;
        private readonly IStealthService _stealth;
        private readonly IAbilityActivationStepsService _activationSteps;

        public AIAttackResumeService(
            ICompanionControlService companionControl,
            ICompanionTargetAuthorityService companionTargetAuthority,
            IEnmityAttackService enmityAttack,
            IStealthService stealth,
            IAbilityActivationStepsService activationSteps)
        {
            _companionControl = companionControl;
            _companionTargetAuthority = companionTargetAuthority;
            _enmityAttack = enmityAttack;
            _stealth = stealth;
            _activationSteps = activationSteps;
        }

        /// <summary>
        /// Gives the activation steps this service as the listener that resumes an attack. A reload runs boot handlers that rerun
        /// before it adopts the carried state, so the list is full when the first cast ends.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterAttackResume()
        {
            _activationSteps.RegisterAttackResumeListener(this);
        }

        public void ResumeAttack(uint activator, uint target, bool clearActions = true)
        {
            if (!GetIsObjectValid(activator) ||
                GetCurrentHitPoints(activator) <= 0)
            {
                return;
            }

            if (_companionControl.TryProcessPendingDefensiveReaction(activator))
                return;

            if (_companionTargetAuthority.IsRegisteredCompanion(activator) &&
                (!GetIsObjectValid(target) ||
                 _companionTargetAuthority.PeekAuthorizedTarget(activator) != target))
            {
                _companionControl.ResumeModePosition(activator);
                return;
            }

            if (!GetIsPC(activator) && !GetIsPC(GetMaster(activator)))
                target = _enmityAttack.GetHighestEnmityAttackTarget(activator);

            if (!GetIsObjectValid(target) ||
                GetCurrentHitPoints(target) <= 0 ||
                GetArea(activator) != GetArea(target))
                return;

            // Attacking ends invisibility and stealth. An activator that is hidden once its ability
            // resolves, such as from Ghost Protocol, keeps it instead of swinging again.
            if (_stealth.IsInvisible(activator) || GetActionMode(activator, ActionMode.Stealth))
                return;

            if (!GetIsPC(activator))
            {
                _enmityAttack.IssueAttackCommand(activator, target, clearActions);
                return;
            }

            AssignCommand(activator, () =>
            {
                ActionAttack(target);
            });
        }
    }
}
