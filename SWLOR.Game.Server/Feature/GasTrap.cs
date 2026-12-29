using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    /// <summary>
    /// The stock gas trap clouds apply native poison, whose ability loss is permanent and invisible to every SWLOR treatment.
    /// These handlers replace the stock cloud scripts so the gas applies the regular Poison status effect.
    /// </summary>
    public static class GasTrap
    {
        public const float PoisonDurationSeconds = 30f;

        [NWNEventHandler(ScriptName.OnMinorGasTrapCloud)]
        [NWNEventHandler(ScriptName.OnAverageGasTrapCloud)]
        [NWNEventHandler(ScriptName.OnStrongGasTrapCloud)]
        [NWNEventHandler(ScriptName.OnDeadlyGasTrapCloud)]
        public static void PoisonCreaturesInCloud()
        {
            var cloud = OBJECT_SELF;
            // The cloud and a one-shot trap vanish before the poison ends. The area lasts, and it has no Agility to scale the damage.
            var source = GetArea(cloud);

            var creatures = ObjectSnapshot.Capture(
                () => GetFirstInPersistentObject(cloud),
                () => GetNextInPersistentObject(cloud),
                GetIsObjectValid);
            foreach (var creature in creatures)
            {
                if (GetIsDead(creature) || GetIsDM(creature) || GetIsReactionTypeFriendly(creature, cloud) == 1)
                    continue;

                StatusEffect.ApplyStatusEffect(source, creature, typeof(PoisonStatusEffect), PoisonDurationSeconds);
            }
        }
    }
}
