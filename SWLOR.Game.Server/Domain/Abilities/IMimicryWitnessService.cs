using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The witness and learning half of Mimicry: a player with the Combat Analyzer perk witnesses a creature using a technique
    /// in combat, and when the creature dies rolls a chance to learn the technique permanently. Witnessing and analysis XP are
    /// separate: a witness is recorded whether or not the player has combat points against the creature, but analysis credit
    /// is recorded only for a player who already has them, and the XP is paid only when the normal kill payout pays that
    /// player. A player can therefore get a learn roll without being paid analysis XP.
    /// The technique catalog it reads is <see cref="IMimicryService"/>'s.
    /// </summary>
    public interface IMimicryWitnessService
    {
        /// <summary>
        /// When the module caches its data, schedules the periodic sweep of witness entries for creatures that no longer exist.
        /// A hot reload reruns it, and each build schedules its own sweep once.
        /// </summary>
        void ScheduleWitnessSweep();

        /// <summary>
        /// Called from the ability-use pipeline whenever a non-player creature uses a registered feat.
        /// If the feat maps to a technique, every nearby player who has the Combat Analyzer perk and
        /// hasn't already learned the technique has the witness recorded (used at the creature's death
        /// to roll for learning). Sends a one-time floating text per (npc, player, technique).
        /// </summary>
        /// <param name="activator">The creature that used the ability.</param>
        /// <param name="npcFeat">The feat that was used.</param>
        void OnCreatureAbilityUsed(uint activator, FeatType npcFeat);

        /// <summary>
        /// Pays observation XP only after the normal kill payout has validated participation,
        /// survival, area, and distance. Consuming the credit prevents repeat event payouts.
        /// </summary>
        void CombatPointXPDistributed();

        /// <summary>
        /// Observation grants 5% of rank-relative kill XP, capped at 30 before normal penalties.
        /// Trivial enemies and mastered Mimicry grant no observation XP.
        /// </summary>
        int CalculateAnalysisXP(int npcLevel, int mimicryRank);

        void ClearAnalysisOnPlayerExit();

        /// <summary>
        /// When a creature dies, every player who witnessed one of its techniques gets a chance to
        /// learn it permanently. The witness cache entry for this creature is always cleared afterward.
        /// </summary>
        void OnCreatureDeath();

        /// <summary>
        /// Computes the percent chance to learn a witnessed technique when the source creature dies.
        /// Scales off Mimicry skill rank above the technique's individual requirement, the Pattern Recognition
        /// perk, and the player's Perception attribute (each point of Perception above 10 adds 1 percent, rewarding
        /// perceptive characters). The result is clamped to 75 percent.
        /// </summary>
        int CalculateLearnChance(int skillRank, int requiredSkillRank, int patternRecognitionLevel, int perception);

        /// <summary>
        /// Grants every registered technique to a player as learned, bypassing the witness/roll flow.
        /// Intended for tester and DM tooling (e.g. the learn-all chat command). Does not equip the
        /// techniques or grant the Combat Analyzer perk; the player still equips them through the
        /// Techniques window. Returns the number of techniques newly added to the player's learned set.
        /// </summary>
        int GrantAllTechniques(uint player);
    }
}
