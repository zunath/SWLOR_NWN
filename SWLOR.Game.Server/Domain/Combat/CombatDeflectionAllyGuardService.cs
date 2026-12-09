using System.Linq;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The deflection record part of <c>Combat</c>: a deflection is noted in the defense memory and can guard the nearest ally.
    /// Cut from <see cref="CombatDamageTakenEffectsService"/> unchanged, so that part takes no more than 10 services once the ally
    /// search is a service; the deflection reactions (<see cref="CombatDeflectionReactionService"/>) call it.
    /// </summary>
    public class CombatDeflectionAllyGuardService : ICombatDeflectionAllyGuardService
    {
        private readonly ICombatDefenseMemoryService _defenseMemory;
        private readonly IStatService _stat;
        private readonly ITemporaryStatModifierService _temporaryStatModifier;
        private readonly IAbilityTargetingService _abilityTargeting;

        public CombatDeflectionAllyGuardService(
            ICombatDefenseMemoryService defenseMemory,
            IStatService stat,
            ITemporaryStatModifierService temporaryStatModifier,
            IAbilityTargetingService abilityTargeting)
        {
            _defenseMemory = defenseMemory;
            _stat = stat;
            _temporaryStatModifier = temporaryStatModifier;
            _abilityTargeting = abilityTargeting;
        }

        public void TrackDeflection(uint creature, DeflectionSource source)
        {
            if (!GetIsObjectValid(creature) || source == DeflectionSource.None)
                return;

            _defenseMemory.NoteDeflection(creature, source);
            ApplyDeflectionNearbyAllyGuard(creature, source);
        }

        private void ApplyDeflectionNearbyAllyGuard(uint creature, DeflectionSource source)
        {
            if (_stat.GetStatTypeDeflectionSource(StatType.DeflectionNearbyAllyGuard) != source)
                return;

            var guard = _stat.GetStatAdjustment(creature, StatType.DeflectionNearbyAllyGuard);
            var duration = _stat.GetStatAdjustment(creature, StatType.DeflectionNearbyAllyGuardDurationSeconds);
            if (guard <= 0 || duration <= 0)
                return;

            var ally = _abilityTargeting.GetFriendlyTargetsNearLocation(creature, GetLocation(creature), 5f, false)
                .Where(target => target != creature)
                .OrderBy(target => GetDistanceBetween(creature, target))
                .FirstOrDefault();
            if (!GetIsObjectValid(ally))
                return;

            _temporaryStatModifier.Replace(
                ally,
                StatType.Guard,
                guard,
                duration,
                StatType.DeflectionNearbyAllyGuard);
        }
    }
}
