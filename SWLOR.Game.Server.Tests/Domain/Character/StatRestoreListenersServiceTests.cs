#nullable enable
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The relay between the FP and Stamina pools and what a restore sets off: each restore reaches every registered listener once,
/// in registration order, with the creature and the stat reader the pools passed; a listener registered twice is told once; and
/// a restore with no listener registered throws, because the boot handlers fill the list before any player can restore.
/// </summary>
[TestFixture]
public class StatRestoreListenersServiceTests
{
    private const uint Creature = 21;

    private sealed class RecordingListener : IResourceRestoredListener
    {
        private readonly string _name;
        private readonly List<string> _told;

        public RecordingListener(string name, List<string> told)
        {
            _name = name;
            _told = told;
        }

        public List<(uint Creature, IStatService StatReader)> FP { get; } = new();
        public List<(uint Creature, IStatService StatReader)> Stamina { get; } = new();

        public void ApplyFPRestoredEffects(uint creature, IStatService statReader)
        {
            FP.Add((creature, statReader));
            _told.Add(_name + " FP");
        }

        public void ApplyStaminaRestoredEffects(uint creature, IStatService statReader)
        {
            Stamina.Add((creature, statReader));
            _told.Add(_name + " Stamina");
        }
    }

    private List<string> _told = null!;
    private IStatService _statReader = null!;
    private StatRestoreListenersService _relay = null!;

    [SetUp]
    public void SetUp()
    {
        _told = new List<string>();
        _statReader = ScriptedProxy.Create<IStatService>(out _);
        _relay = new StatRestoreListenersService();
    }

    [Test]
    public void ARestoreReachesTheOneListenerOnceWithTheSameCreatureAndReader()
    {
        var listener = new RecordingListener("first", _told);
        _relay.RegisterResourceRestoredListener(listener);

        _relay.ApplyFPRestoredEffects(Creature, _statReader);
        _relay.ApplyStaminaRestoredEffects(Creature, _statReader);

        listener.FP.Should().ContainSingle().Which.Should().Be((Creature, _statReader));
        listener.Stamina.Should().ContainSingle().Which.Should().Be((Creature, _statReader));
    }

    [Test]
    public void ARestoreReachesTwoListenersInRegistrationOrder()
    {
        var first = new RecordingListener("first", _told);
        var second = new RecordingListener("second", _told);
        _relay.RegisterResourceRestoredListener(first);
        _relay.RegisterResourceRestoredListener(second);

        _relay.ApplyFPRestoredEffects(Creature, _statReader);
        _relay.ApplyStaminaRestoredEffects(Creature, _statReader);

        _told.Should().Equal("first FP", "second FP", "first Stamina", "second Stamina");
        second.FP.Should().ContainSingle().Which.Should().Be((Creature, _statReader));
    }

    [Test]
    public void AListenerRegisteredTwiceIsToldOnce()
    {
        var listener = new RecordingListener("first", _told);
        _relay.RegisterResourceRestoredListener(listener);
        _relay.RegisterResourceRestoredListener(listener);

        _relay.ApplyFPRestoredEffects(Creature, _statReader);

        _told.Should().Equal("first FP");
    }

    [Test]
    public void ARestoreWithNoListenerRegisteredThrows()
    {
        FluentActions.Invoking(() => _relay.ApplyFPRestoredEffects(Creature, _statReader))
            .Should().Throw<InvalidOperationException>().WithMessage("*No resource restored listener is registered*");
        FluentActions.Invoking(() => _relay.ApplyStaminaRestoredEffects(Creature, _statReader))
            .Should().Throw<InvalidOperationException>().WithMessage("*No resource restored listener is registered*");
    }

    [Test]
    public void TheRelayIsThePoolsRestoreListenerAndItsListIsRuntimeState()
    {
        ((IResourceRestoredListener)_relay).Should().BeSameAs(_relay);
        var list = typeof(StatRestoreListenersService).GetField("_listeners", BindingFlags.Instance | BindingFlags.NonPublic)!;
        list.GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Runtime);
    }
}
