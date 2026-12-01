using SWLOR.Game.Server.Service.MigrationService;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration;

/// <summary>
/// Removes the stale NO_ECONOMY local from carried and worn Perfect Leather, Fiberplast and Electronics, so they stack with
/// new copies (<see cref="StaleEconomyFlagMigration"/>). Server migration 32 does the same for stored items and craft records.
/// Also teaches existing Echani characters the Echani language, which new Echani start with (<see cref="EchaniLanguageGrant"/>).
/// </summary>
internal sealed class _27_RemoveStaleEconomyFlags : ICharacterMigration
{
    public int Version => 27;

    public void Migrate(SavedCharacter character)
    {
        StaleEconomyFlagMigration.MigrateCharacter(character);
        EchaniLanguageGrant.MigrateCharacter(character);
    }
}
