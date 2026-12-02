using System.Reflection;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>Reads the recording state <see cref="ManagedEntryDepth"/> is bound to, which the class keeps private.</summary>
public static class ManagedEntryDepthProbe
{
    private static readonly FieldInfo StateField =
        typeof(ManagedEntryDepth).GetField("_recordingState", BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>The bound state, or null when none is bound.</summary>
    public static ICombatRecordingState Bound => (ICombatRecordingState)StateField.GetValue(null);
}
