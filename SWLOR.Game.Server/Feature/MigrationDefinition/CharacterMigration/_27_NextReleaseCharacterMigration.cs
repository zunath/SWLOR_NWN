using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.Game.Server.Service.MigrationService;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration;

/// <summary>
/// The next release's only player migration: applies the release's item rules
/// (<see cref="_32_NextReleaseServerMigration.MigrateItems"/>) to carried, worn, nested and droid items, so Perfect
/// Leather, Fiberplast and Electronics lose the stale NO_ECONOMY local and dishes that could not be eaten are retagged
/// FOOD with their current Food Bonus, and greatswords on a retired duplicate part move to the part it duplicated.
/// Server migration 32 does the same for stored items and craft records.
/// </summary>
internal sealed class _27_NextReleaseCharacterMigration : ICharacterMigration
{
    public int Version => 27;

    public void Migrate(SavedCharacter character)
    {
        var visited = new HashSet<StoredObjectData.Node>();
        foreach (var item in character.Carried.Concat(character.Equipped))
            _32_NextReleaseServerMigration.MigrateItems(item.Node, true, visited);
    }
}
