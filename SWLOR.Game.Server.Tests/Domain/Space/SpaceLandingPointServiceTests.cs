using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the landing point registry, a part of the space service whose state used to be static and now belongs to the
/// instance. The engine is a fake with local variables and the planet service is scripted; the part reaches nothing else.
/// </summary>
[TestFixture]
public class SpaceLandingPointServiceTests
{
    private const uint Waypoint1 = 2001;
    private const uint Waypoint2 = 2002;
    private const uint Waypoint3 = 2003;
    private const uint ViscaraArea = 3001;
    private const uint UnknownArea = 3002;

    private FakeNWScript _engine = null!;
    private LocalVariables _locals = null!;
    private IDisposable _scope = null!;
    private SpaceLandingPointService _space = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _locals = new LocalVariables(_engine);
        _engine.SetReturnHandler("GetLocation", arguments => EngineStructures.Create<Location>((nint)(uint)arguments[0]!));
        _engine.SetReturnHandler("GetName", arguments => "Dock " + arguments[0]);
        _scope = NWScriptRuntime.Override(_engine);
        _space = NewLandingPoints();
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private static SpaceLandingPointService NewLandingPoints()
    {
        var planet = ScriptedProxy.Create<IPlanetService>(out var scripted);
        scripted.On("GetPlanetType", arguments => (uint)arguments[0]! == ViscaraArea ? PlanetType.Viscara : PlanetType.Invalid);

        return new SpaceLandingPointService(planet);
    }

    // ---- landing points

    [Test]
    public void RegisterLandingPoint_OnARecognizedPlanet_AddsADockPointNamedAfterTheWaypoint()
    {
        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);

        var points = _space.GetDockPointsByPlanet(PlanetType.Viscara);
        points.Should().ContainSingle();
        var point = points.Values.Single();
        point.Name.Should().Be("Dock " + Waypoint1);
        point.IsNPC.Should().BeTrue();
        point.PropertyId.Should().BeEmpty();
        _locals.String(Waypoint1, "STARSHIP_DOCKPOINT_ID").Should().Be(points.Keys.Single());
    }

    [Test]
    public void RegisterLandingPoint_OnAnUnrecognizedPlanet_IsIgnored()
    {
        _space.RegisterLandingPoint(Waypoint1, UnknownArea, true, string.Empty);

        _space.GetDockPointsByPlanet(PlanetType.Viscara).Should().BeEmpty();
        _locals.Has(Waypoint1, "STARSHIP_DOCKPOINT_ID").Should().BeFalse();
    }

    [Test]
    public void RegisterLandingPoint_ForAWaypointAlreadyRegistered_KeepsOnePoint()
    {
        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);
        var id = _space.GetDockPointsByPlanet(PlanetType.Viscara).Keys.Single();

        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);

        _space.GetDockPointsByPlanet(PlanetType.Viscara).Keys.Should().Equal(id);
    }

    [Test]
    public void RegisterLandingPoint_ForAPlayerStarport_ReplacesTheEarlierDockOfThatProperty()
    {
        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, false, "property-1");
        _space.RegisterLandingPoint(Waypoint2, ViscaraArea, false, "property-1");
        _space.RegisterLandingPoint(Waypoint3, ViscaraArea, false, "property-2");

        var points = _space.GetDockPointsByPlanet(PlanetType.Viscara).Values;
        points.Select(x => x.PropertyId).Should().BeEquivalentTo("property-1", "property-2");
        points.Should().OnlyContain(x => x.Name == string.Empty && !x.IsNPC, "a property dock is named by its property, not its waypoint");
    }

    [Test]
    public void RemoveLandingPoint_ForgetsThatWaypointOnly()
    {
        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);
        _space.RegisterLandingPoint(Waypoint2, ViscaraArea, true, string.Empty);

        _space.RemoveLandingPoint(Waypoint1, ViscaraArea);

        _space.GetDockPointsByPlanet(PlanetType.Viscara).Values.Select(x => x.Name).Should().Equal("Dock " + Waypoint2);
    }

    [Test]
    public void RemoveLandingPointByPropertyId_RemovesEveryDockOfThatPropertyOnly()
    {
        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);
        _space.RegisterLandingPoint(Waypoint2, ViscaraArea, false, "property-1");

        _space.RemoveLandingPointByPropertyId(string.Empty);
        _space.GetDockPointsByPlanet(PlanetType.Viscara).Should().HaveCount(2, "a blank id removes nothing");

        _space.RemoveLandingPointByPropertyId("property-1");
        _space.GetDockPointsByPlanet(PlanetType.Viscara).Values.Select(x => x.Name).Should().Equal("Dock " + Waypoint1);
    }

    [Test]
    public void GetDockPointsByPlanet_ReturnsACopyOfTheRegistry()
    {
        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);

        _space.GetDockPointsByPlanet(PlanetType.Viscara).Clear();

        _space.GetDockPointsByPlanet(PlanetType.Viscara).Should().ContainSingle();
        _space.GetDockPointsByPlanet(PlanetType.Tatooine).Should().BeEmpty();
    }

    // ---- loading the landing points at boot (AssignLandingPointIds, boot only, then LoadLandingPoints, rerun)

    private const uint Waypoint4 = 2004;
    private const uint ObjectInvalid = 0x7F000000;
    private const string DockIdVariable = "STARSHIP_DOCKPOINT_ID";

    /// <summary>
    /// The module's dock waypoints: 1 and 2 on Viscara (2 with a stale id an earlier boot left), 3 on an unknown planet and
    /// 4 the dock of a player starport, registered before (the property loader runs earlier in mod_load).
    /// </summary>
    private void PlaceTheDockWaypoints(SpaceLandingPointService space)
    {
        var waypoints = new[] { Waypoint1, Waypoint2, Waypoint3, Waypoint4 };
        _engine.SetReturnHandler("GetObjectByTag", arguments =>
            (string)arguments[0]! == "STARSHIP_DOCKPOINT" && (int)arguments[1]! < waypoints.Length ? waypoints[(int)arguments[1]!] : ObjectInvalid);
        _engine.SetReturnHandler("GetIsObjectValid", arguments => (uint)arguments[0]! != ObjectInvalid);
        _engine.SetReturnHandler("GetArea", arguments => (uint)arguments[0]! == Waypoint3 ? UnknownArea : ViscaraArea);
        _engine.SetLocalString(Waypoint2, DockIdVariable, "stale-id");
        space.RegisterLandingPoint(Waypoint4, ViscaraArea, false, "property-1");
        _locals.ClearCalls();
    }

    /// <summary>The registry as text, in order, with each key checked against the id its waypoint carries.</summary>
    private List<string> Registry(SpaceLandingPointService space)
    {
        return space.GetDockPointsByPlanet(PlanetType.Viscara)
            .Select(entry =>
            {
                var waypoint = new[] { Waypoint1, Waypoint2, Waypoint3, Waypoint4 }.Single(id => _locals.String(id, DockIdVariable) == entry.Key);
                return $"{waypoint} {entry.Value.Name}|{entry.Value.IsNPC}|{entry.Value.PropertyId}|{entry.Value.Location.Handle}";
            })
            .ToList();
    }

    [Test]
    public void AssignLandingPointIds_then_LoadLandingPoints_register_the_dock_waypoints_as_registering_each_one_as_an_npc_dock_did()
    {
        // What the single handler did: RegisterLandingPoint(waypoint, its area, NPC, no property) for every dock waypoint.
        PlaceTheDockWaypoints(_space);
        for (var nth = 0; nth < 4; nth++)
        {
            var waypoint = _engine.GetObjectByTag("STARSHIP_DOCKPOINT", nth);
            _space.RegisterLandingPoint(waypoint, _engine.GetArea(waypoint), true, string.Empty);
        }
        var expected = Registry(_space);
        _scope.Dispose();

        _engine = new FakeNWScript();
        _locals = new LocalVariables(_engine);
        _engine.SetReturnHandler("GetLocation", arguments => EngineStructures.Create<Location>((nint)(uint)arguments[0]!));
        _engine.SetReturnHandler("GetName", arguments => "Dock " + arguments[0]);
        _scope = NWScriptRuntime.Override(_engine);
        var split = NewLandingPoints();
        PlaceTheDockWaypoints(split);

        split.AssignLandingPointIds();

        split.GetDockPointsByPlanet(PlanetType.Viscara).Should().ContainSingle("the boot-only part writes the ids and registers nothing");
        _locals.String(Waypoint2, DockIdVariable).Should().NotBe("stale-id", "a stale id is replaced by a new one");
        _locals.Has(Waypoint3, DockIdVariable).Should().BeFalse("a waypoint on an unknown planet is not tracked");

        split.LoadLandingPoints();

        Registry(split).Should().Equal(expected);
        expected.Should().HaveCount(3);
        expected[0].Should().StartWith(Waypoint4 + " |False|property-1", "the starport's dock stays as the property registered it");
    }

    [Test]
    public void LoadLandingPoints_alone_finds_the_ids_the_boot_gave_the_waypoints_and_writes_no_local()
    {
        PlaceTheDockWaypoints(_space);
        _space.AssignLandingPointIds();
        _space.LoadLandingPoints();
        var booted = Registry(_space);

        // A hot reload: a new build with an empty registry reruns only LoadLandingPoints over the same world.
        var reloaded = NewLandingPoints();
        reloaded.RegisterLandingPoint(Waypoint4, ViscaraArea, false, "property-1");
        _locals.String(Waypoint4, DockIdVariable).Should().NotBeEmpty();
        var starportId = _locals.String(Waypoint4, DockIdVariable);
        _locals.ClearCalls();

        reloaded.LoadLandingPoints();

        _engine.CountOf("SetLocalString").Should().Be(0);
        _engine.CountOf("DeleteLocalString").Should().Be(0);
        Registry(reloaded).Where(line => !line.StartsWith(Waypoint4.ToString())).Should()
            .Equal(booted.Where(line => !line.StartsWith(Waypoint4.ToString())), "the NPC docks keep the ids ships hold");
        _locals.String(Waypoint4, DockIdVariable).Should().Be(starportId);
    }

    [Test]
    public void On_a_reload_AdoptLandingPoint_registers_a_starport_dock_under_the_id_its_waypoint_carries_and_writes_nothing()
    {
        PlaceTheDockWaypoints(_space);
        _space.AssignLandingPointIds();
        _space.LoadLandingPoints();
        var booted = Registry(_space);
        var starportId = _locals.String(Waypoint4, DockIdVariable);
        const uint UnmarkedWaypoint = 2005;

        // The new build reruns LoadLandingPoints, then the property adoption puts the starport dock back.
        var reloaded = NewLandingPoints();
        _locals.ClearCalls();
        reloaded.LoadLandingPoints();
        reloaded.AdoptLandingPoint(Waypoint4, ViscaraArea, false, "property-1");
        reloaded.AdoptLandingPoint(UnmarkedWaypoint, ViscaraArea, false, "property-2");

        _engine.CountOf("SetLocalString").Should().Be(0, "a dock id ships and properties hold is never rewritten");
        _engine.CountOf("DeleteLocalString").Should().Be(0);
        Registry(reloaded).Should().BeEquivalentTo(booted, "a waypoint without an id is left out");
        _locals.String(Waypoint4, DockIdVariable).Should().Be(starportId);
        reloaded.GetDockPointsByPlanet(PlanetType.Viscara)[starportId].IsNPC.Should().BeFalse();
    }

    [Test]
    public void LandingPoints_AreOwnedByTheInstance()
    {
        var other = NewLandingPoints();

        _space.RegisterLandingPoint(Waypoint1, ViscaraArea, true, string.Empty);

        other.GetDockPointsByPlanet(PlanetType.Viscara).Should().BeEmpty();
    }
}
