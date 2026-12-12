using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.Game.Server.Service.TradeService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// What a server restart or crash does to space state a player paid for (SpaceRevampPlan sections 13 and 31, restart
/// state update): a Rift Run the restart cut short gives its key back at the key user's next login, a freight contract
/// still on time when the server went down gets its whole window again, and a ship at a lost Wild Space station goes to
/// the station's home port.
/// </summary>
public class SpaceRestartStateTests
{
    private static readonly DateTime Start = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private static string Root()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        directory.Should().NotBeNull();
        return directory!.FullName;
    }

    private static string ReadSource(params string[] relativePath) =>
        File.ReadAllText(relativePath.Aggregate(Path.Combine(Root(), "SWLOR.Game.Server"), Path.Combine)).Replace("\r\n", "\n");

    private static string Between(string source, string start, string end)
    {
        var from = source.IndexOf(start, StringComparison.Ordinal);
        from.Should().BeGreaterThan(-1, $"the source holds '{start}'");
        var to = source.IndexOf(end, from + start.Length, StringComparison.Ordinal);
        to.Should().BeGreaterThan(from, $"the source holds '{end}' after '{start}'");
        return source.Substring(from, to - from);
    }

    private static RiftRun KeyRun(int tierTenths = 30) => new()
    {
        Key = RiftRunTuning.Keys.Single(x => x.TierTenths == tierTenths),
        StartedAt = Start,
        NextAt = Start.AddSeconds(RiftRunTuning.WaveDelaySeconds),
        KeyUserId = "key-user",
    };

    // Rift Run key refund

    [Test]
    public void AnOpenRunWithASpentKey_OwesItsKeyOnARestart()
    {
        var run = KeyRun();
        RiftRunRules.RefundsKeyOnRestart(run).Should().BeTrue("it is saved as open before the save that spends the key");
        run.KeySpendSaved = true;
        RiftRunRules.RefundsKeyOnRestart(run).Should().BeTrue();

        foreach (var phase in new[] { RiftRunPhase.Waiting, RiftRunPhase.Fighting, RiftRunPhase.Advancing })
        {
            run.Phase = phase;
            RiftRunRules.RefundsKeyOnRestart(run).Should().BeTrue($"a run still {phase} was never finished");
        }
    }

    [Test]
    public void ASettledRun_OwesNoKey()
    {
        RiftRunRules.RefundsKeyOnRestart(null).Should().BeFalse();

        var cleared = KeyRun();
        cleared.Phase = RiftRunPhase.Returning;
        RiftRunRules.RefundsKeyOnRestart(cleared).Should().BeFalse("a cleared run has paid its spoils");

        var closing = KeyRun();
        closing.Phase = RiftRunPhase.Closing;
        RiftRunRules.RefundsKeyOnRestart(closing).Should().BeFalse("a closing run is over");

        var failed = KeyRun();
        failed.Failed = true;
        RiftRunRules.RefundsKeyOnRestart(failed).Should().BeFalse("a failed run spent its key");

        var refunded = KeyRun();
        refunded.KeyRefunded = true;
        RiftRunRules.RefundsKeyOnRestart(refunded).Should().BeFalse("the key is already on its way back");

        var dm = KeyRun();
        dm.KeyUserId = string.Empty;
        RiftRunRules.RefundsKeyOnRestart(dm).Should().BeFalse("a DM's pocket spends no key");
    }

    [Test]
    public void ARunCutShortByARestart_WaitsForItsKeyUsersLogin()
    {
        var run = KeyRun(50);
        var open = RiftRunRules.RecordOpenRun(run);
        open.RunId.Should().Be(run.Id);
        open.KeyUserId.Should().Be("key-user");
        open.KeyResref.Should().Be("rift_key_t5");
        open.KeyName.Should().Be(run.Key.Name);
        open.OpenedAt.Should().Be(Start);

        var other = RiftRunRules.RecordOpenRun(KeyRun(10));
        other.KeyUserId = "other-user";
        var earlier = RiftRunRules.RecordOpenRun(KeyRun(20));
        var openRuns = new Dictionary<string, OpenRiftRun> { [open.RunId] = open, [other.RunId] = other };
        var interrupted = new Dictionary<string, OpenRiftRun> { [earlier.RunId] = earlier };

        var moved = RiftRunRules.InterruptRuns(openRuns, interrupted);

        moved.Should().HaveCount(2);
        openRuns.Should().BeEmpty("a run is interrupted once");
        interrupted.Keys.Should().BeEquivalentTo(new[] { open.RunId, other.RunId, earlier.RunId }, "one waiting from an earlier restart stays");
    }

    [Test]
    public void ABrokenRecord_IsDroppedAtBoot()
    {
        var openRuns = new Dictionary<string, OpenRiftRun>
        {
            ["no-user"] = new() { RunId = "no-user", KeyResref = "rift_key_t1" },
            ["no-key"] = new() { RunId = "no-key", KeyUserId = "key-user" },
            ["no-id"] = new() { KeyUserId = "key-user", KeyResref = "rift_key_t1" },
            ["null"] = null,
        };
        var interrupted = new Dictionary<string, OpenRiftRun>();

        RiftRunRules.InterruptRuns(openRuns, interrupted).Should().BeEmpty();
        RiftRunRules.InterruptRuns(null, interrupted).Should().BeEmpty();
        interrupted.Should().BeEmpty();
        openRuns.Should().BeEmpty();
    }

    [Test]
    public void TheLogin_RefundsOnlyRunsTheCharacterFileHoldsAsSpent()
    {
        var spentInFile = RiftRunRules.RecordOpenRun(KeyRun(30));
        var notSaved = RiftRunRules.RecordOpenRun(KeyRun(40));
        var otherUser = RiftRunRules.RecordOpenRun(KeyRun(10));
        otherUser.KeyUserId = "other-user";
        var file = RiftRunRules.ParseSpentRuns(RiftRunRules.FormatSpentRuns(new[] { spentInFile.RunId, "settled-run" }));

        var (refund, drop) = RiftRunRules.SettleInterruptedRuns(new[] { spentInFile, notSaved, otherUser, null }, "key-user", file);

        refund.Should().Equal(spentInFile);
        drop.Should().Equal(new[] { notSaved }, "a file without the run still holds the pending mark, which returns the key itself");
        RiftRunRules.SettleInterruptedRuns(new[] { spentInFile }, "key-user", new List<string>()).Refund
            .Should().BeEmpty("a refund already given left the list in the save that gave the key");
    }

    [Test]
    public void TheSpentList_RoundTripsThroughTheCharacterFile()
    {
        RiftRunRules.FormatSpentRuns(new[] { "a", "b", "a", "", null }).Should().Be("a,b");
        RiftRunRules.ParseSpentRuns("a, b,,a").Should().Equal("a", "b");
        RiftRunRules.ParseSpentRuns(null).Should().BeEmpty();
        RiftRunRules.FormatSpentRuns(null).Should().BeEmpty();
    }

    [Test]
    public void TheRunIsSavedBeforeTheSpend_AndTheSpendNamesTheRun()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");
        var open = Between(runs, "private static void OpenSpentRiftKey(", "private static RiftKeySpend GetRiftKeySpend(");
        var record = open.IndexOf("RecordOpenRiftRun(run);", StringComparison.Ordinal);
        var list = open.IndexOf("SetSpentRiftRuns(user, GetSpentRiftRuns(user).Append(run.Id));", StringComparison.Ordinal);
        var clear = open.IndexOf("ObjectPlugin.DeleteString(user, PendingRiftKeyVariable);", StringComparison.Ordinal);
        var save = open.IndexOf("if (CharacterCheckpoint.Save(user))", StringComparison.Ordinal);
        record.Should().BeGreaterThan(0).And.BeLessThan(list, "a stop between the saves finds the pending mark, and the record is dropped at login");
        list.Should().BeLessThan(save, "the save that clears the mark lists the run as spent");
        clear.Should().BeGreaterThan(list).And.BeLessThan(save);

        // A refund instead of the spend takes the run off the list with the mark put back, so the file never holds both.
        var settled = Between(runs, "private static RiftKeySpend GetRiftKeySpend(", "public static void ReturnPendingRiftKey()");
        settled.IndexOf("SetSpentRiftRuns(player, GetSpentRiftRuns(player).Where(x => x != run.Id));", StringComparison.Ordinal)
            .Should().BeGreaterThan(settled.IndexOf("run.KeyRefunded = true;", StringComparison.Ordinal))
            .And.BeLessThan(settled.IndexOf("ObjectPlugin.SetString(player, PendingRiftKeyVariable, resref, true);", StringComparison.Ordinal));
    }

    [Test]
    public void ASettledRun_DropsItsRecord_EvenADmCloseOrARestartBeforeItsTick()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");

        // A cleared run drops its record in the same save as its spoils.
        var pay = Between(runs, "private static void PayRiftRun(", "public static void DeliverPendingRiftRunPayout()");
        var forget = pay.IndexOf("ForgetOpenRiftRun(run);", StringComparison.Ordinal);
        forget.Should().BeGreaterThan(pay.IndexOf("var spend = GetRiftKeySpend(run);", StringComparison.Ordinal));
        forget.Should().BeLessThan(pay.IndexOf("SaveIncursions();", StringComparison.Ordinal));

        // A failed, abandoned or closing run drops it too, and so does a DM's close at once.
        var process = Between(runs, "private static void ProcessRiftRun(RiftRun run)", "private static void SpawnRiftWave(");
        process.Should().Contain("if (!RiftRunRules.RefundsKeyOnRestart(run) && ForgetOpenRiftRun(run))\n                SaveIncursions();");
        process.IndexOf("if (ForgetOpenRiftRun(run))", StringComparison.Ordinal).Should()
            .BeLessThan(process.IndexOf("CloseRiftPocket(run);", StringComparison.Ordinal));
        var close = Between(ReadSource("Service", "SpaceDmTools.cs").Replace("\r\n", "\n"), "public static (bool Closed, string Message) DmCloseRiftPocket(", "public static List<string> DmListRiftPockets()");
        close.IndexOf("if (ForgetOpenRiftRun(run))\n                SaveIncursions();", StringComparison.Ordinal).Should()
            .BeGreaterThan(close.IndexOf("run.Phase = RiftRunPhase.Closing;", StringComparison.Ordinal));

        // The forget also takes the run off an online key user's list.
        Between(runs, "private static bool ForgetOpenRiftRun(RiftRun run)", "/// <summary>The run a ship is in")
            .Should().Contain("SetSpentRiftRuns(keyUser, GetSpentRiftRuns(keyUser).Where(x => x != run.Id));");
    }

    [Test]
    public void TheBootInterruptsOpenRuns_AndTheLoginGivesTheKeyOnceInOneSave()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");
        var boot = Between(runs, "[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void RefundInterruptedRiftRuns()", "public static void DeliverRiftKeyRefund()");
        boot.Should().Contain("RiftRunRules.InterruptRuns(state.OpenRiftRuns, state.PendingRiftKeyRefunds);");
        boot.IndexOf("SaveIncursions();", StringComparison.Ordinal).Should()
            .BeGreaterThan(boot.IndexOf("RiftRunRules.InterruptRuns(", StringComparison.Ordinal));

        var login = Between(runs, "public static void DeliverRiftKeyRefund()", "public static void CollectRiftKeyRefund(uint player)");
        login.Should().Contain("DelayCommand(6f, () => CollectRiftKeyRefund(player));");

        var collect = Between(runs, "public static void CollectRiftKeyRefund(uint player)", "private static List<string> GetSpentRiftRuns(");
        var give = collect.IndexOf("FarmItems.GiveToInventory(player, run.KeyResref, 1)", StringComparison.Ordinal);
        var unlist = collect.IndexOf("spent.Remove(run.RunId);", StringComparison.Ordinal);
        var save = collect.IndexOf("if (!CharacterCheckpoint.Save(player))", StringComparison.Ordinal);
        var drop = collect.IndexOf("pending.Remove(run.RunId);\n                SaveIncursions();", StringComparison.Ordinal);
        give.Should().BeGreaterThan(0).And.BeLessThan(unlist);
        unlist.Should().BeLessThan(save, "the key and the run leaving the list are in one character save");
        drop.Should().BeGreaterThan(save, "the record goes only after that save, and a record the file no longer lists is dropped");
        collect.Should().Contain("RiftRunRules.SettleInterruptedRuns(pending.Values.ToList(), playerId, spent);");

        var state = ReadSource("Entity", "IncursionState.cs");
        state.Should().Contain("public Dictionary<string, OpenRiftRun> OpenRiftRuns { get; set; }");
        state.Should().Contain("public Dictionary<string, OpenRiftRun> PendingRiftKeyRefunds { get; set; }");
    }

    [Test]
    public void APlannedRestart_PausesTheRunsSoTheMassLogoutFailsNone()
    {
        var tick = Between(ReadSource("Service", "SpaceRiftRuns.cs"), "private static void ProcessRiftRuns()", "private static void ProcessRiftRun(RiftRun run)");
        var restarting = tick.IndexOf("if (ServerRestart.IsRestarting)", StringComparison.Ordinal);
        restarting.Should().BeGreaterThan(0).And.BeLessThan(tick.IndexOf("foreach (var run in _riftRuns.Values.ToList())", StringComparison.Ordinal));
        var paused = tick[restarting..tick.IndexOf("foreach (var run in _riftRuns.Values.ToList())", StringComparison.Ordinal)];
        paused.Should().Contain("_riftRuns.Values.Where(x => !RiftRunRules.RefundsKeyOnRestart(x))", "a run already settled still drops its record")
            .And.Contain("return;");
        ReadSource("Service", "ServerRestart.cs").Should().Contain("IsRestarting = true;", "booting players for a restart sets the flag first");
    }

    // Freight deadlines

    private static FreightContract Contract(int windowMinutes = 40, int acceptedMinutesBeforeStart = 0) => new()
    {
        Id = "contract",
        Destination = TradeExchangeType.Hutlar,
        AcceptedAt = Start.AddMinutes(-acceptedMinutesBeforeStart),
        Deadline = Start.AddMinutes(windowMinutes - acceptedMinutesBeforeStart),
    };

    private static ServerRestartGap Gap(DateTime stoppedAt, DateTime bootedAt) => new() { StoppedAt = stoppedAt, BootedAt = bootedAt };

    [Test]
    public void AContractOnTimeWhenTheServerWentDown_GetsItsWholeWindowFromTheBoot()
    {
        // Accepted 30 minutes before the server went down with a 40-minute window; back up 5 minutes later.
        var contract = Contract(40, 30);
        var lastAlive = Start;
        var boot = Start.AddMinutes(5);

        FreightContractRules.RestartDeadline(contract, lastAlive, boot).Should().BeTrue();
        contract.Deadline.Should().Be(boot.AddMinutes(40));
        contract.DeadlineRestartedAt.Should().Be(boot);

        FreightContractRules.RestartDeadline(contract, lastAlive, boot).Should().BeFalse("it applies once per boot");
        contract.Deadline.Should().Be(boot.AddMinutes(40));

        // A second restart gives the same whole window again, counted from that boot.
        var lastAlive2 = boot.AddMinutes(20);
        var boot2 = lastAlive2.AddMinutes(3);
        FreightContractRules.RestartDeadline(contract, lastAlive2, boot2).Should().BeTrue();
        contract.Deadline.Should().Be(boot2.AddMinutes(40));
        contract.DeadlineRestartedAt.Should().Be(boot2);
    }

    [Test]
    public void ALateOrNewContract_KeepsItsDeadline()
    {
        var late = Contract(40, 50);
        var lateDeadline = late.Deadline;
        FreightContractRules.RestartDeadline(late, Start, Start.AddMinutes(5)).Should().BeFalse("it was already late when the server went down");
        late.Deadline.Should().Be(lateDeadline);

        var dueAtTheStop = Contract(40, 40);
        FreightContractRules.RestartDeadline(dueAtTheStop, Start, Start.AddMinutes(5)).Should().BeFalse("due the moment the server stopped is late");

        var accepted = Contract(40, -10);
        FreightContractRules.RestartDeadline(accepted, Start, Start.AddMinutes(5)).Should().BeFalse("accepted after the boot");

        var unknown = Contract(40, 30);
        FreightContractRules.RestartDeadline(unknown, default, Start.AddMinutes(5)).Should().BeFalse("no saved heartbeat says when the server went down");
        FreightContractRules.RestartDeadline(unknown, Start, default).Should().BeFalse();
        FreightContractRules.RestartDeadline(null, Start, Start.AddMinutes(5)).Should().BeFalse();
        FreightContractRules.RestartDeadline(unknown, (IEnumerable<ServerRestartGap>)null).Should().BeFalse();
    }

    [Test]
    public void APlayerOfflineThroughTwoRestarts_GetsTheWindowForEachOneTheContractWasOnTimeAt()
    {
        // Due during the first downtime; the server crashed 10 minutes after the first boot; the owner logs in after the second.
        var contract = Contract(40, 35);
        var first = Gap(Start, Start.AddMinutes(10));
        var second = Gap(first.BootedAt.AddMinutes(10), first.BootedAt.AddMinutes(14));

        FreightContractRules.RestartDeadline(contract, new[] { second, first }).Should().BeTrue();
        contract.Deadline.Should().Be(second.BootedAt.AddMinutes(40), "it was on time at the first stop, and again at the second");
        contract.DeadlineRestartedAt.Should().Be(second.BootedAt);
        FreightContractRules.RestartDeadline(contract, new[] { first, second }).Should().BeFalse("each restart applies once");

        // One that ran out while the server was up between the restarts stays late.
        var expired = Contract(40, 35);
        var longUp = Gap(first.BootedAt.AddMinutes(90), first.BootedAt.AddMinutes(95));
        FreightContractRules.RestartDeadline(expired, new[] { first, longUp }).Should().BeTrue();
        expired.Deadline.Should().Be(first.BootedAt.AddMinutes(40), "the second restart came after the window ran out");
    }

    [Test]
    public void TheRestartHistory_KeepsTheRecentRestartsOldestFirst()
    {
        var week = TimeSpan.FromDays(7);
        var old = Gap(Start.AddDays(-8), Start.AddDays(-8).AddMinutes(5));
        var recent = Gap(Start.AddDays(-1), Start.AddDays(-1).AddMinutes(5));

        var history = ServerUptime.AddRestart(new[] { recent, old, null }, Start, Start.AddMinutes(4), week);
        history.Select(x => x.BootedAt).Should().Equal(recent.BootedAt, Start.AddMinutes(4));
        history[^1].StoppedAt.Should().Be(Start);

        ServerUptime.AddRestart(null, default, Start, week).Should().BeEmpty("a first boot has no previous heartbeat");
        ServerUptime.AddRestart(new[] { recent }, default, Start, week).Should().Equal(recent);
        ServerUptime.RestartHistory.Should().BeGreaterThan(TimeSpan.FromDays(1));
    }

    [Test]
    public void AnAgentCourier_IsRestartedTheSameWay()
    {
        var courier = FreightContractRules.AgentCourier("mission", TradeExchangeType.Viscara, TradeExchangeType.MonCala, "ship", 10, 30, Start.AddMinutes(-10));
        FreightContractRules.RestartDeadline(courier, Start, Start.AddMinutes(2)).Should().BeTrue();
        courier.Deadline.Should().Be(Start.AddMinutes(32));
    }

    [Test]
    public void TheLoginRestartsDeadlinesFromTheRestartHistory_AndTheHeartbeatSurvivesAFailedSave()
    {
        var freight = ReadSource("Service", "TradeFreight.cs");
        var login = Between(freight, "[NWNEventHandler(ScriptName.OnModuleEnter)]\n        public static void RestartFreightDeadlines()", "/// <summary>Finishes a delivery");
        login.Should().Contain("RestartFreightDeadlines(player, ServerUptime.Restarts);");
        login.Should().Contain("FreightContractRules.RestartDeadline(x, gaps)");
        login.Should().Contain("DB.Set(dbPlayer);");

        var uptime = ReadSource("Service", "ServerUptime.cs");
        var load = Between(uptime, "[NWNEventHandler(ScriptName.OnModuleLoad)]", "public static List<ServerRestartGap> AddRestart(");
        load.IndexOf("BootedAtUtc = DateTime.UtcNow;", StringComparison.Ordinal).Should().BeLessThan(load.IndexOf("SaveHeartbeat();", StringComparison.Ordinal));
        load.Should().Contain("Scheduler.ScheduleRepeating(SaveHeartbeat, HeartbeatInterval);");
        var save = uptime[uptime.IndexOf("private static void SaveHeartbeat()", StringComparison.Ordinal)..];
        save.IndexOf("try", StringComparison.Ordinal).Should().BeLessThan(save.IndexOf("DB.Get<ServerHeartbeat>", StringComparison.Ordinal),
            "a failed read or write is logged and retried, never thrown out of the load");
        save.IndexOf("heartbeat.Restarts = AddRestart(heartbeat.Restarts, heartbeat.LastAliveAt, BootedAtUtc, RestartHistory);", StringComparison.Ordinal)
            .Should().BeLessThan(save.IndexOf("_heartbeat.LastAliveAt = DateTime.UtcNow;", StringComparison.Ordinal),
                "the previous run's heartbeat is read before this run overwrites it");
        save.Should().Contain("catch (Exception ex)");
        ServerUptime.HeartbeatInterval.Should().Be(TimeSpan.FromMinutes(1));
    }

    // Wild Space station home port

    private static IEnumerable<(PlanetType, PropertyLocation)> StationHomes() =>
        StationTuning.Anchors.Select(x => (x.HomePlanet, new PropertyLocation { AreaResref = x.AreaResref, X = x.X, Y = x.Y }));

    private static PropertyLocation OrbitAt(string areaResref, float x, float y) => new() { AreaResref = areaResref, X = x, Y = y, Z = 3f };

    [Test]
    public void AWildSpaceSystem_ResolvesToItsStationsHomePort()
    {
        var wildAnchors = StationTuning.Anchors.Where(x => x.IsWildSpace).ToList();
        wildAnchors.Should().NotBeEmpty();
        var noPlanets = Array.Empty<(PlanetType, PropertyLocation)>();
        foreach (var anchor in wildAnchors)
        {
            anchor.HomePlanet.Should().NotBe(PlanetType.Invalid, $"{anchor.Id} has a home port");
            StarshipDockReturn.FindOrbitPlanet(OrbitAt(anchor.AreaResref, anchor.X + 4f, anchor.Y - 3f), noPlanets, StationHomes())
                .Should().Be(anchor.HomePlanet, $"a ship docked at {anchor.Id} goes to its home port");
        }

        StarshipDockReturn.FindOrbitPlanet(OrbitAt("space_wspulsar", 60f, 150f), noPlanets).Should().Be(PlanetType.Invalid,
            "without the station anchors a Wild Space system has no planet");
        StarshipDockReturn.FindOrbitPlanet(OrbitAt("space_midrim1", 60f, 150f), noPlanets, StationHomes()).Should().Be(PlanetType.Invalid,
            "a system with neither a planet nor a station keeps the safe dock");
    }

    [Test]
    public void APlanetOrbit_StillResolvesToItsNearestPlanet()
    {
        // The station anchors are a fallback only: a planet's orbit in the area wins even when an anchor is nearer.
        var planets = new[] { (PlanetType.Tatooine, OrbitAt("tatooineorbit", 80f, 52f)) };
        var tatooine1 = StationTuning.Anchors.Single(x => x.Id == "Tatooine1");
        StarshipDockReturn.FindOrbitPlanet(OrbitAt("tatooineorbit", tatooine1.X, tatooine1.Y), planets, StationHomes())
            .Should().Be(PlanetType.Tatooine);
    }

    [Test]
    public void AShipAtALostWildSpaceStation_GoesToTheStationsHomePort_NotItsLastDockManyJumpsAway()
    {
        var pulsar = StationTuning.Anchors.Single(x => x.Id == "VeshPulsar1");
        var home = (Landing: OrbitAt("dathomir_landing", 1f, 1f), Orbit: OrbitAt("space_dathomir", 2f, 2f));
        var korriban = (Landing: OrbitAt("korriban_landing", 5f, 5f), Orbit: OrbitAt("space_korriban", 6f, 6f));
        (PropertyLocation Landing, PropertyLocation Orbit)? Starport(PlanetType planet) => planet switch
        {
            PlanetType.Dathomir => home,
            PlanetType.Korriban => korriban,
            _ => null,
        };
        (PropertyLocation Landing, PropertyLocation Orbit)? AreaStarport(string area) =>
            area == "dathomir_landing" ? home : area == "korriban_landing" ? korriban : null;

        var positions = new Dictionary<PropertyLocationType, PropertyLocation>
        {
            [PropertyLocationType.DockPosition] = new() { InstancePropertyId = "lost-station-starport" },
            [PropertyLocationType.SpacePosition] = OrbitAt(pulsar.AreaResref, pulsar.X + 10f, pulsar.Y),
            [PropertyLocationType.LastNPCDockPosition] = korriban.Landing,
            [PropertyLocationType.LastNPCSpacePosition] = korriban.Orbit,
        };

        var result = StarshipDockReturn.ReturnToSafeDock(positions, _ => false, _ => false, AreaStarport,
            getOrbitStarport: orbit => Starport(StarshipDockReturn.FindOrbitPlanet(orbit, Array.Empty<(PlanetType, PropertyLocation)>(), StationHomes())));

        result.Should().Be(StarshipDockReturnResult.ReturnedFromMissingStarport);
        pulsar.HomePlanet.Should().Be(PlanetType.Dathomir);
        positions[PropertyLocationType.DockPosition].Should().BeEquivalentTo(home.Landing);
        positions[PropertyLocationType.SpacePosition].Should().BeEquivalentTo(home.Orbit);
        positions[PropertyLocationType.LastNPCDockPosition].Should().BeEquivalentTo(home.Landing, "the home port is its safe dock from now on");
    }

    [Test]
    public void TheBootPassesTheStationAnchorsToTheOrbitLookup()
    {
        var orbit = Between(ReadSource("Service", "Property.cs"), "private static (PropertyLocation Landing, PropertyLocation Orbit)? GetOrbitStarport(", "private static (PropertyLocation Landing, PropertyLocation Orbit)? GetStarportOfPlanet(");
        orbit.Should().Contain("StationTuning.Anchors");
        orbit.Should().Contain("StarshipDockReturn.FindOrbitPlanet(orbit, planetOrbits, stationHomes)");
    }
}
