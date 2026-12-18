using System;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    public static class EshanFarmlandsLife
    {
        private const string Farm = "sc_eshfarmland";
        private const int ChoreIntervalSeconds = 20;
        private static readonly (string Name, string Tag, bool TendsNerfs, bool FirstStopInMorning)[] Farmers =
        {
            ("mara", "esh_fam_mara", true, true),
            ("lumi", "esh_fam_lumi", true, false),
            ("dalen", "esh_fam_dalen", false, true),
            ("sela", "esh_farm_sela", false, true),
            ("corven", "esh_farm_corven", false, true)
        };
        private static IDisposable _routine;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void Start()
        {
            _routine?.Dispose();
            _routine = null;

            var area = Area.GetAreaByResref(Farm);
            if (!GetIsObjectValid(area))
                return;

            var routes = Farmers.Select(farmer => ResolveStops(area, farmer.Name, farmer.TendsNerfs)).ToArray();
            var residents = new EshanCitadelResident[Farmers.Length];
            var lastShifts = Enumerable.Repeat(-1, Farmers.Length).ToArray();
            var tick = 0;

            _routine = Scheduler.ScheduleRepeating(() =>
            {
                if (Area.GetPlayersInArea(area).Count == 0)
                    return;

                var hour = GetTimeHour();
                var choreTick = tick++ % ChoreIntervalSeconds;
                for (var index = 0; index < Farmers.Length; index++)
                {
                    var farmer = Farmers[index];
                    var stops = routes[index];
                    if (stops.Any(stop => !GetIsObjectValid(stop)))
                        continue;

                    var shift = GetStop(hour, farmer.FirstStopInMorning);
                    var atPen = farmer.TendsNerfs && shift == 1;
                    var reach = atPen || farmer.Name == "corven";
                    TendFarm(area, farmer.Tag, stops, shift, atPen, reach, choreTick == index * 4,
                        ref residents[index], ref lastShifts[index]);
                }
            }, TimeSpan.FromSeconds(1));
        }

        // Home before 07:00 and after 18:00; use the other work stop after noon.
        internal static int GetStop(int hour, bool firstStopInMorning) => hour switch
        {
            >= 7 and < 12 => firstStopInMorning ? 1 : 2,
            >= 12 and < 18 => firstStopInMorning ? 2 : 1,
            _ => 0
        };

        private static uint[] ResolveStops(uint area, string name, bool tendsNerfs) =>
            (tendsNerfs ? new[] { "home", "pen", "field" } : new[] { "home", "row_a", "row_b" })
                .Select(stop => GetObjectByTag($"es_if_{name}_{stop}"))
                .Select(point => GetIsObjectValid(point) && GetObjectType(point) == ObjectType.Waypoint &&
                                 GetArea(point) == area ? point : OBJECT_INVALID)
                .ToArray();

        private static void TendFarm(uint area, string tag, uint[] stops, int shift, bool atPen, bool reach, bool doChore,
            ref EshanCitadelResident resident, ref int lastShift)
        {
            if (resident == null || !GetIsObjectValid(resident.Creature))
            {
                // Let the standard area spawner own the existing creatures and respawns.
                var creature = GetObjectByTag(tag);
                if (!GetIsObjectValid(creature) || GetArea(creature) != area)
                    return;

                resident = new EshanCitadelResident(creature, stops[0]);
                lastShift = -1;
            }

            var npc = resident.Creature;
            if (GetArea(npc) != area)
                return;

            var stop = stops[shift];
            if (lastShift != shift)
            {
                resident.SetRoute(new[] { stop });
                lastShift = shift;
            }

            var crossed = false;
            resident.Track(ref crossed);
            if (!doChore || shift == 0 || resident.HasRoute || !resident.IsAt(stop) ||
                !resident.IsAvailable() || GetCurrentAction(npc) != ActionType.Invalid)
                return;

            SetFacing(GetFacing(stop), npc);
            if (atPen)
            {
                for (var index = 0; ; index++)
                {
                    var nerf = GetObjectByTag("Nerf", index);
                    if (!GetIsObjectValid(nerf))
                        break;
                    if (GetArea(nerf) != area || GetName(nerf) != "Marie" ||
                        GetDistanceBetween(npc, nerf) > 9f || GetIsDead(nerf))
                        continue;
                    SetFacingPoint(GetPosition(nerf), npc);
                    break;
                }
            }

            var animation = reach ? Animation.LoopingGetMid : Animation.LoopingGetLow;
            AssignCommand(npc, () => ActionPlayAnimation(animation, 1f, 2f));
        }
    }
}
