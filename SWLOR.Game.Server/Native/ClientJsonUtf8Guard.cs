using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.NativeSinks;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Makes the JSON that clients send with NUI events and bind updates safe for the engine to decode and log: enables
    /// the <c>CNWMessage::ReadJSON</c> and <c>CNWSMessage::HandlePlayerToServerNuiEvent</c> hooks that forward to <see cref="ClientJsonUtf8GuardSink"/>, and keeps its counters.
    /// </summary>
    public sealed class ClientJsonUtf8Guard
    {
        private readonly IHookControl _hooks;

        public ClientJsonUtf8Guard(IHookControl hooks)
        {
            _hooks = hooks;
        }

        /// <summary>The most repaired strings kept for one sender's report.</summary>
        public const int MaxReportSamples = 3;

        /// <summary>The number of invalid UTF-8 bytes replaced since the module loaded.</summary>
        public static long ReplacedByteCount { get; internal set; }

        /// <summary>The number of client JSON payloads made unreadable since the module loaded.</summary>
        public static long RejectedPayloadCount { get; internal set; }

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.ClientJsonUtf8Guard);
        }
    }
}
