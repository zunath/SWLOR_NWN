using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Service.CraftService
{
    /// <summary>
    /// The [PROPERTIES] rows of a recipe for a space revamp ship item, whose effects live in the ship catalogs rather
    /// than in item properties. A ship module shows the description and trait lines its examine text shows; a ship
    /// component (or capital part), which has no effects of its own, says so. Each row is one line of the recipe
    /// detail list, so longer text is wrapped to <see cref="LineWidth"/>.
    /// </summary>
    public static class ShipRecipeProperties
    {
        /// <summary>The one line a ship component recipe shows: the component itself does nothing until it is built in.</summary>
        public const string ComponentText = "Ship component: no effects of its own. Its trait passes to the ship or module built from it.";

        /// <summary>The width, in NUI pixels, each row is wrapped to: it fits the Recipes window's detail column at its default size.</summary>
        public const float LineWidth = 240f;

        /// <summary>
        /// The rows for the recipe's item, or none when it is neither a ship component nor a ship module.
        /// </summary>
        /// <param name="resref">The resref the recipe makes.</param>
        /// <param name="moduleDescription">The ship module's description when the item is a registered ship module, else null.</param>
        /// <param name="traits">The traits the item carries.</param>
        public static List<string> Lines(string resref, string moduleDescription, IReadOnlyCollection<ShipComponentTraitType> traits)
        {
            if (ShipComponents.CarriesTraits(resref))
                return Wrap(ComponentText);

            if (string.IsNullOrWhiteSpace(moduleDescription))
                return new List<string>();

            var lines = Wrap(moduleDescription);
            foreach (var trait in ShipTraitRules.DescribeLines(traits))
                lines.AddRange(Wrap(trait));

            return lines;
        }

        /// <summary>The text as rows no wider than <see cref="LineWidth"/>, broken between words.</summary>
        public static List<string> Wrap(string text) =>
            ExamineItemText.Wrap(text, LineWidth)
                .GroupBy(run => run.Y)
                .OrderBy(group => group.Key)
                .Select(group => string.Concat(group.Select(run => run.Text)).Trim())
                .Where(line => line.Length > 0)
                .ToList();
    }
}
