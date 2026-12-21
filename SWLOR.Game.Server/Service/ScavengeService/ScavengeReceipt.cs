using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace SWLOR.Game.Server.Service.ScavengeService
{
    /// <summary>Travels with the inventory until a login confirms what reached the character file.</summary>
    public sealed record ScavengeReceipt(string ReturnId, Dictionary<string, int> Received)
    {
        // Login can replace creature locals with a previous session's values. Use the UUID read from the file.
        private static readonly Dictionary<string, (string Data, bool Loaded)> Receipts = new(StringComparer.OrdinalIgnoreCase);
        private static readonly JsonSerializerOptions Options = new() { AllowDuplicateProperties = false };

        public static bool HasReceipts => Receipts.Count > 0;

        public static string ForExport(string characterId) => Receipts.GetValueOrDefault(characterId).Data;

        public static void Load(string characterId, string data)
        {
            if (string.IsNullOrEmpty(characterId))
                return;

            if (data == null)
                Clear(characterId);
            else
                Receipts[characterId] = (data, true);
        }

        // A missing receipt permits recovery. A damaged one cannot tell us what was already paid.
        internal static bool TryRead(string characterId, string claim, IReadOnlyDictionary<string, int> waiting,
            out ScavengeReceipt receipt, out bool loaded)
        {
            receipt = null;
            loaded = false;
            if (claim == null || !Receipts.TryGetValue(characterId, out var entry))
                return true;

            try
            {
                var saved = JsonSerializer.Deserialize<ScavengeReceipt>(entry.Data, Options);
                if (!Guid.TryParseExact(saved?.ReturnId, "N", out _))
                    return false;
                if (saved.ReturnId != claim)
                    return true;

                if (saved.Received == null || saved.Received.Count == 0 ||
                    saved.Received.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0 ||
                        waiting == null || pair.Value > waiting.GetValueOrDefault(pair.Key)))
                    return false;

                receipt = saved;
                loaded = entry.Loaded;
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        internal static void Record(string characterId, ScavengeReceipt receipt) =>
            Receipts[characterId] = (JsonSerializer.Serialize(receipt, Options), false);

        internal static void Clear(string characterId) => Receipts.Remove(characterId);
    }
}
