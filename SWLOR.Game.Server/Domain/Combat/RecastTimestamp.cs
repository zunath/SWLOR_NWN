using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Stores NPC cooldown expiry times in local strings without losing fractional seconds.
    /// </summary>
    public static class RecastTimestamp
    {
        private static readonly ImmutableArray<string> Formats = ImmutableArray.Create("O", "yyyy-MM-dd HH:mm:ss");

        public static string Format(DateTime endsAt)
        {
            return endsAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string value, out DateTime endsAt)
        {
            // Legacy locals were written from UtcNow without a timezone suffix.
            return DateTime.TryParseExact(value, ImmutableCollectionsMarshal.AsArray(Formats), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out endsAt);
        }
    }
}
