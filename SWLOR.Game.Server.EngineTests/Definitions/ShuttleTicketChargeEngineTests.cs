using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.World;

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
                    purchased = GameServices.ShuttleTicket.TryPurchaseTicket(player, Origin, Destination, string.Empty, 0f);
                });
                ctx.Assert(purchased, "The ticket purchase succeeds");
                ctx.AssertEqual(fare, GameServices.ShuttleTicket.GetRide(passenger.Id)?.FarePaid ?? -1, "The saved ticket records the fare");
                await ctx.WaitUntilAsync(() => GetGold(player) != before, 5f, "the fare leaves the player's credits");
                ctx.AssertEqual(before - fare, GetGold(player), "Buying the ticket takes exactly the fare");

                var refunded = false;
                await ctx.ExecuteInCreatureContextAsync(GetModule(), () => refunded = GameServices.ShuttleTicket.RefundTicket(player));
                ctx.Assert(refunded, "The unboarded ticket is refunded");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(before, GetGold(player), "The refund returns the fare and no more");
                ctx.Assert(GameServices.ShuttleTicket.GetRide(passenger.Id) == null, "The refunded ticket is removed");
                ctx.SetResultDetail($"Fare {fare}: {before} -> {before - fare} after purchase -> {GetGold(player)} after refund.");
            }
            finally
            {
                if (GameServices.ShuttleTicket.GetRide(passenger.Id) != null)
                    await ctx.ExecuteInCreatureContextAsync(GetModule(), () => GameServices.ShuttleTicket.RefundTicket(player));
            }
        }
    }
}
