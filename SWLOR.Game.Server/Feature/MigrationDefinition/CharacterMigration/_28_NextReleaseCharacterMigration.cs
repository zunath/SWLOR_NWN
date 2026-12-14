using SWLOR.Game.Server.Service.MigrationService;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration;

/// <summary>
/// The next release's only player migration. Every character file change for that release goes here, in one
/// traversal of equipped, carried and droid items (<c>Migrations.md</c>, "One pass per data set"). It has no steps yet.
/// </summary>
internal sealed class _28_NextReleaseCharacterMigration : ICharacterMigration
{
    public int Version => 28;

    public void Migrate(SavedCharacter character)
    {
    }
}
