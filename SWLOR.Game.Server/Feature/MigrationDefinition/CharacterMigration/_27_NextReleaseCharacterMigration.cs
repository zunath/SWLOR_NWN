using SWLOR.Game.Server.Service.MigrationService;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration;

/// <summary>
/// The next release's only player migration: applies the release's item rules (<see cref="NextReleaseItemMigration"/>) to
/// carried and worn items. Perfect Leather, Fiberplast and Electronics lose the stale NO_ECONOMY local so they stack with
/// new copies (<see cref="StaleEconomyFlagMigration"/>), and dishes that could not be eaten are retagged FOOD with their
/// current Food Bonus (<see cref="FoodItemMigration"/>). Server migration 32 does the same for stored items and craft records.
/// </summary>
internal sealed class _27_NextReleaseCharacterMigration : ICharacterMigration
{
    public int Version => 27;

    public void Migrate(SavedCharacter character) => NextReleaseItemMigration.MigrateCharacter(character);
}
