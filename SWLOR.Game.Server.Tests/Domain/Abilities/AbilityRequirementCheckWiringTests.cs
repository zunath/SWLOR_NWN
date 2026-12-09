using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Tests.Core;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The target checks and the activation steps cannot take the requirement check through their constructors (it reaches the combat
/// services that reach them), so its module-cache boot handler hands it to them, and both refuse to check a requirement until it has.
/// Built from the server's own registrations: the handler the script registry runs for <c>mod_cache_bef</c>, bound to the
/// container's singleton as the server's dispatch runs it, gives that container's checker to that container's target checks and
/// activation steps; and a reload, which builds a new container whose services start empty, gets the same from its rerun pass
/// (<see cref="ReloadBootstrap.Plan"/>, as the reload bootstrap runs it), without touching the old generation's services.
/// </summary>
[TestFixture]
public class AbilityRequirementCheckWiringTests
{
    private const string Handler = "SWLOR.Game.Server.Domain.Abilities.AbilityRequirementCheckService.RegisterRequirementCheck";

    private static ContainerHost BuildContainer()
    {
        var host = new ContainerHost();
        CompositionRoot.Build(host);
        return host;
    }

    /// <summary>The script registry the server loads: every handler of the game assembly, instance handlers on the container's singletons.</summary>
    private static ScriptRegistry LoadRegistry(ContainerHost host)
    {
        var registry = new ScriptRegistry();
        registry.LoadHandlersFromAssemblies(new[] { ScriptHandlerTestSupport.GameAssembly }, host.ResolveHandlerOwner);
        return registry;
    }

    /// <summary>The requirement checks <paramref name="service"/> holds, read from its fields by type.</summary>
    private static IReadOnlyList<IAbilityRequirementCheckService> Held(object service)
    {
        var held = new List<IAbilityRequirementCheckService>();
        foreach (var field in service.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
        {
            switch (field.GetValue(service))
            {
                case IAbilityRequirementCheckService check:
                    held.Add(check);
                    break;
                case IEnumerable<IAbilityRequirementCheckService> checks:
                    held.AddRange(checks);
                    break;
            }
        }

        return held;
    }

    private static (object TargetCheck, object ActivationSteps, IAbilityRequirementCheckService Check) Services(ContainerHost host) =>
        (host.Resolve<IAbilityTargetCheckService>(), host.Resolve<IAbilityActivationStepsService>(), host.Resolve<IAbilityRequirementCheckService>());

    [Test]
    public void The_module_cache_handler_gives_the_containers_checker_to_its_target_checks_and_activation_steps()
    {
        var host = BuildContainer();
        var registry = LoadRegistry(host);
        var (targetCheck, steps, check) = Services(host);
        Held(targetCheck).Should().BeEmpty("nothing gives the target checks a checker before the module cache runs");
        Held(steps).Should().BeEmpty();

        var handlers = registry.GetActionScripts(ScriptName.OnModuleCacheBefore)
            .Where(handler => ScriptHandlerManifest.HandlerName(handler.Action.Method) == Handler)
            .ToArray();
        handlers.Should().ContainSingle("the checker registers once, at the module cache");
        handlers[0].Action.Target.Should().BeSameAs(check, "the registry runs the handler on the container's singleton");
        handlers[0].Action();

        Held(targetCheck).Should().Equal(check);
        Held(steps).Should().Equal(check);
    }

    [Test]
    public void A_reloads_rerun_pass_gives_the_new_generations_checker_to_its_own_services_and_leaves_the_old_ones()
    {
        var oldHost = BuildContainer();
        var oldRegistry = LoadRegistry(oldHost);
        oldRegistry.GetActionScripts(ScriptName.OnModuleCacheBefore)
            .Single(handler => ScriptHandlerManifest.HandlerName(handler.Action.Method) == Handler).Action();
        var (oldTargetCheck, oldSteps, oldCheck) = Services(oldHost);

        var newHost = BuildContainer();
        var (newTargetCheck, newSteps, newCheck) = Services(newHost);
        newCheck.Should().NotBeSameAs(oldCheck, "each generation builds its own container");
        Held(newTargetCheck).Should().BeEmpty("the new generation's services start without a checker");
        Held(newSteps).Should().BeEmpty();

        var plan = ReloadBootstrap.Plan(LoadRegistry(newHost));
        var steps = plan.Where(step => step.Name == Handler).ToArray();
        steps.Should().ContainSingle().Which.Kind.Should().Be(ReloadStepKind.Rerun, "a reload reruns the registration");
        var results = ReloadBootstrap.Run(steps, action => action());

        results.Should().ContainSingle().Which.Error.Should().BeNull();
        Held(newTargetCheck).Should().Equal(newCheck);
        Held(newSteps).Should().Equal(newCheck);
        Held(oldTargetCheck).Should().Equal(new[] { oldCheck }, "the old generation's services are never given the new checker");
        Held(oldSteps).Should().Equal(oldCheck);
    }
}
