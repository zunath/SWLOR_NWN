using System.Collections.Generic;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Service.ShuttleService
{
    /// <summary>
    /// A credit change is saved with the character. Read its receipt from the same file as the
    /// balance, since on a quick reconnect the engine can copy locals from an older session.
    /// </summary>
    public sealed record ShuttleReceipt(string Token, bool Loaded)
    {
        private static readonly Dictionary<string, ShuttleReceipt> Receipts = new(StringComparer.OrdinalIgnoreCase);

        public static bool HasReceipts => Receipts.Count > 0;

        public static string ForExport(string playerId) => Receipts.GetValueOrDefault(playerId)?.Token;

        public static void Load(string playerId, string token)
        {
            if (string.IsNullOrEmpty(playerId))
                return;

            if (string.IsNullOrEmpty(token))
                Clear(playerId);
            else
                Receipts[playerId] = new ShuttleReceipt(token, true);
        }

        internal static void Record(string playerId, string token) =>
            Receipts[playerId] = new ShuttleReceipt(token, false);

        internal static bool FromFile(string playerId) => Receipts.GetValueOrDefault(playerId)?.Loaded == true;

        internal static void Clear(string playerId) => Receipts.Remove(playerId);

        // The final export can happen after OnModuleExit. An intervening login owns a new entry.
        internal static void ReleaseOnExit(string playerId)
        {
            if (!Receipts.TryGetValue(playerId, out var leaving))
                return;

            var seconds = 2;
            void Release()
            {
                if (!ReferenceEquals(Receipts.GetValueOrDefault(playerId), leaving))
                    return;

                if (!GetIsObjectValid(GetObjectByUUID(playerId)))
                    Clear(playerId);
                else
                {
                    seconds = Math.Min(seconds * 2, 60);
                    Scheduler.Schedule(Release, TimeSpan.FromSeconds(seconds));
                }
            }

            Scheduler.Schedule(Release, TimeSpan.FromSeconds(seconds));
        }
    }
}
