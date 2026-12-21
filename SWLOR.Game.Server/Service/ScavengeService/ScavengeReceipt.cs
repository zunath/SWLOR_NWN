using System.Collections.Generic;
using Newtonsoft.Json;

namespace SWLOR.Game.Server.Service.ScavengeService
{
    /// <summary>Travels with the inventory until Redis acknowledges this return.</summary>
    public sealed record ScavengeReceipt(string ReturnId, Dictionary<string, int> Received)
    {
        // Login can replace creature locals with a previous session's values. Use the UUID read from the file.
        private static readonly Dictionary<string, string> Receipts = new(StringComparer.OrdinalIgnoreCase);

        public static bool HasReceipts => Receipts.Count > 0;

        public static string ForExport(string characterId) => Receipts.GetValueOrDefault(characterId);

        public static void Load(string characterId, string data)
        {
            if (string.IsNullOrEmpty(characterId))
                return;

            if (string.IsNullOrEmpty(data))
                Receipts.Remove(characterId);
            else
                Receipts[characterId] = data;
        }

        // Parse outside the native login hook and only when the player has an unacknowledged return.
        internal static ScavengeReceipt Get(string characterId) =>
            Receipts.TryGetValue(characterId, out var data) ? JsonConvert.DeserializeObject<ScavengeReceipt>(data) : null;

        internal static void Record(string characterId, ScavengeReceipt receipt) =>
            Receipts[characterId] = JsonConvert.SerializeObject(receipt);

        internal static void Clear(string characterId) => Receipts.Remove(characterId);
    }
}
