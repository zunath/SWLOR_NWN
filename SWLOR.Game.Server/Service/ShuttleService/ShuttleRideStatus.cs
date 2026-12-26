namespace SWLOR.Game.Server.Service.ShuttleService
{
    public enum ShuttleRideStatus
    {
        Invalid = 0,
        Ticketed = 1,
        InTransit = 2,
        PurchasePending = 3,
        RefundPending = 4,
        Cancelled = 5
    }
}
