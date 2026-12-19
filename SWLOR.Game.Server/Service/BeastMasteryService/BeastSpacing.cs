using System;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Service.BeastMasteryService
{
    /// <summary>
    /// Fits a beast's combat spacing to its drawn size. The engine reads creature personal space, hit distance and
    /// preferred attack distance from the appearance row at full size and ignores the visual scale a beast is drawn
    /// at, so a half-size beast kept the spacing of the full-size creature and its attackers stood well clear of it.
    /// Environment personal space is left alone: it only decides which corridors a creature fits through.
    /// </summary>
    public static class BeastSpacing
    {
        private const float Unscaled = 1f;
        private const float Tolerance = 0.0001f;

        /// <summary>
        /// The appearance row's spacing at the beast's visual scale: each distance shrinks or grows with the body.
        /// </summary>
        public static (float CreaturePersonalSpace, float HitDistance, float PreferredAttackDistance) Scale(
            float creaturePersonalSpace,
            float hitDistance,
            float preferredAttackDistance,
            float scale)
        {
            return (creaturePersonalSpace * scale, hitDistance * scale, preferredAttackDistance * scale);
        }

        /// <summary>
        /// Scales a spawned beast's spacing. Call it after the beast's appearance is set, since setting an
        /// appearance reloads the row's full-size spacing.
        /// </summary>
        public static void Apply(uint beast, float scale)
        {
            if (scale <= 0f || Math.Abs(scale - Unscaled) < Tolerance)
                return;

            var (creaturePersonalSpace, hitDistance, preferredAttackDistance) = Scale(
                CreaturePlugin.GetCreaturePersonalSpace(beast),
                CreaturePlugin.GetHitDistance(beast),
                CreaturePlugin.GetPreferredAttackDistance(beast),
                scale);

            CreaturePlugin.SetCreaturePersonalSpace(beast, creaturePersonalSpace);
            CreaturePlugin.SetHitDistance(beast, hitDistance);
            CreaturePlugin.SetPreferredAttackDistance(beast, preferredAttackDistance);
        }
    }
}
