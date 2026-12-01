using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// Conversation responses run from the NUI conversation window's event, where OBJECT_SELF is the module.
    /// These tests run each credit payment in that context and check the credits actually leave the player.
    /// </summary>
    public static class ConversationCreditChargeEngineTests
    {
        [EngineTest("The take-credits conversation step charges the player from the conversation window", Category = "CreditCharge")]
        public static async Task TakeCreditsSnippetCharges(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx);
            var before = await FundAsync(ctx, player.Creature, 500);

            var succeeded = false;
            await RunAsModuleAsync(ctx, () => succeeded = GameServices.Snippet.ExecuteAction(player.Creature, "action-take-player-credits", new[] { "75" }));
            ctx.Assert(succeeded, "The take-credits step succeeds");
            await ctx.WaitUntilAsync(() => GetGold(player.Creature) != before, 5f, "the credits leave the player");
            ctx.AssertEqual(before - 75, GetGold(player.Creature), "The step takes exactly 75 credits");

            var refused = true;
            var current = GetGold(player.Creature);
            await RunAsModuleAsync(ctx, () => refused = !GameServices.Snippet.ExecuteAction(player.Creature, "action-take-player-credits", new[] { (current + 1).ToString() }));
            ctx.Assert(refused, "A cost above the player's credits is refused");
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(current, GetGold(player.Creature), "A refused step takes nothing");
            ctx.SetResultDetail($"{before} -> {before - 75} after a 75 credit step.");
        }

        [EngineTest("The paid heal conversation step charges the player from the conversation window", Category = "CreditCharge")]
        public static async Task PaidHealSnippetCharges(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx);
            var before = await FundAsync(ctx, player.Creature, 500);

            var succeeded = false;
            await RunAsModuleAsync(ctx, () => succeeded = GameServices.Snippet.ExecuteAction(player.Creature, "action-heal-player", new[] { "50" }));
            ctx.Assert(succeeded, "The paid heal succeeds");
            await ctx.WaitUntilAsync(() => GetGold(player.Creature) != before, 5f, "the heal's cost leaves the player");
            ctx.AssertEqual(before - 50, GetGold(player.Creature), "The heal takes exactly 50 credits");

            var current = GetGold(player.Creature);
            await RunAsModuleAsync(ctx, () => succeeded = GameServices.Snippet.ExecuteAction(player.Creature, "action-heal-player", Array.Empty<string>()));
            ctx.Assert(succeeded, "The free heal succeeds");
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(current, GetGold(player.Creature), "A heal without a cost takes nothing");
            ctx.SetResultDetail($"{before} -> {before - 50} after a 50 credit heal.");
        }

        [EngineTest("Scrubbing a retired disguise for credits charges the player from the Identity Broker conversation", Category = "CreditCharge")]
        public static async Task RetiredDisguiseScrubCharges(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx);
            var disguise = new PlayerDisguise
            {
                PlayerId = player.Id,
                PrivateName = "Credit Charge Test",
                Descriptor = "credit charge test",
                IsRetired = true,
                DateRetired = DateTime.UtcNow
            };
            GameServices.DB.Set(disguise);

            try
            {
                var before = await FundAsync(ctx, player.Creature, DisguiseService.WipeCreditCost + 1000);

                var result = DeleteRetiredDisguiseResult.NotFound;
                await RunAsModuleAsync(ctx, () =>
                    result = GameServices.Disguise.DeleteRetiredDisguise(player.Creature, disguise.Id, DisguisePaymentMethod.Credits));
                ctx.AssertEqual(DeleteRetiredDisguiseResult.Success, result, "The scrub succeeds");
                ctx.Assert(!GameServices.DB.Exists<PlayerDisguise>(disguise.Id), "The retired disguise is deleted");
                await ctx.WaitUntilAsync(() => GetGold(player.Creature) != before, 5f, "the scrub's cost leaves the player");
                ctx.AssertEqual(before - DisguiseService.WipeCreditCost, GetGold(player.Creature), "The scrub takes exactly its cost");
                ctx.SetResultDetail($"{before} -> {before - DisguiseService.WipeCreditCost} after the scrub.");
            }
            finally
            {
                if (GameServices.DB.Exists<PlayerDisguise>(disguise.Id))
                    GameServices.DB.Delete<PlayerDisguise>(disguise.Id);
            }
        }

        private static async Task<int> FundAsync(EngineTestContext ctx, uint player, int amount)
        {
            await ctx.ExecuteInCreatureContextAsync(player, () => GiveGoldToCreature(player, amount));
            await ctx.WaitFrameAsync();
            ctx.Assert(GetGold(player) >= amount, $"The player holds at least {amount} credits");
            return GetGold(player);
        }

        private static Task RunAsModuleAsync(EngineTestContext ctx, Action action) =>
            ctx.ExecuteInCreatureContextAsync(GetModule(), () =>
            {
                ctx.AssertEqual(GetModule(), OBJECT_SELF, "The payment runs with the module as OBJECT_SELF");
                action();
            });
    }
}
