using FluentAssertions;
using NUnit.Framework;
using SWLOR.Architecture.Tests.Domains;
using SWLOR.Architecture.Tests.Rules;
using SWLOR.Architecture.Tests.Scanning;

namespace SWLOR.Architecture.Tests;

/// <summary>
/// Applies the dependency-injection rules to the real server: the services in <c>ConvertedServices.json</c> are built
/// the way Readmes/DependencyInjection.md says, and nothing outside <c>Composition</c> locates a service. <see cref="ConvertedServiceRulesTests"/> proves the rules themselves.
/// </summary>
[TestFixture]
public class ConvertedServicesTests
{
    private const string ListName = "SWLOR.Architecture.Tests/ConvertedServices.json";
    private const string CompositionNamespace = "SWLOR.Game.Server.Composition";

    private static ConvertedServiceList List => ArchitectureProject.ConvertedServices;

    private static DomainMap Map => DomainMap.Load(ArchitectureProject.DomainMapPath);

    [Test]
    public void The_converted_services_list_is_well_formed_and_agrees_with_the_domain_map()
    {
        Fail(ConvertedServiceRules.ListProblems(List, Map), $"{ListName} has problems");
    }

    [Test]
    public void Combat_is_listed_with_its_parts_and_there_is_no_list_of_services_in_progress()
    {
        // Combat, the last service converted in pieces, was listed and the temporary inProgress list was removed.
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(ArchitectureProject.ConvertedServicesPath));
        document.RootElement.TryGetProperty("inProgress", out _).Should().BeFalse($"{ListName} has no inProgress list any more");
        ConvertedServiceList.Parse("""{ "services": [], "inProgress": [] }""").Problems
            .Should().ContainSingle(problem => problem.Contains("The inProgress list is gone"));

        var combat = List.Services.Should().ContainSingle(service => service.Name == "Combat").Subject;
        combat.Domain.Should().Be("Combat");
        // The ability split added the ability magnitude and the impact geometry; the combat split added the damage roll, the defense memory, the rate modifiers, the repeated-target stacks, the damage taken effects, the damage reflection, the ability activation cost, defense, offense and weapon parts, the dealt effects, the triggered damage, the auto-attack, critical hit and defeated enemy effects, the guarded hit, its effects and the guard retaliation, the queued ability bonuses and the ability hit adjustments; the move of the guard and Embattled state out of the status effects added the guard tracking part; the temporary hit point service took the melee damage taken effects and the Heavy Vibroblade activation parts out of the damage taken effects and the weapon activation; the ability targeting service took the deflection ally guard part out of the damage taken effects.
        combat.Extras.Select(extra => extra.Name).Should().Equal(
            "CombatAbilityActivation", "CombatAbilityAreaImpact", "CombatAbilityBonus", "CombatAbilityCostEffects", "CombatAbilityDamageBonus", "CombatAbilityDefenseEffects", "CombatAbilityHit", "CombatAbilityHitAdjustment", "CombatAbilityHitRiders", "CombatAbilityImpact", "CombatAbilityMagnitude", "CombatAbilityOffenseEffects", "CombatAbilityStatusApplied", "CombatAbilityWeaponActivation", "CombatAbilityWeaponRiders",
            "CombatActivity", "CombatAttackAccuracy", "CombatAttackAction", "CombatAttackCritical", "CombatAttackCriticalRate", "CombatAttackDefense", "CombatAttackFeedback", "CombatAttackMovement", "CombatAttackReady", "CombatAttackRoll", "CombatAttackRound", "CombatAttackSettlement", "CombatAttackSwing", "CombatAttackTiming", "CombatAttackWeapon", "CombatAutoAttackEffects", "CombatCreatureAttackRoll", "CombatCreatureWeaponDamage", "CombatCriticalHitEffects", "CombatDamageCatalog", "CombatDamageModifiers", "CombatDamageReflection", "CombatDamageRoll", "CombatDamageTaken", "CombatDamageTakenEffects",
            "CombatDealtEffects", "CombatDefeatedEnemyEffects", "CombatDefenseMemory", "CombatDeflectionAllyGuard", "CombatFeedback", "CombatForceConversionStance", "CombatGuardRetaliation", "CombatGuardTracking", "CombatGuardedHit", "CombatGuardedHitEffects", "CombatHeavyVibrobladeActivation", "CombatHitEffects", "CombatImpactGeometry", "CombatMeleeDamageTakenEffects", "CombatOffHandCycle", "CombatPairedRangedPresentation", "CombatPairedRangedShot", "CombatQueries", "CombatQueuedAbilityBonus", "CombatQueuedWeaponAbility", "CombatRateModifiers", "CombatRepeatedTarget",
            "CombatResources", "CombatSuppression", "CombatSwingAnimation", "CombatTriggeredDamage", "CombatWeaponAbilityDequeue", "CombatWeaponDamageMitigation", "CombatWeaponDamageRoll", "CombatWeaponDamageStats", "CombatWeaponDamageTarget", "CombatWeaponHitEffects");
    }

    [Test]
    public void The_ability_records_of_the_recorder_are_their_own_converted_service_beside_the_recorder()
    {
        // The recorder split: the session core is a store behind ICombatRecordSession, not a service. The ability records are a
        // service of their own (the domain map would count a part named Combat... under Combat), reached as GameServices.CombatRecordAbility.
        List.Services.Should().ContainSingle(service => service.Name == "CombatRecorder").Which.Domain.Should().Be("Combat");
        var ability = List.Services.Should().ContainSingle(service => service.Name == "CombatRecordAbility").Subject;
        ability.Domain.Should().Be("Combat");
        ability.Extras.Should().BeEmpty();
    }

    [Test]
    public void Every_converted_service_has_an_interface_an_instance_class_and_a_GameServices_property()
    {
        Fail(ConvertedServiceRules.MissingPieces(List, ArchitectureProject.Facts), "A converted service is missing a piece");
    }

    /// <summary>
    /// Support types of services that were never converted (the folders <c>AnimationService</c>, <c>DMToolService</c> and
    /// <c>RoleplayXPService</c>, whose services are not in <c>ConvertedServices.json</c>). The rules below never reached them
    /// while they sat in <c>Service.&lt;Name&gt;Service</c>; they moved into their domain namespace, which the rules now
    /// cover whole, so they keep their constant tables
    /// until their code is converted. Nothing may be added: remove a line when its type is fixed (the list is kept tight).
    /// </summary>
    private static readonly string[] SupportTypesOfUnconvertedServices =
    [
        "SWLOR.Game.Server.Domain.Administration.DMSearchText",
        "SWLOR.Game.Server.Domain.Character.OOCDetectionModel",
        "SWLOR.Game.Server.Domain.Character.OOCMessageScorer",
        "SWLOR.Game.Server.Domain.Character.RoleplayMessageClassifier",
        "SWLOR.Game.Server.Domain.Foundation.ActiveAbilityAnimationCatalog"
    ];

    /// <summary>
    /// The static helpers that moved out of the namespace <c>Service</c> into their domain namespaces, which hold static
    /// state or a boot handler on purpose: <c>Random</c>, <c>Log</c> and <c>FrameProfiler</c> stay static (the facade removal
    /// plan), and the rest keep a constant table or a flag. The rules never reached them while each was a unit of its own in
    /// <c>Service</c>; a line goes when its type no longer breaks a rule (the list is kept tight).
    /// <c>ArmorAppearanceCatalog</c> and <c>ArmorPartAppearance</c> are static classes that left the content namespace whole with their constant
    /// tables (the catalog of armor parts a body shows, and the model name parts); they stay here until their code is converted.
    /// <c>PistolAnimationRemap</c> is a static class that left the content namespace whole with its five event handlers (each keeps its
    /// name, event and place in the manifest); <c>PistolAnimationService</c> only forwards to it, and P5-12o folds the static code into the service.
    /// </summary>
    private static readonly string[] StaticHelpersMovedOutOfService =
    [
        "SWLOR.Game.Server.Domain.Combat.PistolAnimationRemap",
        "SWLOR.Game.Server.Domain.Combat.RecastTimestamp",
        "SWLOR.Game.Server.Domain.Companions.ArmorPartAppearance",
        "SWLOR.Game.Server.Domain.Foundation.ColorToken",
        "SWLOR.Game.Server.Domain.Foundation.Random",
        "SWLOR.Game.Server.Domain.Items.ArmorAppearanceCatalog"
    ];

    [Test]
    public void Each_support_type_of_an_unconverted_service_still_breaks_a_rule()
    {
        var services = List.Services;
        var withState = ConvertedServiceRules.StaticMutableFields(ArchitectureProject.Facts, type => ServicesOwning(type, services, exempt: false).Count > 0);
        var withHandlers = ConvertedServiceRules.HandlersOffTheInstance(ArchitectureProject.Facts,
            type => ServicesOwning(type, services, exempt: false) is { Count: > 0 } owners ? owners.SelectMany(service => service.Pieces).Select(pieces => pieces.Instance).ToList() : null);
        bool Breaks(string type) => withState.Concat(withHandlers).Any(problem => problem.StartsWith(type + ".", StringComparison.Ordinal));

        Fail(SupportTypesOfUnconvertedServices.Where(type => !Breaks(type)).ToList(),
            "These types no longer hold static state or a handler: remove them from SupportTypesOfUnconvertedServices");
        Fail(StaticHelpersMovedOutOfService.Where(type => !Breaks(type)).ToList(),
            "These types no longer hold static state or a handler: remove them from StaticHelpersMovedOutOfService");
    }

    [Test]
    public void Converted_services_hold_no_static_mutable_state()
    {
        var services = List.Services;
        bool IsServiceType(TypeKey type) => ServicesOwning(type, services).Count > 0;

        Fail(ConvertedServiceRules.StaticMutableFields(ArchitectureProject.Facts, IsServiceType),
            "Converted services must keep their state on the instance");
    }

    [Test]
    public void Event_handlers_of_converted_services_are_on_their_instance_classes()
    {
        var services = List.Services;
        // A part of a split service (Combat) is an instance class too: each handler is on the part that owns it.
        IReadOnlyList<TypeKey>? InstancesOf(TypeKey type) => ServicesOwning(type, services) is { Count: > 0 } owners
            ? owners.SelectMany(service => service.Pieces).Select(pieces => pieces.Instance).ToList()
            : null;

        Fail(ConvertedServiceRules.HandlersOffTheInstance(ArchitectureProject.Facts, InstancesOf),
            "Event handlers of converted services are on their instance classes");
    }

    [Test]
    public void No_class_the_container_builds_uses_GameServices()
    {
        ArchitectureProject.Facts.Types.Should().Contain(type => type.Key == ConvertedService.Accessor, "the rule names the real accessor");
        // The content singletons ContentRegistrations lists are built by the container too (MaintainabilityRefactorContentInjection.md).
        var contentSingletons = ArchitectureProject.ContentInjection.ContentSingletonKeys().Select(key => new TypeKey(key.Namespace, key.Name));
        var registered = List.Services.SelectMany(service => service.Pieces).SelectMany(pieces => new[] { pieces.Instance, pieces.Interface })
            .Concat(contentSingletons);

        Fail(ConvertedServiceRules.RegisteredClassesUseTheAccessor(ArchitectureProject.Graph, registered, ConvertedService.Accessor),
            "A class the container builds takes its dependencies through the constructor, never through GameServices");
    }

    [Test]
    public void Nothing_locates_a_service_outside_composition()
    {
        var problems = ServiceLocationRule.Find(
            ArchitectureProject.Graph,
            ArchitectureProject.Facts,
            CompositionNamespace,
            new TypeKey(CompositionNamespace, "FacadeAccessor"));

        Fail(problems, "Service location is allowed only in Composition");
    }

    [Test]
    public void Only_GameAssemblies_lists_the_assemblies_of_the_process()
    {
        var helper = new TypeKey("SWLOR.Game.Server.Core", "GameAssemblies");
        ArchitectureProject.Facts.Types.Should().Contain(type => type.Key == helper, "the rule names the real helper");

        Fail(AssemblyScanRule.Find(ArchitectureProject.Facts, helper),
            "Discovery scans list assemblies through GameAssemblies only, so a retired build is never searched");
    }

    [Test]
    public void Service_classes_in_a_domain_namespace_are_pieces_of_converted_services()
    {
        // Since the namespace move a domain's support types share its namespace with its services, so only the types named like a
        // service class (FooService, IFooService) must be registered pieces; ListProblems and MissingPieces tie each piece
        // to a service of its domain in DomainMap.json.
        Fail(ConvertedServiceRules.UnlistedServiceClasses(ArchitectureProject.Facts, List),
            "A class named like a service in Domain.<Domain> is a piece of a converted service");
    }

    /// <summary>
    /// The converted services a top-level type of the server belongs to: for a type in <c>Domain.&lt;Domain&gt;</c> or a topic
    /// below it, every converted service of that domain (the domain's services and their support types share the namespace,
    /// so the rules hold for all of it, except <see cref="SupportTypesOfUnconvertedServices"/> and
    /// <see cref="StaticHelpersMovedOutOfService"/> unless <paramref name="exempt"/> is false); for a type in a
    /// <c>Service.&lt;Name&gt;Service</c> folder, the converted service named like it. Empty for other types.
    /// </summary>
    private static IReadOnlyList<ConvertedService> ServicesOwning(TypeKey type, IReadOnlyList<ConvertedService> services, bool exempt = true)
    {
        if (exempt && (SupportTypesOfUnconvertedServices.Contains(type.ToString()) || StaticHelpersMovedOutOfService.Contains(type.ToString())))
            return Array.Empty<ConvertedService>();

        return UnitClassifier.Classify(type) switch
        {
            { Kind: UnitKind.Domain } domain => services.Where(service => service.Domain == domain.Name).ToList(),
            { Kind: UnitKind.Service } named => services.Where(service => service.Name == named.Name).ToList(),
            _ => Array.Empty<ConvertedService>()
        };
    }

    private static void Fail(IReadOnlyList<string> problems, string headline)
    {
        if (problems.Count == 0)
            return;

        Assert.Fail($"{headline} ({problems.Count}):{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", problems)}");
    }
}
