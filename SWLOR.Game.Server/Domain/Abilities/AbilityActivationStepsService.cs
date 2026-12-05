using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The steps every ability activation shares (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat</c> unchanged: the active cast bookkeeping, the delayed impact and resume checks, the stealth
    /// break, the requirement effects and the activation targeting telegraphs. It also holds the attack resume listener: the
    /// Creatures attack resume part registers itself from a boot handler, and <see cref="ResumeAttack"/> calls it, so this part
    /// names no Creatures type.
    /// </summary>
    public class AbilityActivationStepsService : IAbilityActivationStepsService
    {
        // The listener told to resume a creature's attack. It is a service instance, so a reload rebuilds the list through the
        // boot handler that registers it.
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<IAbilityAttackResumeListener> _attackResumeListeners = new();

        private readonly ICombatActivityService _combatActivity;
        private readonly ICombatQueuedAbilityBonusService _combatQueuedAbilityBonus;
        private readonly IAbilityImpactState _impactState;
        private readonly ITelegraphService _telegraph;
        private readonly ICompanionTargetQuery _companionTargetAuthority;
        private readonly IEnmityAttackService _enmityAttack;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IMeleeTechniqueService _meleeTechnique;
        private readonly IPairedRangedTraitsService _pairedRangedTraits;

        // The checker of the activation requirements, registered by its boot handler (it reaches the combat services that reach the
        // activation, which reaches these steps), so a reload rebuilds the list through that handler.
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<IAbilityRequirementCheckService> _requirementChecks = new();

        public AbilityActivationStepsService(
            ICombatActivityService combatActivity,
            ICombatQueuedAbilityBonusService combatQueuedAbilityBonus,
            IAbilityImpactState impactState,
            ITelegraphService telegraph,
            ICompanionTargetQuery companionTargetAuthority,
            IEnmityAttackService enmityAttack,
            ICombatRecordAbilityService combatRecordAbility,
            IMeleeTechniqueService meleeTechnique,
            IPairedRangedTraitsService pairedRangedTraits)
        {
            _combatActivity = combatActivity;
            _combatQueuedAbilityBonus = combatQueuedAbilityBonus;
            _impactState = impactState;
            _telegraph = telegraph;
            _companionTargetAuthority = companionTargetAuthority;
            _enmityAttack = enmityAttack;
            _combatRecordAbility = combatRecordAbility;
            _meleeTechnique = meleeTechnique;
            _pairedRangedTraits = pairedRangedTraits;
        }

        public void RegisterRequirementCheck(IAbilityRequirementCheckService check)
        {
            if (!_requirementChecks.Contains(check))
                _requirementChecks.Add(check);
        }

        private IAbilityRequirementCheckService RequireRequirementCheck()
        {
            if (_requirementChecks.Count == 0)
                throw new InvalidOperationException("No requirement check is registered with the activation steps.");

            return _requirementChecks[0];
        }

        public void RegisterAttackResumeListener(IAbilityAttackResumeListener listener)
        {
            if (!_attackResumeListeners.Contains(listener))
                _attackResumeListeners.Add(listener);
        }

        public void ResumeAttack(uint activator, uint target, bool clearActions = true)
        {
            RequireAttackResumeListeners();
            foreach (var listener in _attackResumeListeners)
                listener.ResumeAttack(activator, target, clearActions);
        }

        private void RequireAttackResumeListeners()
        {
            if (_attackResumeListeners.Count == 0)
                throw new InvalidOperationException("No attack resume listener is registered with the activation steps.");
        }

        public uint GetResumeAttackTarget(uint activator, uint target, AbilityDetail ability)
        {
            if (_companionTargetAuthority.IsRegisteredCompanion(activator))
                return _companionTargetAuthority.PeekAuthorizedTarget(activator);

            // Check the queue before activation clears it; a canceled attack can retain its target.
            var attackTarget = ActionInterruption.GetQueuedAttackTarget(activator);
            if (GetIsObjectValid(attackTarget))
                return attackTarget;

            if (!GetIsPC(activator))
            {
                var enmityTarget = _enmityAttack.GetHighestEnmityAttackTarget(activator);
                if (GetIsObjectValid(enmityTarget))
                    return enmityTarget;

                if (ability.IsHostileAbility &&
                    GetIsObjectValid(target) &&
                    target != activator &&
                    GetIsEnemy(target, activator))
                {
                    return target;
                }
            }

            return OBJECT_INVALID;
        }

        public void ClearAbilityActivationIdleSnapshots(uint activator)
        {
            _combatActivity.ClearAbilityActivationIdleBonuses(activator);
            _combatQueuedAbilityBonus.ClearWeaponAbilityActivationIdleBonuses(activator);
        }

        public void ClearActiveAbilityActivation(uint activator, string activationId)
        {
            if (_impactState.TryGetActiveAbilityActivation(activator, out var activation) &&
                activation.ActivationId == activationId)
            {
                _impactState.RemoveActiveAbilityActivation(activator);
            }
        }

        public bool IsDelayedImpactTargetValid(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!GetIsObjectValid(activator) || GetCurrentHitPoints(activator) <= 0)
                return false;

            // MaxRange was enforced when the ability activated and its cost and recast are
            // already spent. A target that moves away during the impact delay (a leap's
            // animation) must not cancel the committed impact.
            if (ability.RequiresTarget)
            {
                if (!GetIsObjectValid(target) ||
                    GetCurrentHitPoints(target) <= 0 ||
                    GetArea(activator) != GetArea(target) ||
                    !LineOfSightObject(activator, target) ||
                    !LineOfSightVector(GetPosition(activator), GetPosition(target)))
                {
                    return false;
                }

                if (ability.IsHostileAbility &&
                    !GetIsReactionTypeHostile(target, activator))
                {
                    return false;
                }
            }

            if (ability.RequiresLocationTarget &&
                GetAreaFromLocation(targetLocation) != GetArea(activator))
            {
                return false;
            }

            if (ability.IsHostileAbility &&
                _companionTargetAuthority.IsRegisteredCompanion(activator) &&
                !_companionTargetAuthority.IsHostileAbilityTargetAuthorized(activator, ability, target))
            {
                return false;
            }

            return true;
        }

        public void ResumeAttackAfterDelay(uint activator, uint target, float delay, bool clearActions = true)
        {
            // Autonomous NPCs reacquire their highest-enmity target inside ResumeAttack. Schedule
            // the callback even when the target saved before the cast has since become invalid.
            var isPlayerControlled = GetIsPC(activator) || GetIsPC(GetMaster(activator));
            if (!GetIsObjectValid(target) &&
                isPlayerControlled &&
                !_companionTargetAuthority.IsRegisteredCompanion(activator))
            {
                return;
            }

            DelayCommand(delay, () =>
            {
                ResumeAttack(activator, target, clearActions);
            });
        }

        /// <summary>
        /// Breaks stealth and invisibility effects if the ability is configured to do so.
        /// </summary>
        /// <param name="activator">The creature using the ability</param>
        /// <param name="ability">The ability details</param>
        public void HandleStealthBreaking(uint activator, AbilityDetail ability)
        {
            if (!ability.BreaksStealth) return;

            _combatActivity.TrackStealthOpeningWindow(activator);

            // If activator is in stealth mode, force them out of stealth mode.
            if (GetActionMode(activator, ActionMode.Stealth))
                SetActionMode(activator, ActionMode.Stealth, false);

            // Remove invisibility effects (stealth generator)
            RemoveEffect(activator, EffectTypeScript.Invisibility, EffectTypeScript.ImprovedInvisibility);
        }

        /// <summary>
        /// Applies effects to the activator for each requirement.
        /// Depending on the ability type, this may be called before or after the ability has finished.
        /// </summary>
        /// <param name="activator">The activator of the ability.</param>
        /// <param name="target">The selected target for the paid activation.</param>
        /// <param name="ability">The ability details</param>
        /// <param name="feat">The feat being activated</param>
        public void ApplyRequirementEffects(uint activator, uint target, AbilityDetail ability, FeatType feat)
        {
            using var recordedCost = _combatRecordAbility.BeginAbilityCost(activator, ability, feat);
            foreach (var req in ability.Requirements)
            {
                RequireRequirementCheck().AfterActivationAction(req, activator, ability);
            }
            _meleeTechnique.BeginPaidActivation(activator, target, ability);
            if (_impactState.TryGetActiveAbilityActivation(activator, out var activation) && activation.Ability == ability)
                _pairedRangedTraits.CommitWeaponAbility(activator, ability, activation.WeaponTraits);
        }

        public List<string> DisplayActivationTargetingTelegraphs(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability,
            float activationDelay)
        {
            var telegraphIds = new List<string>();

            if (activationDelay <= 0f)
                return telegraphIds;

            AddActivationTargetingTelegraph(
                telegraphIds,
                activator,
                target,
                targetLocation,
                ability,
                ability.Targeting,
                activationDelay);

            foreach (var targeting in ability.AdditionalActivationTargeting)
            {
                AddActivationTargetingTelegraph(
                    telegraphIds,
                    activator,
                    target,
                    targetLocation,
                    ability,
                    targeting,
                    activationDelay);
            }

            return telegraphIds;
        }

        private void AddActivationTargetingTelegraph(
            List<string> telegraphIds,
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability,
            AbilityTargetingDetail targeting,
            float activationDelay)
        {
            if (targeting == null)
                return;

            var sizeX = targeting.ResolveSizeX(activator, true);
            var sizeY = targeting.ResolveSizeY();

            if (sizeX <= 0f || sizeY < 0f)
                return;

            var position = ResolveActivationTargetingPosition(activator, target, targetLocation, targeting);
            var rotation = ResolveActivationTargetingRotation(activator, target, targetLocation);
            var isHostile = ability.IsHostileAbility || targeting.Flags.HasFlag(AbilityTargetingFlags.HarmsEnemies);
            var telegraphId = string.Empty;

            switch (targeting.Shape)
            {
                case AbilityTargetingShapeType.Sphere:
                case AbilityTargetingShapeType.HSphere:
                    telegraphId = _telegraph.CreateSphereTelegraph(
                        activator,
                        position,
                        sizeX,
                        activationDelay,
                        isHostile,
                        null);
                    break;
                case AbilityTargetingShapeType.Rect:
                {
                    var originOnSelf = targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf);
                    var backOffsetOrigin = originOnSelf &&
                                           targeting.Flags.HasFlag(AbilityTargetingFlags.BackOffsetOrigin);
                    var origin = CombatImpactShapeGeometry.ResolveOrigin(
                        position,
                        rotation,
                        CombatImpactAreaShape.Line,
                        backOffsetOrigin);
                    var length = CombatImpactShapeGeometry.ResolveLength(
                        CombatImpactAreaShape.Line,
                        sizeX,
                        backOffsetOrigin);
                    telegraphId = _telegraph.CreateLineTelegraph(
                        activator,
                        origin,
                        rotation,
                        length,
                        sizeY,
                        activationDelay,
                        isHostile,
                        null);
                    break;
                }
                case AbilityTargetingShapeType.Cone:
                {
                    var originOnSelf = targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf);
                    var backOffsetOrigin = originOnSelf &&
                                           targeting.Flags.HasFlag(AbilityTargetingFlags.BackOffsetOrigin);
                    var origin = CombatImpactShapeGeometry.ResolveOrigin(
                        position,
                        rotation,
                        CombatImpactAreaShape.Cone,
                        backOffsetOrigin);
                    var length = CombatImpactShapeGeometry.ResolveLength(
                        CombatImpactAreaShape.Cone,
                        sizeX,
                        backOffsetOrigin);
                    telegraphId = _telegraph.CreateConeTelegraph(
                        activator,
                        origin,
                        rotation,
                        length,
                        sizeY,
                        activationDelay,
                        isHostile,
                        null);
                    break;
                }
                case AbilityTargetingShapeType.None:
                default:
                    return;
            }

            if (!string.IsNullOrWhiteSpace(telegraphId))
                telegraphIds.Add(telegraphId);
        }

        public void CancelActivationTargetingTelegraphs(List<string> telegraphIds)
        {
            foreach (var telegraphId in telegraphIds)
            {
                if (string.IsNullOrWhiteSpace(telegraphId))
                    continue;

                _telegraph.CancelTelegraph(telegraphId);
            }
        }

        private Vector3 ResolveActivationTargetingPosition(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityTargetingDetail targeting)
        {
            if (targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf))
                return GetPosition(activator);

            if (GetIsObjectValid(target))
                return GetPosition(target);

            return GetIsObjectValid(GetAreaFromLocation(targetLocation))
                ? GetPositionFromLocation(targetLocation)
                : GetPosition(activator);
        }

        private Vector3 ResolveActivationTargetingDestination(
            uint activator,
            uint target,
            Location targetLocation)
        {
            if (GetIsObjectValid(target))
                return GetPosition(target);

            return GetIsObjectValid(GetAreaFromLocation(targetLocation))
                ? GetPositionFromLocation(targetLocation)
                : GetPosition(activator);
        }

        private float ResolveActivationTargetingRotation(
            uint activator,
            uint target,
            Location targetLocation)
        {
            var origin = GetPosition(activator);
            var destination = ResolveActivationTargetingDestination(activator, target, targetLocation);
            var deltaX = destination.X - origin.X;
            var deltaY = destination.Y - origin.Y;

            if (Math.Abs(deltaX) <= 0.01f && Math.Abs(deltaY) <= 0.01f)
                return GetFacing(activator) * ((float)Math.PI / 180f);

            return (float)Math.Atan2(deltaY, deltaX);
        }
    }
}
