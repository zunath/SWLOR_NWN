using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// What the equipment totals of the player records ask of the resistances: whether a resistance type is real and the value an
    /// item property's cost table entry stands for. Character owns the interface and <c>IResistanceService</c> in Combat extends it
    /// (supply rule 2 of MaintainabilityRefactorDomainOrder.md), so the totals need nothing from Combat above them.
    /// </summary>
    public interface IResistanceTypes
    {
        bool IsValidResistanceType(ResistanceType type);

        int DecodeItemPropertyCostTableValue(int costTableValue);
    }
}
