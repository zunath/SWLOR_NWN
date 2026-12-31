using System;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    public static class EshanEastbankLife
    {
        private const string Farmlands = "sc_eshfarmland";
        private const string House = "esh_veyr_house";
        private const string Stockkeeper = "es_eb_rellan";
        private static readonly string[] Household = { "es_eb_sena", "es_eb_tovin" };
        private static readonly string[] StockyardStops = { "home", "feed", "load", "lamp" };
        private static IDisposable _schedule;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void Start()
        {
            _schedule?.Dispose();
            _schedule = null;
            var farm = Area.GetAreaByResref(Farmlands);
            var house = Area.GetAreaByResref(House);
            if (!GetIsObjectValid(farm) || !GetIsObjectValid(house))
                return;

            var yard = StockyardStops.Select(stop => Point(farm, $"es_eb_{stop}")).ToArray();
            var routes = Enumerable.Range(1, Household.Length)
                .Select(index => new[]
                {
                    Point(house, $"es_eb_room{index}"), Point(farm, $"es_eb_dummy{index}"),
                    Point(farm, $"es_eb_line{index}"), Point(farm, $"es_eb_porch{index}"),
                    Point(house, $"es_eb_entry{index}")
                }).ToArray();
            if (yard.Concat(routes.SelectMany(points => points)).Any(point => !GetIsObjectValid(point)))
                return;

            EshanCitadelResident stockkeeper = null;
            var residents = new EshanCitadelResident[Household.Length];
            var householdShift = new int[Household.Length];
            Array.Fill(householdShift, -1);
            var stockShift = -1;
            var beat = 0;
            _schedule = Scheduler.ScheduleRepeating(() =>
            {
                if (Area.GetPlayersInArea(farm).Count == 0 && Area.GetPlayersInArea(house).Count == 0)
                    return;

                var hour = GetTimeHour();
                var crossed = false;
                var choreBeat = beat++ % 8;
                var stockStop = GetStockStop(hour);
                if (stockkeeper == null || !GetIsObjectValid(stockkeeper.Creature))
                {
                    var actor = GetObjectByTag(Stockkeeper);
                    if (GetIsObjectValid(actor) && GetArea(actor) == farm)
                    {
                        stockkeeper = new EshanCitadelResident(actor, yard[0]);
                        stockShift = -1;
                    }
                }

                if (stockkeeper != null && GetIsObjectValid(stockkeeper.Creature))
                {
                    if (stockShift != stockStop)
                    {
                        stockkeeper.SetRoute(new[] { yard[stockStop] });
                        stockShift = stockStop;
                    }
                    if (AtStop(stockkeeper, yard[stockStop], ref crossed) && choreBeat == 4 && stockStop != 0)
                        Animate(stockkeeper.Creature, stockStop == 3 ? Animation.LoopingGetMid : Animation.LoopingGetLow);
                }

                var shift = GetHouseholdStop(hour);
                for (var index = 0; index < Household.Length; index++)
                {
                    var points = routes[index];
                    var target = points[shift];
                    var resident = residents[index];
                    if (resident == null || !GetIsObjectValid(resident.Creature))
                    {
                        var actor = GetObjectByTag(Household[index]);
                        if (!GetIsObjectValid(actor))
                            actor = CreateObject(ObjectType.Creature, Household[index], GetLocation(target));
                        if (!GetIsObjectValid(actor) || GetIsObjectValid(GetObjectByTag(Household[index], 1)))
                            continue;
                        resident = residents[index] = new EshanCitadelResident(actor, target);
                        householdShift[index] = -1;
                    }

                    var origin = GetArea(resident.Creature);
                    if (origin != farm && origin != house)
                        continue;
                    if (householdShift[index] != shift)
                    {
                        resident.SetRoute(origin == GetArea(target)
                            ? new[] { target }
                            : shift == 0
                                ? new[] { points[3], points[4], target }
                                : new[] { points[4], points[3], target });
                        householdShift[index] = shift;
                    }

                    if (!AtStop(resident, target, ref crossed) || choreBeat != index * 3)
                        continue;

                    if (shift == 1)
                        NamedAnimation.Play(resident.Creature, AuthoredAnimation.Jab);
                    else if (shift == 2)
                        Animate(resident.Creature, index == 0 ? Animation.LoopingGetMid : Animation.LoopingGetLow);
                }
            }, TimeSpan.FromSeconds(1));
        }

        internal static int GetHouseholdStop(int hour) => hour switch
        {
            >= 7 and < 12 => 1,
            >= 12 and < 18 => 2,
            _ => 0
        };

        internal static int GetStockStop(int hour) => hour switch
        {
            >= 7 and < 11 => 1,
            >= 11 and < 17 => 2,
            >= 17 and < 19 => 3,
            _ => 0
        };

        private static uint Point(uint area, string tag)
        {
            var point = GetWaypointByTag(tag);
            return GetIsObjectValid(point) && GetArea(point) == area ? point : OBJECT_INVALID;
        }

        private static bool AtStop(EshanCitadelResident resident, uint point, ref bool crossed)
        {
            resident.Track(ref crossed);
            if (resident.HasRoute || !resident.IsAvailable() || !resident.IsAt(point) ||
                GetCurrentAction(resident.Creature) != ActionType.Invalid)
                return false;

            SetFacing(GetFacing(point), resident.Creature);
            return true;
        }

        private static void Animate(uint actor, Animation animation) =>
            AssignCommand(actor, () => ActionPlayAnimation(animation, 1f, 2f));
    }
}
