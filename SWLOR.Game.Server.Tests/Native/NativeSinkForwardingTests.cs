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
        ("NeckAppearanceSerializationSink", typeof(NeckAppearanceSerializationHook), false),
        ("PlayerCreationSink", typeof(IPlayerCreationHook), true),
        ("PlayerFileCheckpointSink", typeof(PlayerFileCheckpointHook), false),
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
            set.ChatPortraitSpeakers, set.ClientJsonUtf8Guard, set.PlayerCreation, set.ProgFxCoatEffectHooks, set.QuickbarFeatLoading,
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
    public void Each_hook_class_is_a_sealed_public_class_of_the_domain_that_owns_the_behavior()
    {
        var expected = new (Type Hook, string Namespace, bool Static)[]
        {
            (typeof(ChatPortraitSpeakersHook), "SWLOR.Game.Server.Domain.Social", false),
            (typeof(ClientJsonUtf8GuardHook), "SWLOR.Game.Server.Domain.UI", false),
            (typeof(NeckAppearanceSerializationHook), "SWLOR.Game.Server.Domain.Companions", true),
            (typeof(PlayerCreationHook), "SWLOR.Game.Server.Domain.Foundation", false),
            (typeof(PlayerFileCheckpointHook), "SWLOR.Game.Server.Domain.Crafting.Minigame", true),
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
