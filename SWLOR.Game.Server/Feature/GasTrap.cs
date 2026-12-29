using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    /// <summary>
    /// The stock gas trap clouds apply native poison, whose ability loss is permanent and invisible to every SWLOR treatment.
    /// These handlers replace the stock cloud scripts so the gas applies the regular Poison status effect.
    /// </summary>
    public static class GasTrap
    {
        /// <summary>How long gas poisons a creature without Poison Resistance.</summary>
        public const float PoisonDurationSeconds = 30f;

        /// <summary>
        /// Each entry gives the entering creature one full dose. Nobody else in the cloud is touched, and the clouds have no heartbeat,
        /// so a creature that is cured while it stays inside remains cured.
        /// </summary>
        [NWNEventHandler(ScriptName.OnMinorGasTrapCloud)]
        [NWNEventHandler(ScriptName.OnAverageGasTrapCloud)]
        [NWNEventHandler(ScriptName.OnStrongGasTrapCloud)]
        [NWNEventHandler(ScriptName.OnDeadlyGasTrapCloud)]
        public static void PoisonEnteringCreature()
        {
            var cloud = OBJECT_SELF;
            var creature = GetEnteringObject();
            if (GetObjectType(creature) != ObjectType.Creature || GetIsDead(creature) || GetIsDM(creature) ||
                GetIsReactionTypeFriendly(creature, cloud) == 1)
            {
                return;
            }

            if (GetIsImmune(creature, ImmunityType.Poison))
                return;

            // The status effect pipeline applies resistance to the duration only for a hostile source, which the area is not.
            // Gas follows the same rule as an enemy's Poison: resistance shortens it, vulnerability lengthens it, immunity stops it.
            var poison = new PoisonStatusEffect();
            var ticks = Resistance.CalculateResistedTicks(creature, ResistanceType.Poison, (int)(PoisonDurationSeconds / poison.Frequency));
            if (ticks <= 0)
                return;

            // The cloud and a one-shot trap vanish before the poison ends. The area lasts, and it has no Agility to scale the damage.
            StatusEffect.ApplyStatusEffect(GetArea(cloud), creature, poison, ticks * poison.Frequency);
        }
    }
}
