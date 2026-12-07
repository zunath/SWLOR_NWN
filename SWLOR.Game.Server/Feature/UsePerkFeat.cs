using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.Game.Server.Composition;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature
{
    public static class UsePerkFeat
    {
        /// <summary>
        /// Interrupts a cast or channel because an interrupting attack hit its creature, and shows nearby players it worked.
        /// </summary>
        public static bool InterruptAbilityActivationFromHit(uint target)
        {
            if (!AbilityInterruption.InterruptAbilityActivation(target))
                return false;

            Messaging.FloatTextNearbyToPlayers(target, ColorToken.Combat("Interrupted!"));
            return true;
        }

        /// <summary>
        /// When a creature uses any feat, this will check and see if the feat is registered with the perk system.
        /// If it is, requirements to use the feat will be checked and then the ability will activate.
        /// If there are errors at any point in this process, the creature will be notified and the execution will end.
        /// </summary>
        [NWNEventHandler(ScriptName.OnFeatUseBefore)]
        public static void UseFeat()
        {
            var activator = OBJECT_SELF;
            var target = StringToObject(EventsPlugin.GetEventData("TARGET_OBJECT_ID"));
            var targetArea = StringToObject(EventsPlugin.GetEventData("AREA_OBJECT_ID"));
            var targetPosition = Vector3(
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_X")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Y")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Z"))
            );

            // If we have a valid target, use its position
            if (GetIsObjectValid(target))
            {
                targetPosition = GetPosition(target);
            }

            var targetLocation = Location(targetArea, targetPosition, 0.0f);

            var feat = (FeatType)Convert.ToInt32(EventsPlugin.GetEventData("FEAT_ID"));
            if (QuickCastFeatMap.IsAlias(feat))
            {
                EventsPlugin.SkipEvent();
                if (!AbilityUse.TryCast(activator, feat, out var error) && !string.IsNullOrWhiteSpace(error))
                    SendMessageToPC(activator, error);
                return;
            }
            if (GameServices.Performance.IsModeFeat(activator, feat))
            {
                EventsPlugin.SkipEvent();
                GameServices.Performance.HandleInput(activator, feat);
                return;
            }
            AbilityUse.TryUseAbility(activator, target, feat, targetLocation, true);
        }
    }
}
