using SWLOR.Game.Server.Domain.Character;
using System.Linq;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWScript.Enum;
using ObjectType = SWLOR.NWN.API.NWScript.Enum.ObjectType;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// Items players loot are recorded with who took them and where they came from; items scripts hand out are not loot.
    /// </summary>
    public static class LootAuditEngineTests
    {
        private const string LoggerName = "Loot";
        private const string SwordResref = "nw_wswss001";

        [EngineTest("Loot audit records corpse, ground, and loot table items and skips script-created items", Category = "Audit", TimeoutSeconds = 90f)]
        public static async Task LootAuditRecordsLootAndSkipsCreatedItems(EngineTestContext ctx)
        {
            using var looter = await PlayerAbilityFixture.CreateAsync(ctx);
            var playerId = GetObjectUUID(looter.Creature);

            // Items scripts create in a player's inventory (crafting, rewards, purchases) are not loot.
            var created = OBJECT_INVALID;
            await InContext(ctx, looter.Creature, () => created = CreateItemOnObject(SwordResref, looter.Creature));
            ctx.Assert(GetIsObjectValid(created), "the script-created sword exists");
            ctx.AssertEqual(0, AuditLogReader.FindLines(LoggerName, playerId).Count, "loot lines after a script created an item");

            // A loot table filling the player's inventory directly, as mining and scavenging do, is recorded once per item.
            var source = CreateObject(ObjectType.Placeable, "plc_invisobj", ctx.GetArenaLocation(4f, 0f));
            ctx.Assert(GetIsObjectValid(source), "the loot table source exists");
            ctx.Track(source);
            var sourceMarker = $"audit-source-{Guid.NewGuid():N}";
            SetName(source, sourceMarker);
            SetLocalString(source, "LOOT_TABLE_1", "STATION_MAIN,100,2");
            await InContext(ctx, looter.Creature, () => Loot.SpawnLoot(source, looter.Creature, "LOOT_TABLE_"));

            var granted = AuditLogReader.FindLines(LoggerName, sourceMarker);
            ctx.AssertEqual(2, granted.Count, "loot table lines for two rolls");
            ctx.Assert(granted.All(line => line.Contains($"PlayerId={playerId}") &&
                                           line.Contains(" received '") &&
                                           line.Contains($"from loot table 'STATION_MAIN' of Placeable '{sourceMarker}'")),
                $"Each loot table line names the player, the table, and its source: {string.Join(" || ", granted)}");
            ctx.AssertEqual(0, AuditLogReader.FindLines(LoggerName, playerId).Count(line => line.Contains(" took ")),
                "taken-item lines for items the loot table created in the inventory");

            // Taking an item out of a corpse names the creature it came from.
            var body = ctx.SpawnCreature("nw_rat001", 2f);
            var corpse = CreateObject(ObjectType.Placeable, "corpse", ctx.GetArenaLocation(1f, 0f));
            ctx.Assert(GetIsObjectValid(corpse), "the corpse exists");
            ctx.Track(corpse);
            SetLocalObject(corpse, LootService.CorpseBodyVariable, body);
            var corpseItem = OBJECT_INVALID;
            await InContext(ctx, corpse, () => corpseItem = CreateItemOnObject(SwordResref, corpse));
            ctx.Assert(GetIsObjectValid(corpseItem), "the sword is in the corpse");
            var corpseMarker = $"audit-corpse-{Guid.NewGuid():N}";
            SetName(corpseItem, corpseMarker);

            await ctx.ExecuteInCreatureContextAsync(looter.Creature, () => ActionTakeItem(corpseItem, corpse));
            await ctx.WaitUntilAsync(() => GetItemPossessor(corpseItem) == looter.Creature, 15f, "the looter to take the sword out of the corpse");
            await ctx.DelaySecondsAsync(0.5f); // the module acquire event runs after the move and must not add a second line

            var corpseLine = SingleLine(ctx, corpseMarker);
            AssertContains(ctx, corpseLine, $"PlayerId={playerId}", "the looter");
            AssertContains(ctx, corpseLine, $" took '{corpseMarker}' x1 (Resref={SwordResref}, Tag={GetTag(corpseItem)})", "the item");
            AssertContains(ctx, corpseLine, $"from the corpse of Creature '{GetName(body)}' (Tag={GetTag(body)}, Resref=nw_rat001)", "the dead creature");
            AssertContains(ctx, corpseLine, $"at {AuditDescription.DescribeArea(ctx.Arena)} (", "the area");

            // Picking an item up off the ground names where it lay.
            var groundSpot = ctx.GetArenaLocation(2f, 1f);
            var groundItem = OBJECT_INVALID;
            await InContext(ctx, looter.Creature, () => groundItem = CreateObject(ObjectType.Item, SwordResref, groundSpot));
            ctx.Assert(GetIsObjectValid(groundItem), "the sword lies on the ground");
            ctx.Track(groundItem);
            var groundMarker = $"audit-ground-{Guid.NewGuid():N}";
            SetName(groundItem, groundMarker);
            var groundPlace = AuditDescription.DescribePlace(groundItem);

            await ctx.ExecuteInCreatureContextAsync(looter.Creature, () => ActionPickUpItem(groundItem));
            await ctx.WaitUntilAsync(() => GetItemPossessor(groundItem) == looter.Creature, 15f, "the looter to pick the sword up");
            await ctx.DelaySecondsAsync(0.5f);

            var groundLine = SingleLine(ctx, groundMarker);
            AssertContains(ctx, groundLine, $" took '{groundMarker}' x1 (Resref={SwordResref}", "the item");
            AssertContains(ctx, groundLine, $"from the ground in {groundPlace}", "where the item lay");
        }

        // Staff on a player character (authorized by CD key) are covered in the client: engine fixtures have no CD key.
        [EngineTest("Loot audit records a DM taking an item from a player and skips players handing items to each other", Category = "Audit", TimeoutSeconds = 90f)]
        public static async Task LootAuditRecordsDMTakingFromAPlayer(EngineTestContext ctx)
        {
            using var owner = await PlayerAbilityFixture.CreateAsync(ctx);
            using var other = await PlayerAbilityFixture.CreateAsync(ctx, 2f);
            var traded = OBJECT_INVALID;
            var confiscated = OBJECT_INVALID;
            await InContext(ctx, owner.Creature, () =>
            {
                traded = CreateItemOnObject(SwordResref, owner.Creature);
                confiscated = CreateItemOnObject(SwordResref, owner.Creature);
            });
            ctx.Assert(GetIsObjectValid(traded) && GetIsObjectValid(confiscated), "the player carries both swords");
            var tradedMarker = $"audit-traded-{Guid.NewGuid():N}";
            var confiscatedMarker = $"audit-confiscated-{Guid.NewGuid():N}";
            SetName(traded, tradedMarker);
            SetName(confiscated, confiscatedMarker);

            // One player taking an item from another (a trade or a hand-over) is not loot. The module acquire event that
            // records inventory takes runs after the move, so give it time before the other player becomes a DM.
            await InContext(ctx, other.Creature, () => TakeFrom(other.Creature, owner.Creature, traded));
            ctx.AssertEqual(other.Creature, GetItemPossessor(traded), "the other player holds the handed-over sword");
            await ctx.DelaySecondsAsync(1f);
            ctx.AssertEqual(0, AuditLogReader.FindLines(LoggerName, tradedMarker).Count, "loot lines for a hand-over between players");

            // The same move by a DM is recorded with the player it was taken from.
            var restoreDM = PlayerListEngineTests.InstallNativeDM(ctx, other.Creature);
            try
            {
                await InContext(ctx, other.Creature, () => TakeFrom(other.Creature, owner.Creature, confiscated));
                ctx.AssertEqual(other.Creature, GetItemPossessor(confiscated), "the DM holds the confiscated sword");
                await ctx.WaitUntilAsync(() => AuditLogReader.FindLines(LoggerName, confiscatedMarker).Count > 0, 5f,
                    "the loot line for the confiscated sword");
                await ctx.DelaySecondsAsync(0.5f);

                var line = SingleLine(ctx, confiscatedMarker);
                AssertContains(ctx, line, $"DM '{GetName(other.Creature)}' (Account=", "the DM");
                AssertContains(ctx, line, $") on their DM avatar took '{confiscatedMarker}' x1 (Resref={SwordResref}", "the item");
                AssertContains(ctx, line, $"from the inventory of Player '{GetName(owner.Creature)}' (PlayerId={GetObjectUUID(owner.Creature)}",
                    "the player it was taken from");
                ctx.AssertEqual(0, AuditLogReader.FindLines(LoggerName, tradedMarker).Count, "loot lines for the earlier hand-over");
            }
            finally
            {
                restoreDM();
            }
        }

        /// <summary>
        /// Moves an item out of its holder's inventory into a creature's: the creature acquires it naming the holder as
        /// the possessor, which raises the module acquire event with the holder as the source, as a DM dragging an item
        /// out of a player's inventory window does.
        /// </summary>
        private static unsafe void TakeFrom(uint taker, uint holder, uint item)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var nativeItem = (void*)server.GetItemByGameObjectID(item).Pointer;
            server.GetCreatureByGameObjectID(taker).AcquireItem(&nativeItem, holder, OBJECT_INVALID, 0xFF, 0xFF, 0, 1);
        }

        private static async Task InContext(EngineTestContext ctx, uint creature, Action action)
        {
            await ctx.ExecuteInCreatureContextAsync(creature, action);
            await ctx.WaitFrameAsync();
        }

        private static string SingleLine(EngineTestContext ctx, string marker)
        {
            var lines = AuditLogReader.FindLines(LoggerName, marker);
            ctx.AssertEqual(1, lines.Count, $"loot audit lines containing {marker}");
            return lines[0];
        }

        private static void AssertContains(EngineTestContext ctx, string line, string expected, string what)
        {
            ctx.Assert(line.Contains(expected), $"The loot line should record {what} ('{expected}'): {line}");
        }
    }
}
