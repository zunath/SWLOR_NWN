using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.DMToolService
{
    /// <summary>
    /// Tells a DM client's automatic replies apart from a DM's own Appear and Disappear commands. The message that
    /// fades the avatar on the DM's screen makes their client send the matching command back, and the engine applies
    /// it to whatever the DM controls when it arrives, even if the DM has changed their mind since.
    /// </summary>
    public class DMAvatarFadeReplies
    {
        /// <summary>How long a reply can take before the same command counts as the DM's own.</summary>
        public const long ReplyTimeoutMilliseconds = 10000;

        private readonly Dictionary<uint, List<(bool IsManifested, long SentAt)>> _expected = new();

        /// <summary>
        /// Records a fade message sent to a DM's client.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        /// <param name="isManifested">true when the message shows the avatar, false when it fades it.</param>
        /// <param name="now">The current time in milliseconds.</param>
        public void Expect(uint dm, bool isManifested, long now)
        {
            if (!_expected.TryGetValue(dm, out var replies))
                _expected[dm] = replies = new List<(bool, long)>();

            replies.Add((isManifested, now));
        }

        /// <summary>
        /// Returns true when a command from a DM's client is the reply to a fade message, and forgets that message.
        /// Messages the command does not match stay expected: the DM can use a native command while one is on its way.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        /// <param name="isManifested">true for an Appear command, false for a Disappear command.</param>
        /// <param name="now">The current time in milliseconds.</param>
        public bool IsReply(uint dm, bool isManifested, long now)
        {
            if (!_expected.TryGetValue(dm, out var replies))
                return false;

            replies.RemoveAll(message => now - message.SentAt > ReplyTimeoutMilliseconds);
            var match = replies.FindIndex(message => message.IsManifested == isManifested);
            if (match >= 0)
                replies.RemoveAt(match);

            if (replies.Count == 0)
                _expected.Remove(dm);

            return match >= 0;
        }

        /// <summary>
        /// Returns true while a reply from a DM's client is still expected.
        /// </summary>
        /// <param name="dm">The DM avatar.</param>
        public bool IsReplyExpected(uint dm)
        {
            return _expected.ContainsKey(dm);
        }
    }
}
