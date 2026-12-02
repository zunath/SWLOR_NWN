namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The members of the Inspired status effect that game logic reads and writes, so the logic names the effect by
    /// <see cref="StatusEffectKey.Inspired"/> and this interface instead of the content class. The remaining time is the inherited
    /// <see cref="IStatusEffect.GetRemainingDurationSeconds"/>. The content class <c>InspiredStatusEffect</c> implements it.
    /// </summary>
    public interface IInspiredStatusEffect : IStatusEffect
    {
        /// <summary>The composition this effect was built with.</summary>
        InspiredEffectData Data { get; }

        /// <summary>The holder banked Inspired again, which gives them a fresh Requiem.</summary>
        void ResetRequiem();

        /// <summary>Keeps the Requiem a replaced Inspired already spent, unless the holder banked Inspired again since.</summary>
        void CarryStateFrom(IInspiredStatusEffect existing, bool bankedAgain);
    }
}
