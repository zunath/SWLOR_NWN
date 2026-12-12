using System.Globalization;
using SWLOR.Game.Server.Service.FactionService;

namespace SWLOR.Game.Server.Service.TradeService
{
    /// <summary>
    /// A delivered freight contract whose proceeds the character file holds: saved with them, it names what the delivery
    /// still owes outside the file (the contract's clearing, the destination's standing and the trade earnings), so the
    /// next login finishes a delivery a restart interrupted, each part once.
    /// </summary>
    public sealed class PaidFreight
    {
        public string Id { get; init; }

        /// <summary>The fee paid, counted once toward the account's trade earnings.</summary>
        public int Fee { get; init; }

        /// <summary>The faction whose standing the delivery raises, or Invalid at a dock with none.</summary>
        public FactionType StandingFaction { get; init; }

        public string Serialize() =>
            string.Join("|", Id, Fee.ToString(CultureInfo.InvariantCulture), ((int)StandingFaction).ToString(CultureInfo.InvariantCulture));

        /// <summary>Reads a mark: the id, fee and faction, or the id alone an earlier build saved (no fee, no faction).</summary>
        public static bool TryParse(string value, out PaidFreight paid)
        {
            paid = null;
            var parts = (value ?? string.Empty).Split('|');
            if (string.IsNullOrWhiteSpace(parts[0]))
                return false;

            if (parts.Length == 1)
            {
                paid = new PaidFreight { Id = parts[0], StandingFaction = FactionType.Invalid };
                return true;
            }

            if (parts.Length != 3 ||
                !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fee) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var faction))
                return false;

            paid = new PaidFreight { Id = parts[0], Fee = fee, StandingFaction = (FactionType)faction };
            return true;
        }
    }
}
