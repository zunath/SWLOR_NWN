using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Service
{
    public static partial class Space
    {
        private static Dictionary<uint, (int Speed, int Explosive, int Reduction)> _hullAuras = new();

        internal static (int Speed, int Explosive, int Reduction) GetHullAura(uint ship) =>
            _hullAuras.GetValueOrDefault(ship);

        // Hull auras belong to the ship. They use no command-perk slot and only affect other allied ships.
        internal static void RefreshHullAuras()
        {
            var next = new Dictionary<uint, (int Speed, int Explosive, int Reduction)>();
            foreach (var source in _playersInSpace)
            {
                if (!GetIsObjectValid(source) || GetIsDead(source))
                    continue;

                var hull = GetShipStatus(source)?.PlayerHull;
                if (hull == null || (hull.AllySpeedPercent == 0 && hull.AllyExplosivePercent == 0 && hull.AllyDamageReductionPercent == 0))
                    continue;

                var range = hull.AllyAuraRange > 0 ? hull.AllyAuraRange : SpaceAuras.GetCommandRange(source);
                foreach (var ally in Party.GetAllPartyMembersWithinRange(source, range))
                {
                    if (ally == source || !IsShipInSpace(ally) || GetIsDead(ally) || IsShipHostile(source, ally))
                        continue;

                    var current = next.GetValueOrDefault(ally);
                    next[ally] = (Math.Max(current.Speed, hull.AllySpeedPercent),
                                  Math.Max(current.Explosive, hull.AllyExplosivePercent),
                                  Math.Max(current.Reduction, hull.AllyDamageReductionPercent));
                }
            }

            var previous = _hullAuras;
            _hullAuras = next;
            foreach (var ally in previous.Keys.Union(next.Keys))
            {
                if (previous.GetValueOrDefault(ally).Speed != GetHullAura(ally).Speed && IsShipInSpace(ally))
                    ApplyShipSpeed(ally, GetShipStatus(ally));
            }
        }
    }
}
