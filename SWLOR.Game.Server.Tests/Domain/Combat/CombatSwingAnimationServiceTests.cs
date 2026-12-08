using System.Collections;
using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.NativeSinks;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The playbacks of timed melee swings and the two per-object update hooks that show them, moved from
/// <c>Native/WeaponAttackAnimation</c> and <c>NativeSinks/WeaponAttackAnimationSink</c> into
/// <see cref="CombatSwingAnimationService"/>. The packets are shown by the in-engine tests (dual wield, double weapon, the
/// animation remaps); these cover what a unit run reaches: the part and its singleton, the timing rule, the playback table
/// (cancel and the heartbeat's cleanup), what the sink holds and forwards, the handler, what stays in <c>Native/</c>, and the
/// parts that hold the part.
/// </summary>
[TestFixture]
[NonParallelizable]
public unsafe class CombatSwingAnimationServiceTests
{
    private const uint Creature = 801;

    private static IDictionary Playbacks(CombatSwingAnimationService part) =>
        (IDictionary)typeof(CombatSwingAnimationService)
            .GetField("_playbacks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(part)!;

    private static object NewPlayback(long started)
    {
        var type = typeof(CombatSwingAnimationService).GetNestedType("Playback", BindingFlags.NonPublic)!;
        var playback = Activator.CreateInstance(type, nonPublic: true)!;
        type.GetField("Started")!.SetValue(playback, started);
        return playback;
    }

    private static bool Cancelled(object playback) =>
        (bool)playback.GetType().GetField("Cancelled")!.GetValue(playback)!;

    [Test]
    public void The_part_is_a_singleton_of_each_container_and_takes_no_service()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var first = ContainerHost.Create(collection);
        using var second = ContainerHost.Create(collection);

        first.GetRequiredService<ICombatSwingAnimationService>().Should().BeOfType<CombatSwingAnimationService>().And
            .BeSameAs(first.GetRequiredService<ICombatSwingAnimationService>());
        first.GetRequiredService<ICombatSwingAnimationService>().Should()
            .NotBeSameAs(second.GetRequiredService<ICombatSwingAnimationService>(), "each build has playbacks of its own");
        Playbacks((CombatSwingAnimationService)first.GetRequiredService<ICombatSwingAnimationService>())
            .Should().NotBeSameAs(Playbacks((CombatSwingAnimationService)second.GetRequiredService<ICombatSwingAnimationService>()));
        typeof(CombatSwingAnimationService).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
        typeof(CombatSwingAnimationService).IsPublic.Should().BeTrue();
    }

    [Test]
    public void The_interface_offers_the_members_the_map_lists()
    {
        typeof(ICombatSwingAnimationService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo(
            "Capture", "Cancel", "CompleteOffHand", "IsPlaying", "NeedsAnimationUpdate", "ComputeUpdate", "WriteUpdate");
        typeof(ICombatSwingAnimationService).GetMethod("Capture")!.GetParameters().Last().IsOptional.Should().BeTrue();
        typeof(CombatSwingAnimationService).GetMethod(nameof(CombatSwingAnimationService.CalculateSwingDuration),
            BindingFlags.Public | BindingFlags.Static).Should().NotBeNull("the swing duration is a static member of the class");
    }

    [TestCase(5900, 2, 1000)]
    [TestCase(5900, 1, 1000)]
    [TestCase(1750, 2, 775)]
    [TestCase(100, 2, 775)]
    [TestCase(1750, 0, 1000)]
    public void The_swing_duration_is_capped_at_the_clip_length_and_shares_the_cycle_between_the_hands(int cycle, int hands, int expected)
    {
        CombatSwingAnimationService.CalculateSwingDuration(cycle, hands).Should().Be(expected);
    }

    [Test]
    public void Cancelling_marks_the_creature_s_playback_and_a_creature_without_one_is_left_alone()
    {
        var part = new CombatSwingAnimationService();
        var playback = NewPlayback(Clock.TickCount64);
        Playbacks(part)[Creature] = playback;

        part.Cancel(Creature + 1);
        Cancelled(playback).Should().BeFalse();
        part.Cancel(Creature);

        Cancelled(playback).Should().BeTrue();
        Playbacks(part).Count.Should().Be(1, "a cancelled playback is dropped by the heartbeat, not by the cancel");
    }

    [Test]
    public void The_heartbeat_drops_playbacks_older_than_thirty_seconds_and_those_of_creatures_that_are_gone()
    {
        var part = new CombatSwingAnimationService();
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", arguments => (uint)arguments[0]! != Creature + 2);
        using var scope = NWScriptRuntime.Override(engine);
        Playbacks(part)[Creature] = NewPlayback(Clock.TickCount64);
        Playbacks(part)[Creature + 1] = NewPlayback(Clock.TickCount64 - 30_001);
        Playbacks(part)[Creature + 2] = NewPlayback(Clock.TickCount64);

        part.ClearInactive();

        Playbacks(part).Keys.Cast<uint>().Should().Equal(Creature);
    }

    [Test]
    public void The_heartbeat_handler_keeps_its_event_on_the_instance()
    {
        var method = typeof(CombatSwingAnimationService).GetMethod("ClearInactive")!;
        method.IsStatic.Should().BeFalse();
        method.GetCustomAttributes<NWNEventHandler>().Select(attribute => attribute.Script)
            .Should().Equal(ScriptName.OnModuleHeartbeat);
        typeof(WeaponAttackAnimation).GetMethod("RegisterHooks")!.GetCustomAttribute<BootPhaseAttribute>()!
            .Reload.Should().Be(BootReload.NativeHook, "the hook install stays in Native");
    }

    [Test]
    public void The_animation_sink_holds_the_part_the_container_builds_and_only_forwards_its_two_hooks()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);

        var sink = provider.GetRequiredService<IWeaponAttackAnimationSink>();
        var held = typeof(WeaponAttackAnimationSink).GetField("_swingAnimation", BindingFlags.Instance | BindingFlags.NonPublic)!;

        sink.Should().BeOfType<WeaponAttackAnimationSink>();
        held.GetValue(sink).Should().BeSameAs(provider.GetRequiredService<ICombatSwingAnimationService>());
        typeof(WeaponAttackAnimationSink).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(ICombatSwingAnimationService));
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(FindServerFolder(), "NativeSinks", "WeaponAttackAnimationSink.cs")));
        tree.GetRoot().DescendantNodes().OfType<ConstructorDeclarationSyntax>().Single().Body!.Statements
            .Should().ContainSingle().Which.ToString().Should().Be("_swingAnimation = swingAnimation;");
        tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Select(method => method.ExpressionBody!.Expression.ToString())
            .Should().Equal(
                "_swingAnimation.ComputeUpdate(message, player, obj, last, playerObject, original)",
                "_swingAnimation.WriteUpdate(message, player, obj, last, updates, appearance, original)");
    }

    [Test]
    public void The_ready_attack_the_swing_and_the_off_hand_cycle_hold_the_container_s_part()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);
        var part = provider.GetRequiredService<ICombatSwingAnimationService>();

        Held(provider.GetRequiredService<ICombatAttackReadyService>(), "_swingAnimation").Should().BeSameAs(part);
        Held(provider.GetRequiredService<ICombatAttackSwingService>(), "_swingAnimation").Should().BeSameAs(part);
        Held(provider.GetRequiredService<ICombatOffHandCycleService>(), "_swingAnimation").Should().BeSameAs(part);
        typeof(ICombatService).Assembly.GetType("SWLOR.Game.Server.Composition.GameServices", throwOnError: true)!
            .GetProperty("CombatSwingAnimation", BindingFlags.Public | BindingFlags.Static)!.PropertyType
            .Should().Be(typeof(ICombatSwingAnimationService));
    }

    [Test]
    public void The_callers_name_the_part_and_the_native_file_keeps_the_pure_rules_and_the_install()
    {
        var server = FindServerFolder();
        string Text(params string[] path) => File.ReadAllText(Path.Combine([server, .. path]));

        Text("Domain", "Combat", "CombatAttackReadyService.cs").Should().Contain("!_swingAnimation.IsPlaying(pCreature)");
        Text("Domain", "Combat", "CombatAttackSwingService.cs").Should().Contain("_swingAnimation.Capture(");
        var cycle = Text("Domain", "Combat", "CombatOffHandCycleService.cs");
        cycle.Should().Contain("CombatSwingAnimationService.CalculateSwingDuration(cycleDuration, 2)")
            .And.Contain("_swingAnimation.Capture(creature, firstAttack, cycleDuration, pendingOffHand: true)")
            .And.Contain("_swingAnimation.CompleteOffHand(creature, pending.AttackIndex)")
            .And.Contain("WeaponAttackAnimation.HasQueuedAttack(creature, pending.Target)")
            .And.Contain("WeaponAttackAnimation.TransitionDuration");
        cycle.Should().NotContain("WeaponAttackAnimation.Capture(").And.NotContain("WeaponAttackAnimation.Cancel(")
            .And.NotContain("WeaponAttackAnimation.IsPlaying(");

        var native = typeof(WeaponAttackAnimation).GetMembers(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(member => member is MethodInfo or FieldInfo or Type).Select(member => member.Name).ToArray();
        native.Should().NotContain(["_playbacks", "Playback", "Capture", "Cancel", "CompleteOffHand", "IsPlaying", "TryGetPlayback",
            "ObserverStage", "NeedsAnimationUpdate", "ClearInactive", "CalculateSwingDuration"]);
        native.Should().Contain(["Roll", "HasQueuedAttack", "GetQueuedAttackTarget", "WithSwingVariant",
            "WithProjectedAttack", "ReadAnimationReplacements", "AdvanceStage"]);
        typeof(WeaponAttackAnimation).GetMethod("RegisterHooks", BindingFlags.Instance | BindingFlags.Public)
            .Should().NotBeNull("the install is the singleton's (D16)");
        Text("NativeSinks", "WeaponAttackAnimationSink.cs").Should().NotContain("Clock.").And.NotContain("Playback");
    }

    private static object? Held(object part, string field) =>
        part.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(part);

    private static string FindServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;
        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
