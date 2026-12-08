namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The Embattled status effect as the combat logic reads its stacks and compares its live values.</summary>
    public interface IEmbattledStatusEffect
    {
        int Stacks { get; }

        /// <summary>True when the effect holds these stacks and its live stats still grant these values.</summary>
        bool HasValues(int stacks, int defense, int forceDefense, int mobility);
    }
}
