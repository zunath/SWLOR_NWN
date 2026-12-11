using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// Piloting abilities pay the ship's capacitor (plan section 5): the pilot's ship, or the ship a crew member works
    /// from a station (<see cref="ResolveShip"/>). The cost is the ability's own, less the next-ability discounts its
    /// user holds for Piloting (Evasive Reload); ground gear and perks that change STM costs do not reach it. A refund
    /// (Double Shot, Bombardier's Rhythm) returns capacitor to the ship (<see cref="ShipAbilityCapacitorRules.Refund"/>).
    /// </summary>
    public static class SpaceAbilityCapacitor
    {
        private const string PaidVariable = "SPACE_ABILITY_CAPACITOR_PAID";
        private const string RefundedVariable = "SPACE_ABILITY_CAPACITOR_REFUNDED";

        /// <summary>The ship that pays for an ability's user: the ship of the station they hold, otherwise the user's own.</summary>
        public static uint ResolveShip(uint user) => SpaceCrew.TryGetSeat(user, out var ship, out _) ? ship : user;

        /// <summary>
        /// What the ability costs its user's ship now. With <paramref name="consumeDiscount"/> the user's Piloting
        /// discount is used up; without it the cost is only read.
        /// </summary>
        public static int GetCost(uint user, AbilityDetail ability, int baseCost, bool consumeDiscount)
        {
            if (baseCost <= 0)
                return 0;

            var hostile = ability?.IsHostileAbility == true;
            var adjustment = consumeDiscount
                ? Combat.ConsumeNextSkillAbilityStaminaCostAdjustment(user, SkillType.Piloting, hostile)
                : Combat.GetNextSkillAbilityStaminaCostAdjustment(user, SkillType.Piloting, hostile);
            return ShipAbilityCapacitorRules.Cost(baseCost, adjustment);
        }

        /// <summary>Takes the cost from the ship's capacitor and starts a new use for its refunds.</summary>
        public static void Pay(uint ship, ShipStatus status, int cost)
        {
            SetLocalInt(ship, PaidVariable, cost);
            SetLocalInt(ship, RefundedVariable, 0);
            if (cost <= 0)
                return;

            Space.ReduceCapacitor(ship, status, cost);
            Space.SaveShipStatus(ship, status);
        }

        /// <summary>
        /// Returns capacitor to the ship for the ability it last paid for, limited by
        /// <see cref="ShipAbilityCapacitorRules.Refund"/>. Returns the amount restored.
        /// </summary>
        public static int Refund(uint ship, int requested)
        {
            var status = Space.GetShipStatus(ship);
            if (status == null)
                return 0;

            var refunded = GetLocalInt(ship, RefundedVariable);
            var amount = ShipAbilityCapacitorRules.Refund(GetLocalInt(ship, PaidVariable), refunded, requested);
            if (amount <= 0)
                return 0;

            SetLocalInt(ship, RefundedVariable, refunded + amount);
            Space.RestoreCapacitor(ship, status, amount);
            Space.SaveShipStatus(ship, status);
            return amount;
        }

        /// <summary>Restores capacitor to a ship outside any ability use (Fleet Action's tick).</summary>
        public static void Restore(uint ship, ShipStatus status, int amount)
        {
            if (amount <= 0)
                return;

            Space.RestoreCapacitor(ship, status, amount);
            Space.SaveShipStatus(ship, status);
        }
    }
}
