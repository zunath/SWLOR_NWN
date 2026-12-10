using System.Collections.Generic;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.TradeService;

namespace SWLOR.Game.Server.Entity
{
    public class PlayerShip: EntityBase
    {
        public PlayerShip()
        {
            PlayerHotBars = new Dictionary<string, string>();
            DroidCrew = new List<ShipDroidCrew>();
            DockedToShipId = string.Empty;
            DockedCrewPlayerIds = new List<string>();
            DockedDerelictId = string.Empty;
            Cargo = new Dictionary<CommodityType, CargoLot>();
            SealedFreight = new List<SealedFreightLot>();
            SaleId = string.Empty;
            SaleSellerPlayerId = string.Empty;
            TransferToPlayerId = string.Empty;
            TransferFromPlayerId = string.Empty;
            TransferReason = string.Empty;
            TransferPaymentId = string.Empty;
            PaymentIds = new Dictionary<string, string>();
            FittingAcknowledgements = new Dictionary<string, string>();
            LastHoldingCollectionId = string.Empty;
            LastTradeIds = new Dictionary<string, string>();
            PendingSaleTradeId = string.Empty;
            PendingHoldingDeliveryId = string.Empty;
            PendingHoldingDeliveryHoldingId = string.Empty;
            PendingCustomsSeizureShipIds = new List<string>();
        }

        [Indexed]
        public string OwnerPlayerId { get; set; }
        [Indexed]
        public string PropertyId { get; set; }
        public string SerializedItem { get; set; }
        public ShipStatus Status { get; set; }
        public Dictionary<string, string> PlayerHotBars { get; set; }

        /// <summary>
        /// The appearance of the Hull Design a starport Refit gave the ship (plan section 7), or 0 for its base model.
        /// Older records load 0.
        /// </summary>
        public int HullDesignAppearance { get; set; }

        /// <summary>Droids posted at the ship's crew stations (plan section 10). Older records load with none.</summary>
        public List<ShipDroidCrew> DroidCrew { get; set; }

        /// <summary>
        /// The Large or Capital player ship this ship is docked aboard (plan section 10, "Ship-to-ship docking"), or
        /// empty. Older records load empty.
        /// </summary>
        [Indexed]
        public string DockedToShipId { get; set; }

        /// <summary>
        /// The players who came aboard the host with this ship, the docking pilot first. They return to it when the
        /// host is destroyed. Older records load with none.
        /// </summary>
        public List<string> DockedCrewPlayerIds { get; set; }

        /// <summary>
        /// The derelict this ship is docked at while its party is aboard (plan section 28, the derelict's signature id),
        /// or empty. Derelicts live in memory, so a value left by a restart is cleared when read. Older records load empty.
        /// </summary>
        public string DockedDerelictId { get; set; }

        /// <summary>
        /// Commodity units in the ship's cargo bay (plan section 13), never items: they cannot enter an inventory, the
        /// bank, the market or contracts. Older records load empty.
        /// </summary>
        public Dictionary<CommodityType, CargoLot> Cargo { get; set; }

        /// <summary>
        /// Freight contracts' sealed loads aboard (plan section 13): they fill cargo volume and cannot be sold. Older
        /// records load with none.
        /// </summary>
        public List<SealedFreightLot> SealedFreight { get; set; }

        /// <summary>
        /// A market sale whose proceeds the seller is still owed (plan section 7), or empty. It is saved with the new
        /// owner, so a restart between the ownership change and the payout leaves the payout to make at the next
        /// module load. Older records load empty.
        /// </summary>
        public string SaleId { get; set; }

        /// <summary>The player owed <see cref="SaleProceeds"/> for <see cref="SaleId"/>.</summary>
        public string SaleSellerPlayerId { get; set; }

        /// <summary>The credits owed for <see cref="SaleId"/>, after the market tax.</summary>
        public int SaleProceeds { get; set; }

        /// <summary>
        /// The new owner of a transfer under way (a gift or a sale), or empty. Saved before the ship changes hands, so a
        /// restart part-way through the transfer finishes it at the next module load. Older records load empty.
        /// </summary>
        public string TransferToPlayerId { get; set; }

        /// <summary>The owner the ship is leaving in the transfer to <see cref="TransferToPlayerId"/>.</summary>
        public string TransferFromPlayerId { get; set; }

        /// <summary>Why the ship is changing owner, for the messages and log of the transfer to <see cref="TransferToPlayerId"/>.</summary>
        public string TransferReason { get; set; }

        /// <summary>
        /// The payment (<c>ShipTransferPayment</c>) that bought the transfer to <see cref="TransferToPlayerId"/>, or empty.
        /// Saved with the transfer intent, so the transfer the module load finishes still writes the payment's
        /// <see cref="ShipTransferReceipt"/>. Older records load empty.
        /// </summary>
        public string TransferPaymentId { get; set; }

        /// <summary>
        /// Each payer's last credit payment (<c>CreditPaymentMark</c>: a hull refit, repair or customs fine) whose change
        /// was saved on this ship: player id to payment id, saved with the change, so a login settling the payer's mark
        /// keeps it even when another player paid for a change on the ship since. Older records load empty.
        /// </summary>
        public Dictionary<string, string> PaymentIds { get; set; }

        /// <summary>
        /// Modules fitted to this ship whose <c>ShipModuleReceipt</c> may not be saved yet: module instance id to the fitter's
        /// player id, saved in the same write as the fitted module. Removing the module later leaves it, so the fitter's login
        /// still knows the fitting happened; it goes once the receipt is saved, or at that login. Older records load empty.
        /// </summary>
        public Dictionary<string, string> FittingAcknowledgements { get; set; }

        /// <summary>
        /// The last Planetary Holding collection loaded into the cargo bay, saved with the cargo, so a collection a
        /// restart left pending is not loaded twice. Older records load empty.
        /// </summary>
        public string LastHoldingCollectionId { get; set; }

        /// <summary>
        /// The last exchange trade each player applied to the cargo bay (player id to trade id), saved with the cargo, so
        /// a trade whose gold the character file holds but whose cargo change a restart interrupted is applied once at the
        /// next login (PendingTrade). Kept per player, so another player's later trade never makes an applied one look new.
        /// Older records load empty.
        /// </summary>
        public Dictionary<string, string> LastTradeIds { get; set; }

        /// <summary>
        /// The exchange sale whose proceeds are being saved in the owner's character file while its units are still in the
        /// bay, or empty. A restart leaves it set: nobody else can fly the ship and spill units that may already be paid for
        /// until the owner's next login settles the sale (Trade.ApplyPendingTrade). Older records load empty.
        /// </summary>
        public string PendingSaleTradeId { get; set; }

        /// <summary>
        /// A Planetary Holding delivery taken out of the cargo bay whose holding may not have saved it yet, or empty.
        /// It is saved with the cargo it came from, so a restart before the holding saves finishes the delivery at the
        /// next module load. Older records load empty.
        /// </summary>
        public string PendingHoldingDeliveryId { get; set; }

        /// <summary>The holding <see cref="PendingHoldingDeliveryId"/> goes to.</summary>
        public string PendingHoldingDeliveryHoldingId { get; set; }

        /// <summary>The good taken for <see cref="PendingHoldingDeliveryId"/>.</summary>
        public CommodityType PendingHoldingDeliveryCommodity { get; set; }

        /// <summary>The units taken for <see cref="PendingHoldingDeliveryId"/>.</summary>
        public int PendingHoldingDeliveryUnits { get; set; }

        /// <summary>
        /// The dock of a station jump under way, or null. It is saved with the Station Fuel the jump burned, so a restart
        /// before the ship moves finishes the jump at the next module load. Older records load null.
        /// </summary>
        public PropertyLocation PendingJumpDock { get; set; }

        /// <summary>The launch point in space of the jump to <see cref="PendingJumpDock"/>.</summary>
        public PropertyLocation PendingJumpSpace { get; set; }

        /// <summary>
        /// The ships docked aboard whose banned goods a kept customs fine still has to seize, or none. It is saved with
        /// the fine's payment id, so a restart before every docked ship is saved finishes the seizures at the next module
        /// load. Older records load null.
        /// </summary>
        public List<string> PendingCustomsSeizureShipIds { get; set; }

        /// <summary>The authority whose contraband list <see cref="PendingCustomsSeizureShipIds"/> are seized under.</summary>
        public TradeAuthority PendingCustomsAuthority { get; set; }
    }
}
