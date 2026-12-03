namespace SWLOR.Game.Server.Core
{
    /// <summary>
    /// How many NWNX managed entry points (main loop, script, closure, signal) are on the stack
    /// while a combat recording runs. Zero inside an engine callback means the engine itself is
    /// acting, for example applying a weapon hit, rather than a script or closure.
    /// <para>
    /// It runs on the unmanaged entry points, which exist before the container, so it takes no constructor: the boot binds the
    /// container's <see cref="ICombatRecordingState"/> into it (<see cref="Bind"/>, the <c>BindNativeSinks</c> step of both entries)
    /// and the host entry's <c>GameGeneration</c> unbinds it when it lets the build go (<see cref="Unbind"/>).
    /// </para>
    /// </summary>
    public static class ManagedEntryDepth
    {
        private static ICombatRecordingState _recordingState;

        public static int Current { get; private set; }

        /// <summary>Binds the state <see cref="Enter"/> reads. The engine calls back only after the boot returns, so no entry runs before it.</summary>
        internal static void Bind(ICombatRecordingState recordingState)
        {
            _recordingState = recordingState ?? throw new ArgumentNullException(nameof(recordingState));
        }

        /// <summary>Lets go of the bound state, so an entry that runs after the build is let go of counts nothing.</summary>
        internal static void Unbind()
        {
            _recordingState = null;
        }

        /// <summary>
        /// Counts only while recording, so the entry points pay a single flag check otherwise.
        /// Pass the result to <see cref="Exit"/>.
        /// </summary>
        internal static bool Enter()
        {
            var state = _recordingState;
            if (state == null || !state.IsRecording)
                return false;

            Current++;
            return true;
        }

        internal static void Exit(bool entered)
        {
            if (entered)
                Current--;
        }
    }
}
