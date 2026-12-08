using System.Reflection;
using Microsoft.CodeAnalysis;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The source of <c>UsePerkFeat</c> wherever it lives, for the tests that guard a rule by reading the code. The <c>UsePerkFeat</c>
/// split (<c>Readmes/MaintainabilityRefactorUsePerkFeatSplit.md</c>) moves the members of <c>Feature/UsePerkFeat.cs</c> into parts in
/// Abilities, Combat and Creatures one pull request at a time; a test reads the code through this class and keeps its needles, so a
/// move changes this one place.
/// <para>
/// <b>Where a member lives.</b> <see cref="Homes"/> has one key per member of <c>UsePerkFeat</c>, and one for each local function of
/// <c>ActivateAbility</c> (the split turns them into methods of the cast parts), with the files that hold its code, in reading order:
/// <c>Feature/UsePerkFeat.cs</c> today, then the part files the map names. A home that does not exist is skipped. <see cref="Member"/>
/// finds a member by its name in the homes of its key, a local function included, and reads the pieces together when the split cuts a
/// member across two parts. A home written <c>path#Name</c> holds the member under another name (a cut moved into a method of its
/// own, such as <c>Domain/Abilities/AbilityWeaponUseService.cs#QueueReadiedWeaponAbility</c> for <c>TryUseAbility</c>). <see cref="Read"/>
/// is the combined text of every home, in table order.
/// </para>
/// <para>
/// <b>Receivers.</b> The moves change the receiver of a call and nothing else, so the text is read with those receivers dropped
/// (<see cref="Normalise"/>): <c>UsePerkFeat.</c>, a <c>GameServices</c> property (<c>GameServices.Stealth.IsConcealed(</c>, or under
/// <c>using static GameServices</c> <c>Stealth.IsConcealed(</c>), including the properties of the new parts, and the field a part holds a
/// service in (<c>_stealth.IsConcealed(</c>, <c>_impactState.</c> for <c>AbilityImpactState</c>) all read <c>IsConcealed(</c>. A needle is
/// written without a receiver and matches before and after a move; nothing else is rewritten, so a changed condition, a removed or
/// reordered call, or a different argument still fails a needle. A needle that names a declaration leaves out its modifiers
/// (<see cref="WithoutModifiers"/>), which a move changes (<c>static</c> dropped, <c>private</c> raised), and a needle that spans lines
/// is compared with its whitespace flattened (<see cref="Flatten"/>), because a move changes the indentation.
/// </para>
/// </summary>
public static class UsePerkFeatSource
{
    private const string Home = "Feature/UsePerkFeat.cs";

    /// <summary>
    /// The <c>GameServices</c> properties the split adds for its parts (the map's "Homes"), and the property it removes
    /// (<c>AbilityActivationState</c>, folded into <c>AbilityImpactState</c>). They are receivers whether or not the property exists
    /// yet, so a needle reads the same before and after the pull request that adds or removes one.
    /// </summary>
    public static readonly IReadOnlyList<string> SplitReceivers =
    [
        "UsePerkFeat",
        "AbilityActivationState", "AbilityImpactState", "AbilityActivationSteps", "AIAttackResume", "AbilityInterruption",
        "AbilityImpactRun", "AbilityCastPresentation", "AbilityCastStart", "AbilityCastCommit", "AbilityCastCompletion",
        "AbilityCastImpact", "AbilityQueuedWeaponHit", "AbilityWeaponQueue", "AbilityWeaponUse", "AbilityUse",
        "CombatQueuedWeaponAbility", "CombatWeaponAbilityDequeue"
    ];

    /// <summary>
    /// For each member of <c>UsePerkFeat</c> (by name, overloads together) and each local function of <c>ActivateAbility</c>, the files
    /// that hold its code, relative to <c>SWLOR.Game.Server</c>, in reading order, the file it is declared in today first. Later pull
    /// requests add the files their moves create to the end of a list.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Homes = BuildHomes();

    private static readonly Lazy<UsePerkFeatReader> Reader =
        new(() => new UsePerkFeatReader(FindRepositoryRoot(), Homes, ReceiverNames()));

    /// <summary>The names of the members the table has a key for, in table order.</summary>
    public static IReadOnlyList<string> Keys() => Reader.Value.Keys;

    /// <summary>The server-relative homes of a member, in reading order (existing or not).</summary>
    public static IReadOnlyList<string> HomesOf(string member) => Reader.Value.HomesOf(member);

    /// <summary>The full paths of the homes of every member that exist, in table order.</summary>
    public static IReadOnlyList<string> Paths() => Reader.Value.Paths();

    /// <summary>The combined text of every home, in table order, receivers dropped.</summary>
    public static string Read() => Reader.Value.Read();

    /// <summary>The text of the member of this name (a local function of <c>ActivateAbility</c> too) in whichever home declares it, receivers dropped.</summary>
    public static string Member(string member) => Reader.Value.Member(member);

    /// <summary>The text of each of these members, in the order given.</summary>
    public static string Members(params string[] members) => Reader.Value.Members(members);

    /// <summary>The declarations <see cref="Member"/> reads for a name, as syntax nodes of the receiver-free text.</summary>
    public static IReadOnlyList<SyntaxNode> DeclarationsOf(string member) => Reader.Value.DeclarationsOf(member);

    /// <summary>The text of the one overload of a member whose declaration starts with this text (modifiers left out), receivers dropped.</summary>
    public static string Overload(string member, string declaration) => Reader.Value.Overload(member, declaration);

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, that <see cref="Member"/> reads first for a name.</summary>
    public static string HomeOf(string member) => Reader.Value.HomeOf(member);

    /// <summary>The text of every home when it holds every needle; otherwise an error that names the needle.</summary>
    public static string Require(params string[] needles) => Reader.Value.Require(needles);

    /// <summary>Every node of a type across the homes, receivers dropped.</summary>
    public static IEnumerable<TNode> NodesOf<TNode>()
        where TNode : SyntaxNode =>
        Reader.Value.NodesOf<TNode>();

    /// <summary>A text with the receivers the moves change dropped.</summary>
    public static string Normalise(string text) => Reader.Value.Normalise(text);

    /// <summary>A text with every run of whitespace read as one space, for a needle that spans lines.</summary>
    public static string Flatten(string text) => UsePerkFeatReader.Flatten(text);

    /// <summary>A declaration needle without its leading modifiers (<c>public static bool Foo(uint x)</c> reads <c>bool Foo(uint x)</c>).</summary>
    public static string WithoutModifiers(string declaration) => UsePerkFeatReader.WithoutModifiers(declaration);

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> BuildHomes()
    {
        string[] names =
        [
            // The enum and the queued local names.
            "ActivationStatus", "ActiveAbilityIdName", "ActiveAbilityFeatIdName", "ActiveAbilityEffectivePerkLevelName",
            "ActiveAbilityWeaponIneffectiveFeedbackSuppressedName", "ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName",
            "HeldHostileAbilityPressName",
            // The activation state reads, the resume, the interruption and the shared steps.
            "GetActiveWeaponTraits", "GetQueuedWeaponTraitAccuracy", "GetResumeAttackTarget", "ResolveAbilityTarget", "ResumeAttack",
            "InterruptActivationOnDamage", "InterruptAbilityActivation", "GetActiveAbilityActivationId", "SuppressesAutoAttacks",
            "InterruptAbilityActivationFromHit", "ClearAbilityActivationIdleSnapshots", "ClearActiveAbilityActivation",
            "IsDelayedImpactTargetValid", "ResumeAttackAfterDelay", "HandleStealthBreaking",
            // The handler, the use entry and the shared impact steps.
            "UseFeat", "IsWeaponAbilityQueued", "TryUseAbility", "HoldForHostileAbilityDelay", "ApplyRequirementEffects",
            "PlayAbilitySound", "ExecuteAbilityImpact",
            // The cast, with the local functions that become methods of its parts.
            "ActivateAbility", "CalculateActivationDelay", "ProcessAnimationAndVisualEffects", "PlayActivationAnimation",
            "CheckForActivationInterruption", "CompleteActivation", "CancelActivation", "ResolveImpact",
            // The weapon queue and the queued weapon ability.
            "QueueWeaponAbility", "DequeueWeaponAbility", "HasQueuedWeaponAbility", "TryGetQueuedWeaponAbility",
            "ReserveQueuedWeaponAbilityAttack", "GetAttackProjectile", "BeginWeaponAttackRoll", "IsQueuedWeaponAbilityStillAvailable",
            // The targeting telegraphs.
            "DisplayActivationTargetingTelegraphs", "AddActivationTargetingTelegraph", "CancelActivationTargetingTelegraphs",
            "ResolveActivationTargetingPosition", "ResolveActivationTargetingDestination", "ResolveActivationTargetingRotation",
            // The queued hit, the handlers that clear the queue and the feedback.
            "ProcessQueuedWeaponAbility", "ResolveQueuedWeaponAbilityHit", "CaptureQueuedWeaponAbilityHit",
            "ResolveQueuedWeaponAbilityHitCore", "ForgetDestroyedQueuedWeaponAbility", "ClearTemporaryQueuedVariables",
            "ClearTemporaryQueuedVariablesFor", "ClearTemporaryQueuedVariablesOnRest", "ClearTemporaryQueuedVariablesOnEquip",
            "ClearQueuedAbility", "SuppressQueuedAbilityFeedback", "RestoreQueuedAbilityFeedback",
            "RestoreQueuedAbilityFeedbackIfNoQueuedAbility"
        ];

        // The part files each pull request of the split adds to the end of a list: the files a moved member lives in.
        var parts = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Add(string path, params string[] members)
        {
            foreach (var member in members)
                parts[member] = [..parts.GetValueOrDefault(member, []), path];
        }

        // The activation state reads, the shared steps, the resume and the interruption.
        Add("Domain/Combat/ActivationStatus.cs", "ActivationStatus");
        Add("Domain/Combat/AbilityImpactStore.cs", "GetActiveWeaponTraits", "GetQueuedWeaponTraitAccuracy", "GetActiveAbilityActivationId");
        Add("Domain/Abilities/AbilityActivationStepsService.cs",
            "GetResumeAttackTarget", "ClearAbilityActivationIdleSnapshots", "ClearActiveAbilityActivation", "IsDelayedImpactTargetValid",
            "ResumeAttackAfterDelay", "HandleStealthBreaking", "ApplyRequirementEffects", "DisplayActivationTargetingTelegraphs",
            "AddActivationTargetingTelegraph", "CancelActivationTargetingTelegraphs", "ResolveActivationTargetingPosition",
            "ResolveActivationTargetingDestination", "ResolveActivationTargetingRotation");
        Add("Domain/Creatures/AIAttackResumeService.cs", "ResumeAttack");
        Add("Domain/Abilities/AbilityInterruptionService.cs", "InterruptActivationOnDamage", "InterruptAbilityActivation");

        // The queued weapon ability and its dequeue.
        Add("Domain/Combat/CombatQueuedWeaponAbilityService.cs",
            "ActiveAbilityIdName", "ActiveAbilityFeatIdName", "ActiveAbilityEffectivePerkLevelName",
            "ActiveAbilityWeaponIneffectiveFeedbackSuppressedName", "ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName",
            "IsWeaponAbilityQueued", "HasQueuedWeaponAbility", "TryGetQueuedWeaponAbility", "ReserveQueuedWeaponAbilityAttack",
            "GetAttackProjectile", "BeginWeaponAttackRoll", "IsQueuedWeaponAbilityStillAvailable", "ForgetDestroyedQueuedWeaponAbility",
            "ClearTemporaryQueuedVariables", "ClearTemporaryQueuedVariablesFor", "ClearTemporaryQueuedVariablesOnRest",
            "ClearTemporaryQueuedVariablesOnEquip", "ClearQueuedAbility", "SuppressQueuedAbilityFeedback", "RestoreQueuedAbilityFeedback",
            "RestoreQueuedAbilityFeedbackIfNoQueuedAbility");
        Add("Domain/Combat/CombatWeaponAbilityDequeueService.cs", "DequeueWeaponAbility");
        // The use entry, its hostile ability delay hold, its target resolution and the held press name (P5-16u6). Listed before the
        // weapon use step's file, so TryUseAbility reads in the order it had before the move: the entry, then its weapon block.
        Add("Domain/Abilities/AbilityUseService.cs",
            "TryUseAbility", "HoldForHostileAbilityDelay", "ResolveAbilityTarget", "HeldHostileAbilityPressName");
        // The weapon queue, its use step (the weapon block of TryUseAbility as a method of its own) and the queued hit: capture
        // stays with the queued part, the hit core's teardown is a method of its own there.
        Add("Domain/Abilities/AbilityWeaponUseService.cs#QueueReadiedWeaponAbility", "TryUseAbility");
        Add("Domain/Abilities/AbilityWeaponQueueService.cs", "QueueWeaponAbility");
        Add("Domain/Combat/CombatQueuedWeaponAbilityService.cs", "CaptureQueuedWeaponAbilityHit");
        Add("Domain/Abilities/AbilityQueuedWeaponHitService.cs",
            "ProcessQueuedWeaponAbility", "ResolveQueuedWeaponAbilityHit", "ResolveQueuedWeaponAbilityHitCore");
        Add("Domain/Combat/CombatQueuedWeaponAbilityService.cs#CompleteQueuedWeaponAbilityHit", "ResolveQueuedWeaponAbilityHitCore");
        // The cast, its impact run and the one store read. The cast splits at its local functions and two cuts: the start
        // and the commit hold ActivateAbility (the commit as a method of its own), the completion and the impact hold
        // CompleteActivation (the impact as a method of its own, with ResolveImpact and CancelActivation inside it).
        Add("Domain/Combat/AbilityImpactStore.cs", "SuppressesAutoAttacks");
        Add("Domain/Abilities/AbilityImpactRunService.cs", "PlayAbilitySound", "ExecuteAbilityImpact");
        Add("Domain/Abilities/AbilityCastStartService.cs", "ActivateAbility", "CalculateActivationDelay");
        Add("Domain/Abilities/AbilityCastCommitService.cs#CommitActivation", "ActivateAbility");
        Add("Domain/Abilities/AbilityCastPresentationService.cs", "ProcessAnimationAndVisualEffects", "PlayActivationAnimation");
        Add("Domain/Abilities/AbilityInterruptionService.cs", "CheckForActivationInterruption");
        Add("Domain/Abilities/AbilityCastCompletionService.cs", "CompleteActivation");
        Add("Domain/Abilities/AbilityCastImpactService.cs#ResolveActivationImpact", "CompleteActivation");
        Add("Domain/Abilities/AbilityCastImpactService.cs", "CancelActivation", "ResolveImpact");

        return names.ToDictionary(
            name => name,
            name => (IReadOnlyList<string>)[Home, ..parts.GetValueOrDefault(name, [])],
            StringComparer.Ordinal);
    }

    // Every property of GameServices is a receiver the moves change: code that moves into a part reads through the field the part
    // takes it in (Stealth.IsConcealed( becomes _stealth.IsConcealed(. The names come from the type by reflection, so a property a
    // pull request adds is covered, and SplitReceivers names the ones the split adds or removes. The type is named by its full name,
    // not as an identifier, so the static lookup baseline stays as it is.
    private static IEnumerable<string> ReceiverNames() =>
        typeof(ICombatService).Assembly.GetType("SWLOR.Game.Server.Composition.GameServices", throwOnError: true)!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Select(property => property.Name)
            .Concat(SplitReceivers);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate SWLOR.Game.Server.sln from the test directory.");
    }
}
