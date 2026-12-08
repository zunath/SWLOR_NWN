using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The conversation window port Foundation owns and the content that answers it: each member reaches the GUI service with
/// the conversation window type, and the opener builds the window's payload and reads its view model.
/// </summary>
[TestFixture]
public class ConversationWindowOpenerTests
{
    private const uint Player = 7;
    private const uint Tether = 9;
    private const uint UiTarget = 11;

    private ScriptedProxy _gui = null!;
    private ConversationWindowOpener _opener = null!;

    [SetUp]
    public void SetUp()
    {
        var gui = ScriptedProxy.Create<IGuiService>(out _gui);
        _opener = new ConversationWindowOpener(gui);
    }

    [Test]
    public void The_opener_is_registered_for_the_port_and_takes_only_the_gui_service()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        var registration = services.Single(descriptor => descriptor.ServiceType == typeof(IConversationWindow));

        registration.ImplementationType.Should().Be(typeof(ConversationWindowOpener));
        registration.Lifetime.Should().Be(ServiceLifetime.Singleton);
        typeof(ConversationWindowOpener).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(IGuiService));
    }

    [Test]
    public void The_conversation_service_takes_the_window_port_and_not_the_gui_service()
    {
        typeof(ConversationService).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(IConversationWindow), typeof(IDisplayNameLookup));
    }

    [Test]
    public void Open_toggles_the_conversation_window_with_a_payload_of_the_player_and_the_session()
    {
        _gui.On(nameof(IGuiService.TogglePlayerWindow), _ => null);
        var session = Session();

        _opener.Open(Player, session, Tether, UiTarget);

        var call = _gui.Calls.Should().ContainSingle().Subject;
        call.Member.Should().Be(nameof(IGuiService.TogglePlayerWindow));
        call.Arguments[0].Should().Be(Player);
        call.Arguments[1].Should().Be(GuiWindowType.Conversation);
        var payload = call.Arguments[2].Should().BeOfType<ConversationPayload>().Subject;
        payload.ControllerPlayer.Should().Be(Player);
        payload.Session.Should().BeSameAs(session);
        call.Arguments[3].Should().Be(Tether);
        call.Arguments[4].Should().Be(UiTarget);
    }

    [Test]
    public void Open_without_a_session_throws_before_the_gui_is_called()
    {
        var open = () => _opener.Open(Player, null!, Tether, UiTarget);

        open.Should().Throw<ArgumentNullException>();
        _gui.Calls.Should().BeEmpty();
    }

    [Test]
    public void Close_closes_the_conversation_window_on_the_ui_target()
    {
        _gui.On(nameof(IGuiService.ClosePlayerWindow), _ => null);

        _opener.Close(Player, UiTarget);

        var call = _gui.Calls.Should().ContainSingle().Subject;
        call.Member.Should().Be(nameof(IGuiService.ClosePlayerWindow));
        call.Arguments.Should().Equal(Player, GuiWindowType.Conversation, UiTarget);
    }

    [Test]
    public void DetachForReload_detaches_the_conversation_window_shown_on_the_player()
    {
        _gui.On(nameof(IGuiService.DetachWindowForReload), _ => null);

        _opener.DetachForReload(Player);

        var call = _gui.Calls.Should().ContainSingle().Subject;
        call.Member.Should().Be(nameof(IGuiService.DetachWindowForReload));
        call.Arguments.Should().Equal(Player, GuiWindowType.Conversation, Player);
    }

    [Test]
    public void FindOpenSession_is_null_without_asking_for_the_window_when_none_is_open()
    {
        _gui.On(nameof(IGuiService.IsWindowOpen), _ => false);

        _opener.FindOpenSession(Player).Should().BeNull();

        _gui.Calls.Select(call => call.Member).Should().Equal(nameof(IGuiService.IsWindowOpen));
        _gui.Calls[0].Arguments.Should().Equal(Player, GuiWindowType.Conversation);
    }

    [Test]
    public void FindOpenSession_reads_the_active_session_of_the_open_conversation_view_model()
    {
        var session = Session();
        var model = TestContent.WithoutServices.Create<ConversationViewModel>();
        typeof(ConversationViewModel).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, session);
        _gui.On(nameof(IGuiService.IsWindowOpen), _ => true)
            .On(nameof(IGuiService.GetPlayerWindow), _ => new GuiPlayerWindow(model));

        _opener.FindOpenSession(Player).Should().BeSameAs(session);

        _gui.Calls.Select(call => call.Member).Should().Equal(nameof(IGuiService.IsWindowOpen), nameof(IGuiService.GetPlayerWindow));
        _gui.Calls[1].Arguments.Should().Equal(Player, GuiWindowType.Conversation);
    }

    [Test]
    public void FindOpenSession_is_null_for_a_missing_window_or_one_that_is_not_a_conversation()
    {
        GuiPlayerWindow window = null;
        _gui.On(nameof(IGuiService.IsWindowOpen), _ => true)
            .On(nameof(IGuiService.GetPlayerWindow), _ => window);

        _opener.FindOpenSession(Player).Should().BeNull();
        window = new GuiPlayerWindow(null);
        _opener.FindOpenSession(Player).Should().BeNull();
    }

    private static ConversationSession Session()
    {
        var graph = new ConversationGraph
        {
            Id = "opener-test",
            EntryPoints = { new ConversationLink { TargetNodeId = "start" } },
            Nodes = { ["start"] = new ConversationNode { Id = "start" } }
        };
        return new ConversationSession(graph, new ConversationContext(Player, Tether), new ConversationRuntime());
    }
}
