using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Tests.Native;

public class PacketDropTrackerTests
{
    [Test]
    public void APlayersFirstDrop_IsHandledOnce()
    {
        var tracker = new PacketDropTracker();

        tracker.Record(7).Should().BeTrue();
        tracker.Record(7).Should().BeFalse();
        tracker.Record(7).Should().BeFalse();

        tracker.TakePending().Should().Equal(7u);
        tracker.DroppedPacketCount.Should().Be(3);
    }

    [Test]
    public void EveryDroppedPlayer_IsHandled_InTheOrderTheyFirstDropped()
    {
        var tracker = new PacketDropTracker();

        tracker.Record(4);
        tracker.Record(2);
        tracker.Record(4);
        tracker.Record(9);

        tracker.TakePending().Should().Equal(4u, 2u, 9u);
    }

    [Test]
    public void APlayerWhoDropsAgainAfterBeingHandled_IsHandledAgain()
    {
        var tracker = new PacketDropTracker();
        tracker.Record(5);
        tracker.TakePending();

        tracker.Record(5).Should().BeTrue();
        tracker.TakePending().Should().Equal(5u);
        tracker.TakePending().Should().BeEmpty();
        tracker.DroppedPacketCount.Should().Be(2);
    }
}
