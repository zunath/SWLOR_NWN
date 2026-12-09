using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The fit port Character owns, which the appearance fit content answers, and the three services that hold it.
/// </summary>
[TestFixture]
public class AppearanceFitsTests
{
    [Test]
    public void The_fit_content_is_registered_for_the_port_and_takes_no_services()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        var registration = services.Single(descriptor => descriptor.ServiceType == typeof(IAppearanceFits));

        registration.ImplementationType.Should().Be(typeof(AppearanceFits));
        registration.Lifetime.Should().Be(ServiceLifetime.Singleton);
        typeof(AppearanceFits).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
    }

    [Test]
    public void Only_the_fit_content_implements_the_port()
    {
        typeof(AppearanceFits).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IAppearanceFits).IsAssignableFrom(type))
            .Select(type => type.Name)
            .Should().Equal(nameof(AppearanceFits));
    }

    [TestCase(typeof(TintMapApplyService))]
    [TestCase(typeof(PowerGloveEquipmentService))]
    [TestCase(typeof(PerformanceAnimationService))]
    public void The_holders_take_the_port_as_their_last_parameter(System.Type holder)
    {
        holder.GetConstructors().Should().ContainSingle().Which.GetParameters().Last().ParameterType
            .Should().Be(typeof(IAppearanceFits));
    }

    [TestCase("Domain/Companions/TintMapApplyService.cs")]
    [TestCase("Domain/Combat/PowerGloveEquipmentService.cs")]
    [TestCase("Domain/Social/PerformanceAnimationService.cs")]
    [TestCase("Domain/Social/PerformanceService.cs")]
    public void The_holders_name_no_fit_class(string path)
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", path));

        source.Should().NotContain("Feature.AppearanceDefinition");
        Regex.IsMatch(source, @"\b(PowerGloveFit|HornFit|WeaponHandFit)\b").Should().BeFalse("the service reaches each fit through the port");
    }

    [Test]
    public void The_performance_animation_service_seats_the_horn_through_the_port()
    {
        var fits = new RecordingFits();
        var animation = new PerformanceAnimationService(
            ScriptedProxy.Create<INamedAnimationService>(out _),
            ScriptedProxy.Create<IPerformanceRegistryService>(out _), fits);

        animation.ApplyHornFit(42);

        fits.Calls.Should().Equal("Horn 42");
    }

    [Test]
    public void The_power_glove_service_mirrors_a_transform_through_the_port()
    {
        var fits = new RecordingFits { Mirrored = 2.5f };
        var glove = new MirrorGlove(fits);

        glove.Mirror(1, 2, ObjectVisualTransform.RotateX, ObjectVisualTransformDataScopeType.Base).Should().Be(2.5f);

        fits.Calls.Should().Equal("Mirror 1 2 RotateX Base");
    }

    private sealed class MirrorGlove : PowerGloveEquipmentService
    {
        public MirrorGlove(IAppearanceFits fits)
            : base(ScriptedProxy.Create<IItemRequirementService>(out _),
                ScriptedProxy.Create<ICompanionLookup>(out _), ItemAppearanceRefreshFixture.Create(), fits)
        {
        }

        public float Mirror(uint main, uint companion, ObjectVisualTransform transform, ObjectVisualTransformDataScopeType scope) =>
            GetMirroredTransform(main, companion, transform, scope);
    }

    private sealed class RecordingFits : IAppearanceFits
    {
        public readonly List<string> Calls = new();
        public float Mirrored;

        public void ApplyPowerGloveFit(uint creature) => Calls.Add($"PowerGlove {creature}");

        public void ApplyHornFit(uint creature) => Calls.Add($"Horn {creature}");

        public void ApplyWeaponHandFit(uint creature) => Calls.Add($"WeaponHand {creature}");

        public float GetMirroredPowerGloveTransform(uint main, uint companion, ObjectVisualTransform transform,
            ObjectVisualTransformDataScopeType scope)
        {
            Calls.Add($"Mirror {main} {companion} {transform} {scope}");
            return Mirrored;
        }
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
