namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The Infection status effect as the combat logic stacks it.</summary>
    public interface IInfectionStatusEffect
    {
        /// <summary>Adds one stack, up to <paramref name="maximumStacks"/>.</summary>
        void AddStack(int maximumStacks);
    }
}
