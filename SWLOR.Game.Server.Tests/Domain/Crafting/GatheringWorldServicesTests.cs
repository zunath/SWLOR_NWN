using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// The Prospecting, scavenge and fishing worlds take their services from the service that creates them: no world reads a static
/// lookup, no world has an <c>Instance</c>, and each container builds worlds of its own.
/// </summary>
[TestFixture]
public class GatheringWorldServicesTests
{
    private static object? Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner);

    private static T Stand<T>() where T : class => ScriptedProxy.Create<T>(out _);

    [Test]
    public void The_Prospecting_service_gives_its_world_the_services_it_took()
    {
        var activity = Stand<IActivityService>();
        var db = new InMemoryDBService();
        var gui = Stand<IGuiService>();
        var loot = Stand<ILootService>();
        var animation = Stand<INamedAnimationService>();
        var skill = Stand<ISkillService>();
        var craft = Stand<ICraftService>();

        var world = new ProspectingService(activity, db, gui, loot, animation, skill, craft).World;

        Field(world, "_activity").Should().BeSameAs(activity);
        Field(world, "_db").Should().BeSameAs(db);
        Field(world, "_gui").Should().BeSameAs(gui);
        Field(world, "_loot").Should().BeSameAs(loot);
        Field(world, "_namedAnimation").Should().BeSameAs(animation);
        Field(world, "_skill").Should().BeSameAs(skill);
        Field(world, "_craft").Should().BeSameAs(craft, "the world reads the craft service's session world, not a static lookup");
    }

    [Test]
    public void The_scavenge_service_gives_its_world_the_services_it_took()
    {
        var cache = Stand<ICacheService>();
        var db = new InMemoryDBService();
        var gui = Stand<IGuiService>();
        var loot = Stand<ILootService>();
        var skillXP = Stand<ISkillXPService>();
        var craft = Stand<ICraftService>();

        var world = new ScavengeService(cache, db, gui, loot, skillXP, craft).World;

        Field(world, "_cache").Should().BeSameAs(cache);
        Field(world, "_db").Should().BeSameAs(db);
        Field(world, "_gui").Should().BeSameAs(gui);
        Field(world, "_loot").Should().BeSameAs(loot);
        Field(world, "_skillXP").Should().BeSameAs(skillXP);
        Field(world, "_craft").Should().BeSameAs(craft);
    }

    [Test]
    public void The_fishing_fights_service_builds_the_world_it_runs_the_lifecycle_against()
    {
        var activity = Stand<IActivityService>();
        var gui = Stand<IGuiService>();
        var messaging = Stand<IMessagingService>();
        var animation = Stand<INamedAnimationService>();
        var skillXP = Stand<ISkillXPService>();

        var service = new FishingFightsService(activity, gui, messaging, animation, skillXP);
        var lifecycle = Field(service, "_lifecycle")!;
        var world = Field(lifecycle, "_world")!;

        world.Should().BeOfType<NwnFishingFightWorld>();
        Field(world, "_activity").Should().BeSameAs(activity);
        Field(world, "_gui").Should().BeSameAs(gui);
        Field(world, "_messaging").Should().BeSameAs(messaging);
        Field(world, "_namedAnimation").Should().BeSameAs(animation);
        Field(world, "_skillXP").Should().BeSameAs(skillXP);
    }

    [Test]
    public void No_world_keeps_a_static_instance()
    {
        foreach (var type in new[] { typeof(NwnProspectingWorld), typeof(NwnScavengeWorld), typeof(NwnFishingFightWorld) })
            type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Should().BeNull(type.Name);
    }

    [Test]
    public void Each_container_builds_worlds_of_its_own_that_read_that_containers_craft_service()
    {
        using var first = new FacadeContainer();
        using var second = new FacadeContainer();

        var firstProspecting = first.Get<IProspectingService>().World;
        var secondProspecting = second.Get<IProspectingService>().World;
        var firstScavenge = first.Get<IScavengeService>().World;
        var secondScavenge = second.Get<IScavengeService>().World;

        firstProspecting.Should().NotBeSameAs(secondProspecting);
        firstScavenge.Should().NotBeSameAs(secondScavenge);
        Field(firstProspecting, "_craft").Should().BeSameAs(first.Get<ICraftService>());
        Field(secondProspecting, "_craft").Should().BeSameAs(second.Get<ICraftService>());
        Field(firstScavenge, "_craft").Should().BeSameAs(first.Get<ICraftService>());
        Field(secondScavenge, "_craft").Should().BeSameAs(second.Get<ICraftService>());
        first.Get<IFishingFightsService>().Should().NotBeSameAs(second.Get<IFishingFightsService>());
    }
}
