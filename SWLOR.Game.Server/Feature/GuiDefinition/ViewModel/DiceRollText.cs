using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    /// <summary>
    /// Builds the result part of a dice bag roll message, listing each die so players can see the individual rolls.
    /// </summary>
    public static class DiceRollText
    {
        /// <summary>
        /// Formats a roll such as "3d6: 4 + 2 + 6 = 12", or "3d6+5: (4 + 2 + 6) + 5 = 17" with a skill modifier.
        /// A single die shows only its value ("1d6: 4", or "1d6+5: 4 + 5 = 9").
        /// </summary>
        /// <param name="sides">The number of sides on each die.</param>
        /// <param name="rolls">The value each die rolled.</param>
        /// <param name="modifier">The skill modifier added to the total, or null when no skill was picked.</param>
        public static string Format(int sides, IReadOnlyList<int> rolls, int? modifier = null)
        {
            var dieRoll = rolls.Count + "d" + sides;
            var sum = rolls.Sum();
            var dice = string.Join(" + ", rolls);

            if (modifier == null)
            {
                return rolls.Count == 1
                    ? $"{dieRoll}: {sum}"
                    : $"{dieRoll}: {dice} = {sum}";
            }

            var diceTerm = rolls.Count == 1 ? dice : $"({dice})";
            return $"{dieRoll}+{modifier}: {diceTerm} + {modifier} = {sum + modifier}";
        }
    }
}
