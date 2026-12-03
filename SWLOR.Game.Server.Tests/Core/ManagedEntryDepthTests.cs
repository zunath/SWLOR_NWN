using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// <see cref="ManagedEntryDepth"/> counts the managed entry points that run while a recording does, through the
/// <see cref="ICombatRecordingState"/> the boot binds into it (D17 of the static helpers map).
/// </summary>
[TestFixture]
[NonParallelizable]
public class ManagedEntryDepthTests
{
    private sealed class State : ICombatRecordingState
    {
        public bool IsRecording { get; set; }
    }

    [SetUp]
    public void Unbound() => ManagedEntryDepthProbe.Reset();

    [TearDown]
    public void LeaveUnbound() => ManagedEntryDepthProbe.Reset();

    [Test]
    public void An_entry_counts_while_the_bound_state_records_and_the_exit_gives_it_back()
    {
        ManagedEntryDepth.Bind(new State { IsRecording = true });

        var outer = ManagedEntryDepth.Enter();
        var inner = ManagedEntryDepth.Enter();
        var during = ManagedEntryDepth.Current;
        ManagedEntryDepth.Exit(inner);
        var between = ManagedEntryDepth.Current;
        ManagedEntryDepth.Exit(outer);

        (outer, inner).Should().Be((true, true));
        (during, between).Should().Be((2, 1));
        ManagedEntryDepth.Current.Should().Be(0);
    }

    [Test]
    public void An_entry_counts_nothing_while_the_bound_state_does_not_record()
    {
        ManagedEntryDepth.Bind(new State { IsRecording = false });

        var entered = ManagedEntryDepth.Enter();
        var during = ManagedEntryDepth.Current;
        ManagedEntryDepth.Exit(entered);

        entered.Should().BeFalse();
        during.Should().Be(0);
        ManagedEntryDepth.Current.Should().Be(0);
    }

    [Test]
    public void The_state_is_read_at_each_entry_not_when_it_is_bound()
    {
        var state = new State();
        ManagedEntryDepth.Bind(state);

        var before = ManagedEntryDepth.Enter();
        state.IsRecording = true;
        var started = ManagedEntryDepth.Enter();
        ManagedEntryDepth.Exit(started);
        ManagedEntryDepth.Exit(before);

        (before, started).Should().Be((false, true));
        ManagedEntryDepth.Current.Should().Be(0);
    }

    [Test]
    public void An_entry_that_runs_with_nothing_bound_counts_nothing()
    {
        var entered = ManagedEntryDepth.Enter();
        ManagedEntryDepth.Exit(entered);

        entered.Should().BeFalse();
        ManagedEntryDepth.Current.Should().Be(0);
    }

    [Test]
    public void Binding_again_replaces_the_state_and_unbinding_lets_it_go()
    {
        var first = new State { IsRecording = true };
        var second = new State();
        ManagedEntryDepth.Bind(first);
        ManagedEntryDepth.Bind(second);

        ManagedEntryDepthProbe.Bound.Should().BeSameAs(second);
        ManagedEntryDepth.Enter().Should().BeFalse("the second state does not record");

        ManagedEntryDepth.Unbind();

        ManagedEntryDepthProbe.Bound.Should().BeNull();
    }

    [Test]
    public void Binding_nothing_is_refused()
    {
        var bind = () => ManagedEntryDepth.Bind(null);

        bind.Should().Throw<ArgumentNullException>();
    }
}
