namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The Toxic Rush status effect as the combat logic reads its stacks.</summary>
    public interface IToxicRushStatusEffect
    {
        int Stacks { get; }
    }
}
