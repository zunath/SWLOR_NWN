using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;

namespace SWLOR.Game.Server.Tests.Domain.UI;

/// <summary>
/// The view models that logic reaches through a capability the logic owns, and the examine window port.
/// </summary>
[TestFixture]
public class GuiWindowCapabilityTests
{
    [Test]
    public void The_extra_hotbar_view_model_answers_the_extra_hotbar_window_capability()
    {
        typeof(IExtraHotbarWindow).IsAssignableFrom(typeof(ExtraHotbarViewModel)).Should().BeTrue();
        typeof(IGuiViewModel).IsAssignableFrom(typeof(IExtraHotbarWindow)).Should().BeTrue("the service reads the bar's geometry through it");
    }

    [Test]
    public void The_performance_watching_view_model_answers_the_watching_window_capability()
    {
        typeof(IPerformanceWatchingWindow).IsAssignableFrom(typeof(PerformanceWatchingViewModel)).Should().BeTrue();
    }

    [Test]
    public void The_character_sheet_view_model_answers_the_target_capability()
    {
        typeof(ICharacterSheetTarget).IsAssignableFrom(typeof(CharacterSheetViewModel)).Should().BeTrue();
    }

    [Test]
    public void Only_the_window_view_models_implement_the_capabilities()
    {
        var assembly = typeof(CharacterSheetViewModel).Assembly;
        foreach (var capability in new[] { typeof(IExtraHotbarWindow), typeof(IPerformanceWatchingWindow), typeof(ICharacterSheetTarget) })
        {
            var implementers = assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && capability.IsAssignableFrom(type))
                .Select(type => type.Name)
                .ToList();
            implementers.Should().HaveCount(1, $"{capability.Name} is held by one window type");
        }
    }

    [Test]
    public void The_examine_window_opener_is_registered_for_the_port_and_forwards_without_services()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        var registration = services.Single(descriptor => descriptor.ServiceType == typeof(IExamineItemWindowOpener));

        registration.ImplementationType.Should().Be(typeof(ExamineItemWindowOpener));
        registration.Lifetime.Should().Be(ServiceLifetime.Singleton);
        typeof(ExamineItemWindowOpener).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
    }

    [Test]
    public void The_gui_service_takes_the_opener_as_its_fourth_parameter()
    {
        typeof(GuiService).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(IDBService), typeof(IDMWindowPresence), typeof(IContentFactory), typeof(IExamineItemWindowOpener));
    }

    [TestCase("Domain/Social/ExtraHotbarsWindowService.cs")]
    [TestCase("Domain/Social/PerformanceWindowsService.cs")]
    [TestCase("Domain/UI/GuiService.cs")]
    public void The_logic_services_name_no_view_model(string path)
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", path));

        source.Should().NotContain("Feature.GuiDefinition.ViewModel");
        System.Text.RegularExpressions.Regex.IsMatch(source, @"\b(ExtraHotbar|PerformanceWatching|CharacterSheet|ExamineItem)ViewModel\b")
            .Should().BeFalse("the service reaches each window through its capability");
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
