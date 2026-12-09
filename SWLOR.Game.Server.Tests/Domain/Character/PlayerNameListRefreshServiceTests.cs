#nullable enable
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The relay between the services that publish a player list refresh and the list that answers it: each request reaches every
/// registered listener once, in registration order; a listener registered twice is told once; and a request with no listener
/// registered throws, because the list registers at boot before any player can cause a refresh.
/// </summary>
[TestFixture]
public class PlayerNameListRefreshServiceTests
{
    private sealed class RecordingListener : IPlayerListRefresh
    {
        private readonly string _name;
        private readonly List<string> _told;

        public RecordingListener(string name, List<string> told)
        {
            _name = name;
            _told = told;
        }

        public int Refreshes { get; private set; }

        public void QueueRefresh()
        {
            Refreshes++;
            _told.Add(_name);
        }
    }

    private List<string> _told = null!;
    private PlayerNameListRefreshService _relay = null!;

    [SetUp]
    public void SetUp()
    {
        _told = new List<string>();
        _relay = new PlayerNameListRefreshService();
    }

    [Test]
    public void ARequestReachesTheOneListenerOnce()
    {
        var listener = new RecordingListener("list", _told);
        _relay.RegisterPlayerListRefresh(listener);

        _relay.QueueRefresh();

        listener.Refreshes.Should().Be(1);
    }

    [Test]
    public void ARequestReachesTwoListenersInRegistrationOrder()
    {
        _relay.RegisterPlayerListRefresh(new RecordingListener("first", _told));
        _relay.RegisterPlayerListRefresh(new RecordingListener("second", _told));

        _relay.QueueRefresh();
        _relay.QueueRefresh();

        _told.Should().Equal("first", "second", "first", "second");
    }

    [Test]
    public void AListenerRegisteredTwiceIsToldOnce()
    {
        var listener = new RecordingListener("list", _told);
        _relay.RegisterPlayerListRefresh(listener);
        _relay.RegisterPlayerListRefresh(listener);

        _relay.QueueRefresh();

        listener.Refreshes.Should().Be(1);
    }

    [Test]
    public void ARequestWithNoListenerRegisteredThrows()
    {
        FluentActions.Invoking(() => _relay.QueueRefresh())
            .Should().Throw<InvalidOperationException>().WithMessage("*No player list refresh listener is registered*");
    }

    [Test]
    public void TheRelayIsThePublishersRefreshRequestAndItsListIsRuntimeState()
    {
        ((IPlayerListRefresh)_relay).Should().BeSameAs(_relay);
        var list = typeof(PlayerNameListRefreshService).GetField("_listeners", BindingFlags.Instance | BindingFlags.NonPublic)!;
        list.GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Runtime);
    }
}
