using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.DMToolService
{
    /// <summary>
    /// Tells a DM client's automatic replies apart from a DM's own Appear and Disappear commands. The message that
    /// fades the avatar on the DM's screen makes their client send the matching command back, and the engine applies
    /// it to whatever the DM controls when it arrives, even if the DM has changed their mind since.
    /// A reply looks exactly like the DM's own command, so for a short time after a message every matching command
    /// counts as a reply. Counting replies instead would let one through after a DM's own command took its place.
    /// </summary>
    public class DMAvatarFadeReplies
    {
        /// <summary>How long after a message a matching command counts as its reply.</summary>
        public const long ReplyWindowMilliseconds = 10000;

        private readonly Dictionary<(uint DM, bool IsManifested), long> _sentAt = new();

        /// <summary>
        /// Records a fade message sent to a DM's client.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        /// <param name="isManifested">true when the message shows the avatar, false when it fades it.</param>
        /// <param name="now">The current time in milliseconds.</param>
        public void RecordMessage(uint dm, bool isManifested, long now)
        {
            _sentAt[(dm, isManifested)] = now;
        }

        /// <summary>
        /// Returns true when a command from a DM's client counts as the reply to a fade message.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        /// <param name="isManifested">true for an Appear command, false for a Disappear command.</param>
        /// <param name="now">The current time in milliseconds.</param>
        public bool IsReply(uint dm, bool isManifested, long now)
        {
            if (!_sentAt.TryGetValue((dm, isManifested), out var sentAt))
                return false;

            if (now - sentAt <= ReplyWindowMilliseconds)
                return true;

            _sentAt.Remove((dm, isManifested));
            return false;
        }
    }
}
