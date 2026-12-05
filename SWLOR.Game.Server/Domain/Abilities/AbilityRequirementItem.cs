using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Adds an inventory item requirement to activate a perk.
    /// </summary>
    public class AbilityRequirementItem : IAbilityActivationRequirement
    {
        public string ItemResref { get; }
        public int Quantity { get; }
        public StatType PreserveChanceStatType { get; }

        public AbilityRequirementItem(
            string itemResref,
            int quantity = 1,
            StatType preserveChanceStatType = StatType.Invalid)
        {
            ItemResref = itemResref;
            Quantity = Math.Max(1, quantity);
            PreserveChanceStatType = preserveChanceStatType;
        }
    }
}
