using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.NativeSinks;
using SWLOR.Game.Server.Tests.Service.Search;

namespace SWLOR.Game.Server.Tests.Native;

/// <summary>
/// The seven sinks whose bodies live in the hook classes of the domains that own the behavior (P5-16b4) only forward: each
/// member is one call to its hook with the sink's own parameters, in order, and the sink never calls the engine function itself.
/// The container builds each of them with its hook.
/// </summary>
[TestFixture]
public class NativeSinkForwardingTests
{
    /// <summary>The sink, its hook type, and whether the hook is a container instance (otherwise a static class).</summary>
    private static readonly (string Sink, Type Hook, bool Instance)[] Forwarded =
    [
        ("ChatPortraitSpeakersSink", typeof(IChatPortraitSpeakersHook), true),
        ("ClientJsonUtf8GuardSink", typeof(IClientJsonUtf8GuardHook), true),
        ("NeckAppearanceSerializationSink", typeof(INeckAppearanceSerializationHook), true),
        ("PlayerCreationSink", typeof(IPlayerCreationHook), true),
        ("PlayerFileCheckpointSink", typeof(IPlayerFileCheckpointHook), true),
        ("ProgFxCoatEffectHooksSink", typeof(IProgFxCoatEffectHook), true),
        ("QuickbarFeatLoadingSink", typeof(IQuickbarFeatLoadingHook), true),
    ];

    private static IEnumerable<TestCaseData> Cases() =>
        Forwarded.Select(entry => new TestCaseData(entry.Sink, entry.Hook, entry.Instance).SetArgDisplayNames(entry.Sink));

    [TestCaseSource(nameof(Cases))]
    public void A_sink_member_is_one_call_to_its_hook_with_the_sinks_own_parameters(string sink, Type hook, bool instance)
    {
        var declaration = Parse(sink);
        var methods = declaration.Members.OfType<MethodDeclarationSyntax>().ToList();
        var hookMethods = hook.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => method.Name).ToHashSet();

        methods.Should().NotBeEmpty();
        methods.Select(method => method.Identifier.ValueText).Should().BeEquivalentTo(hookMethods, $"{sink} forwards every hook member and nothing else");
        foreach (var method in methods)
        {
            method.Body.Should().BeNull($"{sink}.{method.Identifier} is an expression body");
            var call = method.ExpressionBody!.Expression.Should().BeOfType<InvocationExpressionSyntax>().Subject;
            var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText).ToList();
            call.ArgumentList.Arguments.Select(argument => argument.Expression.ToString()).Should().Equal(parameters,
                $"{sink}.{method.Identifier} passes its parameters as written, the engine function's trampoline last");
            call.Expression.ToString().Should().Be((instance ? "_hook." : hook.Name + ".") + method.Identifier.ValueText);
            call.ToString().Should().NotContain("delegate*", "the engine function is called by the hook, never the sink");
        }

        declaration.Members.Where(member => member is not MethodDeclarationSyntax)
            .Select(member => member.Kind()).Should().BeEquivalentTo(instance
                ? [SyntaxKind.FieldDeclaration, SyntaxKind.ConstructorDeclaration]
                : Array.Empty<SyntaxKind>());
    }

    [TestCaseSource(nameof(Cases))]
    public void A_sink_with_an_instance_hook_assigns_it_in_its_constructor_and_a_static_one_has_none(string sink, Type hook, bool instance)
    {
        var declaration = Parse(sink);
        var constructors = declaration.Members.OfType<ConstructorDeclarationSyntax>().ToList();
        if (!instance)
        {
            constructors.Should().BeEmpty();
            return;
        }

        constructors.Should().ContainSingle();
        constructors[0].ParameterList.Parameters.Select(parameter => parameter.Type!.ToString()).Should().Equal(hook.Name);
        constructors[0].Body!.Statements.Should().ContainSingle().Which.ToString().Should().Be("_hook = hook;");
        declaration.Members.OfType<FieldDeclarationSyntax>().Should().ContainSingle()
            .Which.Modifiers.Select(modifier => modifier.ValueText).Should().Equal("private", "readonly");
    }

    [Test]
    public void The_container_builds_each_instance_sink_with_the_hook_it_registers_for_the_interface()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);
        var set = provider.GetRequiredService<NativeSinkSet>();
        var sinks = new object[]
        {
            set.ChatPortraitSpeakers, set.ClientJsonUtf8Guard, set.NeckAppearanceSerialization, set.PlayerCreation, set.PlayerFileCheckpoint, set.ProgFxCoatEffectHooks, set.QuickbarFeatLoading,
        };

        var hooks = Forwarded.Where(entry => entry.Instance).Select(entry => entry.Hook).ToList();
        hooks.Should().HaveCount(sinks.Length);
        for (var index = 0; index < sinks.Length; index++)
        {
            services.Count(descriptor => descriptor.ServiceType == hooks[index]).Should().Be(1, hooks[index].Name);
            var held = sinks[index].GetType().GetField("_hook", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sinks[index]);
            held.Should().BeSameAs(provider.GetRequiredService(hooks[index]), $"the sink takes the container's {hooks[index].Name}");
            held.Should().BeAssignableTo(hooks[index]);
        }
    }

    [Test]
    public void Each_container_builds_hooks_of_its_own_so_a_reload_generation_never_shares_one()
    {
        // A reload builds a new container, whose set holds sinks that hold that container's hooks (the same states a generation
        // of the hot reload has: the hooks are replaced with the build, never carried).
        var first = BuildSetAndHooks();
        var second = BuildSetAndHooks();

        foreach (var hook in Forwarded.Where(entry => entry.Instance).Select(entry => entry.Hook))
        {
            first.Hooks[hook].Should().NotBeSameAs(second.Hooks[hook], $"{hook.Name} belongs to its container's generation");
            first.Hooks[hook].Should().BeAssignableTo(hook);
        }

        foreach (var (sink, hook) in new (object, Type)[]
                 {
                     (first.Set.ChatPortraitSpeakers, typeof(IChatPortraitSpeakersHook)), (first.Set.ClientJsonUtf8Guard, typeof(IClientJsonUtf8GuardHook)),
                     (first.Set.NeckAppearanceSerialization, typeof(INeckAppearanceSerializationHook)),
                     (first.Set.PlayerCreation, typeof(IPlayerCreationHook)), (first.Set.PlayerFileCheckpoint, typeof(IPlayerFileCheckpointHook)),
                     (first.Set.ProgFxCoatEffectHooks, typeof(IProgFxCoatEffectHook)),
                     (first.Set.QuickbarFeatLoading, typeof(IQuickbarFeatLoadingHook)),
                 })
        {
            HeldHook(sink).Should().BeSameAs(first.Hooks[hook]);
        }

        foreach (var (sink, hook) in new (object, Type)[]
                 {
                     (second.Set.ChatPortraitSpeakers, typeof(IChatPortraitSpeakersHook)), (second.Set.PlayerCreation, typeof(IPlayerCreationHook)),
                 })
        {
            HeldHook(sink).Should().BeSameAs(second.Hooks[hook]).And.NotBeSameAs(first.Hooks[hook]);
        }
    }

    private static (NativeSinkSet Set, Dictionary<Type, object> Hooks) BuildSetAndHooks()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);
        var hooks = Forwarded.Where(entry => entry.Instance).ToDictionary(entry => entry.Hook, entry => provider.GetRequiredService(entry.Hook));
        return (provider.GetRequiredService<NativeSinkSet>(), hooks);
    }

    private static object? HeldHook(object sink) =>
        sink.GetType().GetField("_hook", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sink);

    [Test]
    public void Each_hook_class_is_a_sealed_public_class_of_the_domain_that_owns_the_behavior()
    {
        var expected = new (Type Hook, string Namespace, bool Static)[]
        {
            (typeof(ChatPortraitSpeakersHook), "SWLOR.Game.Server.Domain.Social", false),
            (typeof(ClientJsonUtf8GuardHook), "SWLOR.Game.Server.Domain.UI", false),
            (typeof(NeckAppearanceSerializationHook), "SWLOR.Game.Server.Domain.Companions", false),
            (typeof(PlayerCreationHook), "SWLOR.Game.Server.Domain.Foundation", false),
            (typeof(PlayerFileCheckpointHook), "SWLOR.Game.Server.Domain.Crafting.Minigame", false),
            (typeof(ProgFxCoatEffectHook), "SWLOR.Game.Server.Domain.Companions", false),
            (typeof(QuickbarFeatLoadingHook), "SWLOR.Game.Server.Domain.Abilities", false),
        };

        foreach (var (hook, @namespace, isStatic) in expected)
        {
            hook.Namespace.Should().Be(@namespace);
            hook.IsPublic.Should().BeTrue(hook.Name);
            (hook.IsSealed && hook.IsAbstract).Should().Be(isStatic, $"{hook.Name} is {(isStatic ? "a static class" : "an instance class")}");
            if (!isStatic)
                hook.IsSealed.Should().BeTrue(hook.Name);
        }
    }

    private static TypeDeclarationSyntax Parse(string sink)
    {
        var path = Path.Combine(TestRepository.FindRoot(), "SWLOR.Game.Server", "NativeSinks", sink + ".cs");
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();
        return root.DescendantNodes().OfType<TypeDeclarationSyntax>().Should().ContainSingle().Subject;
    }
}
