using SWLOR.Game.Server.Service.MigrationService;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;

/// <summary>
/// The next release's only server migration. Every database change for that release goes here as another step,
/// never as another version (<c>Migrations.md</c>, "One migration per release"). It has no steps yet.
/// </summary>
public sealed class _33_NextReleaseServerMigration : IServerMigration
{
    public int Version => 33;
    public MigrationExecutionType ExecutionType => MigrationExecutionType.PostCacheLoad;

    public void Migrate()
    {
    }
}
