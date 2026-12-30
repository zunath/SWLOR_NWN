#nullable enable
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.Game.Server.Service.MigrationService;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class MigrationDataTests
{
    // Production has run player migration 27 and server migration 32. Master's next release fills the stubs registered at
    // player migration NextPlayerVersion and server migration NextServerVersion. The space revamp sits above them, at
    // player 29 and server 34, and the city revamp, launched with space, at server 35, so either release can ship first:
    // the one that ships second keeps or moves above the first's versions. Update these at each post-release cleanup.
    private const int SpacePlayerVersion = 29;
    private const int SpaceServerVersion = 34;
    private const int CityServerVersion = 35;
    private const int ReleasedPlayerVersion = 27;
    private const int ReleasedServerVersion = 32;
    private const int NextPlayerVersion = ReleasedPlayerVersion + 1;
    private const int NextServerVersion = ReleasedServerVersion + 1;
    private static readonly Assembly ServerAssembly = typeof(SWLOR.Game.Server.Service.Migration).Assembly;

    [Test]
    public void CharacterMigrationsHaveUniqueVersionsAndOneSpacePass()
    {
        var migrations = CharacterMigrations.ImplementationTypes
            .Select(type => Activator.CreateInstance(type)!).ToArray();
        migrations.Select(CharacterMigrations.VersionOf).Should().OnlyHaveUniqueItems();
        // 27 shipped on 2026-12-09; 28 is master's next release; 29 is the space revamp's, above it.
        migrations.Where(migration => CharacterMigrations.VersionOf(migration) > NextPlayerVersion).Select(migration => migration.GetType())
            .Should().BeEquivalentTo(new[] { CharacterMigrations.Named("_29_ConvertSpaceItems") },
                "the space revamp receives one combined player-item pass");
        migrations.Should().Contain(migration => CharacterMigrations.VersionOf(migration) == NextPlayerVersion,
            "the next release's player migration is registered");
        CharacterMigrations.VersionOf("_29_ConvertSpaceItems").Should().Be(SpacePlayerVersion).And.BeGreaterThan(NextPlayerVersion);
        CharacterMigrations.LatestVersion.Should().Be(SpacePlayerVersion);
    }

    [Test]
    public void TheCharacterUpgradeRunsEveryMigrationInVersionOrder()
    {
        var registered = CharacterMigrations.Registered.Select(CharacterMigrations.VersionOf).ToArray();
        registered.Should().OnlyHaveUniqueItems();
        registered.Should().BeInAscendingOrder("the upgrade applies migrations oldest first");
        registered.Should().BeEquivalentTo(
            CharacterMigrations.ImplementationTypes.Select(type => CharacterMigrations.VersionOf(Activator.CreateInstance(type)!)),
            "every migration class is registered");
        CharacterMigrations.LatestVersion.Should().Be(registered[^1]);
    }

    [Test]
    public void AFailedLaterPhaseCannotCheckpointAnEarlierHigherVersion()
    {
        var type = ServerAssembly.GetType("SWLOR.Game.Server.Service.MigrationService.ServerMigrationState")!;
        var state = Activator.CreateInstance(type, 20)!;
        var run = type.GetMethod("Run")!;
        run.Invoke(state, new object[] { new StandInMigration(22, MigrationExecutionType.PostDatabaseLoad), (Action<IServerMigration>)(_ => { }) });
        var later = new StandInMigration(21, MigrationExecutionType.PostCacheLoad);
        Action fail = () => run.Invoke(state, new object[]
        {
            later, (Action<IServerMigration>)(_ => throw new InvalidOperationException("failed item"))
        });
        fail.Should().Throw<TargetInvocationException>();
        type.GetProperty("Failed")!.GetValue(state).Should().Be(true);
        type.GetProperty("CompletedVersion")!.GetValue(state).Should().Be(20);

        var executed = false;
        Action retry = () => run.Invoke(state, new object[]
        {
            later, (Action<IServerMigration>)(_ => executed = true)
        });
        retry.Should().Throw<TargetInvocationException>();
        executed.Should().BeFalse();
    }

    [Test]
    public void SuccessfulPhasesKeepTheHighestCompletedVersion()
    {
        var type = ServerAssembly.GetType("SWLOR.Game.Server.Service.MigrationService.ServerMigrationState")!;
        var state = Activator.CreateInstance(type, 20)!;
        foreach (var migration in new IServerMigration[]
                 {
                     new StandInMigration(22, MigrationExecutionType.PostDatabaseLoad), new StandInMigration(21, MigrationExecutionType.PostCacheLoad),
                     new StandInMigration(22, MigrationExecutionType.PostCacheLoad),
                 })
            type.GetMethod("Run")!.Invoke(state, new object[] { migration, (Action<IServerMigration>)(_ => { }) });
        type.GetProperty("CompletedVersion")!.GetValue(state).Should().Be(22);
    }

    [Test]
    public void RetiredServerMigrations_StartNewDatabasesAtTheBaselineAndRejectOlderOnes()
    {
        var migration = ServerAssembly.GetType("SWLOR.Game.Server.Service.Migration")!;
        var baseline = (int)migration.GetField("RetiredServerMigrationVersion", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var resolve = migration.GetMethod("ResolveConfiguration", BindingFlags.NonPublic | BindingFlags.Static)!;
        ServerConfiguration Resolve(ServerConfiguration stored) => (ServerConfiguration)resolve.Invoke(null, new object[] { stored! })!;

        baseline.Should().Be(ReleasedServerVersion, "every server migration production has run is retired");
        Resolve(null!).MigrationVersion.Should().Be(baseline, "a new database has nothing for the retired migrations to change");
        Resolve(new ServerConfiguration { MigrationVersion = baseline - 1 }).Should().BeNull("this build no longer has the migrations an older database needs");
        var current = new ServerConfiguration { MigrationVersion = baseline };
        Resolve(current).Should().BeSameAs(current);

        var remaining = ServerAssembly.GetTypes()
            .Where(type => !type.IsAbstract && !type.IsInterface && typeof(IServerMigration).IsAssignableFrom(type))
            .Select(type => (IServerMigration)Activator.CreateInstance(type)!).ToArray();
        remaining.Should().OnlyContain(server => server.Version > baseline, "retired migrations are removed, not kept beside the baseline");
        remaining.Select(server => server.GetType()).Should().BeEquivalentTo(
            new[] { typeof(_33_NextReleaseServerMigration), typeof(_34_ConvertSpaceItems), typeof(_35_PlayerCityRevamp) },
            $"master's next release has one server migration ({NextServerVersion}), the space revamp's one stored-item pass " +
            "sits above it, and the city revamp's one pass follows it");
        new _33_NextReleaseServerMigration().Version.Should().Be(NextServerVersion);
        new _34_ConvertSpaceItems().ExecutionType.Should().Be(MigrationExecutionType.PostCacheLoad);
        new _34_ConvertSpaceItems().Version.Should().Be(SpaceServerVersion).And.BeGreaterThan(NextServerVersion);
        new _35_PlayerCityRevamp().ExecutionType.Should().Be(MigrationExecutionType.PostDatabaseLoad);
        new _35_PlayerCityRevamp().Version.Should().Be(CityServerVersion);
    }

    private static object? Invoke(string type, string method, params object[] args) =>
        ServerAssembly.GetType("SWLOR.Game.Server.Feature.MigrationDefinition." + type)!
            .GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, args);

    private sealed class StandInMigration : IServerMigration
    {
        public StandInMigration(int version, MigrationExecutionType executionType)
        {
            Version = version;
            ExecutionType = executionType;
        }

        public int Version { get; }
        public MigrationExecutionType ExecutionType { get; }
        public void Migrate() { }
    }
}
