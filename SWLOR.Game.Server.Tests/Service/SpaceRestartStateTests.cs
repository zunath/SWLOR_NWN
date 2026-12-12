using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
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
        KeySpendSaved = true,
    };

    // Rift Run key refund

    [Test]
    public void AnOpenRunWithASavedSpend_OwesItsKeyOnARestart()
    {
        var run = KeyRun();
        RiftRunRules.RefundsKeyOnRestart(run).Should().BeTrue();

        foreach (var phase in new[] { RiftRunPhase.Waiting, RiftRunPhase.Fighting, RiftRunPhase.Advancing })
        {
            run.Phase = phase;
            RiftRunRules.RefundsKeyOnRestart(run).Should().BeTrue($"a run still {phase} was never finished");
        }
    }

    [Test]
    public void ASettledOrUnspentRun_OwesNoKey()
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

        var unsaved = KeyRun();
        unsaved.KeySpendSaved = false;
        RiftRunRules.RefundsKeyOnRestart(unsaved).Should().BeFalse("the character file still holds the pending key mark, which returns the key at login");

        var refunded = KeyRun();
        refunded.KeyRefunded = true;
        RiftRunRules.RefundsKeyOnRestart(refunded).Should().BeFalse("the key is already on its way back");

        var dm = KeyRun();
        dm.KeyUserId = string.Empty;
        RiftRunRules.RefundsKeyOnRestart(dm).Should().BeFalse("a DM's pocket spends no key");
    }

    [Test]
    public void ARunCutShortByARestart_BecomesAKeyRefundForItsKeyUser()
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
        var openRuns = new Dictionary<string, OpenRiftRun> { [open.RunId] = open, [other.RunId] = other };
        var refunds = new Dictionary<string, IncursionPayout>();

        var refunded = RiftRunRules.RefundInterruptedRuns(openRuns, refunds);

        refunded.Should().HaveCount(2);
        openRuns.Should().BeEmpty("a run is refunded once");
        refunds["key-user"].Items.Should().Equal("rift_key_t5");
        refunds["key-user"].Credits.Should().Be(0, "the key comes back, nothing else");
        refunds["key-user"].RegionName.Should().Be(run.Key.Name);
        refunds["other-user"].Items.Should().Equal("rift_key_t1");
    }

    [Test]
    public void RefundsForTheSameKeyUser_AddUp()
    {
        var refunds = new Dictionary<string, IncursionPayout>
        {
            ["key-user"] = new() { Id = "waiting", Items = new List<string> { "rift_key_t2" } },
        };
        var openRuns = new Dictionary<string, OpenRiftRun>
        {
            ["run"] = RiftRunRules.RecordOpenRun(KeyRun(30)),
        };

        RiftRunRules.RefundInterruptedRuns(openRuns, refunds);

        refunds["key-user"].Id.Should().Be("waiting", "a refund still waiting from an earlier restart keeps its delivery mark");
        refunds["key-user"].Items.Should().Equal("rift_key_t2", "rift_key_t3");
    }

    [Test]
    public void ABrokenRecord_RefundsNothingAndIsDropped()
    {
        var openRuns = new Dictionary<string, OpenRiftRun>
        {
            ["no-user"] = new() { RunId = "no-user", KeyResref = "rift_key_t1" },
            ["no-key"] = new() { RunId = "no-key", KeyUserId = "key-user" },
            ["null"] = null,
        };
        var refunds = new Dictionary<string, IncursionPayout>();

        RiftRunRules.RefundInterruptedRuns(openRuns, refunds).Should().BeEmpty();
        RiftRunRules.RefundInterruptedRuns(null, refunds).Should().BeEmpty();
        refunds.Should().BeEmpty();
        openRuns.Should().BeEmpty();
    }

    [Test]
    public void TheRunSavesItsOpenRecordWhereTheSpendIsSaved_AndDropsItWhenSettled()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");

        // Every place that marks the spend saved also records the run as open.
        var saved = System.Text.RegularExpressions.Regex.Matches(runs, @"run\.KeySpendSaved = true;\s*\n\s*(\S+)");
        saved.Count.Should().Be(3);
        foreach (System.Text.RegularExpressions.Match match in saved)
            match.Groups[1].Value.Should().Be("RecordOpenRiftRun(run);");

        // A cleared run drops its record in the same save as its spoils.
        var pay = Between(runs, "private static void PayRiftRun(", "public static void DeliverPendingRiftRunPayout()");
        var forget = pay.IndexOf("ForgetOpenRiftRun(run);", StringComparison.Ordinal);
        forget.Should().BeGreaterThan(pay.IndexOf("var spend = GetRiftKeySpend(run);", StringComparison.Ordinal));
        forget.Should().BeLessThan(pay.IndexOf("SaveIncursions();", StringComparison.Ordinal));

        // A withheld payout (a refunded key) saves nothing: its key was never saved as spent, so it has no record.
        var withheld = KeyRun();
        withheld.KeySpendSaved = false;
        withheld.KeyRefunded = true;
        RiftRunRules.RefundsKeyOnRestart(withheld).Should().BeFalse();

        // A failed, abandoned or closing run (a DM's close included) drops it too.
        var process = Between(runs, "private static void ProcessRiftRun(RiftRun run)", "private static void SpawnRiftWave(");
        process.Should().Contain("if (!RiftRunRules.RefundsKeyOnRestart(run) && ForgetOpenRiftRun(run))\n                SaveIncursions();");
        process.IndexOf("if (ForgetOpenRiftRun(run))", StringComparison.Ordinal).Should()
            .BeLessThan(process.IndexOf("CloseRiftPocket(run);", StringComparison.Ordinal));
    }

    [Test]
    public void TheBootRefundsInterruptedRuns_AndTheLoginHandsTheKeyOut()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");
        var boot = Between(runs, "[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void RefundInterruptedRiftRuns()", "public static void DeliverRiftKeyRefund()");
        boot.Should().Contain("RiftRunRules.RefundInterruptedRuns(state.OpenRiftRuns, state.PendingRiftKeyRefunds);");
        boot.IndexOf("SaveIncursions();", StringComparison.Ordinal).Should()
            .BeGreaterThan(boot.IndexOf("RiftRunRules.RefundInterruptedRuns(", StringComparison.Ordinal));

        var login = Between(runs, "[NWNEventHandler(ScriptName.OnModuleEnter)]\n        public static void DeliverRiftKeyRefund()", "private static void RecordOpenRiftRun(");
        login.Should().Contain("DelayCommand(6f, () => CollectRiftKeyRefund(player));");
        login.Should().Contain("CollectPendingPayout(player, pending, playerId, \"Rift Key refund\", \"RIFT KEY REFUND\");",
            "the key goes through the marked, saved payout delivery, so it is never given twice");

        var state = ReadSource("Entity", "IncursionState.cs");
        state.Should().Contain("public Dictionary<string, OpenRiftRun> OpenRiftRuns { get; set; }");
        state.Should().Contain("public Dictionary<string, IncursionPayout> PendingRiftKeyRefunds { get; set; }");
    }

    [Test]
    public void APlannedRestart_PausesTheRunsSoTheMassLogoutFailsNone()
    {
        var tick = Between(ReadSource("Service", "SpaceRiftRuns.cs"), "private static void ProcessRiftRuns()", "private static void ProcessRiftRun(RiftRun run)");
        tick.IndexOf("if (ServerRestart.IsRestarting)\n                return;", StringComparison.Ordinal).Should()
            .BeGreaterThan(0).And.BeLessThan(tick.IndexOf("foreach (var run in _riftRuns.Values.ToList())", StringComparison.Ordinal));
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
    }

    [Test]
    public void AnAgentCourier_IsRestartedTheSameWay()
    {
        var courier = FreightContractRules.AgentCourier("mission", TradeExchangeType.Viscara, TradeExchangeType.MonCala, "ship", 10, 30, Start.AddMinutes(-10));
        FreightContractRules.RestartDeadline(courier, Start, Start.AddMinutes(2)).Should().BeTrue();
        courier.Deadline.Should().Be(Start.AddMinutes(32));
    }

    [Test]
    public void TheLoginRestartsDeadlinesFromTheSavedHeartbeat()
    {
        var freight = ReadSource("Service", "TradeFreight.cs");
        var login = Between(freight, "[NWNEventHandler(ScriptName.OnModuleEnter)]\n        public static void RestartFreightDeadlines()", "/// <summary>Finishes a delivery");
        login.Should().Contain("RestartFreightDeadlines(player, ServerUptime.PreviousLastAliveUtc, ServerUptime.BootedAtUtc);");
        login.Should().Contain("FreightContractRules.RestartDeadline(x, lastAliveUtc, bootUtc)");
        login.Should().Contain("DB.Set(dbPlayer);");

        var uptime = ReadSource("Service", "ServerUptime.cs");
        var load = Between(uptime, "[NWNEventHandler(ScriptName.OnModuleLoad)]", "private static void SaveHeartbeat()");
        load.IndexOf("PreviousLastAliveUtc = DB.Get<ServerHeartbeat>", StringComparison.Ordinal).Should()
            .BeLessThan(load.IndexOf("SaveHeartbeat();", StringComparison.Ordinal), "the previous run's heartbeat is read before this run overwrites it");
        load.Should().Contain("Scheduler.ScheduleRepeating(SaveHeartbeat, HeartbeatInterval);");
        ServerUptimeInterval().Should().Be(TimeSpan.FromMinutes(1));
    }

    private static TimeSpan ServerUptimeInterval() => SWLOR.Game.Server.Service.ServerUptime.HeartbeatInterval;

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
