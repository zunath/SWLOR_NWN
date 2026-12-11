using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class PilotSpeedEngineTests
    {
        [EngineTest("A stance's movement speed reaches the ship at every hull speed, past the engine's 1.5 cap, and the HUD speed", Category = "Space", TimeoutSeconds = 30f)]
        public static async Task StanceMovementSpeedReachesTheShip(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;

            try
            {
                // Small, Medium, Large and Capital hulls fly at different speeds; the stance scales each the same, even
                // on the fastest hulls, whose factor passes the engine's usual cap of 1.5.
                foreach (var shipSpeed in new[] { 1.5f, 1.3f, 1.0f, 0.8f, 0.6f })
                {
                    SetLocalFloat(player, Stat.ShipMovementSpeedVariable, shipSpeed);
                    Stat.ApplyCreatureMovementRate(player);
                    AssertClose(1.25f * shipSpeed, CreaturePlugin.GetMovementRateFactor(player), $"ship speed {shipSpeed} without a stance");
                    AssertClose(shipSpeed, (float)Stat.GetPilotShipSpeed(player, shipSpeed), $"HUD speed at ship speed {shipSpeed}");

                    StatusEffect.ApplyStatusEffect(player, player, typeof(SkirmisherStanceStatusEffect), 60f);
                    AssertClose(1.35f * shipSpeed, CreaturePlugin.GetMovementRateFactor(player), $"ship speed {shipSpeed} in Ace Stance");
                    AssertClose(1.35f / 1.25f * shipSpeed, (float)Stat.GetPilotShipSpeed(player, shipSpeed), $"Ace Stance HUD speed at ship speed {shipSpeed}");

                    // Removing a status effect reapplies the movement rate a moment later.
                    StatusEffect.RemoveStatusEffect(player, typeof(SkirmisherStanceStatusEffect), false);
                    await ctx.DelaySecondsAsync(0.5f);
                    AssertClose(1.25f * shipSpeed, CreaturePlugin.GetMovementRateFactor(player), $"ship speed {shipSpeed} after the stance ends");
                }

                // Leaving space (landing, death or logging in) deletes the ship speed, and the pilot's cap comes off.
                DeleteLocalFloat(player, Stat.ShipMovementSpeedVariable);
                Stat.ApplyCreatureMovementRate(player);
                AssertClose(0f, CreaturePlugin.GetMovementRateFactorCap(player), "cap after leaving space");
                AssertClose(1.25f, CreaturePlugin.GetMovementRateFactor(player), "factor after leaving space");
                CreaturePlugin.SetMovementRateFactor(player, 2f);
                AssertClose(1.5f, CreaturePlugin.GetMovementRateFactor(player), "engine cap on the ground");
            }
            finally
            {
                StatusEffect.RemoveStatusEffect(player, typeof(SkirmisherStanceStatusEffect), false);
                DeleteLocalFloat(player, Stat.ShipMovementSpeedVariable);
                Stat.ApplyCreatureMovementRate(player);
            }

            void AssertClose(float expected, float actual, string label) =>
                ctx.Assert(Math.Abs(expected - actual) < 0.001f, $"{label}: expected {expected}, got {actual}");
        }
    }
}
