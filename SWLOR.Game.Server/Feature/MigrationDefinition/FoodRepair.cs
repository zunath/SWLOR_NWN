using System.Collections.Generic;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// One dish's correction (<see cref="FoodItemMigration"/>). <see cref="Previous"/> lists the blueprint properties a copy
/// made before the fix carries; <see cref="Current"/> lists the Food Bonuses the blueprint now grants in their place.
/// </summary>
public sealed record FoodRepair(IReadOnlyList<FoodRepairProperty> Previous, IReadOnlyList<FoodRepairProperty> Current);
