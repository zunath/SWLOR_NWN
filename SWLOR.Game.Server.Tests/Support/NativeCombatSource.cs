using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The source of the native combat hooks wherever it lives, for the tests that guard a rule by reading the code. The hook code
/// sits in <c>Native/</c> and <c>NativeSinks/</c>, and the native hooks split (<c>Readmes/MaintainabilityRefactorNativeHooks.md</c>)
/// moves it into the <c>Combat*Service</c> parts of <c>Domain/Combat/</c> one pull request at a time; a test reads the code through
/// this class and keeps its needles, so a move changes this one place.
/// <c>Native/ResolveAttackRoll.cs</c> and <c>Native/GetDamageRoll.cs</c> were split into types by responsibility
/// (<c>Native/AttackRoll*.cs</c>, <c>Native/DamageRoll*.cs</c>, <c>Native/WeaponDamageProfile.cs</c>); a test reads the
/// combined text of a roll and keeps its needles. Each roll's files are combined hook file first, then in the order the
/// roll runs them, so a needle that orders two calls of one moved method still compares them in that method.
/// <para>
/// <b>Where a member lives.</b> <see cref="Homes"/> lists, for each file the hooks started in, the files that hold its code, in reading
/// order: the file itself, then the part files the map names. A home that does not exist is skipped. <see cref="Member"/> finds a
/// member by name in any home, a sink included, and prefers the declaration that holds code over a sink member that only forwards.
/// </para>
/// <para>
/// <b>Receivers.</b> The moves change the receiver of a call and nothing else, so the text is read with those receivers dropped
/// (<see cref="Normalise"/>): a <c>GameServices</c> property (<c>GameServices.Stat.GetFoo(</c>, or under <c>using static GameServices</c>
/// <c>Stat.GetFoo(</c>), a call into a static class the moves dissolve (<c>AttackRollAccuracy.GetFoo(</c>), and a call on an injected
/// field of the same file (<c>_stat.GetFoo(</c>, a field declared <c>private readonly I...</c>) all read <c>GetFoo(</c>. A needle is
/// written without a receiver and matches before and after a move; nothing else is rewritten, so a changed condition, a removed or
/// reordered call, or a different argument still fails a needle. A needle that names a declaration leaves out its modifiers, which
/// a move may change (<c>static</c> dropped, <c>private</c> raised).
/// </para>
/// </summary>
public static class NativeCombatSource
{
    /// <summary>The attack roll: the hook and its flow, then accuracy, defense, critical, settlement and feedback.</summary>
    public static readonly IReadOnlyList<string> AttackRollFiles =
    [
        "ResolveAttackRoll.cs",
        "AttackRollAccuracy.cs",
        "AttackRollDefense.cs",
        "AttackRollCritical.cs",
        "AttackRollSettlement.cs",
        "AttackRollFeedback.cs"
    ];

    /// <summary>The damage roll: the hook and its flow, then the weapon, the creature formula, mitigation and hit effects.</summary>
    public static readonly IReadOnlyList<string> DamageRollFiles =
    [
        "GetDamageRoll.cs",
        "DamageRollWeapon.cs",
        "DamageRollCreature.cs",
        "DamageRollMitigation.cs",
        "DamageRollHitEffects.cs",
        "WeaponDamageProfile.cs"
    ];

    /// <summary>The attack action's file as the hooks started: the sink holds the body; its homes add the hook file (the constants and tables) and the parts.</summary>
    public const string AttackActionFile = "OnAIActionAttackObjectSink.cs";

    /// <summary>
    /// For each file the hooks started in (by file name), the files that hold its code, relative to <c>SWLOR.Game.Server</c>, in
    /// reading order, the file itself first. The parts are the ones the map's "Homes" names for the members of that file.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Homes = BuildHomes();

    private static readonly Lazy<NativeCombatReader> Reader = new(() => new NativeCombatReader(FindRepositoryRoot(), Homes));

    /// <summary>The combined text of the attack roll's files and their homes.</summary>
    public static string AttackRoll() => Reader.Value.Read(AttackRollFiles.ToArray());

    /// <summary>The combined text of the damage roll's files and their homes.</summary>
    public static string DamageRoll() => Reader.Value.Read(DamageRollFiles.ToArray());

    /// <summary>The combined text of the attack action: the sink, the hook file, then the parts in the order the sink ran its members.</summary>
    public static string AttackAction() => Reader.Value.Read(AttackActionFile);

    /// <summary>The full paths of the attack roll's files and their homes that exist, in reading order.</summary>
    public static IReadOnlyList<string> AttackRollPaths() => Reader.Value.PathsOf(AttackRollFiles);

    /// <summary>The full paths of the damage roll's files and their homes that exist, in reading order.</summary>
    public static IReadOnlyList<string> DamageRollPaths() => Reader.Value.PathsOf(DamageRollFiles);

    /// <summary>The text of one file of <c>SWLOR.Game.Server/Native</c> (or the sink named), with its homes (the parts that hold its code), receivers dropped.</summary>
    public static string Read(string fileName) => Reader.Value.Read(fileName);

    /// <summary>The full path of one file the hooks started in: its first home that exists (<c>SWLOR.Game.Server/Native</c> until the file moves).</summary>
    public static string PathOf(string fileName) =>
        Reader.Value.PathsOf([fileName]).FirstOrDefault()
        ?? throw new FileNotFoundException($"None of the homes of {fileName} exists.");

    /// <summary>The server-relative homes of a file name, in reading order (existing or not).</summary>
    public static IReadOnlyList<string> HomesOf(string fileName) => Reader.Value.HomesOf(fileName);

    /// <summary>The text of the member of this name in whichever home declares it, receivers dropped.</summary>
    public static string Member(string name) => Reader.Value.Member(name);

    /// <summary>The text of each of these members, in the order given.</summary>
    public static string Members(params string[] names) => Reader.Value.Members(names);

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, that <see cref="Member"/> reads for a name.</summary>
    public static string HomeOf(string name) => Reader.Value.HomeOf(name);

    /// <summary>Every node of a type across the homes of these files, as the files hold their text (receivers kept), for tests that look at members.</summary>
    public static IEnumerable<TNode> NodesOf<TNode>(params string[] fileNames)
        where TNode : SyntaxNode =>
        Reader.Value.NodesOf<TNode>(fileNames);

    /// <summary>The name a call goes by: the member name of <c>receiver.Name(</c>, or the identifier of <c>Name(</c>.</summary>
    public static string CalledName(InvocationExpressionSyntax call) => NativeCombatReader.CalledName(call);

    /// <summary>A file's text with the receivers the moves change dropped.</summary>
    public static string Normalise(string text) => NativeCombatReader.Normalise(text);

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> BuildHomes()
    {
        static string Part(string name) => "Domain/Combat/" + name + ".cs";
        static string Hook(string name) => "Native/" + name + ".cs";
        static string Sink(string name) => "NativeSinks/" + name + ".cs";

        return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["ResolveAttackRoll.cs"] = [Hook("ResolveAttackRoll"), Part("CombatAttackRollService"), Part("CombatCreatureAttackRollService")],
            ["ResolveAttackRollSink.cs"] = [Sink("ResolveAttackRollSink")],
            ["AttackRollAccuracy.cs"] = [Hook("AttackRollAccuracy"), Part("CombatAttackAccuracyService")],
            ["AttackRollDefense.cs"] = [Hook("AttackRollDefense"), Part("CombatAttackDefenseService")],
            ["AttackRollCritical.cs"] = [Hook("AttackRollCritical"), Part("CombatAttackCriticalService"), Part("CombatAttackCriticalRateService")],
            ["AttackRollSettlement.cs"] = [Hook("AttackRollSettlement"), Part("CombatAttackSettlementService")],
            ["AttackRollFeedback.cs"] = [Hook("AttackRollFeedback"), Part("CombatAttackFeedbackService")],
            ["GetDamageRoll.cs"] =
            [
                Hook("GetDamageRoll"), Part("CombatWeaponDamageRollService"), Part("CombatWeaponDamageTargetService"),
                Part("CombatForceConversionStanceService")
            ],
            ["GetDamageRollSink.cs"] = [Sink("GetDamageRollSink")],
            ["DamageRollWeapon.cs"] = [Hook("DamageRollWeapon"), Part("CombatWeaponDamageStatsService")],
            ["DamageRollCreature.cs"] = [Hook("DamageRollCreature"), Part("CombatCreatureWeaponDamageService")],
            ["DamageRollMitigation.cs"] =
            [
                Hook("DamageRollMitigation"), Part("CombatWeaponDamageMitigationService"), Part("CombatAttackWeaponService")
            ],
            ["DamageRollHitEffects.cs"] = [Hook("DamageRollHitEffects"), Part("CombatWeaponHitEffectsService")],
            ["WeaponDamageProfile.cs"] = [Hook("WeaponDamageProfile"), Part("WeaponDamageProfile")],
            ["OnAIActionAttackObjectSink.cs"] =
            [
                Sink("OnAIActionAttackObjectSink"), Hook("OnAIActionAttackObject"), Part("CombatAttackActionService"),
                Part("CombatAttackMovementService"), Part("CombatAttackReadyService"), Part("CombatAttackRoundService"),
                Part("CombatAttackSwingService")
            ],
            ["PairedRangedAttackCycle.cs"] =
            [
                Hook("PairedRangedAttackCycle"), Part("CombatOffHandCycleService"), Part("CombatPairedRangedShotService")
            ],
            ["WeaponAttackCycle.cs"] = [Hook("WeaponAttackCycle"), Part("CombatOffHandCycleService"), Part("CombatAttackWeaponService")],
            ["PairedRangedPresentation.cs"] = [Hook("PairedRangedPresentation"), Part("CombatPairedRangedPresentationService")],
            ["WeaponAttackAnimation.cs"] = [Hook("WeaponAttackAnimation"), Part("CombatSwingAnimationService")],
            ["WeaponAttackAnimationSink.cs"] = [Sink("WeaponAttackAnimationSink"), Part("CombatSwingAnimationService")],
            ["PlayerFileCheckpointSink.cs"] = [Sink("PlayerFileCheckpointSink"), "Domain/Crafting/Minigame/PlayerFileCheckpointHook.cs"]
        };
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
