using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class PilotSpeedEngineTests
    {
        [EngineTest("A stance's movement speed reaches the ship at every hull speed and the HUD factor", Category = "Space", TimeoutSeconds = 30f)]
        public static async Task StanceMovementSpeedReachesTheShip(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;

            try
            {
                // Small, Medium, Large and Capital hulls fly at different speeds; the stance scales each the same.
                foreach (var shipSpeed in new[] { 1.3f, 1.0f, 0.8f, 0.6f })
                {
                    SetLocalFloat(player, Stat.ShipMovementSpeedVariable, shipSpeed);
                    Stat.ApplyCreatureMovementRate(player);
                    AssertClose(1.25f * shipSpeed, CreaturePlugin.GetMovementRateFactor(player), $"ship speed {shipSpeed} without a stance");
                    AssertClose(1.0f, Stat.GetPilotSpeedFactor(player), $"no pilot factor at ship speed {shipSpeed}");

                    StatusEffect.ApplyStatusEffect(player, player, typeof(SkirmisherStanceStatusEffect), 60f);
                    AssertClose(1.35f * shipSpeed, CreaturePlugin.GetMovementRateFactor(player), $"ship speed {shipSpeed} in Ace Stance");
                    AssertClose(1.35f / 1.25f, Stat.GetPilotSpeedFactor(player), $"Ace Stance pilot factor at ship speed {shipSpeed}");

                    StatusEffect.RemoveStatusEffect(player, typeof(SkirmisherStanceStatusEffect), false);
                    AssertClose(1.25f * shipSpeed, CreaturePlugin.GetMovementRateFactor(player), $"ship speed {shipSpeed} after the stance ends");
                }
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
