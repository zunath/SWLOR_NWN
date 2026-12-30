using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.PerkService;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// Caches that outlive a server frame must still return what Redis holds and must not keep
    /// unsaved changes.
    /// </summary>
    public static class PlayerDataCacheEngineTests
    {
        [EngineTest("Player records read across frames return fresh instances without unsaved changes", Category = "PlayerDataCache", TimeoutSeconds = 30f)]
        public static async Task PlayerRecordsStayFresh(EngineTestContext ctx)
        {
            var id = Guid.NewGuid().ToString();
            try
            {
                DB.Set(new Player(id) { Name = "Saved" });
                await ctx.WaitFrameAsync();

                var first = DB.Get<Player>(id);
                ctx.AssertEqual("Saved", first.Name, "Record read in a later frame");
                first.Name = "Unsaved";
                await ctx.WaitFrameAsync();

                var second = DB.Get<Player>(id);
                ctx.Assert(!ReferenceEquals(first, second), "Each frame gets its own instance.");
                ctx.AssertEqual("Saved", second.Name, "Unsaved change is discarded at the end of the frame");

                second.Name = "Saved again";
                DB.Set(second);
                await ctx.WaitFrameAsync();
                ctx.AssertEqual("Saved again", DB.Get<Player>(id).Name, "Record read after a save");

                DB.Delete<Player>(id);
                await ctx.WaitFrameAsync();
                ctx.Assert(DB.Get<Player>(id) == null, "Deleted record is not returned.");
            }
            finally
            {
                DB.Delete<Player>(id);
            }
        }

        [EngineTest("Perk levels kept across frames follow every write and never keep unsaved changes", Category = "PlayerDataCache", TimeoutSeconds = 45f)]
        public static async Task PerkLevelsFollowWrites(EngineTestContext ctx)
        {
            const PerkType Perk = PerkType.Tame;
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            int Level() => Service.Perk.GetPerkLevel(fixture.Creature, Perk);
            async Task AssertLaterFramesAsync(int expected, string label)
            {
                // The first lookup may build the kept levels; the second one, a frame later, must read them.
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(expected, Level(), $"{label}: next frame");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(expected, Level(), $"{label}: two frames later");
            }

            void Save(int level)
            {
                var record = DB.Get<Player>(fixture.Id);
                record.Perks[Perk] = level;
                DB.Set(record);
            }

            Save(2);
            ctx.AssertEqual(2, Level(), "Saved level: same frame");
            await AssertLaterFramesAsync(2, "Saved level");

            await ctx.WaitFrameAsync();
            Level();
            ctx.Assert(!IsLoaded(fixture.Id), "A perk lookup with kept levels does not load the player record.");

            await ctx.WaitFrameAsync();
            DB.Get<Player>(fixture.Id).Perks[Perk] = 5;
            ctx.AssertEqual(5, Level(), "Unsaved level: same frame");
            await AssertLaterFramesAsync(2, "Unsaved level is discarded");

            Save(3);
            ctx.AssertEqual(3, Level(), "Set over kept levels: same frame");
            await AssertLaterFramesAsync(3, "Set over kept levels");

            // The first lookup of a frame loads the record it copies, so an unsaved change to that same record must not reach the copy.
            Save(3);
            await ctx.WaitFrameAsync();
            Level();
            DB.Get<Player>(fixture.Id).Perks[Perk] = 5;
            await AssertLaterFramesAsync(3, "Unsaved change to the record the kept levels were copied from");

            // Levels are kept and the record is loaded with a different unsaved level when the partial write lands.
            var perks = DB.Get<Player>(fixture.Id).Perks;
            perks[Perk] = 4;
            var json = JsonConvert.SerializeObject(perks);
            perks[Perk] = 1;
            SetPlayerPerksOnly(fixture.Id, json);
            ctx.AssertEqual(4, Level(), "Partial write over kept levels: same frame");
            await AssertLaterFramesAsync(4, "Partial write over kept levels");

            var saved = DB.Get<Player>(fixture.Id);
            DB.Delete<Player>(fixture.Id);
            try
            {
                ctx.AssertEqual(0, Level(), "Deleted record: same frame");
                await AssertLaterFramesAsync(0, "Deleted record");
            }
            finally
            {
                DB.Set(saved);
            }
        }

        private static bool IsLoaded(string playerId)
        {
            var arguments = new object[] { playerId, null };
            return (bool)DatabaseMethod("TryGetLoaded").MakeGenericMethod(typeof(Player)).Invoke(null, arguments);
        }

        private static void SetPlayerPerksOnly(string playerId, string json) =>
            DatabaseMethod("SetUnindexedJsonProperty").MakeGenericMethod(typeof(Player))
                .Invoke(null, new object[] { playerId, nameof(Player.Perks), json });

        private static MethodInfo DatabaseMethod(string name) =>
            typeof(DB).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);

        [EngineTest("Known names read across frames follow saves and direct deletes", Category = "PlayerDataCache", TimeoutSeconds = 45f)]
        public static async Task KnownNamesFollowWrites(EngineTestContext ctx)
        {
            using var observer = await PlayerAbilityFixture.CreateAsync(ctx);
            using var target = await PlayerAbilityFixture.CreateAsync(ctx, 3f);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(observer.Creature, () =>
                    PlayerName.SetKnownName(observer.Creature, target.Creature, "Tessar"));
                await ctx.WaitFrameAsync();
                await ctx.WaitFrameAsync();

                ctx.Assert(PlayerName.TryGetKnownName(observer.Creature, target.Creature, out var knownName),
                    "Known name is found in a later frame.");
                ctx.AssertEqual("Tessar", knownName, "Known name read in a later frame");

                foreach (var record in DB.Search(new DBQuery<PlayerKnownName>()
                             .AddFieldSearch(nameof(PlayerKnownName.ObserverPlayerId), observer.Id, false)).ToList())
                    DB.Delete<PlayerKnownName>(record.Id);
                await ctx.WaitFrameAsync();

                ctx.Assert(!PlayerName.TryGetKnownName(observer.Creature, target.Creature, out _),
                    "A deleted known name is not served from the cache.");
            }
            finally
            {
                foreach (var record in DB.Search(new DBQuery<PlayerKnownName>()
                             .AddFieldSearch(nameof(PlayerKnownName.ObserverPlayerId), observer.Id, false)).ToList())
                    DB.Delete<PlayerKnownName>(record.Id);
            }
        }
    }
}
