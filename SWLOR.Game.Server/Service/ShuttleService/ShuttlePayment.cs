using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.ShuttleService
{
    /// <summary>
    /// Persist the intent before moving credits. A pending ride cannot board. After interruption,
    /// reconcile the receipt against the intent without repeating either credit operation.
    /// </summary>
    public static class ShuttlePayment
    {
        private static string Token(ShuttleRide ride) => $"{ride.Id}:{(int)ride.Status}";

        public static void Start(ShuttleRide ride, Action<ShuttleRide> store, Func<int> balance, Action<int> setBalance)
        {
            var purchase = ride.Status == ShuttleRideStatus.Invalid;
            if (!purchase && ride.Status != ShuttleRideStatus.Ticketed)
                throw new InvalidOperationException("Only new or unboarded tickets can change hands.");

            var before = balance();
            var change = purchase ? -checked(ride.FarePaid + ride.TaxPaid) : ride.FarePaid;
            var expected = checked(before + change);
            if (expected < 0 || ride.FarePaid < 0 || ride.TaxPaid < 0)
                throw new InvalidOperationException("Invalid shuttle payment.");

            ride.Status = purchase ? ShuttleRideStatus.PurchasePending : ShuttleRideStatus.RefundPending;
            store(ride);
            try
            {
                setBalance(expected);
            }
            finally
            {
                // A handler may throw after the engine has already changed the balance.
                if (balance() == expected)
                    ShuttleReceipt.Record(ride.PlayerId, Token(ride));
            }

            if (ShuttleReceipt.ForExport(ride.PlayerId) != Token(ride))
                throw new InvalidOperationException("The shuttle credit transfer did not complete.");
        }

        public static bool HasBooking(ShuttleRide ride) =>
            ride?.Status is ShuttleRideStatus.Ticketed or ShuttleRideStatus.InTransit;

        public static void DepositTax(ShuttleRide ride, WorldProperty city, Func<string, bool> purchasePending,
            Action<WorldProperty> storeCity)
        {
            var receipts = city.PendingShuttleTaxReceipts ??= new();
            receipts.RemoveWhere(id => id != ride.Id && !purchasePending(id));
            if (!receipts.Contains(ride.Id))
            {
                city.Treasury = checked(city.Treasury + ride.TaxPaid);
                receipts.Add(ride.Id);
            }

            // A failed write may have left this object in the frame cache. Persist even on a retry.
            storeCity(city);
        }

        public static void Settle(ShuttleRide ride, Action saveCharacter, Action<ShuttleRide> store,
            Action<ShuttleRide> depositTax = null)
        {
            if (ride.Status is not (ShuttleRideStatus.PurchasePending or ShuttleRideStatus.RefundPending))
                return;

            var paid = ShuttleReceipt.ForExport(ride.PlayerId) == Token(ride);
            if (paid && !ShuttleReceipt.FromFile(ride.PlayerId))
                saveCharacter();

            if (paid && ride.Status == ShuttleRideStatus.PurchasePending &&
                ride.TaxPaid > 0 && !string.IsNullOrWhiteSpace(ride.CityPropertyId))
            {
                ArgumentNullException.ThrowIfNull(depositTax);
                depositTax(ride);
            }

            // Without a matching receipt the previous character balance survived. Undo the
            // intent only. Never infer payment from a balance that may have changed elsewhere.
            var keepTicket = (ride.Status == ShuttleRideStatus.PurchasePending) == paid;
            ride.Status = keepTicket ? ShuttleRideStatus.Ticketed : ShuttleRideStatus.Cancelled;
            store(ride);
            ShuttleReceipt.Clear(ride.PlayerId);
        }
    }
}
