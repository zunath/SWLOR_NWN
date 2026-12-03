using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Gameplay;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Gameplay;

/// <summary>What <see cref="ServerRestartService"/> does when a planned restart boots the players, and what it remembers about it.</summary>
[TestFixture]
public class ServerRestartServiceTests
{
    private const uint FirstPlayer = 21;
    private const uint SecondPlayer = 22;

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private List<string> _order = null!;

    [SetUp]
    public void SetUp()
    {
        _order = new List<string>();
        _engine = new FakeNWScript();
        _engineScope = NWScriptRuntime.Override(_engine);
        _engine.SetReturn("GetFirstPC", FirstPlayer);
        _engine.SetReturnSequence("GetNextPC", SecondPlayer, 0x7F000000u);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is FirstPlayer or SecondPlayer);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    [Test]
    public void A_service_that_has_not_booted_anyone_is_not_restarting()
    {
        NewService().IsRestarting.Should().BeFalse();
    }

    [Test]
    public void Booting_the_players_marks_the_restart_so_leaving_does_not_count_as_a_choice()
    {
        var service = NewService();

        service.BootAllPlayers("The server is restarting.");

        service.IsRestarting.Should().BeTrue();
    }

    [Test]
    public void Each_service_instance_holds_its_own_restart_flag_so_a_new_build_starts_false()
    {
        var old = NewService();
        old.BootAllPlayers("The server is restarting.");

        NewService().IsRestarting.Should().BeFalse("a reload builds a new service, as a new build's static started false");
    }

    [Test]
    public void The_stances_that_survive_a_restart_are_saved_before_any_player_is_exported_or_booted()
    {
        var service = NewService();

        service.BootAllPlayers("The server is restarting.");

        _order.Should().Equal("SaveTogglesForRestart");
        _engine.CallsTo("ExportSingleCharacter").Select(call => call.Arguments[0]).Should().Equal(FirstPlayer, SecondPlayer);
        _engine.CallsTo("BootPC").Select(call => (call.Arguments[0], call.Arguments[1])).Should().Equal(
            (FirstPlayer, "The server is restarting."), (SecondPlayer, "The server is restarting."));
        _engine.Calls.Select(call => call.Member).Where(member => member is "ExportSingleCharacter" or "BootPC").Should().Equal(
            "ExportSingleCharacter", "BootPC", "ExportSingleCharacter", "BootPC");
    }

    [Test]
    public void With_nobody_online_the_restart_is_still_marked()
    {
        _engine.SetReturnHandler("GetIsObjectValid", _ => false);
        var service = NewService();

        service.BootAllPlayers("The server is restarting.");

        service.IsRestarting.Should().BeTrue();
        _engine.CallsTo("BootPC").Should().BeEmpty();
    }

    [Test]
    public void The_restart_flag_is_runtime_state_a_reload_does_not_carry()
    {
        var field = typeof(ServerRestartService).GetField("_isRestarting", BindingFlags.Instance | BindingFlags.NonPublic);

        field.Should().NotBeNull();
        field!.GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Runtime);
    }

    private ServerRestartService NewService()
    {
        var session = ScriptedProxy.Create<IStatusEffectSessionService>(out var proxy);
        proxy.On("SaveTogglesForRestart", _ =>
        {
            _order.Add("SaveTogglesForRestart");
            return null;
        });
        return new ServerRestartService(session);
    }
}
