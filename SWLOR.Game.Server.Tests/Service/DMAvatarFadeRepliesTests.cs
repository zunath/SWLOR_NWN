using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service.DMToolService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A DM's client answers each fade message with an Appear or Disappear command that must not count as the DM's choice.
/// </summary>
public class DMAvatarFadeRepliesTests
{
    private const uint DM = 1;
    private const uint OtherDM = 2;

    private DMAvatarFadeReplies _replies = null!;

    [SetUp]
    public void Create() => _replies = new DMAvatarFadeReplies();

    [TestCase(true)]
    [TestCase(false)]
    public void EachMessageIsAnsweredOnce(bool isManifested)
    {
        _replies.Expect(DM, isManifested, 0);

        _replies.IsReply(DM, isManifested, 500).Should().BeTrue();
        _replies.IsReply(DM, isManifested, 600).Should().BeFalse("the DM used the native menu");
    }

    [Test]
    public void LateAppearReplyIsStillAReplyAfterTheDMDisappears()
    {
        _replies.Expect(DM, true, 0);
        _replies.Expect(DM, false, 100);

        _replies.IsReply(DM, true, 200).Should().BeTrue("applying it would show a DM who has just disappeared");
        _replies.IsReply(DM, false, 300).Should().BeTrue();
    }

    [Test]
    public void ACommandWithoutAMessageIsTheDMsOwn()
    {
        _replies.IsReply(DM, true, 0).Should().BeFalse();
    }

    [Test]
    public void AnotherDMsMessageIsNotAnswered()
    {
        _replies.Expect(DM, true, 0);

        _replies.IsReply(OtherDM, true, 100).Should().BeFalse();
        _replies.IsReply(DM, true, 100).Should().BeTrue();
    }

    [Test]
    public void ANativeCommandWhileAMessageIsOnItsWayKeepsTheReplyExpected()
    {
        _replies.Expect(DM, true, 0);

        _replies.IsReply(DM, false, 100).Should().BeFalse("the DM chose Disappear before their client got the message");
        _replies.IsReplyExpected(DM).Should().BeTrue();
        _replies.IsReply(DM, true, 200).Should().BeTrue("applying it would undo the DM's Disappear");
        _replies.IsReplyExpected(DM).Should().BeFalse();
    }

    [Test]
    public void AnOldMessageDoesNotSwallowTheDMsOwnCommand()
    {
        _replies.Expect(DM, true, 0);

        _replies.IsReply(DM, true, DMAvatarFadeReplies.ReplyTimeoutMilliseconds + 1).Should().BeFalse();
        _replies.IsReplyExpected(DM).Should().BeFalse();
    }

    [TestCase(true, 10u, DM, true, TestName = "Creature to avatar is a release")]
    [TestCase(false, 10u, DM, false, TestName = "A player returning from their familiar is not a DM release")]
    [TestCase(true, DM, 10u, false, TestName = "Avatar to creature is not a release")]
    [TestCase(true, 10u, 11u, false, TestName = "Creature to creature is not a release")]
    [TestCase(true, DM, DM, false, TestName = "A refused possession is not a release")]
    public void OnlyAReturnToTheAvatarIsARelease(bool isDM, uint controlledBefore, uint controlledAfter, bool expected)
    {
        DMPossessionRelease.IsRelease(isDM, DM, controlledBefore, controlledAfter).Should().Be(expected);
    }
}
