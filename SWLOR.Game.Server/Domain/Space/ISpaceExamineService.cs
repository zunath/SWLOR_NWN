namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// What examining a ship or a ship module item shows: the module's description and the perks its use requires. A part of
    /// <c>Space</c>.
    /// </summary>
    public interface ISpaceExamineService
    {
        void ExamineShipModuleItem();

        /// <summary>
        /// Applies ship and ship module examine details to an item.
        /// </summary>
        void ApplyExamineDetails(uint item);

        /// <summary>
        /// Combines an item's authored description with its ship module description. An item with no
        /// authored description reports its base item's placeholder text, which is dropped.
        /// </summary>
        string BuildShipModuleDescription(string originalDescription, string baseItemDescription, string moduleDescription);

        void ExamineShipItem();
    }
}
