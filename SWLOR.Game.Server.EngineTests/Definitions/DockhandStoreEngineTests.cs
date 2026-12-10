using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CityStoreService;
using SWLOR.Game.Server.Service.TravelerService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions;

public static class DockhandStoreEngineTests
{
    [EngineTest("A dockhand passes over a traveler's store waiting beside it", Category = "DockhandStore")]
    public static async Task DockhandSkipsTravelerStore(EngineTestContext ctx)
    {
        var dockhand = ctx.SpawnCreature("nw_rat001");
        await ctx.WaitFrameAsync();

        await ctx.ExecuteInCreatureContextAsync(dockhand, () =>
        {
            // A traveler waiting at the hub stands right beside the dockhand, as at the Veles starport.
            var traveler = TravelerCatalog.All.Values.First();
            var travelerStore = CityStores.CreateTraveler(null, traveler, ctx.GetArenaLocation(1f));
            ctx.Track(travelerStore);
            ctx.Assert(GetIsObjectValid(travelerStore), "The traveler's store was created");
            ctx.AssertEqual(travelerStore, CityStores.FindNearest(dockhand), "The traveler's store is the nearest city store");
            ctx.Assert(!GetIsObjectValid(CityStores.FindNearest(dockhand, CityStoreKind.Starport)),
                "With no Starport store nearby, the dockhand finds none and falls back to its dockhand store");

            // A city's Starport store farther away is still the one the dockhand opens.
            var starportStore = CreateObject(ObjectType.Store, "dockhand_store", ctx.GetArenaLocation(4f), false, CityStores.StoreTag);
            ctx.Track(starportStore);
            SetLocalString(starportStore, "CITY_STORE_CITY_ID", "engine-test-city");
            SetLocalInt(starportStore, "CITY_STORE_KIND", (int)CityStoreKind.Starport);
            ctx.AssertEqual(starportStore, CityStores.FindNearest(dockhand, CityStoreKind.Starport),
                "The dockhand finds the city's Starport store past the traveler's");
        });
    }
}
