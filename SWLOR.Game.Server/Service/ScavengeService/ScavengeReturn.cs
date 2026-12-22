using System.Collections.Generic;
using System.IO;
using System.Linq;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.ScavengeService
{
    /// <summary>
    /// Returns saved Search finds and keeps any undelivered quantity for the next attempt.
    /// </summary>
    public static class ScavengeReturn
    {
        /// <summary>Adds up the finds of several lists by resref. Empty lists and non-positive quantities add nothing.</summary>
        public static Dictionary<string, int> Merge(params IReadOnlyDictionary<string, int>[] sources)
        {
            var merged = new Dictionary<string, int>();
            foreach (var source in sources)
            {
                if (source == null)
                    continue;

                foreach (var (resref, quantity) in source)
                {
                    if (quantity <= 0)
                        continue;

                    merged[resref] = merged.GetValueOrDefault(resref) + quantity;
                }
            }

            return merged;
        }

        /// <summary>
        /// Tries to deliver every wanted quantity and splits the wanted finds into what was delivered and what was not.
        /// <paramref name="deliver"/> gets a resref and the quantity wanted and returns how many were actually put in the inventory; a
        /// result below zero counts as none, and one above the wanted quantity counts as all of it. Delivered plus remainder is always
        /// exactly the wanted finds, so nothing is lost or made.
        /// </summary>
        public static ScavengeReturnSplit Divide(IReadOnlyDictionary<string, int> wanted, Func<string, int, int> deliver)
        {
            if (wanted == null)
                throw new ArgumentNullException(nameof(wanted));
            if (deliver == null)
                throw new ArgumentNullException(nameof(deliver));

            var delivered = new Dictionary<string, int>();
            var remainder = new Dictionary<string, int>();
            foreach (var (resref, quantity) in wanted.Where(find => find.Value > 0).ToList())
            {
                var given = Math.Clamp(deliver(resref, quantity), 0, quantity);
                if (given > 0)
                    delivered[resref] = given;
                if (given < quantity)
                    remainder[resref] = quantity - given;
            }

            return new ScavengeReturnSplit(delivered, remainder);
        }

        private static readonly HashSet<string> Returning = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Queue a dumpster reward in the same save as its cooldown.</summary>
        public static void QueueFind(Player character, ScavengeFind find)
        {
            // Validate before increasing the balance. More of the same item could make an oversized receipt appear valid.
            if (!TryReadReceipt(character, out _, out _))
            {
                HoldClaim(character);
                character.ScavengeReturnId = null;
                character.ScavengeFindsAwaitingRoom = new Dictionary<string, int>();
            }

            var waiting = character.ScavengeFindsAwaitingRoom ??= new Dictionary<string, int>();
            waiting[find.Resref] = waiting.GetValueOrDefault(find.Resref) + find.Quantity;
        }

        private static bool TryReadReceipt(Player character, out ScavengeReceipt receipt, out bool loaded)
        {
            if (ScavengeReceipt.TryRead(character.Id, character.ScavengeReturnId, character.ScavengeFindsAwaitingRoom,
                    out receipt, out loaded))
                return true;

            // No room or a missed export can leave the same damaged file in the vault after the old
            // claim was set aside. Matching bytes alone are unsafe: a later payout can be damaged too.
            // A failed recount may add a live hold without changing the file. Only the last
            // hold read from disk can identify the damaged receipt still in the vault.
            var held = character.HeldScavengeReturns?.LastOrDefault(entry => entry?.FileSequence != null);
            if (held?.FileSequence is int sequence && held.ReturnId != character.ScavengeReturnId &&
                ScavengeReceipt.LoadedSequence(character.Id) == sequence &&
                ScavengeReceipt.ForExport(character.Id) == held.Receipt)
                return true;

            Log.WriteError(new InvalidDataException("Invalid Search receipt"),
                "Holding Search return {Claim} for character {CharacterId}", character.ScavengeReturnId, character.Id);
            return false;
        }

        private static void HoldClaim(Player character)
        {
            var held = new HeldScavengeReturn
            {
                ReturnId = character.ScavengeReturnId,
                Receipt = ScavengeReceipt.ForExport(character.Id),
                FileSequence = ScavengeReceipt.LoadedSequence(character.Id),
                Finds = character.ScavengeFindsAwaitingRoom == null ? new() : new(character.ScavengeFindsAwaitingRoom)
            };
            var holds = character.HeldScavengeReturns?.ToList() ?? new List<HeldScavengeReturn>();
            holds.Add(held);
            character.HeldScavengeReturns = holds;
        }

        /// <summary>Reserve finds before delivery. Only a receipt read back from the character file settles the claim.</summary>
        public static ScavengeReturnSplit ReturnFinds(Player character, Func<string, int> count, Action<string, int> give,
            Action<Player> save, Action export, ScavengeFind only = null)
        {
            // Giving an item can run another game script before we have measured the gain.
            if (!Returning.Add(character.Id))
                return null;

            try
            {
                return DeliverFinds(character, count, give, save, export, only);
            }
            finally
            {
                Returning.Remove(character.Id);
            }
        }

        private static ScavengeReturnSplit DeliverFinds(Player character, Func<string, int> count, Action<string, int> give,
            Action<Player> save, Action export, ScavengeFind only)
        {
            if (only != null && (character.PendingScavengeReturnSequence > 0 || character.PendingScavengeFinds?.Count > 0 ||
                only.Quantity <= 0))
                return null;

            var hold = !TryReadReceipt(character, out var receipt, out var loaded);
            if (hold && (only != null || character.PendingScavengeFinds?.Count is not > 0))
                return null;

            // A new board overwrites PendingScavengeFinds. Recover those independent finds even if an older claim is held.
            var waiting = Merge(character.PendingScavengeFinds, hold ? null : character.ScavengeFindsAwaitingRoom);
            var unpaid = new Dictionary<string, int>(waiting);
            if (receipt != null)
                Subtract(unpaid, receipt.Received);

            if (only != null && unpaid.GetValueOrDefault(only.Resref) < only.Quantity)
                return null;

            // A live receipt covers grants in this session, even if the engine skipped or delayed an export.
            if (receipt == null || loaded)
            {
                if (unpaid.Count > 0 || character.ScavengeReturnId != null)
                    SaveWaiting(character, unpaid, unpaid.Count > 0 ? Guid.NewGuid().ToString("N") : null, save, hold);

                ScavengeReceipt.Clear(character.Id);
                if (unpaid.Count == 0)
                    return null;

                receipt = new ScavengeReceipt(character.ScavengeReturnId, new Dictionary<string, int>());
            }
            else
            {
                if (unpaid.Count == 0)
                    return null;

                SaveWaiting(character, waiting, receipt.ReturnId, save);
            }

            var wanted = only == null ? unpaid : new Dictionary<string, int> { [only.Resref] = only.Quantity };
            var split = Divide(wanted, (resref, quantity) =>
            {
                var before = count(resref);
                int received;
                try
                {
                    give(resref, quantity);
                }
                finally
                {
                    // The engine can grant the item before a later operation in the same call throws.
                    try
                    {
                        received = Math.Clamp(count(resref) - before, 0, quantity);
                    }
                    catch
                    {
                        // If even the inventory cannot be read, hold this claim for review instead of guessing.
                        ScavengeReceipt.Record(character.Id, receipt with { Received = null });
                        throw;
                    }
                    if (received > 0)
                    {
                        receipt.Received[resref] = receipt.Received.GetValueOrDefault(resref) + received;
                        ScavengeReceipt.Record(character.Id, receipt);
                    }
                }

                return received;
            });

            if (split.Delivered.Count > 0)
                export();

            return split;
        }

        private static void Subtract(Dictionary<string, int> waiting, IReadOnlyDictionary<string, int> received)
        {
            foreach (var (resref, quantity) in received)
            {
                var left = waiting.GetValueOrDefault(resref) - quantity;
                if (left > 0)
                    waiting[resref] = left;
                else
                    waiting.Remove(resref);
            }
        }

        private static void SaveWaiting(Player character, Dictionary<string, int> waiting, string claim, Action<Player> save,
            bool hold = false)
        {
            // DB.Get can return this same object again in the current frame if the write throws.
            var pending = character.PendingScavengeFinds;
            var sequence = character.PendingScavengeReturnSequence;
            var original = character.ScavengeFindsAwaitingRoom;
            var originalClaim = character.ScavengeReturnId;
            var originalHolds = character.HeldScavengeReturns;
            if (hold)
                HoldClaim(character);

            character.PendingScavengeFinds = new Dictionary<string, int>();
            character.PendingScavengeReturnSequence = 0;
            character.ScavengeFindsAwaitingRoom = waiting;
            character.ScavengeReturnId = claim;
            try
            {
                save(character);
            }
            catch
            {
                character.PendingScavengeFinds = pending;
                character.PendingScavengeReturnSequence = sequence;
                character.ScavengeFindsAwaitingRoom = original;
                character.ScavengeReturnId = originalClaim;
                character.HeldScavengeReturns = originalHolds;
                throw;
            }
        }

        /// <summary>Lists quantities for a message, such as <c>3x Ruined Fiberp, 1x Ruby</c>, using the given names where there are any.</summary>
        public static string Describe(IReadOnlyDictionary<string, int> finds, IReadOnlyDictionary<string, string> names) =>
            string.Join(", ", finds.Select(find => $"{find.Value}x {(names != null && names.TryGetValue(find.Key, out var name) ? name : find.Key)}"));
    }
}
