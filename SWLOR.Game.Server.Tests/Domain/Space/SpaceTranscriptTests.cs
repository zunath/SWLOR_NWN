#nullable enable
using System.Globalization;
using System.Text;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Tests.Support.SpaceTranscriptBench;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// The order of every call a ship module activation and a pilot's death make, through the engine fake: each scenario sets up a
/// pilot, a ship and a target, runs the member through the space services the container hands out, and the transcript is every
/// engine, plugin, database and neighbour call in order (<see cref="SpaceTranscriptBench"/>), then what the scenario finds after
/// it. The text was recorded before <c>SpaceService</c> was split into parts, and the split must not change it: the parts call
/// the same things in the same order. Regenerate only for a deliberate change (<c>SWLOR_UPDATE_SNAPSHOTS=1</c>).
/// </summary>
/// <remarks>
/// The fixture reads what it calls as a property of the container (<c>SpaceModuleActivation</c>, <c>SpaceLaunch</c> and
/// <c>SpaceDeath</c>, each the part's interface), so the pull request that moves a member these scenarios call points the call at
/// its part and changes neither a scenario nor a line of the text.
/// </remarks>
[TestFixture]
[NonParallelizable]
public class SpaceTranscriptTests
{
    private const string ActivationPath = "SWLOR.Game.Server.Tests/Fixtures/SpaceTranscripts/ShipModuleActivation.txt";
    private const string DeathPath = "SWLOR.Game.Server.Tests/Fixtures/SpaceTranscripts/ShipDeath.txt";
    private const string Laser = "probe_laser";
    private const string Repairer = "probe_repairer";
    private const string Hull = "probe_hull";
    private const string PilotShip = "ship-pilot";
    private const string WingmateShip = "ship-wingmate";
    private const string PilotProperty = "property-pilot";

    private readonly StringBuilder _text = new();
    private SpaceTranscriptBench _bench = null!;
    private string _validation = string.Empty;

    private ISpaceModuleActivationService SpaceModuleActivation => _bench.Get<ISpaceModuleActivationService>();

    private ISpaceLaunchService SpaceLaunch => _bench.Get<ISpaceLaunchService>();

    private ISpaceDeathService SpaceDeath => _bench.Get<ISpaceDeathService>();

    private ISpaceModuleActivationService SpaceModuleActivation => _bench.Get<ISpaceModuleActivationService>();

    [SetUp]
    public void SetUp()
    {
        _text.Clear();
        _validation = string.Empty;
    }

    [Test]
    public void A_module_that_fires_and_each_refusal_make_the_same_calls_in_the_same_order()
    {
        Scenario("fires: a player's laser at an NPC ship, from the feat event", () =>
        {
            ArmShips();
            Target(Pilot, Raider);
            _bench.Engine.SetReturn("OBJECT_SELF", Pilot);
            _bench.EventsFake.SetReturn("GetEventData", ((int)FeatType.ShipModule1).ToString(CultureInfo.InvariantCulture));
        }, () => SpaceModuleActivation.HandleShipModuleFeats(), () => After(PilotShip, high: 1));

        Scenario("fires: a player's laser at a player's ship", () =>
        {
            ArmShips();
            StorePlayer(Wingmate, WingmateShip, Status());
            Target(Pilot, Wingmate);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("fires: a low-power repairer on the pilot's own ship when the target is an asteroid", () =>
        {
            ArmShips();
            Target(Pilot, Asteroid);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule11), () => After(PilotShip, low: 1));

        Scenario("fires: an NPC ship's laser at a player", () =>
        {
            ArmShips();
            Target(Raider, Pilot);
        }, () => SpaceModuleActivation.ActivateShipModule(Raider, FeatType.ShipModule1), () => AfterNpc());

        Scenario("refused: the feat is not a ship module", () =>
        {
            ArmShips();
            Target(Pilot, Raider);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.Flash1), () => After(PilotShip, high: 1));

        Scenario("refused: the player has no ship", () =>
        {
            ArmShips();
            _bench.Db.With(new Player("uuid-Crewmate"));
            Target(Crewmate, Raider);
        }, () => SpaceModuleActivation.ActivateShipModule(Crewmate, FeatType.ShipModule1));

        Scenario("refused: the slot is past the low-power slots", () =>
        {
            ArmShips();
            Target(Pilot, Raider);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule21), () => After(PilotShip, high: 1));

        Scenario("refused: not enough capacitor", () =>
        {
            ArmShips(status => status.Capacitor = 5);
            Target(Pilot, Raider);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("refused: the module is recharging", () =>
        {
            ArmShips(status => status.HighPowerModules[1].RecastTime = DateTime.UtcNow.AddMinutes(5));
            Target(Pilot, Raider);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("refused: the global recast is running", () =>
        {
            ArmShips(status => status.GlobalRecast = DateTime.UtcNow.AddMinutes(5));
            Target(Pilot, Raider);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("refused: the laser cannot act on a placeable", () =>
        {
            ArmShips();
            Target(Pilot, Asteroid);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("refused: the target has no ship", () =>
        {
            ArmShips();
            Target(Pilot, Bystander);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("refused: the target is too far away", () =>
        {
            ArmShips();
            Target(Pilot, Raider);
            _bench.Engine.SetReturn("GetDistanceBetween", 50f);
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        Scenario("refused: an NPC ship's offensive module out of range", () =>
        {
            ArmShips();
            Target(Raider, Pilot);
            _bench.Engine.SetReturn("GetDistanceBetween", 50f);
        }, () => SpaceModuleActivation.ActivateShipModule(Raider, FeatType.ShipModule1), () => AfterNpc());

        Scenario("refused: the module's own check", () =>
        {
            ArmShips();
            Target(Pilot, Raider);
            _validation = "The probe is jammed.";
        }, () => SpaceModuleActivation.ActivateShipModule(Pilot, FeatType.ShipModule1), () => After(PilotShip, high: 1));

        CombatTranscriptBench.AssertGolden(ActivationPath, _text.ToString());
    }

    [Test]
    public void A_pilot_dying_in_space_or_with_a_launch_pending_makes_the_same_calls_in_the_same_order()
    {
        Scenario("a pilot in space, with two fitted modules and a crewmate aboard", () =>
        {
            Catalog();
            var status = Status();
            status.HighPowerModules[1] = Module("laser-1", Laser);
            status.LowPowerModules[1] = Module("repairer-1", Repairer);
            var player = InSpace(status);
            player.SerializedHotBar = "pilot-hotbar";
            player.AppearanceScale = 1.1f;
            player.HeadAppearanceScale = 0.9f;
            player.RecastTimes[RecastGroup.ShipModule1] = DateTime.UtcNow.AddSeconds(10);
            Target(Pilot, Raider);
            _bench.Engine.SetLocalObject(Pilot, "SPACE_PILOT_CLONE", PilotClone);
            _bench.Leaf<IGuiService>().Script(nameof(IGuiService.IsWindowOpen), _ => true);
            _bench.Leaf<IPropertyService>().Script(nameof(IPropertyService.TryGetLoadedInstance), args =>
            {
                var instance = new PropertyInstance(Interior, PropertyLayoutType.Invalid);
                instance.Players.Add(Crewmate);
                args[1] = instance;
                return true;
            });
            _bench.CreatureFake.SetReturn("DeserializeQuickbar", true);
            _bench.Engine.SetReturn("GetLastPlayerDied", Pilot);
        }, () => SpaceDeath.ApplyDeath(), AfterDeath);

        Scenario("a pilot in space whose saved hot bar does not load and whose appearance was lost", () =>
        {
            Catalog();
            var player = InSpace(Status(), positioned: false);
            player.OriginalAppearanceType = AppearanceType.Invalid;
            _bench.Leaf<IRaceService>().Script(nameof(IRaceService.GetDefaultAppearance), _ => new RacialAppearance());
            _bench.Engine.SetReturn("GetLastPlayerDied", Pilot);
        }, () => SpaceDeath.ApplyDeath(), AfterDeath);

        Scenario("a pilot whose launch is pending", () =>
        {
            Catalog();
            _bench.Db.With(new Player("uuid-Pilot"));
            _bench.Db.With(new PlayerShip { Id = PilotShip, PropertyId = PilotProperty, Status = Status() });
            var permission = new WorldPropertyPermission { Id = "permission-pilot", PropertyId = PilotProperty, PlayerId = "uuid-Pilot" };
            permission.Permissions[PropertyPermissionType.PilotShip] = true;
            _bench.Db.With(permission);
            var property = new WorldProperty { Id = PilotProperty };
            property.Positions[PropertyLocationType.SpacePosition] = new PropertyLocation { AreaResref = "space_probe", X = 10f, Y = 20f, Z = 0f, Orientation = 90f };
            _bench.Db.With(property);
            _bench.Engine.SetReturn("OBJECT_SELF", Computer);
            _bench.Engine.SetReturn("GetLastUsedBy", Pilot);
            _bench.Engine.SetReturn("GetLastPlayerDied", Pilot);
            _bench.Engine.SetReturn("GetEnteringObject", Pilot);
            _bench.Leaf<IPropertyService>().Script(nameof(IPropertyService.GetPropertyId), _ => PilotProperty);
            _bench.Leaf<IAreaService>().Script(nameof(IAreaService.GetAreaByResref), _ => SpaceArea);
        }, () =>
        {
            _bench.Note("the pilot uses the ship computer");
            SpaceLaunch.UseShipComputer();
            _bench.Note("the pilot dies before the jump lands");
            SpaceDeath.ApplyDeath();
            _bench.Note("the pilot arrives in the space area");
            _bench.AreaOf[Pilot] = SpaceArea;
            SpaceLaunch.UpdateSpacePosition();
        }, AfterDeath);

        Scenario("a player who is not in space", () =>
        {
            Catalog();
            _bench.Db.With(new Player("uuid-Crewmate"));
            _bench.Engine.SetReturn("GetLastPlayerDied", Crewmate);
        }, () => SpaceDeath.ApplyDeath());

        CombatTranscriptBench.AssertGolden(DeathPath, _text.ToString());
    }

    private void Scenario(string name, Action arrange, Action act, Action? after = null)
    {
        using var bench = new SpaceTranscriptBench();
        _bench = bench;
        arrange();
        bench.Clear();
        act();
        after?.Invoke();
        _text.Append("== ").Append(name).Append('\n');
        foreach (var line in bench.Lines)
            _text.Append(line).Append('\n');
    }

    private static ShipStatus Status() => new()
    {
        ItemTag = Hull, Shield = 20, MaxShield = 30, Hull = 25, MaxHull = 40, Capacitor = 50, MaxCapacitor = 100
    };

    private static ShipStatus.ShipStatusModule Module(string instanceId, string itemTag) => new()
    {
        ItemInstanceId = instanceId, ItemTag = itemTag, SerializedItem = "serialized-" + instanceId, ModuleBonus = 2
    };

    // The two modules and the hull of the catalog; each writes what the space code asks of it.
    private void Catalog()
    {
        _bench.ShipModules[Laser] = new ShipModuleDetail
        {
            Name = "Probe Laser", ShortName = "Probe Laser", Type = ShipModuleType.CombatLaser, Texture = "probe_laser_tex",
            ValidTargetTypes = new HashSet<ObjectType> { ObjectType.Creature },
            CalculateCapacitorAction = (creature, _, bonus) =>
            {
                Write($"Laser.CalculateCapacitor({_bench.Name(creature)}, {bonus})");
                return 10;
            },
            CalculateRecastAction = (creature, _, bonus) =>
            {
                Write($"Laser.CalculateRecast({_bench.Name(creature)}, {bonus})");
                return 12f;
            },
            ModuleMaxDistanceAction = (activator, _, target, targetStatus, bonus) =>
            {
                Write($"Laser.MaxDistance({_bench.Name(activator)}, {_bench.Name(target)}, {Ship(targetStatus)}, {bonus})");
                return 20f;
            },
            ModuleValidationAction = (activator, _, target, targetStatus, bonus) =>
            {
                Write($"Laser.Validate({_bench.Name(activator)}, {_bench.Name(target)}, {Ship(targetStatus)}, {bonus})");
                return _validation;
            },
            ModuleActivatedAction = (activator, _, target, targetStatus, bonus) =>
                Write($"Laser.Activated({_bench.Name(activator)}, {_bench.Name(target)}, {Ship(targetStatus)}, {bonus})"),
            ModuleUnequippedAction = (_, bonus) => Write($"Laser.Unequipped({bonus})")
        };
        _bench.ShipModules[Repairer] = new ShipModuleDetail
        {
            Name = "Probe Repairer", ShortName = "Probe Repair", Type = ShipModuleType.ShieldRepairer, Texture = "probe_repairer_tex",
            CanTargetSelf = true, RangeRule = ShipModuleRangeRule.NonEnemyTarget,
            ValidTargetTypes = new HashSet<ObjectType> { ObjectType.Creature },
            CalculateCapacitorAction = (creature, _, bonus) =>
            {
                Write($"Repairer.CalculateCapacitor({_bench.Name(creature)}, {bonus})");
                return 6;
            },
            CalculateRecastAction = (creature, _, bonus) =>
            {
                Write($"Repairer.CalculateRecast({_bench.Name(creature)}, {bonus})");
                return 30f;
            },
            ModuleActivatedAction = (activator, _, target, targetStatus, bonus) =>
                Write($"Repairer.Activated({_bench.Name(activator)}, {_bench.Name(target)}, {Ship(targetStatus)}, {bonus})"),
            ModuleUnequippedAction = (_, bonus) => Write($"Repairer.Unequipped({bonus})")
        };
        _bench.Ships[Hull] = new ShipDetail { Name = "Probe Hull", ItemResref = "probe_hull_deed" };
    }

    // The pilot's ship in space with the laser in high-power slot 1 and the repairer in low-power slot 1, and the raider's ship; every
    // creature has one rank of Energy Management, which every perk read answers.
    private void ArmShips(Action<ShipStatus>? adjust = null)
    {
        Catalog();
        var status = Status();
        status.HighPowerModules[1] = Module("laser-1", Laser);
        status.LowPowerModules[1] = Module("repairer-1", Repairer);
        adjust?.Invoke(status);
        StorePlayer(Pilot, PilotShip, status);
        ArmRaider();
        _bench.Leaf<IPerkService>().Script(nameof(IPerkService.GetPerkLevel), _ => 1);
    }

    // The raider's ship, an NPC's, held in the space service's memory with the laser in high-power slot 1.
    private void ArmRaider()
    {
        var status = Status();
        status.HighPowerModules[1] = Module("raider-laser", Laser);
        _bench.NpcShips[Raider] = status;
    }

    private void StorePlayer(uint player, string shipId, ShipStatus status)
    {
        var name = _bench.Name(player);
        _bench.Db.With(new Player("uuid-" + name) { ActiveShipId = shipId });
        _bench.Db.With(new PlayerShip { Id = shipId, PropertyId = "property-" + name.ToLowerInvariant(), Status = status });
    }

    // The pilot in space mode: the ship is active, its clone floats in space, the pilot is tracked in space and has a seat to return to.
    private Player InSpace(ShipStatus status, bool positioned = true)
    {
        var player = new Player("uuid-Pilot") { ActiveShipId = PilotShip, OriginalAppearanceType = AppearanceType.Human };
        _bench.Db.With(player);
        var ship = new PlayerShip { Id = PilotShip, PropertyId = PilotProperty, Status = status };
        ship.PlayerHotBars["uuid-Pilot"] = "ship-hotbar";
        _bench.Db.With(ship);
        var property = new WorldProperty { Id = PilotProperty };
        property.Positions[PropertyLocationType.DockPosition] = new PropertyLocation { AreaResref = "starport_probe" };
        if (positioned)
            property.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation { AreaResref = "space_probe", X = 1f, Y = 2f, Z = 3f };
        _bench.Db.With(property);
        _bench.ShipClones[PilotShip] = ShipClone;
        _bench.PlayersInSpace.Add(Pilot);
        _bench.Engine.SetLocalBool(Pilot, "SPACE_INSTANCE_LOCATION_SET", true);
        return player;
    }

    // A creature's target is a local variable on it, set on the fake directly so the setting is not part of the transcript.
    private void Target(uint creature, uint target) => _bench.Engine.SetLocalObject(creature, "SPACE_TARGET", target);

    private void Write(string line) => _bench.Lines.Add(line);

    private static string Ship(ShipStatus? status) => status == null ? "no ship" : "ship";

    private void After(string shipId, int high = 0, int low = 0)
    {
        var status = _bench.Db.Get<PlayerShip>(shipId).Status;
        var module = high > 0 ? status.HighPowerModules[high] : status.LowPowerModules[low];
        _bench.Note($"after: capacitor {status.Capacitor}, module recast {Recast(module)}, global recast {GlobalRecast(status, module)}");
    }

    private void AfterNpc()
    {
        var status = _bench.NpcShips[Raider];
        var module = status.HighPowerModules[1];
        _bench.Note($"after: raider capacitor {status.Capacitor}, module recast {Recast(module)}, global recast {GlobalRecast(status, module)}");
    }

    private void AfterDeath()
    {
        var player = _bench.Db.Get<Player>("uuid-Pilot");
        var ship = _bench.Db.Get<PlayerShip>(PilotShip);
        var property = _bench.Db.Get<WorldProperty>(PilotProperty);
        _bench.Note($"after: active ship {(player.ActiveShipId == Guid.Empty.ToString() ? "none" : player.ActiveShipId)}, " +
                    $"hull {ship.Status.Hull}, shield {ship.Status.Shield}, high modules {ship.Status.HighPowerModules.Count}, " +
                    $"low modules {ship.Status.LowPowerModules.Count}, ship hot bars {ship.PlayerHotBars.Count}, " +
                    $"positions [{string.Join(",", property.Positions.Keys.OrderBy(key => key))}], appearance {player.OriginalAppearanceType}, " +
                    $"recasts [{string.Join(",", player.RecastTimes.Keys.OrderBy(key => key))}], hot bar {Text(player.SerializedHotBar)}, " +
                    $"ship clones [{string.Join(",", _bench.ShipClones.Keys)}], players in space [{string.Join(",", _bench.PlayersInSpace.Select(_bench.Name))}]");
    }

    private static string Text(string? value) => string.IsNullOrEmpty(value) ? "empty" : value;

    private static string Recast(ShipStatus.ShipStatusModule module) =>
        module.RecastStartedAt != default ? Seconds(module.RecastTime - module.RecastStartedAt)
        : module.RecastTime != default ? "as before"
        : "none";

    private static string GlobalRecast(ShipStatus status, ShipStatus.ShipStatusModule module) =>
        status.GlobalRecast == default ? "none"
        : module.RecastStartedAt != default ? Seconds(status.GlobalRecast - module.RecastStartedAt)
        : "as before";

    private static string Seconds(TimeSpan span) => span.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + "s";
}
