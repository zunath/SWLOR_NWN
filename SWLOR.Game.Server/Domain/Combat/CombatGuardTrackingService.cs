using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Who pressures, guards and wards whom, moved from the static tables of the Embattled, Guarded, Iron Guard Cover and
    /// Ward Bond status effects: the Embattled attackers of each defender with Embattled's refresh and stack count, the Guarded
    /// links with the queries the weapon abilities ask, and the recent hits on a protected ally. The bodies are the originals
    /// with the services they reached through <c>GameServices</c> injected, the effect classes named by key or by the capability
    /// interfaces the effects implement, and the clock read through <see cref="Clock"/>. The effects keep their messages and
    /// visuals. Nothing here is carried across a hot reload, as nothing was in the static tables.
    /// </summary>
    public class CombatGuardTrackingService : ICombatGuardTrackingService
    {
        /// <summary>How many Embattled stacks Perfect Aegis counts as.</summary>
        public const int TreatedAsEmbattledStacks = 5;
        private const float PressureWindowSeconds = 6f;

        // defender -> (attacker -> last pressuring attack time)
        private readonly Dictionary<uint, Dictionary<uint, DateTime>> _embattledAttackers = new();
        private readonly Dictionary<uint, HashSet<uint>> _guardedTargetsBySource = new();
        private readonly Dictionary<uint, uint> _sourceByGuardedTarget = new();
        private readonly Dictionary<(uint Source, uint Attacker), DateTime> _recentGuardedAllyHits = new();
        private readonly Dictionary<(uint Source, uint Attacker), DateTime> _recentIronGuardCoverHits = new();
        private readonly Dictionary<(uint Source, uint Attacker), DateTime> _recentWardHits = new();

        private readonly IStatService _stat;
        private readonly IStatusEffectService _statusEffect;
        private readonly IStatusEffectDurationService _statusEffectDuration;
        private readonly IStatusEffectApplicationService _statusEffectApplication;

        public CombatGuardTrackingService(
            IStatService stat,
            IStatusEffectService statusEffect,
            IStatusEffectDurationService statusEffectDuration,
            IStatusEffectApplicationService statusEffectApplication)
        {
            _stat = stat;
            _statusEffect = statusEffect;
            _statusEffectDuration = statusEffectDuration;
            _statusEffectApplication = statusEffectApplication;
        }

        /// <summary>
        /// Records a pressuring attacker against the defender and applies Embattled with the updated
        /// stack count, or restarts the pressure window when the stacks are unchanged. Does nothing
        /// unless the defender owns the Surrounded, Not Outmatched trait, as declared by the per-stack
        /// Defense stat.
        /// </summary>
        public void RefreshEmbattled(uint defender, uint attacker)
        {
            if (!GetIsObjectValid(defender) || GetIsDead(defender))
            {
                _embattledAttackers.Remove(defender);
                return;
            }

            var perStackDefense = _stat.GetStatAdjustment(defender, StatType.EmbattledStackDefensePercent);
            if (perStackDefense <= 0)
                return;

            var perStackForceDefense = _stat.GetStatAdjustment(defender, StatType.EmbattledStackForceDefensePercent);
            var maxStacks = Math.Max(1, _stat.GetStatAdjustment(defender, StatType.EmbattledMaxStacks));
            var highStackThreshold = _stat.GetStatAdjustment(defender, StatType.EmbattledHighStackThreshold);
            var highStackMobility = _stat.GetStatAdjustment(defender, StatType.EmbattledHighStackMobilityResistance);

            var stackCount = TrackAndCount(defender, attacker, maxStacks);
            var mobility = highStackThreshold > 0 && stackCount >= highStackThreshold ? highStackMobility : 0;
            var defense = stackCount * perStackDefense;
            var forceDefense = stackCount * perStackForceDefense;

            // Unchanged stacks restart the window in place, without another application message.
            if (_statusEffect.GetStatusEffect(defender, _statusEffect.GetStatusEffectType(StatusEffectKey.Embattled), defender) is IEmbattledStatusEffect current &&
                current.HasValues(stackCount, defense, forceDefense, mobility) &&
                _statusEffectDuration.RestartStatusEffectDuration(defender, _statusEffect.GetStatusEffectType(StatusEffectKey.Embattled), defender, PressureWindowSeconds))
            {
                return;
            }

            _statusEffect.RemoveStatusEffect(defender, _statusEffect.GetStatusEffectType(StatusEffectKey.Embattled), false);
            _statusEffectApplication.ApplyStatusEffect(
                defender,
                defender,
                _statusEffectApplication.CreateEmbattled(stackCount, defense, forceDefense, mobility),
                PressureWindowSeconds);
        }

        /// <summary>
        /// Current Embattled stack count on the defender, treating Perfect Aegis as the maximum.
        /// </summary>
        public int GetEmbattledStackCount(uint defender)
        {
            if (_statusEffect.HasStatusEffect(defender, _statusEffect.GetStatusEffectType(StatusEffectKey.PerfectAegis)))
                return TreatedAsEmbattledStacks;

            return _statusEffect.GetStatusEffect(defender, _statusEffect.GetStatusEffectType(StatusEffectKey.Embattled)) is IEmbattledStatusEffect pressure
                ? pressure.Stacks
                : 0;
        }

        private int TrackAndCount(uint defender, uint attacker, int maxStacks)
        {
            if (!_embattledAttackers.TryGetValue(defender, out var attackerTimes))
            {
                attackerTimes = new Dictionary<uint, DateTime>();
                _embattledAttackers[defender] = attackerTimes;
            }

            var now = Clock.UtcNow;
            if (GetIsObjectValid(attacker))
                attackerTimes[attacker] = now;

            foreach (var stale in attackerTimes
                         .Where(x => (now - x.Value).TotalSeconds > PressureWindowSeconds)
                         .Select(x => x.Key)
                         .ToList())
            {
                attackerTimes.Remove(stale);
            }

            if (attackerTimes.Count == 0)
                _embattledAttackers.Remove(defender);

            return Math.Clamp(attackerTimes.Count, 1, maxStacks);
        }

        public void TrackGuardedTarget(uint source, uint target)
        {
            if (!_guardedTargetsBySource.TryGetValue(source, out var targets))
            {
                targets = new HashSet<uint>();
                _guardedTargetsBySource[source] = targets;
            }

            targets.Add(target);
            _sourceByGuardedTarget[target] = source;
            _statusEffectApplication.ApplyStatusEffect(source, source, _statusEffect.GetStatusEffectType(StatusEffectKey.Guarding), 0f);
        }

        public void UntrackGuardedTarget(uint source, uint target)
        {
            if (_guardedTargetsBySource.TryGetValue(source, out var targets))
            {
                targets.Remove(target);
                if (targets.Count <= 0)
                    _guardedTargetsBySource.Remove(source);
            }

            if (_sourceByGuardedTarget.TryGetValue(target, out var trackedSource) && trackedSource == source)
                _sourceByGuardedTarget.Remove(target);

            if (GetIsObjectValid(source) && !HasGuardedTarget(source))
                _statusEffect.RemoveStatusEffect(source, _statusEffect.GetStatusEffectType(StatusEffectKey.Guarding), source, false);
        }

        public bool HasGuardedTarget(uint source)
        {
            return _guardedTargetsBySource.TryGetValue(source, out var targets) && targets.Count > 0;
        }

        public uint GetGuardingSource(uint guarded)
        {
            return _sourceByGuardedTarget.TryGetValue(guarded, out var guarding)
                ? guarding
                : OBJECT_INVALID;
        }

        public bool IsActiveGuardedBySource(uint target, uint source)
        {
            var effect = _statusEffect.GetStatusEffect<IGuardedStatusEffect>(target);
            return effect != null &&
                   effect.Source == source &&
                   effect.IsProtectionActive(target);
        }

        public uint GetActiveGuardedTarget(uint source)
        {
            if (!_guardedTargetsBySource.TryGetValue(source, out var targets))
                return OBJECT_INVALID;

            foreach (var target in targets)
            {
                if (IsActiveGuardedBySource(target, source))
                    return target;
            }

            return OBJECT_INVALID;
        }

        public void RefreshGuardBenefitsFromSource(uint source)
        {
            if (!_guardedTargetsBySource.TryGetValue(source, out var targets))
                return;

            foreach (var target in targets.ToList())
            {
                var effect = _statusEffect.GetStatusEffect<IGuardedStatusEffect>(target);
                if (effect?.Source != source)
                    continue;

                if (effect.IsProtectionActive(target))
                    effect.RefreshGuardBenefit(target);
                else
                    effect.ClearGuardBenefit(target);
            }
        }

        public void NoteGuardedAllyHit(uint source, uint attacker)
        {
            _recentGuardedAllyHits[(source, attacker)] = Clock.UtcNow;
        }

        public bool HasRecentGuardedAllyHit(uint source, uint attacker, int windowSeconds)
        {
            if (!GetIsObjectValid(source) ||
                !GetIsObjectValid(attacker) ||
                windowSeconds <= 0 ||
                !_recentGuardedAllyHits.TryGetValue((source, attacker), out var hitTime))
            {
                return false;
            }

            if ((Clock.UtcNow - hitTime).TotalSeconds <= windowSeconds)
                return true;

            _recentGuardedAllyHits.Remove((source, attacker));
            return false;
        }

        public void NoteIronGuardCoverHit(uint source, uint attacker)
        {
            _recentIronGuardCoverHits[(source, attacker)] = Clock.UtcNow;
        }

        public bool HasRecentIronGuardCoverHit(uint source, uint attacker, int windowSeconds)
        {
            if (!GetIsObjectValid(source) ||
                !GetIsObjectValid(attacker) ||
                windowSeconds <= 0 ||
                !_recentIronGuardCoverHits.TryGetValue((source, attacker), out var hitTime))
            {
                return false;
            }

            if ((Clock.UtcNow - hitTime).TotalSeconds <= windowSeconds)
                return true;

            _recentIronGuardCoverHits.Remove((source, attacker));
            return false;
        }

        public void NoteWardHit(uint source, uint attacker)
        {
            _recentWardHits[(source, attacker)] = Clock.UtcNow;
        }

        public bool HasRecentWardHit(uint source, uint attacker, int windowSeconds)
        {
            if (!GetIsObjectValid(source) ||
                !GetIsObjectValid(attacker) ||
                windowSeconds <= 0 ||
                !_recentWardHits.TryGetValue((source, attacker), out var hitTime))
            {
                return false;
            }

            if ((Clock.UtcNow - hitTime).TotalSeconds <= windowSeconds)
                return true;

            _recentWardHits.Remove((source, attacker));
            return false;
        }
    }
}
