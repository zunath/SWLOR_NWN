using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Tests.Native;

public class DMPossessionReleaseTests
{
    private const uint Avatar = 1;
    private const uint Creature = 10;
    private const uint OtherCreature = 11;

    [TestCase(true, Creature, Avatar, true, TestName = "Creature to avatar is a release")]
    [TestCase(false, Creature, Avatar, false, TestName = "A player returning from their familiar is not a DM release")]
    [TestCase(true, Avatar, Creature, false, TestName = "Avatar to creature is not a release")]
    [TestCase(true, Creature, OtherCreature, false, TestName = "Creature to creature is not a release")]
    [TestCase(true, Avatar, Avatar, false, TestName = "A refused possession is not a release")]
    public void OnlyADMsReturnToTheirAvatarIsARelease(bool isDM, uint controlledBefore, uint controlledAfter, bool expected)
    {
        DMPossessionRelease.IsRelease(isDM, Avatar, controlledBefore, controlledAfter).Should().Be(expected);
    }
}
