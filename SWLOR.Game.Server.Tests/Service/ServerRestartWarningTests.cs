using System;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Service;

[NonParallelizable]
public class ServerRestartWarningTests
{
    private static readonly DateTime Restart = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

    [SetUp]
    [TearDown]
    public void ClearWarning() =>
        typeof(ServerRestart)
            .GetField("_warnedRestartUtc", BindingFlags.Static | BindingFlags.NonPublic)!
            .SetValue(null, DateTime.MinValue);

    [Test]
    public void NoReminder_IsNotNearRestart()
    {
        ServerRestart.IsNearRestart(Restart.AddMinutes(-5)).Should().BeFalse();
    }

    [Test]
    public void ReminderHoursAhead_IsNotTheWarning()
    {
        ServerRestart.RecordReminder(Restart.AddHours(-2), Restart);

        ServerRestart.IsNearRestart(Restart.AddMinutes(-5)).Should().BeFalse();
    }

    [Test]
    public void ReminderWithinTheLastHour_IsNearRestartUntilTheRestartWindowCloses()
    {
        ServerRestart.RecordReminder(Restart.AddMinutes(-58), Restart);

        ServerRestart.IsNearRestart(Restart.AddMinutes(-30)).Should().BeTrue();
        ServerRestart.IsNearRestart(Restart.AddSeconds(20)).Should().BeTrue("the heartbeat that boots everyone may not have run yet");
        ServerRestart.IsNearRestart(Restart.AddMinutes(1)).Should().BeFalse("a restart that never happened does not stay armed");
    }
}
