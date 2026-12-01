using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Crafting
{
    /// <summary>
    /// The decorative prop placeable that stands on a resource node. The harvester content destroys it when the node
    /// despawns, and the Prospecting session destroys it when it kills the node.
    /// </summary>
    public static class ProspectingResourceProps
    {
        public static void DestroyProp(uint resource)
        {
            var prop = GetLocalObject(resource, "RESOURCE_PROP_OBJ");
            if (GetIsObjectValid(prop))
            {
                SetPlotFlag(prop, false);
                ApplyEffectToObject(DurationType.Instant, EffectDeath(), prop);
            }
        }
    }
}
