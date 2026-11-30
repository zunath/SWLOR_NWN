namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// What the performance logic reads and writes on an Inspired status effect, so it does not name the class. The remaining duration
    /// read is <see cref="IStatusEffect.GetRemainingDurationSeconds"/>.
    /// </summary>
    public interface IInspiredStatusEffect : IStatusEffect
    {
        /// <summary>The performance buff the effect carries.</summary>
        InspiredEffectData Data { get; }

        /// <summary>The holder banked Inspired again, which gives them a fresh Requiem.</summary>
        void ResetRequiem();

        /// <summary>Keeps the Requiem a replaced Inspired already spent, unless the holder banked Inspired again since.</summary>
        void CarryStateFrom(IInspiredStatusEffect existing, bool bankedAgain);
    }
}
