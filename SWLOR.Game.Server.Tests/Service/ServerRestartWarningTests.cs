using System;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Gameplay;

namespace SWLOR.Game.Server.Tests.Service;

public class ServerRestartWarningTests
{
    private static readonly DateTime Restart = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

    // The warning is the instance's own state, so each test starts from a service that has sent no reminder. The
    // session part is only used to boot players, which these tests never do.
    private ServerRestartService _serverRestart = null!;

    [SetUp]
    public void NewService() => _serverRestart = new ServerRestartService(null!);

    [Test]
    public void NoReminder_IsNotNearRestart()
    {
        _serverRestart.IsNearRestart(Restart.AddMinutes(-5)).Should().BeFalse();
    }

    [Test]
    public void ReminderHoursAhead_IsNotTheWarning()
    {
        _serverRestart.RecordReminder(Restart.AddHours(-2), Restart);

        _serverRestart.IsNearRestart(Restart.AddMinutes(-5)).Should().BeFalse();
    }

    [Test]
    public void ReminderWithinTheLastHour_IsNearRestartUntilTheRestartWindowCloses()
    {
        _serverRestart.RecordReminder(Restart.AddMinutes(-58), Restart);

        _serverRestart.IsNearRestart(Restart.AddMinutes(-30)).Should().BeTrue();
        _serverRestart.IsNearRestart(Restart.AddSeconds(20)).Should().BeTrue("the heartbeat that boots everyone may not have run yet");
        _serverRestart.IsNearRestart(Restart.AddMinutes(1)).Should().BeFalse("a restart that never happened does not stay armed");
    }
}
