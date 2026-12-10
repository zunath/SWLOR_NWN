using SWLOR.Game.Server.Domain.Character;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// Staff chat commands are recorded with who ran them, through which character, where they stood, and what they targeted.
    /// </summary>
    public static class ChatCommandAuditEngineTests
    {
        private const string LoggerName = "ChatCommand";

        [EngineTest("Staff chat command audit names the user's character, area, and creature target", Category = "Audit", TimeoutSeconds = 60f)]
        public static async Task ChatCommandAuditRecordsUserAreaAndCreatureTarget(EngineTestContext ctx)
        {
            using var user = await PlayerAbilityFixture.CreateAsync(ctx);
            var target = ctx.SpawnCreature("nw_rat001", 3f);
            var marker = $"audit-{Guid.NewGuid():N}";
            SetName(target, marker);

            ChatCommandAudit.Write("kill", new[] { marker }, AuthorizationLevel.DM, user.Creature, target, GetLocation(target));

            var line = SingleLine(ctx, marker);
            AssertContains(ctx, line, $"/kill {marker} | User: ", "the command as typed");
            AssertContains(ctx, line, $"PlayerId={GetObjectUUID(user.Creature)}", "the user's character");
            AssertContains(ctx, line, "on their player character", "that the user acted on a player character");
            AssertContains(ctx, line, "| Authorization: DM |", "the user's authorization");
            AssertContains(ctx, line, $"| User location: {AuditDescription.DescribeArea(ctx.Arena)} (", "the user's area");
            AssertContains(ctx, line, $"| Target: Creature '{marker}' (Tag={GetTag(target)}, Resref=nw_rat001)", "the target creature");
            AssertContains(ctx, line, $"[HP {GetCurrentHitPoints(target)}/{GetMaxHitPoints(target)}]", "the target's hit points");
            ctx.Assert(!line.Contains("Target location"), $"An object target's position is in its description already: {line}");
        }

        [EngineTest("Staff chat command audit records a ground click and a command without a target", Category = "Audit", TimeoutSeconds = 60f)]
        public static async Task ChatCommandAuditRecordsGroundClickAndNoTarget(EngineTestContext ctx)
        {
            using var user = await PlayerAbilityFixture.CreateAsync(ctx);
            var groundMarker = $"audit-{Guid.NewGuid():N}";
            var spot = ctx.GetArenaLocation(5f, 0f);

            ChatCommandAudit.Write("tpto", new[] { groundMarker }, AuthorizationLevel.Admin, user.Creature, ctx.Arena, spot);

            var ground = SingleLine(ctx, groundMarker);
            AssertContains(ctx, ground, "| Authorization: Admin |", "the user's authorization");
            AssertContains(ctx, ground, $"| Target: Area {AuditDescription.DescribeArea(ctx.Arena)}", "the clicked area");
            AssertContains(ctx, ground, $"| Target location: {AuditDescription.DescribeLocation(spot)}", "the clicked spot");

            var noTargetMarker = $"audit-{Guid.NewGuid():N}";
            ChatCommandAudit.Write("spawngold", new[] { "5000", noTargetMarker }, AuthorizationLevel.DM, user.Creature, OBJECT_INVALID, new Location(IntPtr.Zero));

            var noTarget = SingleLine(ctx, noTargetMarker);
            AssertContains(ctx, noTarget, $"/spawngold 5000 {noTargetMarker} | User: ", "the command and its arguments");
            AssertContains(ctx, noTarget, "| Target: none", "that the command had no target");
            ctx.Assert(!noTarget.Contains("Target location"), $"A command without a target has no target location: {noTarget}");

            // The same user on a DM avatar is named as a DM acting through the avatar.
            var restoreDM = PlayerListEngineTests.InstallNativeDM(ctx, user.Creature);
            var dmMarker = $"audit-{Guid.NewGuid():N}";
            try
            {
                ChatCommandAudit.Write("rez", new[] { dmMarker }, AuthorizationLevel.DM, user.Creature, user.Creature, GetLocation(user.Creature));
            }
            finally
            {
                restoreDM();
            }

            var dmLine = SingleLine(ctx, dmMarker);
            AssertContains(ctx, dmLine, $"| User: DM '{GetName(user.Creature)}' (Account=", "the DM");
            AssertContains(ctx, dmLine, ") on their DM avatar |", "that the DM acted on their DM avatar");
            AssertContains(ctx, dmLine, $"| Target: DM '{GetName(user.Creature)}' (Account=", "the DM avatar as the target");
        }

        private static string SingleLine(EngineTestContext ctx, string marker)
        {
            var lines = AuditLogReader.FindLines(LoggerName, marker);
            ctx.AssertEqual(1, lines.Count, $"chat command audit lines containing {marker}");
            return lines[0];
        }

        private static void AssertContains(EngineTestContext ctx, string line, string expected, string what)
        {
            ctx.Assert(line.Contains(expected), $"The audit line should record {what} ('{expected}'): {line}");
        }
    }
}
