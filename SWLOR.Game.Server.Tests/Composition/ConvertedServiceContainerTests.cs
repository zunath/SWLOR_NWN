using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Composition;

/// <summary>
/// Proves, for every converted service in <c>ConvertedServices.json</c>, that the container holds exactly one instance of it,
/// that its handlers are on the instance class under the names <c>HandlerRenames.txt</c> gives them, and that the
/// <c>GameServices</c> property static code reaches it through returns the installed container's instance. The architecture
/// tests prove the shape (static state, handlers, service location).
/// <para>
/// A service whose members went to several classes (<c>Combat</c>) has one <c>GameServices</c> property per part, so a call
/// goes through no other service first; its pure members are on its rules class (<c>Domain.Combat.CombatRules</c>).
/// </para>
/// </summary>
[TestFixture]
public class ConvertedServiceContainerTests
{
    // Every class of every converted service: the main one, its further classes and its parts.
    private static IEnumerable<TestCaseData> Services() => ConvertedServiceFixtures.AsTestCases();

    // The classes static code reaches through a GameServices property.
    private static IEnumerable<TestCaseData> Accessed() => ConvertedServiceFixtures.AsAccessedTestCases();

    // The pure static rules class of a service (Domain.<Domain>.<Name>Rules), whose members static code calls directly.
    private static Type? Rules(ConvertedServiceTypes service) =>
        typeof(CompositionRoot).Assembly.GetType($"SWLOR.Game.Server.Domain.{service.Domain}.{service.Name}Rules") is { IsAbstract: true, IsSealed: true } rules
            ? rules
            : null;

    [TestCaseSource(nameof(Services))]
    public void The_container_holds_one_instance_of_the_service_and_it_is_the_instance_class(ConvertedServiceTypes service)
    {
        var host = new ContainerHost();
        CompositionRoot.Build(host);

        var first = host.Provider.GetRequiredService(service.Contract);
        var second = host.Provider.GetRequiredService(service.Contract);

        first.Should().BeOfType(service.Instance);
        second.Should().BeSameAs(first);
    }

    [TestCaseSource(nameof(Services))]
    public void The_handlers_of_a_service_are_on_its_instance_class_under_the_names_HandlerRenames_gives_them(ConvertedServiceTypes service)
    {
        const string HandlerAttribute = "NWNEventHandler";

        // The static facades are gone: their handlers moved onto the instance methods they forwarded to, each renamed in
        // tools/Refactor/HandlerRenames.txt, and the script registry binds them to the container's singleton. A line names
        // master's handler, which for an earlier move is not on the facade master had
        // (SWLOR.Game.Server.Domain.Combat.TemporaryStatModifier before the facade moved to Service.TemporaryStatModifier), so a line
        // belongs to this service when its master name is on that facade or its branch name on the instance; of a split
        // service (Combat), only a line whose branch name is on this class: the facade's handlers went to the parts that own
        // them. A handler that left for content (Migration's login restoration) is on that content class, so a line whose
        // branch name is in Feature is not this service's. A master handler split across two services (Mimicry's cache handler and
        // the trait stat service's) names a branch on each, and the one on the other service's class is that service's.
        var moved = service.Instance.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes().Any(a => a.GetType().Name == HandlerAttribute))
            .ToList();
        var isSplit = service.IsSplitFacade;
        var otherClasses = ConvertedServiceFixtures.Load()
            .SelectMany(other => other.Parts.Prepend(other.Instance))
            .Where(type => type != service.Instance)
            .Select(type => type.FullName + ".")
            .ToArray();
        moved.Select(method => service.Instance.FullName + "." + method.Name).Should().BeEquivalentTo(
            ConvertedServiceFixtures.HandlerRenames()
                .Where(rename => (!isSplit && service.RemovedFacade is not null && rename.Master.StartsWith(service.RemovedFacade + ".", StringComparison.Ordinal) &&
                                  !rename.Branch.StartsWith("SWLOR.Game.Server.Feature.", StringComparison.Ordinal) &&
                                  !otherClasses.Any(other => rename.Branch.StartsWith(other, StringComparison.Ordinal))) ||
                                 rename.Branch.StartsWith(service.Instance.FullName + ".", StringComparison.Ordinal))
                .Select(rename => rename.Branch),
            "the instance keeps exactly the handlers its facade had, under the names HandlerRenames.txt gives them");
        moved.Should().OnlyContain(method => method.IsPublic && !method.IsStatic && method.GetParameters().Length == 0 &&
                                             (method.ReturnType == typeof(void) || method.ReturnType == typeof(bool)),
            "the script registry binds a public instance handler as an Action (or a conditional script) on the singleton");
    }

    [TestCaseSource(nameof(Accessed))]
    public void The_GameServices_property_of_a_service_returns_the_installed_containers_instance(ConvertedServiceTypes service)
    {
        var name = service.AccessorProperty!;
        var property = typeof(GameServices).GetProperty(name, BindingFlags.Public | BindingFlags.Static);
        property.Should().NotBeNull($"static code reaches {service.Contract.Name} through GameServices.{name}");
        property!.PropertyType.Should().Be(service.Contract);

        var proxyInstance = RecordingProxy.Create(service.Contract, out var proxy);
        using (var provider = ContainerHost.Create(new ServiceCollection().AddSingleton(service.Contract, proxyInstance)))
        using (CompositionRoot.InstallForTests(provider))
        {
            property.GetValue(null).Should().BeSameAs(proxyInstance, "the property reads the container a test installed");
        }

        proxy.Calls.Should().BeEmpty("reading the property only resolves the service");

        var host = new ContainerHost();
        CompositionRoot.Build(host);
        using (CompositionRoot.InstallForTests(host.Provider))
        {
            property.GetValue(null).Should().BeOfType(service.Instance).And.BeSameAs(host.Provider.GetRequiredService(service.Contract));
        }
    }

    [Test]
    public void GameServices_has_a_property_for_each_class_static_code_reaches_and_nothing_else()
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        // Content is the temporary content factory for code not converted yet (MaintainabilityRefactorContentInjection.md); it goes
        // with GameServices.
        var expected = ConvertedServiceFixtures.Load().Where(service => service.AccessorProperty is not null)
            .Select(service => $"{service.Contract.Name} {service.AccessorProperty}")
            .Append("IContentFactory Content")
            // The accessors of the interfaces a lower domain owns: static code below the services reaches them.
            .Append("ICombatRecording CombatRecording")
            .Append("ICharacterRecording CharacterRecording")
            .Append("ICombatRecordingState CombatRecordingState")
            .Append("ICompanionLookup CompanionQuery")
            .Append("IHeadScaleAppearance HeadScaleAppearance")
            // The species head scale range Companions owns, which the species content answers: the static helmet renderer reaches it.
            .Append("IRacialHeadScaleLimits RacialHeadScaleLimits")
            // The ability impact state store Combat owns: a store, not a service, reached by the content that reads an impact.
            .Append("IAbilityImpactState AbilityImpactState")
            // The recording session Combat owns: the state and queue of a recording, not a service, reached by the native damage and heal hooks.
            .Append("ICombatRecordSession CombatRecordSession")
            // The party roster reads Combat owns: an interface of the roster, reached by the ability target queries in Combat.
            .Append("IPartyRoster PartyRoster")
            // The weapon ability parts (Readmes/MaintainabilityRefactorWeaponAbilitySplit.md): content singletons the unconverted ability base and the status spread snapshot reach here until they are converted.
            .Append("StatusAbilityEffects StatusAbilityEffects")
            .Append("WeaponAbilityActivations WeaponAbilityActivations")
            .Append("WeaponAbilityFriendlyTargets WeaponAbilityFriendlyTargets")
            .Append("WeaponAbilityImpacts WeaponAbilityImpacts")
            .Append("WeaponAbilityStatusRiders WeaponAbilityStatusRiders")
            // The legacy item property hook's install class (D16): a Native singleton, not a service, installed at module preload by
            // EventRegistration.OnModulePreload, static content that reaches it here until it is converted.
            .Append("LegacyItemProperties LegacyItemProperties")
            // The Heavy Vibroblade hit point cost: a content singleton the unconverted Heavy Vibroblade ability base reaches here until it is converted.
            .Append("HeavyVibrobladeHitPointCost HeavyVibrobladeHitPointCost")
            // The pistol animation remap folded into the pistol animation service (D8): its old name reaches the same instance until
            // the content that calls it through that name is converted.
            .Append("IPistolAnimationService PistolAnimationRemap")
            .OrderBy(text => text, StringComparer.Ordinal);

        typeof(GameServices).GetProperties(Declared).Select(property => $"{property.PropertyType.Name} {property.Name}")
            .OrderBy(text => text, StringComparer.Ordinal)
            .Should().Equal(expected, "the accessor has one property per service and per further class, and per part of a split service, named like it and typed as its interface");
        typeof(GameServices).GetFields(Declared).Should().BeEmpty("the accessor holds no state; its properties only resolve");
        typeof(GameServices).GetMethods(Declared).Should().OnlyContain(method => method.IsSpecialName && method.Name.StartsWith("get_", StringComparison.Ordinal));
    }

    [Test]
    public void Every_domain_service_in_the_container_is_listed_as_converted()
    {
        // The interfaces a lower domain owns and a higher service implements: the same instance as the service behind them.
        var notServices = new[] { "ICompanionLookup", "IHeadScaleAppearance", "ICombatRecording", "ICharacterRecording", "IGuiRefreshPublisher" }
            // The ability split: the catalog as Character reads it, and the impact state store with its Character read.
            .Concat(new[] { "IAbilityCatalog", "IAbilityImpactState", "IActiveAbilityImpact" })
            // The ability split: the party roster as Combat reads it, and the aura part as the death service's revive listener.
            .Concat(new[] { "IPartyRoster", "ICreatureRevivedListener" })
            // The hit effects split: the record of a beast hit as Combat reads it, the same instance as the capstone proofs.
            .Concat(new[] { "IBeastDamageRecording" })
            // The ability split: the space mode read the activation checks own, which Space answers.
            .Concat(new[] { "ISpaceModeQuery" })
            // The ability split: the music and capstone proof services as the hostile impact's observers.
            .Concat(new[] { "IAbilityImpactObserver" })
            // The stat split: the pools' restore listener, which Character's relay answers (the restore riders register with it).
            .Concat(new[] { "IResourceRestoredListener" })
            // The inversions: the lower-domain interfaces a higher service implements, and the two adapters Creatures answers.
            .Concat(new[] { "IAreaLookup", "ICityUpgradeLookup", "IQuestAdvancer", "IConcealmentQuery", "ICurrencyBalance",
                "IPlayerListRefresh", "IItemCacheInfo", "IPropertyIdLookup", "IDMActorResolver", "IDMWindowPresence", "IAIProfileDescription", "IDMSpawnPreparation" })
            // The inversions: the Espionage, recast, beast corpse reads a higher service implements, and the achievement window UI draws.
            .Concat(new[] { "IEspionageEnmityQuery", "IEspionageStealthQuery", "IRecastDelays", "IBeastCorpseInfo", "IAchievementNotification" })
            // The creature split: the leash and the companion target reads Combat owns, which Creatures answers.
            .Concat(new[] { "ICombatLeash", "ICompanionTargetQuery" })
            // The status effect split: the resistance reads the status effects own, which Combat answers.
            .Concat(new[] { "IStatusResistance" })
            // The status effect keys: the key table and the typed creators the content implements, which the status services read.
            .Concat(new[] { "IStatusEffectKeyTable", "IStatusEffectFactory" })
            // The recorder split: the state and queue of a recording, a store with no services.
            .Concat(new[] { "ICombatRecordSession" })
            // The player name split: the display name read Foundation owns, which the name service answers, and the stale portrait tell refusal Character owns, which the chat portrait service answers.
            .Concat(new[] { "IDisplayNameLookup", "IPortraitTellGuard" })
            // The skill split: the Twin Pistol pairing read Character owns, which the Combat equipment service answers.
            .Concat(new[] { "ITwinPistolPairQuery" })
            // The perk split: the quick bar reads Character owns, which the quick cast service answers, and the stat-driven tracker refresh Character owns, which the combat service answers.
            .Concat(new[] { "IFeatHotBar", "IStatDrivenTrackerRefresh" })
            // The enmity split: the hologram read Combat owns, which the HoloCom service answers.
            .Concat(new[] { "IHologramQuery" })
            // The combat split: the state owner list the cleanup walks, the same instances as the twelve services behind it.
            .Concat(new[] { "ICombatCreatureStateOwner" })
            // The logic-to-content split: the capstone proofs Quests reads, which the quest content answers.
            .Concat(new[] { "ICapstoneProofCatalog" })
            // The examine window port the GUI service calls, which the examine window content answers.
            .Concat(new[] { "IExamineItemWindowOpener" })
            // The worn item's look Items owns, which the item appearance refresh service answers: the same instance, no service of its own.
            .Concat(new[] { "IEquippedItemAppearance" })
            // The explicit throw play Foundation owns, which the pistol animation service answers: the same instance, no service of its own.
            .Concat(new[] { "IExplicitThrowAnimation" })
            // The fits Character owns, which the appearance fit content answers.
            .Concat(new[] { "IAppearanceFits" })
            // The species head scale range Companions owns, which the species content answers.
            .Concat(new[] { "IRacialHeadScaleLimits" })
            // Where the droid instruction rules register with the companion lookup at boot (it is built before the perks the rules read): the lookup's own instance, registered under its class so the alias does not depend on a cast of the lookup interface.
            .Concat(new[] { "IDroidInstructionsRegistry", "CompanionLookup" })
            // The field note and song reads Items owns for the key item icons, which the incubation field notes and the music answer: the same instances.
            .Concat(new[] { "IKeyItemFieldNoteLookup", "IKeyItemSongLookup" })
            // The weapon type and resistance type reads Character owns for the equipment totals, which Items and Combat answer: the same instances.
            .Concat(new[] { "IAttackWeaponTypes", "IResistanceTypes" })
            // The native hooks: the bodies of the native sinks that the domain owning the behavior holds, which the sink takes by
            // its constructor (NativeSinkRegistrations); they are no services of the game, so no GameServices property.
            .Concat(new[] { "IChatPortraitSpeakersHook", "IClientJsonUtf8GuardHook", "IPlayerCreationHook", "IPlayerFileCheckpointHook", "IProgFxCoatEffectHook", "IQuickbarFeatLoadingHook" })
            // The saved-character stat rules and cache warm-up Foundation owns, which the migration content answers (the saved-character data service calls them).
            .Concat(new[] { "ISavedEquipmentStatEffects", "ISavedCharacterCacheWarmup" })
            // The Leadership weapon hit port Combat owns, which the ability aura service answers (the aura service is the service).
            .Concat(new[] { "ILeadershipWeaponHitRecording" })
            // The activation interruption port Combat owns, which the ability interruption service answers (the interruption service is the service).
            .Concat(new[] { "IAbilityActivationInterruption" })
            // The queued weapon ability clearing port Combat owns, which the queued weapon ability part answers (the part is the service).
            .Concat(new[] { "IQueuedWeaponAbilityClearing" })
            // The player death listener port Combat owns, which the revive rules answer (the revive rules are the service).
            .Concat(new[] { "IPlayerDeathListener" })
            // The style restore port Character owns, which the crafting style effects answer (the style effects are the service).
            .Concat(new[] { "ICraftStyleRestore" })
            // The queued weapon ability hit port Combat owns, which the queued hit part answers (the part is the service).
            .Concat(new[] { "IQueuedWeaponAbilityHitListener" })
            // The Embattled pressure notice Combat owns, which the guard tracking part answers (the part is the service).
            .Concat(new[] { "IEmbattledPressureListener" })
            // The attack cycle ports Combat owns: the channel's cancellation of a pending swing and the attack action's target change,
            // which the off-hand and paired ranged cycles and the two attack traits services answer (each of them is the service).
            .Concat(new[] { "IAttackCycleCancellation", "IAttackTargetTraits" })
            // The conversation window port Foundation owns, which the conversation window content answers.
            .Concat(new[] { "IConversationWindow" })
            // The temporary hit point recording port Character owns, which the combat record damage service answers (the record damage service is the service).
            .Concat(new[] { "ITemporaryHitPointRecording" })
            // The recast delay display and the trait resistance read Combat owns, which the ability cooldown visual and Mimicry answer (those are the services).
            .Concat(new[] { "IRecastDelayDisplay", "IMimicryResistanceQuery" })
            // The equip limit reads Items owns: the Twin Pistol pair rules, which the Combat equipment service answers, and the open
            // crafting window, which the crafting window routing answers (each of them is the service).
            .Concat(new[] { "ITwinPistolPairRules", "ICraftWindowQuery" })
            .ToArray();
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        var registered = services
            .Select(descriptor => descriptor.ServiceType)
            .Where(type => type.Namespace!.StartsWith("SWLOR.Game.Server.Domain.", StringComparison.Ordinal) && !notServices.Contains(type.Name))
            .Select(type => type.Name)
            .OrderBy(name => name, StringComparer.Ordinal);
        var listed = ConvertedServiceFixtures.Load().Select(service => service.Contract.Name).OrderBy(name => name, StringComparer.Ordinal);

        registered.Should().Equal(listed, "SWLOR.Architecture.Tests/ConvertedServices.json lists exactly the services Composition registers");
    }

    [Test]
    public void The_server_registrations_build_and_every_service_is_a_singleton()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        services.Should().OnlyContain(descriptor => descriptor.Lifetime == ServiceLifetime.Singleton);
        var build = () => ContainerHost.Create(services).Dispose();
        build.Should().NotThrow();
    }

    [Test]
    public void Combat_lists_its_seventy_three_parts_and_each_part_has_a_GameServices_property()
    {
        // The cases above would pass vacuously if the list lost its parts. The ability split added the impact
        // geometry and the ability magnitude; the combat split added the damage roll, the defense memory, the rate modifiers, the repeated-target stacks, the damage taken effects, the damage reflection, the ability activation cost, defense, offense and weapon parts, the dealt effects, the triggered damage, the auto-attack, critical hit and defeated enemy effects, the guarded hit, its effects and the guard retaliation, the queued ability bonuses and the ability hit adjustments, and the ability damage bonus, hit riders and area impact parts, and the ability weapon riders and status-applied parts; the native hooks split added the off-hand cycle, the paired ranged shot, the attack action's movement, round, swing, action and ready parts, the eight attack roll parts, and the damage roll's three parts (the roll, its target damage and the Force conversion stance), the four weapon damage parts (the weapon stats, the creature damage, its mitigation and the hit effects), and the presentation's two parts (the pistol launches and the swing animation), and the attack weapon part (the selected profiles, the rolls and the attack weapon); the UsePerkFeat split added the queued weapon ability and its dequeue; the move of the guard and Embattled state out of the status effects added the guard tracking part; the temporary hit point service took the melee damage taken effects and the Heavy Vibroblade activation parts out of the damage taken effects and the weapon activation.
        // geometry and the ability magnitude; the combat split added the damage roll, the defense memory, the rate modifiers, the repeated-target stacks, the damage taken effects, the damage reflection, the ability activation cost, defense, offense and weapon parts, the dealt effects, the triggered damage, the auto-attack, critical hit and defeated enemy effects, the guarded hit, its effects and the guard retaliation, the queued ability bonuses and the ability hit adjustments, and the ability damage bonus, hit riders and area impact parts, and the ability weapon riders and status-applied parts; the native hooks split added the off-hand cycle, the paired ranged shot, the attack action's movement, round, swing, action and ready parts, the eight attack roll parts, and the damage roll's three parts (the roll, its target damage and the Force conversion stance), the four weapon damage parts (the weapon stats, the creature damage, its mitigation and the hit effects), and the presentation's two parts (the pistol launches and the swing animation), and the attack weapon part (the selected profiles, the rolls and the attack weapon); the UsePerkFeat split added the queued weapon ability and its dequeue; the move of the guard and Embattled state out of the status effects added the guard tracking part; the static helpers' conversion added the paired ranged cycle (split from the off-hand cycle) and the shot profile (the name keeps its count: test names stay).
        var combat = ConvertedServiceFixtures.Load().Single(service => service.Name == "Combat");
        combat.Parts.Should().HaveCount(73);
        Rules(combat).Should().NotBeNull();
        combat.Parts.Should().OnlyContain(part => typeof(GameServices).GetProperty(part.Name.Substring(1, part.Name.Length - 1 - "Service".Length), BindingFlags.Public | BindingFlags.Static) != null);
    }
}
