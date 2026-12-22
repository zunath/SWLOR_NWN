using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    public static class EshanCitadelLife
    {
        private const string ShopOpen = "es_gc_shop_open";
        private const string MoonGardenConversation = "es_gc_moon_garden";
        private const int SparringTurnSeconds = 3;
        private const int MinutesPerDay = 24 * 60;
        private const int SecondPatrolDelay = 4;
        private const int PatrolWindow = 40;

        private static readonly int[] PatrolTimes = { 7 * 60, 12 * 60, 17 * 60, 21 * 60 };

        private static readonly string[] CityLinks =
        {
            "iv_home,middle", "ks_home,middle", "me_home,south", "ve_home,south",
            "south,middle,pat_square", "south,artisan,ve_stall", "pat_square,court,iv_mat,ks_mat",
            "court,iv_dummy", "court,ks_dummy", "pat_square,pat_market,me_stall",
            "pat_market,browse1", "pat_market,browse2", "pat_market,browse3",
            "pat_market,pat_west1", "pat_market,pat_west2"
        };

        // Use the player landings and existing Old Quarter street nodes. Only the
        // private customer stop is new; none of these are additional player routes.
        private static readonly (string Key, string Tag)[] ClothworkStops =
        {
            ("ve_citadel_gate", "wp_esh_grand_in"),
            ("ve_old_gate", "wp_esh_oq_return"),
            ("ve_old_grove", "es_monk_path_old_grove"),
            ("ve_old_square", "es_monk_path_008"),
            ("ve_old_south", "es_monk_path_old_01"),
            ("ve_old_cerin", "eoq_cerin_1"),
            ("ve_old_shop", "cer_shop_out"),
            ("ve_shop_entry", "cer_shop_in"),
            ("ve_shop_counter", "cer_venn_stop")
        };

        private static readonly string[] GardenLinks =
        {
            "pat_south1,pat_sw,pat_w1,pat_w2,pat_nw,pat_n1,pat_pav",
            "pat_south2,pat_se,pat_e2,pat_e1,pat_ne,pat_n2,pat_pav",
            "pat_nw,ta_home", "pat_w1,ta_west", "pat_e1,ta_east", "pat_pav,ks_pav",
            "pat_n1,ta_lamp_w", "pat_n2,ta_lamp_e",
            "pat_west1,pat_south1", "pat_west2,pat_south2"
        };

        private static readonly string[] GardenLoop =
        {
            "pat_sw", "pat_w1", "pat_w2", "pat_nw", "pat_n1", "pat_pav",
            "pat_n2", "pat_ne", "pat_e1", "pat_e2", "pat_se"
        };

        private static IDisposable _startup;
        private static IDisposable _schedule;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void Start()
        {
            _startup?.Dispose();
            _startup = null;
            _schedule?.Dispose();
            _schedule = null;

            var garden = Area.GetAreaByResref("pw_sc_es_moongdn");
            if (!GetIsObjectValid(Area.GetAreaByResref("pw_sc_es_grandct")) || !GetIsObjectValid(garden))
                return;

            SetLocalInt(garden, MoonGardenConversation, 1);

            // Start after Spawn.StoreSpawns has registered the editor-placed population.
            _startup = Scheduler.Schedule(StartResidents, TimeSpan.FromSeconds(1));
        }

        private static void StartResidents()
        {
            _startup = null;
            var minutesPerHour = UtilPlugin.GetMinutesPerHour();
            if (minutesPerHour <= 0)
            {
                Log.Write(LogGroup.Error, "Citadel schedule needs a valid module clock.");
                return;
            }

            var points = new Dictionary<string, uint>();
            var links = new Dictionary<uint, List<uint>>();
            uint Resolve(string key)
            {
                if (points.TryGetValue(key, out var point))
                    return point;

                var tag = "es_wp_" + key;
                point = FindUnique(tag, ObjectType.Waypoint);
                points.Add(key, point);
                if (GetIsObjectValid(point))
                    links.Add(point, new List<uint>());
                return point;
            }

            foreach (var line in CityLinks.Concat(GardenLinks))
            {
                var route = line.Split(',').Select(Resolve).ToArray();
                if (route.Any(point => !GetIsObjectValid(point)))
                    return;

                for (var index = 1; index < route.Length; index++)
                {
                    links[route[index - 1]].Add(route[index]);
                    links[route[index]].Add(route[index - 1]);
                }
            }

            var hasClothworkVisit = GetIsObjectValid(Area.GetAreaByResref("pw_sc_es_cerin"));
            if (hasClothworkVisit)
            {
                var clothworkPoints = ClothworkStops.Select(stop => FindUnique(stop.Tag, ObjectType.Waypoint)).ToArray();
                hasClothworkVisit = clothworkPoints.All(GetIsObjectValid);
                if (hasClothworkVisit)
                {
                    var previous = points["south"];
                    for (var index = 0; index < clothworkPoints.Length; index++)
                    {
                        var point = clothworkPoints[index];
                        points.Add(ClothworkStops[index].Key, point);
                        links.Add(point, new List<uint> { previous });
                        links[previous].Add(point);
                        previous = point;
                    }
                }
            }

            var routes = Enumerable.Range(1, 2).Select(number => new[]
                {
                    "pat_home" + number, "pat_avenue", "pat_square", "pat_market",
                    "pat_west" + number, "pat_south" + number
                }.Concat(GardenLoop).Concat(new[]
                {
                    "pat_south" + number, "pat_west" + number,
                    "pat_market", "pat_square", "pat_avenue", "pat_home" + number
                }).Select(Resolve).ToArray()).ToArray();
            if (routes.SelectMany(route => route).Any(point => !GetIsObjectValid(point)))
                return;

            var hallCaptain = Resolve("hall_captain");
            var hallSentry = Resolve("hall_sentry");
            if (!GetIsObjectValid(hallCaptain) || !GetIsObjectValid(hallSentry))
                return;

            var patrols = new[]
            {
                Resident("es_gc_patrol1", "pat_home1"), Resident("es_gc_patrol2", "pat_home2")
            };
            var ivara = Resident("es_gc_ivara", "iv_home");
            var kesh = Resident("es_gc_kesh", "ks_home");
            var mera = Resident("es_gc_mera", "me_home");
            var venn = Resident("es_gc_venn", "ve_home");
            var tali = Resident("es_mg_tali", "ta_home");
            var westLamp = FindUnique("es_mg_lamp_w", ObjectType.Placeable);
            var eastLamp = FindUnique("es_mg_lamp_e", ObjectType.Placeable);
            var watch = SpawnAt("es_gc_captain", hallCaptain);
            var sentry = SpawnAt("es_gc_sentry", hallSentry);
            if (patrols.Append(ivara).Append(kesh).Append(mera).Append(venn).Append(tali)
                    .Any(resident => !GetIsObjectValid(resident.Creature)) ||
                !GetIsObjectValid(watch) || !GetIsObjectValid(sentry))
                return;

            EshanCitadelResident Resident(string tag, string origin)
            {
                var anchor = Resolve(origin);
                return new EshanCitadelResident(SpawnAt(tag, anchor), anchor);
            }

            var citadel = GetArea(hallCaptain);
            var garden = GetArea(points["ta_home"]);
            var otherAreas = links.Keys.Select(point => GetArea(point)).Distinct()
                .Where(area => area != citadel && area != garden).ToArray();
            var dispatched = new int[patrols.Length];
            Array.Fill(dispatched, -1);
            var date = (0, 0, 0);
            var browse = 0;
            var beat = 0;
            var sparringTick = 0;
            var lastBow = -1;
            _schedule = Scheduler.ScheduleRepeating(() =>
            {
                var inCitadel = Area.GetPlayersInArea(citadel).Count > 0;
                var inGarden = Area.GetPlayersInArea(garden).Count > 0;
                // Venn also crosses the Old Quarter to reach the clothier.
                if (!inCitadel && !inGarden && !otherAreas.Any(area => Area.GetPlayersInArea(area).Count > 0))
                    return;

                var minute = GetScheduleMinute(GetTimeHour(), GetTimeMinute(), GetTimeSecond(), minutesPerHour);
                var today = (GetCalendarYear(), GetCalendarMonth(), GetCalendarDay());
                if (date != today)
                {
                    date = today;
                    Array.Fill(dispatched, -1);
                    browse = Random(3) + 1;
                    lastBow = -1;
                }

                var crossed = false;
                for (var index = 0; index < patrols.Length; index++)
                {
                    var patrol = patrols[index];
                    var due = GetPatrolSlot(minute, index);
                    if (due >= 0 && dispatched[index] != due && !patrol.HasRoute && patrol.IsAvailable())
                    {
                        patrol.SetRoute(routes[index]);
                        dispatched[index] = due;
                    }
                    patrol.Track(ref crossed);
                }

                var ivaraDestination = GetIvaraStop(minute, browse);
                var keshDestination = GetKeshStop(minute);
                var ivaraReady = Go(ivara, ivaraDestination);
                var keshReady = Go(kesh, keshDestination);
                var atPracticeMats = inCitadel && ivaraDestination == "iv_mat" && keshDestination == "ks_mat" &&
                    ivara.IsAt(points["iv_mat"]) && kesh.IsAt(points["ks_mat"]);
                var sparringTurn = AdvanceSparring(ref sparringTick, atPracticeMats, ivaraReady && keshReady);
                if (sparringTurn >= 0)
                {
                    var attacker = sparringTurn == 0 ? ivara.Creature : kesh.Creature;
                    var partner = sparringTurn == 0 ? kesh.Creature : ivara.Creature;
                    SetFacingPoint(GetPosition(partner), attacker);
                    SetFacingPoint(GetPosition(attacker), partner);
                    NamedAnimation.Play(attacker, AuthoredAnimation.Jab);
                    AssignCommand(partner, () => ActionPlayAnimation(Animation.FireForgetDodgeSide));
                }
                var merasShift = IsOpen(minute, 8, 17);
                var vennsShift = IsOpen(minute, 10, 18);
                Go(mera, merasShift ? "me_stall" : "me_home");
                Go(venn, GetVennStop(minute, hasClothworkVisit));

                if (GetIsObjectValid(mera.Creature))
                    SetLocalInt(mera.Creature, ShopOpen, merasShift && mera.IsAt(points["me_stall"]) ? 1 : 0);
                if (GetIsObjectValid(venn.Creature))
                    SetLocalInt(venn.Creature, ShopOpen, vennsShift && venn.IsAt(points["ve_stall"]) ? 1 : 0);

                var taliDestination = GetKeeperStop(minute);
                var taliReady = Go(tali, taliDestination);
                if (++beat % 8 == 0)
                {
                    if (inCitadel && ivaraReady && ivaraDestination == "iv_dummy")
                        NamedAnimation.Play(ivara.Creature, AuthoredAnimation.Jab);
                    if (inGarden && taliReady && taliDestination != "ta_home")
                    {
                        var lamp = taliDestination switch
                        {
                            "ta_lamp_w" => westLamp,
                            "ta_lamp_e" => eastLamp,
                            _ => OBJECT_INVALID
                        };
                        if (GetIsObjectValid(lamp) && GetDistanceBetween(tali.Creature, lamp) <= 2.3f)
                        {
                            SetFacingPoint(GetPosition(lamp), tali.Creature);
                            AssignCommand(tali.Creature, () => ActionPlayAnimation(Animation.LoopingGetMid, 1f, 2f));
                        }
                        else if (taliDestination is "ta_west" or "ta_east")
                        {
                            AssignCommand(tali.Creature, () => ActionPlayAnimation(Animation.LoopingGetLow, 1f, 2f));
                        }
                    }
                }

                var watchHour = minute / 60;
                if (inCitadel && (watchHour == 6 || watchHour == 18) && lastBow != watchHour &&
                    minute % 60 < 5 && EshanCitadelResident.CanAct(watch) && EshanCitadelResident.CanAct(sentry))
                {
                    lastBow = watchHour;
                    AssignCommand(watch, () => ActionPlayAnimation(Animation.FireForgetBow));
                    AssignCommand(sentry, () => ActionPlayAnimation(Animation.FireForgetBow));
                }

                bool Go(EshanCitadelResident resident, string key)
                {
                    var target = points[key];
                    if (ShouldRedirect(resident.RouteDestination, target, GetArea(resident.Creature) == GetArea(resident.LastStop)))
                        resident.SetRoute(FindRoute(links, resident.LastStop, target));
                    resident.Track(ref crossed);
                    return resident.IsAt(target) && resident.IsAvailable() && GetCurrentAction(resident.Creature) == ActionType.Invalid;
                }
            }, TimeSpan.FromSeconds(1));
        }

        // Wait a tick after crossing until Track records the first stop in the new area.
        internal static bool ShouldRedirect(uint currentTarget, uint scheduledTarget, bool anchorIsInCurrentArea) =>
            currentTarget != scheduledTarget && anchorIsInCurrentArea;

        // The NWN minute and second are elapsed time inside a compressed game hour.
        internal static int GetScheduleMinute(int hour, int elapsedMinute, int elapsedSecond, int minutesPerHour) =>
            hour * 60 + Math.Clamp((elapsedMinute * 60 + elapsedSecond) / minutesPerHour, 0, 59);

        internal static int GetPatrolSlot(int minute, int patrol)
        {
            for (var slot = 0; slot < PatrolTimes.Length; slot++)
            {
                var start = PatrolTimes[slot] + patrol * SecondPatrolDelay;
                if (minute >= start && minute < start + PatrolWindow)
                    return slot;
            }

            return -1;
        }

        internal static string GetIvaraStop(int minute, int browse) => minute switch
        {
            >= 450 and < 480 => "iv_dummy",
            >= 480 and < 570 => "iv_mat",
            >= 720 and < 780 => "browse" + browse,
            _ => "iv_home"
        };

        internal static int AdvanceSparring(ref int tick, bool atPracticeMats, bool bothReady)
        {
            if (!atPracticeMats)
                tick = 0;
            if (!atPracticeMats || !bothReady)
                return -1;

            var turn = tick % SparringTurnSeconds == 0 ? tick / SparringTurnSeconds : -1;
            tick = (tick + 1) % (2 * SparringTurnSeconds);
            return turn;
        }

        internal static string GetKeshStop(int minute) => minute switch
        {
            >= 480 and < 570 => "ks_mat",
            >= 960 and < 1140 => "ks_pav",
            _ => "ks_home"
        };

        internal static string GetKeeperStop(int minute) => minute switch
        {
            >= 420 and < 780 => "ta_west",
            >= 780 and < 1110 => "ta_east",
            >= 1110 and < 1140 => "ta_lamp_e",
            >= 1140 and < 1170 => "ta_lamp_w",
            _ => "ta_home"
        };

        internal static string GetVennStop(int minute, bool hasClothworkVisit) =>
            IsOpen(minute, 10, 18) ? "ve_stall" :
            hasClothworkVisit && IsOpen(minute, 7, 9) ? "ve_shop_counter" : "ve_home";

        internal static bool IsOpen(int minute, int fromHour, int toHour) =>
            minute >= fromHour * 60 && minute < Math.Min(toHour * 60, MinutesPerDay);

        internal static uint[] FindRoute(Dictionary<uint, List<uint>> links, uint start, uint end)
        {
            var waiting = new Queue<uint>();
            var previous = new Dictionary<uint, uint> { [start] = start };
            waiting.Enqueue(start);
            while (waiting.TryDequeue(out var point))
            {
                if (point == end)
                {
                    var route = new List<uint> { end };
                    while (route[^1] != start)
                        route.Add(previous[route[^1]]);

                    route.Reverse();
                    return route.ToArray();
                }

                foreach (var next in links[point])
                    if (previous.TryAdd(next, point))
                        waiting.Enqueue(next);
            }

            return Array.Empty<uint>();
        }

        private static uint SpawnAt(string resref, uint anchor)
        {
            var creature = GetObjectByTag(resref);
            if (!GetIsObjectValid(creature))
                creature = CreateObject(ObjectType.Creature, resref, GetLocation(anchor));

            if (GetIsObjectValid(creature) && GetObjectType(creature) == ObjectType.Creature &&
                !GetIsObjectValid(GetObjectByTag(resref, 1)))
                return creature;

            Log.Write(LogGroup.Error, $"Citadel schedule could not create one creature from '{resref}'.");
            return OBJECT_INVALID;
        }

        private static uint FindUnique(string tag, ObjectType expected)
        {
            var item = GetObjectByTag(tag);
            if (GetIsObjectValid(item) && GetObjectType(item) == expected && !GetIsObjectValid(GetObjectByTag(tag, 1)))
                return item;

            Log.Write(LogGroup.Error, $"Citadel schedule requires one {expected} tagged '{tag}'.");
            return OBJECT_INVALID;
        }
    }
}
