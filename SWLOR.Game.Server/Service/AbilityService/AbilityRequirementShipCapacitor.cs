using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Service.AbilityService
{
    /// <summary>
    /// A space ability's cost in ship capacitor (plan section 5). Requirements receive the ability's user, so a crew
    /// member at a station pays from the ship they work. See <see cref="SpaceAbilityCapacitor"/>.
    /// </summary>
    public class AbilityRequirementShipCapacitor : IAbilityActivationRequirement
    {
        public int RequiredCapacitor { get; }

        public AbilityRequirementShipCapacitor(int requiredCapacitor)
        {
            RequiredCapacitor = requiredCapacitor;
        }

        public string CheckRequirements(uint player, AbilityDetail ability = null)
        {
            // DMs are assumed to be able to activate.
            if (GetIsDM(player)) return string.Empty;

            var required = SpaceAbilityCapacitor.GetCost(player, ability, RequiredCapacitor, false);
            var status = Space.GetShipStatus(SpaceAbilityCapacitor.ResolveShip(player));
            if (status != null && status.Capacitor >= required) return string.Empty;
            return $"Not enough capacitor. (Required: {required})";
        }

        public void AfterActivationAction(uint player, AbilityDetail ability = null)
        {
            if (GetIsDM(player)) return;

            var ship = SpaceAbilityCapacitor.ResolveShip(player);
            var status = Space.GetShipStatus(ship);
            if (status == null) return;

            SpaceAbilityCapacitor.Pay(ship, status, SpaceAbilityCapacitor.GetCost(player, ability, RequiredCapacitor, true));
        }
    }
}
