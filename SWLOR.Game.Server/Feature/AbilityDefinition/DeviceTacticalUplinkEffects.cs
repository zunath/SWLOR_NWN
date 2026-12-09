using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition
{
    /// <summary>
    /// The Tactical Uplink rider of the assault gadgets: a hit gives the gadget user's party the uplink. It lives apart from
    /// <see cref="DeviceAbilityEffects"/> because the party search reads the ability targeting service, which would take that
    /// class over 10 services.
    /// </summary>
    public static class DeviceTacticalUplinkEffects
    {
        public static void ApplyTacticalUplink(uint activator)
        {
            if (Stat.GetStatAdjustment(activator, StatType.AssaultGadgetTacticalUplink) <= 0)
                return;

            foreach (var friendly in AbilityTargeting.GetFriendlyTargets(activator, activator, true))
            {
                StatusEffectApplication.ApplyStatusEffect(activator, friendly, new TacticalUplinkStatusEffect(), 30f);
            }
        }
    }
}
