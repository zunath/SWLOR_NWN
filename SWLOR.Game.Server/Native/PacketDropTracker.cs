using System.Collections.Generic;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Collects the players whose outgoing packets the engine dropped, once each, until they are handled.
    /// </summary>
    public class PacketDropTracker
    {
        private readonly List<uint> _pending = new();

        /// <summary>The number of dropped player packets since the module loaded.</summary>
        public long DroppedPacketCount { get; private set; }

        /// <summary>
        /// Counts a dropped packet for <paramref name="playerId"/>. True only for the player's first drop
        /// since the last <see cref="TakePending"/>, so each player is handled once per batch.
        /// </summary>
        public bool Record(uint playerId)
        {
            DroppedPacketCount++;
            if (_pending.Contains(playerId))
                return false;

            _pending.Add(playerId);
            return true;
        }

        /// <summary>Returns the players recorded since the last call, in the order their first drop happened.</summary>
        public IReadOnlyList<uint> TakePending()
        {
            var players = _pending.ToArray();
            _pending.Clear();
            return players;
        }
    }
}
