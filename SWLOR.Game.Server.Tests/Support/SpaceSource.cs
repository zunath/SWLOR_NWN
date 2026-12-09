namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The source of <c>SpaceService</c> wherever it lives, for the tests that guard a rule by reading the code. The <c>SpaceService</c>
/// split (<c>Readmes/MaintainabilityRefactorSpaceSplit.md</c>) moves its members into parts in <c>Domain/Space</c> one pull request at
/// a time; a test reads the code through this class and keeps its needles, so a move changes this one place.
/// <para>
/// <b>Where a member lives.</b> <see cref="Homes"/> has one key per member of <c>SpaceService</c> (overloads are one key), with the
/// files that hold its code, in reading order: <c>Domain/Space/SpaceService.cs</c> today, then the part files the map names. A home
/// that does not exist is skipped. <see cref="Member"/> finds a member by its name in the homes of its key and reads the pieces
/// together when the split cuts a member across two parts. A home written <c>path#Name</c> holds the member under another name (a
/// cut moved into a method of its own, such as the fire step of <c>ActivateShipModule</c>). <see cref="Read"/> is the combined text
/// of every home, in table order.
/// </para>
/// <para>
/// <b>Receivers.</b> The moves change the receiver of a call and nothing else, so the text is read with those receivers dropped
/// (<see cref="Normalise"/>): the fields a part holds the stay-part and the other parts in (<see cref="FieldReceivers"/>:
/// <c>_space.GetShipStatus(</c> reads <c>GetShipStatus(</c>), the <c>GameServices</c> property of each part
/// (<see cref="PropertyReceivers"/>: <c>SpaceDamage.ApplyShipDamage(</c> reads <c>ApplyShipDamage(</c>), and <c>GameServices.</c>. A
/// needle is written without a receiver and matches before and after a move; nothing else is rewritten, so a changed condition, a
/// removed or reordered call, or a different argument still fails a needle. A needle that names a declaration leaves out its
/// modifiers (<see cref="WithoutModifiers"/>), which a move changes (<c>private</c> raised to <c>public</c>), and a needle that spans
/// lines is compared with its whitespace flattened (<see cref="Flatten"/>), because a move changes the indentation.
/// </para>
/// </summary>
public static class SpaceSource
{
    private const string Home = "Domain/Space/SpaceService.cs";

    /// <summary>
    /// The <c>GameServices</c> properties the split adds for its thirteen parts (the map's "Homes"). They are receivers whether or
    /// not the property exists yet, so a needle reads the same before and after the pull request that adds one.
    /// </summary>
    public static readonly IReadOnlyList<string> PropertyReceivers =
    [
        "SpaceLandingPoint", "SpaceCombatStat", "SpaceDamage", "SpaceModuleActivation", "SpaceNpcAI", "SpaceLaunch", "SpaceDeath",
        "SpaceEntry", "SpaceExit", "SpacePilotAppearance", "SpaceTarget", "SpaceModuleRecast", "SpaceExamine"
    ];

    /// <summary>
    /// The fields a part holds the stay-part (<c>_space</c>) and the parts it calls in (the map's "How a moved body reaches its code"),
    /// without the underscore.
    /// </summary>
    public static readonly IReadOnlyList<string> FieldReceivers = ["space", "target", "recast", "appearance", "entry", "exit", "launch"];

    /// <summary>
    /// For each member of <c>SpaceService</c> (by name, overloads together), the files that hold its code, relative to
    /// <c>SWLOR.Game.Server</c>, in reading order, the file it is declared in today first. Later pull requests add the files their
    /// moves create to the end of a list.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Homes = BuildHomes();

    private static readonly Lazy<SpaceReader> Reader =
        new(() => new SpaceReader(FindRepositoryRoot(), Homes, PropertyReceivers, FieldReceivers));

    /// <summary>The names of the members the table has a key for, in table order.</summary>
    public static IReadOnlyList<string> Keys() => Reader.Value.Keys;

    /// <summary>The server-relative homes of a member, in reading order (existing or not).</summary>
    public static IReadOnlyList<string> HomesOf(string member) => Reader.Value.HomesOf(member);

    /// <summary>The full paths of the homes of every member that exist, in table order.</summary>
    public static IReadOnlyList<string> Paths() => Reader.Value.Paths();

    /// <summary>The combined text of every home, in table order, receivers dropped.</summary>
    public static string Read() => Reader.Value.Read();

    /// <summary>The text of the member of this name in whichever home declares it, receivers dropped.</summary>
    public static string Member(string member) => Reader.Value.Member(member);

    /// <summary>The text of each of these members, in the order given.</summary>
    public static string Members(params string[] members) => Reader.Value.Members(members);

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, that <see cref="Member"/> reads first for a name.</summary>
    public static string HomeOf(string member) => Reader.Value.HomeOf(member);

    /// <summary>The text of every home when it holds every needle; otherwise an error that names the needle.</summary>
    public static string Require(params string[] needles) => Reader.Value.Require(needles);

    /// <summary>A text with the receivers the moves change dropped.</summary>
    public static string Normalise(string text) => Reader.Value.Normalise(text);

    /// <summary>A text with every run of whitespace read as one space, for a needle that spans lines.</summary>
    public static string Flatten(string text) => SpaceReader.Flatten(text);

    /// <summary>A declaration needle without its leading modifiers (<c>private void Foo(uint x)</c> reads <c>void Foo(uint x)</c>).</summary>
    public static string WithoutModifiers(string declaration) => SpaceReader.WithoutModifiers(declaration);

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> BuildHomes()
    {
        string[] names =
        [
            // The constants and the state.
            "MaxRegisteredShips", "_shipTypes", "_shipModules", "_spaceObjects", "_shipNPCs", "_spaceObjectInstances", "ShipModuleFeats",
            "NpcShips", "_shipItemResrefs", "_shipModuleItemTags", "_shipAppearances", "_shipClones", "ShipClones", "_pendingShipLaunches",
            "_dockPoints", "_playersInSpace", "PlayersInSpace", "NPCShipKeepDistance", "ShipDamageMessageRange",
            // The service fields and the constructor.
            "_abilityAura", "_abilityCooldownVisual", "_leash", "_area", "_db", "_enmity", "_enmityChange", "_gui", "_messaging", "_perk",
            "_planet", "_playerName", "_property", "_race", "_recast", "_creatureStat", "_stat", "_statusEffect", "_tintMap", "SpaceService",
            // The catalog load and the session handlers.
            "LoadSpaceSystem", "EnterServer", "ExitServer",
            // The landing points.
            "AssignLandingPointIds", "LoadLandingPoints", "GetDockWaypoints", "RegisterLandingPoint", "AdoptLandingPoint",
            "RemoveLandingPoint", "RemoveLandingPointByPropertyId", "GetDockPointsByPlanet",
            // The catalog and its lookups.
            "LoadShips", "LoadShipModules", "LoadShipEnemies", "GetShipDetailByItemTag", "GetShipModuleDetailByItemTag",
            "IsRegisteredShip", "IsRegisteredShipModule", "TryGetShipModuleDetail", "IsRegisteredSpaceObject", "IsItemShip", "IsItemShipModule", "IsStarshipAmmo",
            // The target.
            "SetCurrentTarget", "GetCurrentTarget", "ClearCurrentTarget", "SelectTarget",
            // The launch.
            "UpdateSpacePosition", "ClearTargetOnAreaExit", "UseShipComputer", "OnCarriedStateAdopted", "ScheduleShipLaunchCheck",
            "TryCompleteShipLaunch", "CheckShipLaunch",
            // The slots and feats.
            "GetFeatSlotNumber", "HighSlotToFeat", "HighSlotFeat", "LowSlotToFeat", "LowSlotFeat", "HighFeatToSlot", "LowFeatToSlot",
            // Entering and leaving space, and the pilot's appearance.
            "ReloadPlayerTlkStrings", "IsPlayerInSpaceMode", "EnterSpaceMode", "WarpPlayerInsideShip", "ClonePlayerAndSit",
            "ApplyShipModuleFeat", "IsShipAppearance", "RestoreCharacterAppearance", "ExitSpaceMode", "CloneShip", "DestroyPilotClone",
            // The fitting rules.
            "CanPlayerUseShip", "CanPlayerUseShipModule",
            // The examine handlers.
            "ExamineShipModuleItem", "ApplyExamineDetails", "BuildShipModuleDescription", "ApplyShipModuleExamineDetails",
            "ExamineShipItem", "ApplyShipExamineDetails",
            // The module activation, the recovery and the ship status.
            "HandleShipModuleFeats", "ActivateShipModule", "ApplyAutoShipRecovery", "PlayerShipRecovery", "RestoreShield", "ReduceShield",
            "RestoreHull", "ReduceHull", "RestoreCapacitor", "ReduceCapacitor", "CreatureSpawn", "CreatureDeath", "GetShipStatus",
            // The combat stats and the damage.
            "CalculateChanceToHit", "GetShipAccuracy", "GetShipEvasion", "GetShipAttack", "GetShipDefense", "GetAttackStat",
            "ApplyShipDamage", "ApplyHullDamage",
            // The death.
            "ApplyDeath",
            // The NPC AI and the leash.
            "ProcessSpaceNPCAI", "CanShipFire", "RestoreLeashedShip", "HasEnemyShipWithin", "CanNPCFireShipModule", "NotifyShipDamage",
            "IsOffensiveShipModule", "GetShipModuleMaxDistance",
            // The space object target, the emergency exit, the fitting bonuses and the stealth guard.
            "TargetSpaceObject", "PerformEmergencyExit", "GetModuleBonus", "GetShipBonuses", "PreventSpaceStealth",
            // The module recasts.
            "ModuleRecastSlots", "ApplyShipModuleRecast", "RestoreShipModuleRecasts", "ClearShipModuleRecasts"
        ];

        // The parts the members have moved to, each added after the file the member was declared in.
        (string Part, string[] Members)[] moves =
        [
            ("Domain/Space/SpaceLandingPointService.cs",
            [
                "_dockPoints", "_planet", "AssignLandingPointIds", "LoadLandingPoints", "GetDockWaypoints", "RegisterLandingPoint",
                "AdoptLandingPoint", "RemoveLandingPoint", "RemoveLandingPointByPropertyId", "GetDockPointsByPlanet"
            ]),
            ("Domain/Space/SpaceCombatStatService.cs",
            [
                "_stat", "CalculateChanceToHit", "GetShipAccuracy", "GetShipEvasion", "GetShipAttack", "GetShipDefense", "GetAttackStat"
            ]),
            ("Domain/Space/SpaceDamageService.cs",
            [
                "ShipDamageMessageRange", "_messaging", "_playerName", "ApplyShipDamage", "ApplyHullDamage", "NotifyShipDamage"
            ]),
            ("Domain/Space/SpaceModuleActivationService.cs", ["_perk", "HandleShipModuleFeats", "ActivateShipModule"]),
            ("Domain/Space/SpaceModuleActivationService.cs#FireShipModule", ["ActivateShipModule"]),
            ("Domain/Space/SpaceNpcAIService.cs",
            [
                "NPCShipKeepDistance", "_enmity", "_leash", "ProcessSpaceNPCAI", "HasEnemyShipWithin", "CanNPCFireShipModule",
                "GetShipModuleMaxDistance"
            ]),
            ("Domain/Space/SpaceNpcAIService.cs#ScheduleSpaceNpcAI", ["LoadSpaceSystem"]),
            ("Domain/Space/ShipModuleSlotFeats.cs#High", ["HighSlotFeat"]),
            ("Domain/Space/ShipModuleSlotFeats.cs#Low", ["LowSlotFeat"]),
            ("Domain/Space/SpaceLaunchService.cs",
            [
                "_pendingShipLaunches", "_area", "_property", "ExitServer", "UpdateSpacePosition", "ClearTargetOnAreaExit", "UseShipComputer",
                "OnCarriedStateAdopted", "ScheduleShipLaunchCheck", "TryCompleteShipLaunch", "CheckShipLaunch", "PerformEmergencyExit"
            ]),
            ("Domain/Space/SpaceDeathService.cs", ["_creatureStat", "_enmityChange", "_property", "ApplyDeath"]),
            ("Domain/Space/SpaceEntryService.cs",
            [
                "_creatureStat", "_statusEffect", "EnterServer", "ReloadPlayerTlkStrings", "EnterSpaceMode", "ApplyShipModuleFeat"
            ]),
            ("Domain/Space/SpaceExitService.cs",
            [
                "_abilityAura", "_creatureStat", "_enmityChange", "WarpPlayerInsideShip", "ExitSpaceMode", "CloneShip"
            ]),
            ("Domain/Space/SpacePilotAppearanceService.cs",
            [
                "_race", "_tintMap", "ClonePlayerAndSit", "RestoreCharacterAppearance", "DestroyPilotClone"
            ]),
            ("Domain/Space/SpaceTargetService.cs",
            [
                "_spaceObjectInstances", "_gui", "SetCurrentTarget", "GetCurrentTarget", "ClearCurrentTarget", "SelectTarget",
                "TargetSpaceObject"
            ]),
            ("Domain/Space/SpaceModuleRecastService.cs",
            [
                "_abilityCooldownVisual", "_recast", "ModuleRecastSlots", "ApplyShipModuleRecast", "RestoreShipModuleRecasts",
                "ClearShipModuleRecasts"
            ]),
            ("Domain/Space/SpaceExamineService.cs",
            [
                "ExamineShipModuleItem", "ApplyExamineDetails", "BuildShipModuleDescription", "ApplyShipModuleExamineDetails",
                "ExamineShipItem", "ApplyShipExamineDetails"
            ])
        ];
        var homes = names.ToDictionary(name => name, _ => new List<string> { Home }, StringComparer.Ordinal);
        foreach (var (part, members) in moves)
        {
            foreach (var member in members)
                homes[member].Add(part);
        }

        return homes.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<string>)entry.Value, StringComparer.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate SWLOR.Game.Server.sln from the test directory.");
    }
}
