using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using Precipitation = SWLOR.NWN.API.NWScript.Enum.Weather;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class WeatherEngineTests
    {
        [EngineTest("Settlement maps and copied city areas retain weather hazard protection", Category = "Weather")]
        public static async Task SettlementWeatherProtection(EngineTestContext ctx)
        {
            var weather = CompositionRoot.ServerHost.Provider.GetService(typeof(IWeatherService))!;
            var predicate = weather.GetType().GetMethod("IsHazardousWeatherArea",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            var protectedAreas = 0;
            var wildernessAreas = 0;
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                if (GetLocalBool(area, "WEATHER_HAZARD_SAFE"))
                {
                    ctx.Assert(!(bool)predicate.Invoke(weather, new object[] { area })!,
                        $"Authored settlement {GetResRef(area)} is safe from weather hazards");
                    protectedAreas++;
                }
                else if (GetResRef(area) == "viscarawildlands" || GetResRef(area) == "hutlar_qion")
                {
                    ctx.Assert((bool)predicate.Invoke(weather, new object[] { area })!,
                        $"Wilderness {GetResRef(area)} retains weather hazards");
                    wildernessAreas++;
                }
            }
            ctx.AssertEqual(40, protectedAreas, "All authored outdoor settlement and faction base markers survive module packing");
            ctx.AssertEqual(2, wildernessAreas, "Both wilderness controls were loaded");

            var city = ctx.CreateInstancedArea("tat_tocheemain");
            ctx.Assert(GetLocalBool(city, "WEATHER_HAZARD_SAFE"), "City instances inherit the authored marker");
            GameServices.Weather.SetWeather(city);
            ctx.Assert(GameServices.Weather.GetWeather(city) != Precipitation.Invalid, "The protected city retains weather visuals");
            ctx.Assert(!(bool)predicate.Invoke(weather, new object[] { city })!, "The new city instance is hazard safe");

            var target = ctx.SpawnCreature("nw_bandit001");
            ObjectPlugin.AddToArea(target, city, GetPositionFromLocation(ctx.GetArenaLocation()));
            await ctx.WaitFrameAsync();
            SetPlotFlag(target, false);
            CreatureStat.SetNPCMaxHitPoints(target, 200, true);
            var hp = GetCurrentHitPoints(target);
            var knockdowns = CountKnockdowns(target);
            var bolt = weather.GetType().GetMethod("Thunderstorm", BindingFlags.Instance | BindingFlags.NonPublic)!;
            await ctx.ExecuteInCreatureContextAsync(city,
                () => bolt.Invoke(weather, new object[] { GetLocation(target), 40 }));
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(hp, GetCurrentHitPoints(target), "Settlement lightning causes no damage");
            ctx.AssertEqual(knockdowns, CountKnockdowns(target), "Settlement lightning causes no knockdown");

            // Only this private copy is changed; the authored world remains safe.
            DeleteLocalInt(city, "WEATHER_HAZARD_SAFE");
            await ctx.ExecuteInCreatureContextAsync(city,
                () => bolt.Invoke(weather, new object[] { GetLocation(target), 40 }));
            await ctx.WaitUntilAsync(() => GetCurrentHitPoints(target) < hp, 3f,
                "the unprotected lightning control to deal damage");
            ctx.SetResultDetail($"Verified {protectedAreas} packed settlement markers, two harmful wilderness controls, copied city weather visuals, and actual lightning immunity. Removing protection in the private instance restored lightning damage.");
        }

        [EngineTest("Lightning spares DM-placed placeables but still strikes authored ones", Category = "Weather")]
        public static async Task LightningSparesDMPlacedPlaceables(EngineTestContext ctx)
        {
            // A private city copy without its marker behaves like wilderness.
            var area = ctx.CreateInstancedArea("tat_tocheemain");
            DeleteLocalInt(area, "WEATHER_HAZARD_SAFE");
            var weather = CompositionRoot.ServerHost.Provider.GetService(typeof(IWeatherService))!;
            var predicate = weather.GetType().GetMethod("IsHazardousWeatherArea",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            ctx.Assert((bool)predicate.Invoke(weather, new object[] { area })!, "The unmarked copy has weather hazards");

            var position = GetPositionFromLocation(ctx.GetArenaLocation());
            var location = Location(area, position, 0f);
            var witness = ctx.SpawnCreature("nw_bandit001");
            ObjectPlugin.AddToArea(witness, area, position);
            await ctx.WaitFrameAsync();
            SetPlotFlag(witness, false);
            CreatureStat.SetNPCMaxHitPoints(witness, 200, true);

            var dmPlaced = OBJECT_INVALID;
            var authored = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(area, () =>
            {
                dmPlaced = CreateObject(ObjectType.Placeable, "mando_crate", location);
                authored = CreateObject(ObjectType.Placeable, "mando_crate", location);
            });
            ctx.Track(dmPlaced);
            ctx.Track(authored);
            ctx.Assert(GetIsObjectValid(dmPlaced) && GetIsObjectValid(authored), "Both crates exist");
            foreach (var crate in new[] { dmPlaced, authored })
            {
                SetPlotFlag(crate, false);
                ObjectPlugin.SetMaxHitPoints(crate, 20000);
                ApplyEffectToObject(DurationType.Instant, EffectHeal(20000), crate);
            }
            // The same marker every DM spawn path records; the bandit stands in for the DM.
            DMActionsService.MarkDMSpawnedPlaceable(witness, dmPlaced);
            await ctx.WaitFrameAsync();

            var witnessHp = GetCurrentHitPoints(witness);
            var dmPlacedHp = GetCurrentHitPoints(dmPlaced);
            var authoredHp = GetCurrentHitPoints(authored);
            var bolt = weather.GetType().GetMethod("Thunderstorm", BindingFlags.Instance | BindingFlags.NonPublic)!;
            await ctx.ExecuteInCreatureContextAsync(area,
                () => bolt.Invoke(weather, new object[] { location, 40 }));
            await ctx.WaitUntilAsync(() => GetCurrentHitPoints(authored) < authoredHp && GetCurrentHitPoints(witness) < witnessHp,
                3f, "the bolt to strike the authored crate and the creature beside it");
            await ctx.WaitFrameAsync();

            ctx.AssertEqual(dmPlacedHp, GetCurrentHitPoints(dmPlaced), "The DM-placed crate takes no lightning damage");
            ctx.SetResultDetail($"One bolt hit the authored crate ({authoredHp} -> {GetCurrentHitPoints(authored)}) and the creature ({witnessHp} -> {GetCurrentHitPoints(witness)}); the DM-placed crate beside them stayed at {GetCurrentHitPoints(dmPlaced)}.");
        }

        private static int CountKnockdowns(uint target)
        {
            var count = 0;
            var creature = global::NWN.Native.API.NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(target).AsNWSCreature();
            foreach (var effect in creature.m_appliedEffects)
                if ((EffectTypeEngine)effect.m_nType == EffectTypeEngine.Knockdown) count++;
            return count;
        }

        [EngineTest("Outdoor weather stays consistent across Viscara maps", Category = "Weather")]
        public static async Task SharedOutdoorWeather(EngineTestContext ctx)
        {
            // Use a warm, wet, windy front so independently rolled storms would
            // split the planet's maps between ordinary rain and thunderstorms.
            GameServices.Weather.LoadData();
            try
            {
                var weather = CompositionRoot.ServerHost.Provider.GetService(typeof(IWeatherService))!;
                var pattern = (WeatherPattern)weather.GetType()
                    .GetField("_pattern", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(weather);
                pattern.TryAdvance(DateTime.UtcNow, 6, false, max => max - 1);
                var areas = new List<uint>();
                for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
                {
                    if (Planet.GetPlanetType(area) != PlanetType.Viscara || GetIsAreaInterior(area) ||
                        !GetIsAreaAboveGround(area) || GetIsAreaNatural(area) == 0 ||
                        GetLocalBool(area, "SPACE") || !string.IsNullOrWhiteSpace(GetLocalString(area, "VAR_WEATHER_CLIMATE")) ||
                        GetLocalInt(area, "VAR_WEATHER_HEAT") != 0 || GetLocalInt(area, "VAR_WEATHER_HUMIDITY") != 0 ||
                        GetLocalInt(area, "VAR_WEATHER_WIND") != 0) continue;
                    areas.Add(area);
                }
                // Production copies areas only for interiors (property layouts and the shuttle), which never get
                // weather, so an outdoor copy is not part of this check.
                ctx.Assert(areas.Count >= 10, "Need several comparable outdoor maps to exercise shared storm selection.");

                int? storm = null;
                foreach (var area in areas)
                {
                    GameServices.Weather.SetWeather(area);
                    ctx.AssertEqual(10, GameServices.Weather.GetHeatIndex(area), $"Heat in {GetResRef(area)}");
                    ctx.AssertEqual(10, GameServices.Weather.GetHumidity(area), $"Humidity in {GetResRef(area)}");
                    ctx.AssertEqual(10, GameServices.Weather.GetWindStrength(area), $"Wind in {GetResRef(area)}");
                    ctx.AssertEqual(Precipitation.Rain, GameServices.Weather.GetWeather(area), $"Rain in {GetResRef(area)}");
                    storm ??= GetLocalInt(area, "GS_AM_SKY_OVERRIDE");
                    ctx.AssertEqual(storm.Value, GetLocalInt(area, "GS_AM_SKY_OVERRIDE"), $"Storm in {GetResRef(area)}");
                    GameServices.Weather.SetWeather(area);
                    ctx.AssertEqual(storm.Value, GetLocalInt(area, "GS_AM_SKY_OVERRIDE"), "Repeated entry retains the shared storm");
                }
                ctx.SetResultDetail($"Verified equal heat, humidity, wind, native rain and storm sky flags across {areas.Count} outdoor maps. Repeated requests retained the same storm.");
                await ctx.WaitFrameAsync();
            }
            finally
            {
                GameServices.Weather.LoadData();
                GameServices.Weather.InitializeWeather();
            }
        }
    }
}
