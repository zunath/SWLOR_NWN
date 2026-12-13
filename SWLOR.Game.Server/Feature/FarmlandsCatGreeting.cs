using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Feature
{
    public static class FarmlandsCatGreeting
    {
        private const float GreetingDistance = 4f;
        private const float ResetDistance = 6f;
        private static IDisposable _greetingSchedule;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void StartGreetings()
        {
            _greetingSchedule?.Dispose();
            _greetingSchedule = null;

            var area = Area.GetAreaByResref("sc_eshfarmland");
            if (!GetIsObjectValid(area))
                return;

            var cats = new[]
            {
                (Tag: "esh_farm_moonlight", Sound: "as_an_catmeow1", GreetedPlayers: new HashSet<uint>()),
                (Tag: "esh_farm_starlight", Sound: "as_an_catmeow2", GreetedPlayers: new HashSet<uint>())
            };

            _greetingSchedule = Scheduler.ScheduleRepeating(() => CheckApproaches(area, cats), TimeSpan.FromSeconds(1));
        }

        private static void CheckApproaches(uint area, (string Tag, string Sound, HashSet<uint> GreetedPlayers)[] cats)
        {
            var players = Area.GetPlayersInArea(area)
                .Where(player => GetIsObjectValid(player) && GetIsPC(player) && !GetIsDM(player) &&
                                 !GetIsDead(player) && GetArea(player) == area)
                .ToHashSet();

            foreach (var (tag, sound, greetedPlayers) in cats)
            {
                // Placed creatures are recreated by the spawn service, so look up the current copy.
                var cat = players.Count > 0 ? GetObjectByTag(tag) : OBJECT_INVALID;
                if (!GetIsObjectValid(cat) || GetIsDead(cat) || GetArea(cat) != area)
                {
                    greetedPlayers.Clear();
                    continue;
                }

                // A wider reset radius prevents repeated meows from small movements at the edge.
                greetedPlayers.RemoveWhere(player => !players.Contains(player) || GetDistanceBetween(cat, player) > ResetDistance);
                foreach (var player in players)
                {
                    if (greetedPlayers.Contains(player) || GetDistanceBetween(cat, player) > GreetingDistance ||
                        !LineOfSightObject(cat, player))
                        continue;

                    greetedPlayers.Add(player);
                    PlayerPlugin.PlaySound(player, sound, cat);
                }
            }
        }
    }
}
