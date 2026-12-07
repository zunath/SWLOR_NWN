using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Applying status effects (part 3 of the status effect split): the checks, the replaced and conflicting effects, the
    /// activation and the messages. The trackers, the removal, the durations and the native effect stay in
    /// <see cref="IStatusEffectService"/> until their parts move.
    /// </summary>
    public interface IStatusEffectApplicationService : IStatusEffectTypeLookup, IStatusEffectFactory
    {
        /// <summary>Builds the effect a key stands for with no values, unapplied; the same instance the generic apply builds.</summary>
        IStatusEffect CreateStatusEffect(StatusEffectKey key);

        void ApplyPermanentStatusEffect<T>(uint source, uint creature)
            where T: IStatusEffect;

        void ApplyPermanentStatusEffect(Type type, uint source, uint creature);

        bool ApplyStatusEffect<T>(
            uint source,
            uint creature,
            float durationSeconds,
            ResistanceType resistanceOverride = ResistanceType.Invalid)
            where T: IStatusEffect;

        bool ApplyStatusEffect<T>(
            uint source,
            uint creature,
            float durationSeconds,
            CombatDamageType sourceDamageType)
            where T : IStatusEffect;

        bool ApplyStatusEffect(
            uint source,
            uint creature,
            IStatusEffect statusEffect,
            float durationSeconds,
            ResistanceType resistanceOverride = ResistanceType.Invalid);

        bool ApplyStatusEffect(
            uint source,
            uint creature,
            IStatusEffect statusEffect,
            float durationSeconds,
            CombatDamageType sourceDamageType);

        bool ApplyStatusEffect(
            uint source,
            uint creature,
            Type statusEffectClass,
            float durationSeconds,
            ResistanceType resistanceOverride = ResistanceType.Invalid);

        bool ApplyStatusEffect(
            uint source,
            uint creature,
            Type statusEffectClass,
            float durationSeconds,
            CombatDamageType sourceDamageType,
            Type replacedStatusEffectType = null);

        /// <summary>Tells a player which aura ended, and what replaced it when another aura did (<see cref="ToggleDeactivationNotice"/>).</summary>
        void SendAuraDeactivationNotice(uint player, Type auraType, Type replacementType = null);

        /// <summary>Tells a player which stance ended, and what replaced it when another stance did (<see cref="ToggleDeactivationNotice"/>).</summary>
        void SendStanceDeactivationNotice(uint player, Type stanceType, Type replacementType = null);

        /// <summary>
        /// Ends every other stance on <paramref name="player"/> before <paramref name="newStanceType"/> is applied, and names
        /// each stance that ended.
        /// </summary>
        void ReplaceStances(uint player, Type newStanceType);
    }
}
