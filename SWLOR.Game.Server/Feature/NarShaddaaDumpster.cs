using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.LootService;
using SWLOR.Game.Server.Service.QuestService;
using SWLOR.Game.Server.Service.ScavengeService;

namespace SWLOR.Game.Server.Feature
{
    public static class NarShaddaaDumpster
    {
        public const string LootTableName = "NARSHADDAA_SCAVENGERS";

        public static bool IsSewerDumpster(string areaResref, string tag) =>
            areaResref == "pw_ar_undrnasha" && tag is "ns_dumpster_01" or "ns_dumpster_02" or "ns_dumpster_03";

        [NWNEventHandler(ScriptName.OnNarShaddaaDumpsterUsed)]
        public static void OnUsed()
        {
            var player = GetLastUsedBy();
            if (!GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player) || GetIsDead(player))
                return;

            var dumpster = OBJECT_SELF;
            var area = GetArea(dumpster);
            var tag = GetTag(dumpster);
            if (!IsSewerDumpster(GetResRef(area), tag) || GetArea(player) != area ||
                GetDistanceBetween(player, dumpster) > ScavengeLifecycle.MaxDistance)
                return;

            if (GetIsInCombat(player))
            {
                PlayerFeedback.SendWarningToPlayer(player, "DUMPSTER_COMBAT", "You can't search a dumpster during combat.");
                return;
            }

            var character = DB.Get<Player>(GetObjectUUID(player));
            if (character == null)
                return;

            var (retryAfter, find) = Search(character, tag, DateTime.UtcNow,
                Loot.GetLootTableByName(LootTableName), ServiceMinigameRandom.Instance);
            if (retryAfter > TimeSpan.Zero)
            {
                var wait = Time.GetTimeLongIntervals(TimeSpan.FromSeconds(Math.Ceiling(retryAfter.TotalSeconds)), false);
                PlayerFeedback.SendWarningToPlayer(player, tag, $"You've searched this dumpster. Try again in {wait}.");
                return;
            }

            // Save the search before awarding anything, even when the bin was empty.
            DB.Set(character);
            var result = find == null ? "You turn up nothing but soggy wrappers." : Deliver(player, dumpster, character, find);
            FloatingTextStringOnCreature(result, player, false);
        }

        public static (TimeSpan RetryAfter, ScavengeFind Find) Search(
            Player character, string tag, DateTime now, LootTable table, IMinigameRandom random)
        {
            var remaining = QuestEncounter.GetCooldownRemaining(character, tag, now);
            if (remaining > TimeSpan.Zero)
                return (remaining, null);

            character.EncounterCooldowns ??= new Dictionary<string, DateTime>();
            character.EncounterCooldowns[tag] = now.AddHours(1);
            var attempt = ScavengeQuickSearch.Resolve(random, hardLookLevel: 0, deltaXp: 0);
            var find = attempt.Successes == 0 ? null : ScavengeLoot.Roll(table, 0, 0, false, random);
            return (TimeSpan.Zero, find);
        }

        private static string Deliver(uint player, uint dumpster, Player character, ScavengeFind find)
        {
            var credits = find.Resref == ScavengeLoot.GoldResref;
            var before = credits ? GetGold(player) : NwnQuickCraftWorld.CountComponent(player, find.Resref);
            var item = OBJECT_INVALID;
            if (credits)
                GiveGoldToCreature(player, find.Quantity);
            else
                item = CreateItemOnObject(find.Resref, player, find.Quantity);

            // A stack merge can invalidate the new item. A full pack can leave it on the ground.
            if (GetIsObjectValid(item) && GetItemPossessor(item) != player)
                DestroyObject(item);

            var after = credits ? GetGold(player) : NwnQuickCraftWorld.CountComponent(player, find.Resref);
            var received = Math.Clamp(after - before, 0, find.Quantity);
            if (received > 0)
            {
                if (!credits && !GetIsObjectValid(item))
                    item = GetItemPossessedBy(player, find.Resref);

                LootAudit.RecordLootTableItem(dumpster, player, LootTableName, item, find.Resref, received);
            }

            if (received < find.Quantity)
            {
                var waiting = character.ScavengeFindsAwaitingRoom ??= new Dictionary<string, int>();
                waiting[find.Resref] = waiting.GetValueOrDefault(find.Resref) + find.Quantity - received;
                DB.Set(character);
                return "Your find is saved. Make room and open a scavenge site or log in again to collect it.";
            }

            if (credits)
                return received == 1 ? "You find 1 credit." : $"You find {received} credits.";

            return $"You salvage {Cache.GetItemNameByResref(find.Resref)}.";
        }
    }
}
