namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// A step a quest state asks for. The types keep only their values; what an objective does (start its counters, advance, report
    /// whether it is done and its text) is <see cref="IQuestObjectiveService"/>, which has a case for each concrete type.
    /// </summary>
    public interface IQuestObjective
    {
    }

    public class CollectItemObjective : IQuestObjective
    {
        public string Resref => _resref;
        public int Quantity => _quantity;
        public CollectItemProducerRequirementType ProducerRequirement { get; }
        private readonly string _resref;
        private readonly int _quantity;

        /// <summary>
        /// Creates a collect-item objective.
        /// </summary>
        /// <param name="resref">The resref of the required item.</param>
        /// <param name="quantity">The number of items needed to complete the objective.</param>
        /// <param name="producerRequirement">If <see cref="CollectItemProducerRequirementType.PlayerProduced"/>, the item must be crafted (stamped with <see cref="Items.ItemService.PlayerProducedItemVariable"/>). See <see cref="CollectItemProducerRequirementType"/>.</param>
        public CollectItemObjective(
            string resref,
            int quantity,
            CollectItemProducerRequirementType producerRequirement = CollectItemProducerRequirementType.None)
        {
            _resref = resref;
            _quantity = quantity;
            ProducerRequirement = producerRequirement;
        }
    }

}
