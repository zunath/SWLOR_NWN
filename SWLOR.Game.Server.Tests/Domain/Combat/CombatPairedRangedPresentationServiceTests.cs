using System.Collections;
using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The Twin Pistol muzzle anchors and bolts, moved from <c>Native/PairedRangedPresentation</c> into
/// <see cref="CombatPairedRangedPresentationService"/>. The bolts are shown by the in-engine tests (twin pistol presentation,
/// twin pistol, dual wield); these cover what a unit run reaches: the part's services and singleton, the anchor pool a pair
/// keeps and gives back, the handlers' events, the reload hook, the muzzle geometry that stays in <c>Native/</c>, and the
/// parts and content that hold or call the part.
/// </summary>
[TestFixture]
[NonParallelizable]
public class CombatPairedRangedPresentationServiceTests
{
    private const uint Actor = 701;
    private const uint Target = 702;
    private const uint Area = 900;

    private List<string> _calls = null!;
    private bool _activePair;

    private CombatPairedRangedPresentationService Build()
    {
        _calls = new List<string>();
        _activePair = true;
        return new CombatPairedRangedPresentationService(ScriptedService.Create<ITwinPistolEquipmentService>(
            _calls, (member, _) => member == nameof(ITwinPistolEquipmentService.IsActivePair) ? _activePair : null));
    }

    private static IDictionary Table(CombatPairedRangedPresentationService part, string name) =>
        (IDictionary)typeof(CombatPairedRangedPresentationService)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(part)!;

    private static FakeNWScript Engine(Func<uint, uint>? area = null)
    {
        var created = 10_000u;
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", arguments => (uint)arguments[0]! != 0x7F000000);
        engine.SetReturnHandler("GetObjectType", _ => ObjectType.Creature);
        engine.SetReturnHandler("GetArea", arguments => area?.Invoke((uint)arguments[0]!) ?? Area);
        engine.SetReturnHandler("CreateObject", _ => ++created);
        return engine;
    }

    [Test]
    public void The_part_is_a_singleton_of_each_container_and_takes_only_the_twin_pistol_equipment()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var first = ContainerHost.Create(collection);
        using var second = ContainerHost.Create(collection);

        first.GetRequiredService<ICombatPairedRangedPresentationService>().Should()
            .BeOfType<CombatPairedRangedPresentationService>().And
            .BeSameAs(first.GetRequiredService<ICombatPairedRangedPresentationService>());
        first.GetRequiredService<ICombatPairedRangedPresentationService>().Should()
            .NotBeSameAs(second.GetRequiredService<ICombatPairedRangedPresentationService>(), "each build has anchor tables of its own");
        typeof(CombatPairedRangedPresentationService).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(ITwinPistolEquipmentService));
        typeof(CombatPairedRangedPresentationService).IsPublic.Should().BeTrue();
    }

    [Test]
    public void The_interface_offers_the_members_the_map_lists()
    {
        typeof(ICombatPairedRangedPresentationService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo(
            "Prepare", "GetLaunchCount", "Release", "Park", "OnCompanionLaunch", "OnAbilityWeaponLaunch", "ReleaseFor");
    }

    [Test]
    public void The_three_anchor_tables_are_runtime_reload_state_of_the_instance_and_the_two_constants_keep_their_values()
    {
        foreach (var name in new[] { "Anchors", "LastPoses", "LaunchCounts" })
        {
            var field = typeof(CombatPairedRangedPresentationService).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            field.IsStatic.Should().BeFalse(name);
            field.GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Runtime, name);
        }
        Constant("ReplicationWarmupMilliseconds").Should().Be(250L);
        Constant("ParkToleranceMeters").Should().Be(.05f);
    }

    [Test]
    public void Each_handler_and_the_reload_hook_keeps_its_event_and_stays_on_the_instance()
    {
        (string Method, string[] Events)[] handlers =
        [
            ("StartParking", [ScriptName.OnModuleLoad]), ("OnAreaEnter", [ScriptName.OnAreaEnter]),
            ("OnExit", [ScriptName.OnAreaExit, ScriptName.OnModuleExit]), ("OnCreatureDeath", [ScriptName.OnCreatureDeathAfter]),
            ("OnPlayerDeath", [ScriptName.OnModuleDeath]), ("RemoveAbandonedAnchors", [ScriptName.OnModuleHeartbeat])
        ];
        foreach (var (method, events) in handlers)
        {
            var info = typeof(CombatPairedRangedPresentationService).GetMethod(method)!;
            info.IsStatic.Should().BeFalse(method);
            info.GetCustomAttributes<NWNEventHandler>().Select(attribute => attribute.Script)
                .Should().BeEquivalentTo(events, method);
        }
        typeof(CombatPairedRangedPresentationService).GetMethod("StartParking")!.GetCustomAttribute<BootPhaseAttribute>()!
            .Reload.Should().Be(BootReload.Rerun);
        var exit = typeof(CombatPairedRangedPresentationService).GetMethod("OnExit")!.GetCustomAttribute<PlayerSessionAttribute>()!;
        exit.Step.Should().Be("ReleaseFor");
        typeof(CombatPairedRangedPresentationService).GetMethod("ReleaseAllForReload")!.GetCustomAttribute<ReloadHookAttribute>()!
            .Phase.Should().Be(ReloadHookPhase.Quiesce);
    }

    [Test]
    public void The_muzzle_geometry_and_offsets_stay_in_Native_and_hold_no_anchor_state()
    {
        typeof(PairedRangedPresentation).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(field => !field.IsLiteral).Select(field => field.Name)
            .Should().BeEquivalentTo("MainMuzzleOffset", "CompanionMuzzleOffset");
        typeof(PairedRangedPresentation).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(method => method.Name).Distinct().Should().BeEquivalentTo(
                "ResolveMuzzle", "FlightSeconds", "ShouldPresentAbilityWeapon", "IsCompanionSlot", "ResolveSlotMuzzle", "LeaseProjectileAnchor");
        PairedRangedPresentation.SourceAnchorCount.Should().Be(16);
        PairedRangedPresentation.MuzzleBlueprint.Should().Be("tp_muzzle");
        PairedRangedPresentation.MuzzleTag.Should().Be("paired_pistol_muzzle");
    }

    [Test]
    public void Preparing_a_pair_creates_the_anchor_pool_once_for_the_area()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);

        part.Prepare(Actor);
        part.Prepare(Actor);

        engine.CountOf("CreateObject").Should().Be(PairedRangedPresentation.SourceAnchorCount);
        engine.CallsTo("CreateObject").Should().OnlyContain(call =>
            (string)call.Arguments[1]! == PairedRangedPresentation.MuzzleBlueprint &&
            (string)call.Arguments[4]! == PairedRangedPresentation.MuzzleTag);
        Table(part, "Anchors").Contains(Actor).Should().BeTrue();
        Table(part, "LastPoses").Contains(Actor).Should().BeTrue();
    }

    [Test]
    public void Preparing_an_actor_without_a_pair_or_an_area_creates_nothing()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);

        _activePair = false;
        part.Prepare(Actor);
        _activePair = true;
        engine.SetReturnHandler("GetArea", _ => 0x7F000000u);
        part.Prepare(Actor);

        engine.CountOf("CreateObject").Should().Be(0);
        Table(part, "Anchors").Count.Should().Be(0);
    }

    [Test]
    public void Preparing_in_a_new_area_gives_the_old_pool_back_and_builds_another()
    {
        var part = Build();
        var area = Area;
        var engine = Engine(_ => area);
        using var scope = NWScriptRuntime.Override(engine);

        part.Prepare(Actor);
        area = 901;
        part.Prepare(Actor);

        engine.CountOf("DestroyObject").Should().Be(PairedRangedPresentation.SourceAnchorCount);
        engine.CountOf("CreateObject").Should().Be(PairedRangedPresentation.SourceAnchorCount * 2);
    }

    [Test]
    public void Releasing_an_actor_destroys_its_anchors_and_forgets_its_pose_and_launch_count()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);
        part.Prepare(Actor);
        Table(part, "LaunchCounts")[Actor] = 3;
        part.GetLaunchCount(Actor).Should().Be(3);

        part.Release(Actor);

        engine.CountOf("DestroyObject").Should().Be(PairedRangedPresentation.SourceAnchorCount);
        part.GetLaunchCount(Actor).Should().Be(0);
        Table(part, "Anchors").Count.Should().Be(0);
        Table(part, "LastPoses").Count.Should().Be(0);
        part.Release(Actor);
        engine.CountOf("DestroyObject").Should().Be(PairedRangedPresentation.SourceAnchorCount, "a second release has nothing left to destroy");
    }

    [Test]
    public void A_reload_destroys_the_anchors_of_every_actor_and_the_exit_step_does_the_exit_handlers_work()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);
        part.Prepare(Actor);
        part.Prepare(Target);

        part.ReleaseFor(Actor);
        engine.CountOf("DestroyObject").Should().Be(PairedRangedPresentation.SourceAnchorCount);
        part.ReleaseAllForReload(Array.Empty<uint>());

        engine.CountOf("DestroyObject").Should().Be(PairedRangedPresentation.SourceAnchorCount * 2);
        Table(part, "Anchors").Count.Should().Be(0);
    }

    [Test]
    public void The_heartbeat_releases_the_pool_of_a_dead_actor_and_keeps_a_living_actors()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);
        part.Prepare(Actor);
        part.Prepare(Target);
        engine.SetReturnHandler("GetIsDead", arguments => (uint)arguments[0]! == Actor);

        part.RemoveAbandonedAnchors();

        Table(part, "Anchors").Contains(Actor).Should().BeFalse();
        Table(part, "Anchors").Contains(Target).Should().BeTrue();
        engine.CountOf("DestroyObject").Should().Be(PairedRangedPresentation.SourceAnchorCount);
    }

    [Test]
    public void The_heartbeat_releases_the_pool_of_an_actor_that_no_longer_wears_a_pair()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);
        part.Prepare(Actor);

        _activePair = false;
        part.RemoveAbandonedAnchors();

        Table(part, "Anchors").Count.Should().Be(0);
    }

    [Test]
    public void A_launch_at_an_invalid_target_or_with_a_weapon_in_neither_hand_presents_nothing()
    {
        var part = Build();
        var engine = Engine();
        using var scope = NWScriptRuntime.Override(engine);

        part.OnCompanionLaunch(Actor, 0x7F000000u, true);
        part.OnAbilityWeaponLaunch(Actor, Target, 555, true);

        engine.CountOf("CreateObject").Should().Be(0);
        engine.CountOf("ApplyEffectToObject").Should().Be(0);
        part.GetLaunchCount(Actor).Should().Be(0);
    }

    [Test]
    public void The_off_hand_cycle_the_paired_shot_and_the_ability_hold_the_container_s_part()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);
        var part = provider.GetRequiredService<ICombatPairedRangedPresentationService>();

        Held(provider.GetRequiredService<ICombatPairedRangedCycleService>(), "_pairedRangedPresentation").Should().BeSameAs(part);
        Held(provider.GetRequiredService<ICombatPairedRangedShotService>(), "_pairedRangedPresentation").Should().BeSameAs(part);
        Held(provider.GetRequiredService<ITwinPistolAbilityService>(), "_pairedRangedPresentation").Should().BeSameAs(part);
        GameServicesPropertyType("CombatPairedRangedPresentation").Should().Be(typeof(ICombatPairedRangedPresentationService));
    }

    [Test]
    public void The_moved_callers_name_the_part_and_the_native_file_keeps_only_the_geometry()
    {
        var server = FindServerFolder();
        string Text(params string[] path) => File.ReadAllText(Path.Combine([server, .. path]));

        Text("Domain", "Combat", "CombatPairedRangedCycleService.cs").Should().Contain("_pairedRangedPresentation.Park(actor);")
            .And.NotContain("PairedRangedPresentation.Park(");
        Text("Domain", "Combat", "CombatPairedRangedShotService.cs").Should().Contain("_pairedRangedPresentation.OnCompanionLaunch(")
            .And.Contain("PairedRangedPresentation.FlightSeconds(");
        Text("Domain", "Abilities", "TwinPistolAbilityService.cs").Should().Contain("_pairedRangedPresentation.OnAbilityWeaponLaunch(");
        Text("Domain", "Combat", "PistolAnimationService.cs").Should().Contain("_combatPairedRangedPresentation.Prepare(creature);")
            .And.Contain("_combatPairedRangedPresentation.Release(creature);");
        Text("Feature", "TwinPistolCombatLifecycle.cs").Should().Contain("CombatPairedRangedPresentation.Release(actor);");
        var native = Text("Native", "PairedRangedPresentation.cs");
        native.Should().NotContain("GameServices").And.NotContain("ReloadState").And.NotContain("Clock.")
            .And.NotContain("NWNEventHandler");
        CSharpSyntaxTree.ParseText(native).GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Count(field => field.Modifiers.Any(token => token.IsKind(SyntaxKind.StaticKeyword)) && !field.Modifiers.Any(token => token.IsKind(SyntaxKind.ConstKeyword))).Should().Be(2);
    }

    private static object? Held(object part, string field) =>
        part.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(part);

    private static Type GameServicesPropertyType(string name) =>
        GameServicesType.GetProperty(name, BindingFlags.Public | BindingFlags.Static)!.PropertyType;

    private static Type GameServicesType =>
        typeof(ICombatService).Assembly.GetType("SWLOR.Game.Server.Composition.GameServices", throwOnError: true)!;

    private static object? Constant(string name) =>
        typeof(CombatPairedRangedPresentationService).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue();

    private static string FindServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;
        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
