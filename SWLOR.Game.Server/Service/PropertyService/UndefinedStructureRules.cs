using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.PropertyService
{
    /// <summary>
    /// Saved structures whose <see cref="StructureType"/> the running build does not define, as after a rollback that keeps the
    /// database. Such a structure is left alone: it is not spawned and its saved record is never changed, so a build that defines the
    /// type again brings it back where it was. Its category is unknown here, so it keeps a place under every placement limit, and
    /// bringing it back never takes a property over one.
    /// </summary>
    public static class UndefinedStructureRules
    {
        /// <summary>
        /// Splits a property's saved structures into the ones the catalog defines, in their saved order, and the ones it does not.
        /// The records themselves are returned as they are.
        /// </summary>
        public static List<WorldProperty> SplitDefined(
            IEnumerable<WorldProperty> structures,
            IReadOnlyDictionary<StructureType, StructureAttribute> catalog,
            out List<WorldProperty> undefined)
        {
            var defined = new List<WorldProperty>();
            undefined = new List<WorldProperty>();
            foreach (var structure in structures ?? Enumerable.Empty<WorldProperty>())
            {
                if (structure == null)
                    continue;

                if (catalog.ContainsKey(structure.StructureType))
                    defined.Add(structure);
                else
                    undefined.Add(structure);
            }

            return defined;
        }

        /// <summary>
        /// How many of the saved structures count against a limit of the given category: placed fixtures (no interior) of that
        /// category, plus every structure the catalog does not define, whose category is unknown here.
        /// </summary>
        public static int CountFixtures(
            IEnumerable<WorldProperty> structures,
            IReadOnlyDictionary<StructureType, StructureAttribute> catalog,
            StructureCategoryType category)
        {
            return (structures ?? Enumerable.Empty<WorldProperty>()).Count(x =>
                x != null &&
                (!catalog.TryGetValue(x.StructureType, out var detail) ||
                 detail.LayoutType == PropertyLayoutType.Invalid && detail.Category == category));
        }

        /// <summary>
        /// How many of a city's saved structures count against its building limit: its buildings
        /// (<see cref="CityBuildingRules.CountsAsBuilding"/>), plus every structure the catalog does not define.
        /// </summary>
        public static int CountCityBuildings(
            IEnumerable<WorldProperty> structures,
            IReadOnlyDictionary<StructureType, StructureAttribute> catalog)
        {
            return (structures ?? Enumerable.Empty<WorldProperty>()).Count(x =>
                x != null &&
                (!catalog.ContainsKey(x.StructureType) || CityBuildingRules.CountsAsBuilding(x.StructureType)));
        }

        /// <summary>The one log line for a property load that skipped structures the build does not define.</summary>
        public static string DescribeSkipped(string propertyId, IReadOnlyCollection<WorldProperty> undefined)
        {
            var entries = string.Join(", ", undefined.Select(x => $"{x.Id} (StructureType {(int)x.StructureType})"));
            return $"Property {propertyId}: skipped {undefined.Count} saved structure(s) whose StructureType this build does not define. " +
                   $"Their saved records are kept unchanged: {entries}.";
        }
    }
}
