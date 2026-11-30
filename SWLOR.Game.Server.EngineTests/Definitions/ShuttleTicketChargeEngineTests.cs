using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.ShuttleService;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class ShuttleTicketChargeEngineTests
    {
        private const PlanetType Origin = PlanetType.Viscara;
        private const PlanetType Destination = PlanetType.MonCala;

        [EngineTest("A flight ticket bought from the terminal's conversation window charges the fare, and a refund returns only that fare", Category = "ShuttleTicket")]
        public static async Task TicketChargesFareFromConversationContext(EngineTestContext ctx)
        {
            using var passenger = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = passenger.Creature;
            var fare = GalaxyMap.GetFare(Origin, Destination);
            ctx.Assert(fare > 0, $"The {Origin} to {Destination} fare is positive; was {fare}");

            try
            {
                await ctx.ExecuteInCreatureContextAsync(player, () => GiveGoldToCreature(player, fare * 3));
                await ctx.WaitFrameAsync();
                var before = GetGold(player);

                // Conversation responses run from the NUI conversation window's event, where OBJECT_SELF is the module.
                var purchased = false;
                await ctx.ExecuteInCreatureContextAsync(GetModule(), () =>
                {
                    ctx.AssertEqual(GetModule(), OBJECT_SELF, "The purchase runs with the module as OBJECT_SELF");
                    purchased = Shuttle.TryPurchaseTicket(player, Origin, Destination, string.Empty, 0f);
                });
                ctx.Assert(purchased, "The ticket purchase succeeds");
                ctx.AssertEqual(fare, Shuttle.GetRide(passenger.Id)?.FarePaid ?? -1, "The saved ticket records the fare");
                await ctx.WaitUntilAsync(() => GetGold(player) != before, 5f, "the fare leaves the player's credits");
                ctx.AssertEqual(before - fare, GetGold(player), "Buying the ticket takes exactly the fare");

                var refunded = false;
                await ctx.ExecuteInCreatureContextAsync(GetModule(), () => refunded = Shuttle.RefundTicket(player));
                ctx.Assert(refunded, "The unboarded ticket is refunded");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(before, GetGold(player), "The refund returns the fare and no more");
                ctx.Assert(Shuttle.GetRide(passenger.Id) == null, "The refunded ticket is removed");
                ctx.SetResultDetail($"Fare {fare}: {before} -> {before - fare} after purchase -> {GetGold(player)} after refund.");
            }
            finally
            {
                if (Shuttle.GetRide(passenger.Id) != null)
                    await ctx.ExecuteInCreatureContextAsync(GetModule(), () => Shuttle.RefundTicket(player));
            }
        }

        [EngineTest("Migration 32 clears the unpaid fare on saved shuttle tickets so a refund pays nothing", Category = "ShuttleTicket")]
        public static async Task MigrationClearsUnpaidTicketFares(EngineTestContext ctx)
        {
            using var passenger = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = passenger.Creature;
            var ticket = new ShuttleRide(passenger.Id)
            {
                Status = ShuttleRideStatus.Ticketed, Origin = Origin, Destination = Destination, FarePaid = 245, TaxPaid = 12
            };
            var inFlight = new ShuttleRide(Guid.NewGuid().ToString())
            {
                Status = ShuttleRideStatus.InTransit, Origin = Origin, Destination = Destination, FarePaid = 245, TaxPaid = 12,
                FlightId = "migration-test-flight", DepartureUtc = DateTime.UtcNow.AddMinutes(-1), ArrivalUtc = DateTime.UtcNow.AddMinutes(4)
            };
            DB.Set(ticket);
            DB.Set(inFlight);

            try
            {
                for (var run = 1; run <= 2; run++)
                {
                    new _32_NextReleaseServerMigration().Migrate();
                    var saved = DB.Get<ShuttleRide>(ticket.Id);
                    ctx.AssertEqual(ShuttleRideStatus.Ticketed, saved.Status, $"run {run}: the ticket stays valid");
                    ctx.AssertEqual(Destination, saved.Destination, $"run {run}: the ticket keeps its route");
                    ctx.AssertEqual(0, saved.FarePaid, $"run {run}: the unpaid fare is cleared");
                    ctx.AssertEqual(0, saved.TaxPaid, $"run {run}: the unpaid tax is cleared");
                    var flying = DB.Get<ShuttleRide>(inFlight.Id);
                    ctx.AssertEqual(245, flying.FarePaid, $"run {run}: a ride in the air keeps its record");
                    ctx.AssertEqual(ShuttleRideStatus.InTransit, flying.Status, $"run {run}: a ride in the air stays in the air");
                }

                var before = GetGold(player);
                var refunded = false;
                await ctx.ExecuteInCreatureContextAsync(GetModule(), () => refunded = Shuttle.RefundTicket(player));
                ctx.Assert(refunded, "The migrated ticket can still be refunded");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(before, GetGold(player), "Refunding the migrated ticket pays nothing");
                ctx.Assert(!DB.Exists<ShuttleRide>(ticket.Id), "The refunded ticket is removed");
            }
            finally
            {
                foreach (var ride in new[] { ticket, inFlight })
                {
                    if (DB.Exists<ShuttleRide>(ride.Id))
                        DB.Delete<ShuttleRide>(ride.Id);
                }
            }
        }
    }
}
