using System.Collections.Generic;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature.AbilityDefinition;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The pure native reads of the combat recorder's effect hooks: a creature's hit points and temporary-HP pools, read
    /// from the engine the way the damage hook reads them. They hold no state and run only in the engine.
    /// </summary>
    public static class CombatRecordHitPointReads
    {
        private const int EngineTemporaryHitPointsEffectType = 15;

        /// <summary>
        /// A creature's current HP without temporary HP, read the same way as the damage hook.
        /// </summary>
        internal static int GetHitPointsExcludingTemporary(uint creature)
        {
            var gameObject = NWNXUtils.GetGameObject(creature);
            return gameObject == IntPtr.Zero ? 0 : CNWSObject.FromPointer(gameObject).GetCurrentHitPoints(1);
        }

        /// <summary>
        /// A creature's temporary-HP pools, read the same way as the damage hook.
        /// </summary>
        internal static CombatRecordTemporaryHitPointPool[] CaptureTemporaryHitPointPools(uint creature)
        {
            var gameObject = NWNXUtils.GetGameObject(creature);
            return gameObject == IntPtr.Zero ? null : CaptureTemporaryHitPointPools(CNWSObject.FromPointer(gameObject));
        }

        /// <summary>
        /// Reads each temporary-HP effect's remaining pool straight from the native effect list.
        /// Script effect iteration is avoided because it would reset an iterator a running script
        /// may be using on the same creature.
        /// </summary>
        internal static CombatRecordTemporaryHitPointPool[] CaptureTemporaryHitPointPools(CNWSObject target)
        {
            List<CombatRecordTemporaryHitPointPool> pools = null;
            foreach (var effect in target.m_appliedEffects)
            {
                if (effect.m_nType != EngineTemporaryHitPointsEffectType)
                    continue;

                pools ??= new List<CombatRecordTemporaryHitPointPool>();
                pools.Add(new CombatRecordTemporaryHitPointPool
                {
                    EffectId = effect.m_nID,
                    EffectKey = TemporaryHitPointEffectsService.GetEffectKey(effect.m_sCustomTag.ToString()),
                    Amount = Math.Max(0, effect.GetInteger(0))
                });
            }

            return pools?.ToArray();
        }
    }
}
