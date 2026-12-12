using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NReJSON;
using StackExchange.Redis;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.EngineTests.Framework;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class WalkmeshStorageEngineTests
    {
        private const string Category = "WalkmeshStorage";

        [EngineTest("Baked walkmesh points are stored one record per area", Category = Category, TimeoutSeconds = 120f)]
        public static Task StoresEachAreaInItsOwnRecord(EngineTestContext ctx)
        {
            var cacheJson = DB.GetRawJson<ModuleCache>(ModuleCache.RecordId);
            var cache = JsonConvert.DeserializeObject<ModuleCache>(cacheJson);
            ctx.Assert(!cacheJson.Contains("WalkmeshesByArea") && !cacheJson.Contains("PlaceableSpawnPointsByArea"),
                "the module cache record holds no area points");
            ctx.Assert(cacheJson.Length < 64 * 1024, $"the module cache record stays small ({cacheJson.Length} bytes)");
            ctx.AssertEqual(Walkmesh.BakeVersion, cache.WalkmeshBakeVersion, "stored bake version");

            var inMemory = InMemoryWalkmeshes();
            ctx.Assert(inMemory.Count > 0, "the server baked or loaded area walkmeshes");
            ctx.Assert(cache.WalkmeshAreaResrefs.OrderBy(resref => resref).SequenceEqual(inMemory.Keys.OrderBy(resref => resref)),
                "the cache lists exactly the areas held in memory");

            var areasWithPoints = 0;
            foreach (var (resref, points) in inMemory)
            {
                var record = DB.Get<AreaWalkmesh>(resref);
                if (record == null)
                {
                    ctx.Fail($"{resref} has no stored walkmesh record");
                    continue;
                }

                if (record.WalkPoints.Count != points.Count)
                    ctx.Fail($"{resref} stored {record.WalkPoints.Count} points, memory holds {points.Count}");
                if (points.Count > 0)
                    areasWithPoints++;
            }

            ctx.Assert(areasWithPoints > 0, "some areas have walkable points");
            return Task.CompletedTask;
        }

        [EngineTest("Startup reads single cache fields and bakes an older cache again", Category = Category, TimeoutSeconds = 120f)]
        public static Task ReadsSingleFieldsAndRejectsOlderCache(EngineTestContext ctx)
        {
            ctx.Assert(TryGetProperty<int>(ModuleCache.RecordId, nameof(ModuleCache.LastModuleMTime), out var mtime) &&
                       mtime == SWLOR.NWN.API.NWNX.UtilPlugin.GetModuleMTime(),
                "the stored module time matches the module file");
            ctx.Assert(!TryGetProperty<int>("walkmesh-engine-test-missing", nameof(ModuleCache.LastModuleMTime), out _),
                "a missing record reads as absent");

            ctx.Assert(TryReadStored(out var stored), "the current cache loads area by area");
            ctx.AssertEqual(InMemoryWalkmeshes().Count, stored.Count, "areas loaded from the stored records");

            var key = $"{nameof(ModuleCache)}:{ModuleCache.RecordId}";
            var database = Multiplexer().GetDatabase();
            var original = DB.GetRawJson<ModuleCache>(ModuleCache.RecordId);
            try
            {
                // The shape older builds stored: every area's points inside the one record.
                var legacy = JsonConvert.SerializeObject(new
                {
                    Id = ModuleCache.RecordId,
                    EntityType = nameof(ModuleCache),
                    LastModuleMTime = mtime,
                    WalkmeshesByArea = new Dictionary<string, List<Vector3>> { ["veles_sewers"] = new() { new(2f, 4f, 0f) } },
                    PlaceableSpawnPointsByArea = new Dictionary<string, List<Vector3>>(),
                    WalkmeshBakeVersion = 2,
                });
                database.JsonSet(key, legacy);

                ctx.Assert(TryGetProperty<int>(ModuleCache.RecordId, nameof(ModuleCache.LastModuleMTime), out var legacyMTime) &&
                           legacyMTime == mtime, "the module time reads from an older record");
                ctx.Assert(!TryReadStored(out _), "an older record is baked again instead of loaded");
            }
            finally
            {
                database.JsonSet(key, original);
            }

            ctx.Assert(TryReadStored(out _), "the restored cache loads again");

            try
            {
                // A bake clears the stored version first, so one cut short is never loaded as current.
                typeof(Walkmesh).GetMethod("MarkStoredWalkmeshesIncomplete", BindingFlags.Static | BindingFlags.NonPublic)!
                    .Invoke(null, null);
                ctx.Assert(TryGetProperty<int>(ModuleCache.RecordId, nameof(ModuleCache.WalkmeshBakeVersion), out var cleared) &&
                           cleared == 0, "a starting bake clears the stored version");
                ctx.Assert(!TryReadStored(out _), "a cache whose bake did not finish is baked again instead of loaded");
            }
            finally
            {
                database.JsonSet(key, original);
            }

            ctx.Assert(TryReadStored(out _), "the cache loads again once the bake version is back");
            return Task.CompletedTask;
        }

        private static Dictionary<string, List<Vector3>> InMemoryWalkmeshes()
        {
            return (Dictionary<string, List<Vector3>>)typeof(Walkmesh)
                .GetField("_walkmeshesByArea", BindingFlags.Static | BindingFlags.NonPublic)!
                .GetValue(null);
        }

        private static bool TryReadStored(out Dictionary<string, List<Vector3>> walkmeshes)
        {
            var args = new object[] { null, null };
            var result = (bool)typeof(Walkmesh)
                .GetMethod("TryReadStoredWalkmeshes", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, args)!;
            walkmeshes = (Dictionary<string, List<Vector3>>)args[0];
            return result;
        }

        private static bool TryGetProperty<TValue>(string id, string propertyName, out TValue value)
        {
            var args = new object[] { id, propertyName, null };
            var result = (bool)typeof(DB)
                .GetMethod("TryGetJsonProperty", BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(typeof(ModuleCache), typeof(TValue))
                .Invoke(null, args)!;
            value = (TValue)args[2];
            return result;
        }

        private static ConnectionMultiplexer Multiplexer()
        {
            return (ConnectionMultiplexer)typeof(DB)
                .GetField("_multiplexer", BindingFlags.Static | BindingFlags.NonPublic)!
                .GetValue(null);
        }
    }
}
