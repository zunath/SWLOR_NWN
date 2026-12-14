using System.Collections.Generic;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Vibroblade
{
    /// <summary>
    /// Chooses which Shield Wall channel covers a creature that stands inside more than one, so walls
    /// never stack and two overlapping walls do not trade the creature back and forth.
    /// </summary>
    public static class ShieldWallCoverPolicy
    {
        /// <summary>
        /// Picks the strongest covering channel. Among equally strong channels the one already covering
        /// the creature keeps it.
        /// </summary>
        /// <param name="candidates">The channelers whose radius holds the creature, with their reduction.</param>
        /// <param name="currentSource">The channeler behind the creature's current Shield Wall, if any.</param>
        /// <returns>The index of the chosen candidate, or -1 when there are none.</returns>
        public static int SelectCover(
            IReadOnlyList<(uint Channeler, int DamageReductionPercent)> candidates,
            uint currentSource)
        {
            var selected = -1;
            for (var index = 0; index < candidates.Count; index++)
            {
                if (selected < 0)
                {
                    selected = index;
                    continue;
                }

                var candidate = candidates[index];
                var best = candidates[selected];
                if (candidate.DamageReductionPercent > best.DamageReductionPercent ||
                    candidate.DamageReductionPercent == best.DamageReductionPercent &&
                    candidate.Channeler == currentSource)
                {
                    selected = index;
                }
            }

            return selected;
        }
    }
}
