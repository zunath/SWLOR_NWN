using System.Collections.Generic;

namespace SWLOR.Game.Server.EngineTests.Framework
{
    /// <summary>
    /// Names the types that make up combat since it was split (see <c>Readmes/MaintainabilityRefactorCombatSplit.md</c>)
    /// and its facade was removed: the part services <c>Domain/Combat/Combat*Service.cs</c> (<c>CombatService</c> holds what
    /// is left) and the static <c>CombatRules</c>.
    /// Tests that read the source of <c>Combat</c> or reflect on its private members go through <see cref="CombatSource"/>-style
    /// helpers built on this list, so a move changes this one place.
    /// </summary>
    public static class CombatParts
    {
        /// <summary>
        /// Services of the Combat domain whose names start with <c>Combat</c> but that are not parts of <c>Combat</c>:
        /// they were converted on their own, or came from another service (<c>CombatRatingService</c>, part 5 of the stat
        /// split, and <c>CombatDeflectionReactionService</c>, part 6), or are layers of the recorder.
        /// </summary>
        public static readonly IReadOnlySet<string> OtherServices = new HashSet<string>(StringComparer.Ordinal)
        {
            "CombatDeflectionReactionService",
            "CombatPointService",
            "CombatRatingService",
            "CombatRecorderService",
            // The recorder layers of the combat services split; the session core is not named Combat*Service.
            "CombatRecordAbilityService",
            "CombatRecordDamageService"
        };

        /// <summary>The static class the pure formulas move to.</summary>
        public const string RulesTypeName = "CombatRules";

        /// <summary>
        /// The 26 services the native hooks split (<c>Readmes/MaintainabilityRefactorNativeHooks.md</c>, "Homes") moves the hook logic of
        /// <c>Native/</c> and <c>NativeSinks/</c> into, and the paired ranged cycle later split from the off-hand cycle. They are named <c>Combat...Service</c> but hold hook code, not the code of the
        /// combat services, so they are not parts of <c>Combat</c>: <see cref="IsPartTypeName"/> is false for each, and the combined
        /// <c>Combat</c> source and the members the tests reflect on stay what they were. The names are listed before the files exist,
        /// as the recorder layers are in <see cref="OtherServices"/>.
        /// </summary>
        public static readonly IReadOnlySet<string> HookParts = new HashSet<string>(StringComparer.Ordinal)
        {
            "CombatAttackAccuracyService",
            "CombatAttackActionService",
            "CombatAttackCriticalRateService",
            "CombatAttackCriticalService",
            "CombatAttackDefenseService",
            "CombatAttackFeedbackService",
            "CombatAttackMovementService",
            "CombatAttackReadyService",
            "CombatAttackRollService",
            "CombatAttackRoundService",
            "CombatAttackSettlementService",
            "CombatAttackSwingService",
            "CombatAttackWeaponService",
            "CombatCreatureAttackRollService",
            "CombatCreatureWeaponDamageService",
            "CombatForceConversionStanceService",
            "CombatOffHandCycleService",
            // The paired ranged half of the off-hand cycle, split from it.
            "CombatPairedRangedCycleService",
            "CombatPairedRangedPresentationService",
            "CombatPairedRangedShotService",
            // A part of CombatRecordDamage, which holds the recorder's damage hooks.
            "CombatRecordDamageEffectHooksService",
            "CombatSwingAnimationService",
            "CombatWeaponDamageMitigationService",
            "CombatWeaponDamageRollService",
            "CombatWeaponDamageStatsService",
            "CombatWeaponDamageTargetService",
            "CombatWeaponHitEffectsService"
        };

        /// <summary>
        /// Whether a type or file name (without extension) is a part of <c>Combat</c> in <c>Domain/Combat</c>: a
        /// <c>Combat*Service</c> class or <c>CombatRules</c>, but not an interface and not one of <see cref="OtherServices"/> or
        /// <see cref="HookParts"/>.
        /// </summary>
        public static bool IsPartTypeName(string name)
        {
            if (name == RulesTypeName)
                return true;

            if (!name.StartsWith("Combat", StringComparison.Ordinal) ||
                !name.EndsWith("Service", StringComparison.Ordinal))
                return false;

            return !OtherServices.Contains(name) && !HookParts.Contains(name);
        }
    }
}
