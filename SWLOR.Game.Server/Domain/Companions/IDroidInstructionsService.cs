using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The droid instruction rules: which instruction ranks a droid can use, how many AI slots they take and which are
    /// active. Static callers reach the container's instance of this interface through <c>GameServices.DroidInstructions</c>.
    /// </summary>
    public interface IDroidInstructionsService
    {
        /// <summary>Whether the instruction is an active perk rank that gives AI slots, and the perk level it names.</summary>
        bool TryGetLevel(DroidPerk instruction, out PerkLevel level);

        /// <summary>The highest usable rank of an instruction at or below the rank it names.</summary>
        bool TryNormalize(DroidPerk instruction, out DroidPerk normalized);

        /// <summary>The AI slots a list of instructions takes.</summary>
        int GetSlots(IEnumerable<DroidPerk> instructions);

        /// <summary>The instructions that fit a controller's tier and slots, one rank per ability.</summary>
        List<DroidPerk> SelectActive(IEnumerable<DroidPerk> instructions, int tier, int slots);

        /// <summary>Rewrites a droid's learned and active instructions to usable ranks that fit the tier and slots; whether anything changed.</summary>
        bool Normalize(ConstructedDroid droid, int tier, int slots);
    }
}
