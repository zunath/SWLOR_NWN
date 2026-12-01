namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The Venom status effect as the poison logic refreshes it.</summary>
    public interface IVenomStatusEffect
    {
        /// <summary>Sets the damage each tick deals and the percent added to it.</summary>
        void UpdatePotency(int baseDamagePerTick, int damageBonusPercent);
    }
}
