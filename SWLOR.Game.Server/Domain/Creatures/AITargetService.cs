using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Creatures
{
    /// <summary>
    /// The target selectors of the AI actions. Static callers reach the container's instance of <see cref="IAITargetService"/>
    /// through <c>GameServices.AITarget</c>; the members that need no service stay static on this class.
    /// </summary>
    public class AITargetService : IAITargetService
    {
        // NPC area abilities are part of their kit against a lone player too, not only against groups.
        private const int DefaultAreaAbilityMinimumTargets = 1;

        private readonly IEnmityService _enmity;
        private readonly IStealthService _stealth;

        public AITargetService(
            IEnmityService enmity,
            IStealthService stealth)
        {
            _enmity = enmity;
            _stealth = stealth;
        }

        public static AITargetSelector Self()
        {
            return context => context.Self;
        }

        public static AITargetSelector HighestEnmity()
        {
            return context => context.CurrentEnmityTarget;
        }

        public static AITargetSelector HighestEnmityWithinRange(float maxRange)
        {
            return context =>
            {
                var target = context.CurrentEnmityTarget;
                return maxRange > 0f && GetIsObjectValid(target) &&
                       GetArea(target) == GetArea(context.Self) &&
                       GetDistanceBetween(context.Self, target) <= maxRange &&
                       LineOfSightObject(context.Self, target)
                    ? target
                    : OBJECT_INVALID;
            };
        }

        public static AITargetSelector SelfWithEnemyWithinRange(float maxRange)
        {
            var selectEnemy = HighestEnmityWithinRange(maxRange);
            return context => selectEnemy(context) != OBJECT_INVALID
                ? context.Self
                : OBJECT_INVALID;
        }

        public static AITargetSelector Master()
        {
            return context => context.Master;
        }

        public static AITargetSelector LowestHealthAlly(bool includeSelf = true, float maxRange = 5f)
        {
            return context => context.GetLowestHealthAlly(includeSelf, maxRange);
        }

        public AITargetSelector HostileCluster(float radius, int minimumTargets)
        {
            return context =>
            {
                var target = context.CurrentEnmityTarget;
                // The area centers on this target, so a visible bystander must not draw it onto a hidden one.
                if (target == OBJECT_INVALID || !GetIsObjectValid(target) || _stealth.IsHiddenFrom(context.Self, target))
                    return OBJECT_INVALID;

                context.SetEvaluatedTarget(target);
                return context.CountHostilesNearTarget(radius) >= minimumTargets
                    ? target
                    : OBJECT_INVALID;
            };
        }

        private static AITargetSelector SelfCenteredHostileArea(AbilityDetail ability)
        {
            return context =>
            {
                var target = context.CurrentEnmityTarget;
                if (!GetIsObjectValid(target))
                    return OBJECT_INVALID;

                var radius = ability.Targeting.ResolveSizeX(context.Self, true);

                context.SetEvaluatedTarget(context.Self);
                return radius > 0f &&
                       context.CountHostilesNearTarget(radius) >= DefaultAreaAbilityMinimumTargets
                    ? context.Self
                    : OBJECT_INVALID;
            };
        }

        public AITargetSelector AllyAttacker(float maxRange = 10f)
        {
            return context =>
            {
                var bestTarget = OBJECT_INVALID;
                var bestEnmity = 0;

                foreach (var ally in context.Allies)
                {
                    if (ally == context.Self || !GetIsObjectValid(ally))
                        continue;

                    foreach (var (enemy, amount) in _enmity.GetEnmityTowardsAllEnemies(ally))
                    {
                        if (amount <= bestEnmity ||
                            enemy == context.Self ||
                            !GetIsObjectValid(enemy) ||
                            !GetIsEnemy(enemy, context.Self) ||
                            maxRange > 0f && GetDistanceBetween(context.Self, enemy) > maxRange ||
                            !LineOfSightObject(context.Self, enemy) ||
                            _enmity.GetHighestEnmityTarget(enemy) == context.Self)
                        {
                            continue;
                        }

                        bestTarget = enemy;
                        bestEnmity = amount;
                    }
                }

                return bestTarget != OBJECT_INVALID
                    ? bestTarget
                    : context.CurrentEnmityTarget;
            };
        }

        public AITargetSelector InferDefault(FeatType feat, AbilityDetail ability)
        {
            if (ability.IsHostileAbility)
            {
                if (!ability.IsAreaAbility)
                    return HighestEnmity();

                return ability.Targeting?.Shape == AbilityTargetingShapeType.Sphere &&
                       ability.Targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf)
                    ? SelfCenteredHostileArea(ability)
                    : HostileCluster(ability.MaxRange, DefaultAreaAbilityMinimumTargets);
            }

            if (ability.RequiresTarget)
                return LowestHealthAlly(true, ability.MaxRange);

            return Self();
        }
    }
}
