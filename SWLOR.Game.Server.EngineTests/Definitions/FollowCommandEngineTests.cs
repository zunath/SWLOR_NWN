using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class FollowCommandEngineTests
    {
        private const float CaughtUpDistance = 2.5f;

        [EngineTest("/follow keeps following a target after catching up to it", Category = "FollowCommand", TimeoutSeconds = 60f)]
        public static async Task FollowKeepsFollowingAfterCatchingUp(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var follower = fixture.Creature;
            var target = ctx.SpawnCreature("civilian", 4f);
            await StartFollowing(ctx, follower, target);

            foreach (var (x, y) in new[] { (-4f, 3f), (3f, -3f), (0f, 5f) })
            {
                await ctx.WaitUntilAsync(() => GetDistanceBetween(follower, target) < CaughtUpDistance, 15f,
                    "the follower catches up to the target");
                // The old single move ended here; wait long enough that it would have been idle.
                await ctx.DelaySecondsAsync(1.5f);
                MoveTarget(ctx, target, x, y);
            }

            await ctx.WaitUntilAsync(() => GetDistanceBetween(follower, target) < CaughtUpDistance, 15f,
                "the follower is still following after several catch-ups");
        }

        [EngineTest("/follow ends when the follower's actions are cleared", Category = "FollowCommand", TimeoutSeconds = 45f)]
        public static async Task FollowEndsWhenActionsAreCleared(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var follower = fixture.Creature;
            var target = ctx.SpawnCreature("civilian", 4f);
            await StartFollowing(ctx, follower, target);
            await ctx.WaitUntilAsync(() => GetDistanceBetween(follower, target) < CaughtUpDistance, 15f,
                "the follower catches up to the target");

            AssignCommand(follower, () => ClearAllActions());
            await ctx.DelaySecondsAsync(0.5f);
            MoveTarget(ctx, target, -5f, 4f);
            await ctx.DelaySecondsAsync(3f);

            ctx.Assert(GetDistanceBetween(follower, target) > 4f, "a cleared follow stays where it stopped");
            ctx.AssertEqual(ActionType.Invalid, GetCurrentAction(follower), "no follow step remains queued");
        }

        [EngineTest("/follow ends without jumping when the target leaves the area", Category = "FollowCommand", TimeoutSeconds = 45f)]
        public static async Task FollowEndsWhenTargetLeavesArea(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var follower = fixture.Creature;
            var target = ctx.SpawnCreature("civilian", 4f);
            var otherArea = ctx.CreateInstancedArea(GetResRef(ctx.Arena));
            await StartFollowing(ctx, follower, target);
            await ctx.WaitUntilAsync(() => GetDistanceBetween(follower, target) < CaughtUpDistance, 15f,
                "the follower catches up to the target");
            // Let the catch-up move finish: a move toward a target that leaves the area never
            // ends in the engine, with or without /follow.
            await ctx.DelaySecondsAsync(1.5f);

            var arenaPosition = GetPositionFromLocation(ctx.GetArenaLocation());
            AssignCommand(target, () => ClearAllActions());
            AssignCommand(target, () => JumpToLocation(Location(otherArea, arenaPosition, 0f)));
            await ctx.WaitUntilAsync(() => GetArea(target) == otherArea, 10f, "the target reaches the other area");
            await ctx.WaitUntilAsync(() => GetCurrentAction(follower) == ActionType.Invalid, 5f,
                "the follow ends once the target is gone");

            ctx.AssertEqual(ctx.Arena, GetArea(follower), "the follower stays in its own area");
        }

        private static async Task StartFollowing(EngineTestContext ctx, uint follower, uint target)
        {
            SetAILevel(target, AILevel.VeryLow);
            var command = new CharacterChatCommand().BuildChatCommands()["follow"];
            await ctx.ExecuteInCreatureContextAsync(follower, () => command.DoAction(follower, target, null));
        }

        private static void MoveTarget(EngineTestContext ctx, uint target, float x, float y)
        {
            var destination = ctx.GetArenaLocation(x, y);
            AssignCommand(target, () => ClearAllActions());
            AssignCommand(target, () => JumpToLocation(destination));
        }
    }
}
