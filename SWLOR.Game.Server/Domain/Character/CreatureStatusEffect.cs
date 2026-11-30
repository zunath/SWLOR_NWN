using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Character;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Domain.Character
{
    public class CreatureStatusEffect
    {
        private readonly HashSet<IStatusEffect> _allActiveEffects = new();
        private readonly HashSet<IStatusEffect> _tickEffects = new();
        private readonly HashSet<IStatusEffect> _onHitEffects = new();
        private readonly Dictionary<StatusEffectSourceType, HashSet<IStatusEffect>> _effectsBySourceType = new();
        public StatGroup StatGroup { get; set; }

        public void Add(IStatusEffect statusEffect)
        {
            _allActiveEffects.Add(statusEffect);

            // Every StatGroup lists every stat, mostly at zero. A zero never changes a sum, or a
            // maximum or bitwise OR built up from zero, so only nonzero entries are applied.
            foreach (var (type, value) in statusEffect.StatGroup.Stats)
            {
                if (value == 0)
                    continue;

                // Non-additive stats cannot be maintained as a running sum. Recompute them from
                // the active set so removing one effect reveals the next active value correctly.
                if (Stat.GetStatTypeAggregation(type) != StatTypeAggregation.Additive)
                {
                    RecomputeNonAdditiveStat(type);
                    continue;
                }

                StatGroup.Stats.TryGetValue(type, out var current);
                StatGroup.Stats[type] = current + value;
            }

            foreach (var (type, value) in statusEffect.StatGroup.Resists)
            {
                if (value == 0)
                    continue;

                StatGroup.Resists.TryGetValue(type, out var current);
                StatGroup.Resists[type] = current + value;
            }

            foreach (var (type, value) in statusEffect.StatGroup.Abilities)
            {
                if (value == 0)
                    continue;

                StatGroup.Abilities.TryGetValue(type, out var current);
                StatGroup.Abilities[type] = current + value;
            }

            foreach (var (bonusType, skills) in statusEffect.StatGroup.CraftSkillBonuses)
            {
                foreach (var (skill, value) in skills)
                {
                    if (value == 0)
                        continue;

                    StatGroup.CraftSkillBonuses[bonusType].TryGetValue(skill, out var current);
                    StatGroup.CraftSkillBonuses[bonusType][skill] = current + value;
                }
            }

            if (statusEffect.ActivationType == StatusEffectActivationType.Tick)
            {
                _tickEffects.Add(statusEffect);
            }
            else if (statusEffect.ActivationType == StatusEffectActivationType.OnHit)
            {
                _onHitEffects.Add(statusEffect);
            }

            if (!_effectsBySourceType.ContainsKey(statusEffect.SourceType))
                _effectsBySourceType[statusEffect.SourceType] = new HashSet<IStatusEffect>();
            _effectsBySourceType[statusEffect.SourceType].Add(statusEffect);
        }

        public void Remove(IStatusEffect statusEffect)
        {
            _allActiveEffects.Remove(statusEffect);

            foreach (var (type, value) in statusEffect.StatGroup.Stats)
            {
                if (value == 0)
                    continue;

                if (Stat.GetStatTypeAggregation(type) != StatTypeAggregation.Additive)
                {
                    RecomputeNonAdditiveStat(type);
                    continue;
                }

                if (StatGroup.Stats.TryGetValue(type, out var current))
                    StatGroup.Stats[type] = current - value;
            }

            foreach (var (type, value) in statusEffect.StatGroup.Resists)
            {
                if (value != 0 && StatGroup.Resists.TryGetValue(type, out var current))
                    StatGroup.Resists[type] = current - value;
            }

            foreach (var (type, value) in statusEffect.StatGroup.Abilities)
            {
                if (value != 0 && StatGroup.Abilities.TryGetValue(type, out var current))
                    StatGroup.Abilities[type] = current - value;
            }

            foreach (var (bonusType, skills) in statusEffect.StatGroup.CraftSkillBonuses)
            {
                foreach (var (skill, value) in skills)
                {
                    if (value != 0 && StatGroup.CraftSkillBonuses[bonusType].TryGetValue(skill, out var current))
                        StatGroup.CraftSkillBonuses[bonusType][skill] = current - value;
                }
            }

            if (_tickEffects.Contains(statusEffect))
                _tickEffects.Remove(statusEffect);
            if (_onHitEffects.Contains(statusEffect))
                _onHitEffects.Remove(statusEffect);

            if (_effectsBySourceType.ContainsKey(statusEffect.SourceType) &&
                _effectsBySourceType[statusEffect.SourceType].Contains(statusEffect))
                _effectsBySourceType[statusEffect.SourceType].Remove(statusEffect);
        }

        /// <summary>Consumes one stat payload while retaining each effect's other bonuses and lifetime.</summary>
        public void ConsumeStat(StatType type)
        {
            foreach (var effect in GetAllEffects())
            {
                if (!effect.StatGroup.Stats.TryGetValue(type, out var value) || value == 0)
                    continue;

                Remove(effect);
                effect.StatGroup.Stats[type] = 0;
                Add(effect);
            }
        }

        /// <summary>
        /// Changes one stat payload of an effect. A tracked effect is removed and re-added around the change
        /// so the creature total reflects the new value and a later Remove subtracts what was added.
        /// Returns true when the creature total changed.
        /// </summary>
        public bool SetStat(IStatusEffect statusEffect, StatType type, int value)
        {
            if (statusEffect.StatGroup.Stats.TryGetValue(type, out var current) && current == value)
                return false;

            if (!_allActiveEffects.Contains(statusEffect))
            {
                statusEffect.StatGroup.Stats[type] = value;
                return false;
            }

            Remove(statusEffect);
            statusEffect.StatGroup.Stats[type] = value;
            Add(statusEffect);
            return true;
        }

        private void RecomputeNonAdditiveStat(StatType type)
        {
            var combined = 0;
            foreach (var effect in _allActiveEffects)
            {
                if (effect.StatGroup.Stats.TryGetValue(type, out var value))
                    combined = Stat.AggregateStatAdjustment(type, combined, value);
            }

            StatGroup.Stats[type] = combined;
        }

        public IReadOnlyList<StatAdjustmentSource> GetStatSources(StatType payloadStat)
        {
            List<StatAdjustmentSource> sources = null;
            foreach (var effect in _allActiveEffects)
            {
                if (effect.IsFlaggedForRemoval ||
                    !effect.StatGroup.Stats.TryGetValue(payloadStat, out var value) || value == 0)
                    continue;

                // Refreshes preserve the trigger's cap. Independently stackable effects
                // retain separate caps according to their declared stacking policy.
                var contributor = effect.StackingType switch
                {
                    StatusEffectStackType.UnlimitedStacking => effect.Id,
                    StatusEffectStackType.StackFromMultipleSources => effect.Source.ToString(),
                    _ => string.Empty
                };
                sources ??= new List<StatAdjustmentSource>();
                sources.Add(new StatAdjustmentSource($"status:{effect.GetType().FullName}:{contributor}", effect.StatGroup.Stats));
            }

            // Snapshot only the matching sources before callers can apply or remove effects.
            return sources == null ? Array.Empty<StatAdjustmentSource>() : sources;
        }

        public bool HasAnyActiveEffect(IReadOnlySet<Type> effectTypes)
        {
            foreach (var effect in _allActiveEffects)
            {
                if (!effect.IsFlaggedForRemoval && effectTypes.Contains(effect.GetType()))
                    return true;
            }

            return false;
        }

        public bool HasAnyActiveEffect(StatusEffectSourceType sourceType)
        {
            if (!_effectsBySourceType.TryGetValue(sourceType, out var effects))
                return false;

            foreach (var effect in effects)
            {
                if (!effect.IsFlaggedForRemoval)
                    return true;
            }

            return false;
        }

        public HashSet<IStatusEffect> GetAllEffects()
        {
            return _allActiveEffects.ToHashSet();
        }

        public HashSet<IStatusEffect> GetAllTickEffects()
        {
            return _tickEffects.ToHashSet();
        }

        public HashSet<IStatusEffect> GetAllOnHitEffects()
        {
            return _onHitEffects.ToHashSet();
        }

        public HashSet<IStatusEffect> GetAllBySourceType(StatusEffectSourceType sourceType)
        {
            if (!_effectsBySourceType.ContainsKey(sourceType))
                return new HashSet<IStatusEffect>();

            return _effectsBySourceType[sourceType].ToHashSet();
        }

        public bool HasEffect(Type effectType)
        {
            return _allActiveEffects.Any(x => x.GetType() == effectType);
        }

        public IStatusEffect GetEffect(Type effectType)
        {
            return _allActiveEffects.FirstOrDefault(x => x.GetType() == effectType);
        }

        /// <summary>The first effect that is of <paramref name="type"/> or a subclass of it, or null: what <see cref="GetEffect{T}"/> finds for the class <paramref name="type"/> (<see cref="GetEffect(Type)"/> matches the exact type only).</summary>
        public IStatusEffect FindEffect(Type type)
        {
            // The key table maps StatusEffectKey.Invalid to no type, so a keyed read of Invalid finds nothing, as GetEffect(Type) does.
            if (type == null)
                return null;

            foreach (var effect in _allActiveEffects)
            {
                if (type.IsInstanceOfType(effect))
                    return effect;
            }

            return null;
        }

        public T GetEffect<T>()
            where T : class, IStatusEffect
        {
            return _allActiveEffects.OfType<T>().FirstOrDefault();
        }

        public CreatureStatusEffect()
        {
            StatGroup = new StatGroup();
        }
    }
}
