namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Adds a stamina requirement to activate a perk.
    /// </summary>
    public class AbilityRequirementStamina : IAbilityActivationRequirement
    {
        public int RequiredSTM { get; }

        public AbilityRequirementStamina(int requiredSTM)
        {
            RequiredSTM = requiredSTM;
        }
    }
}
