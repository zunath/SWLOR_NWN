namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The ordinary attack haste status effect as the attack trait logic reads it.</summary>
    public interface IOrdinaryAttackHasteStatusEffect
    {
        int Stacks { get; }

        int HastePerStack { get; }
    }
}
