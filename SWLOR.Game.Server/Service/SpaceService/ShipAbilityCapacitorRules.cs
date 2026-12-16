namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The rules for Piloting abilities paid from the ship's capacitor (plan section 5) as pure functions. The pilot's
    /// base STM budget (Stat.GetMaxStamina and NaturalRegeneration with no gear) moves into the ship: the ship gains
    /// that much max capacitor and capacitor regen, and every Piloting ability pays its cost there.
    /// </summary>
    public static class ShipAbilityCapacitorRules
    {
        /// <summary>Max capacitor the pilot adds: 10 + MGT x 3 / 2, the ground's base max STM.</summary>
        public static int PilotCapacitor(int might) => 10 + might * 3 / 2;

        /// <summary>Capacitor per second the pilot adds: (10 + MGT / 4) every 30 s, the ground's base STM regen.</summary>
        public static double PilotCapacitorRegenPerSecond(int might) => (10 + might / 4) / 30.0;

        /// <summary>An ability's capacitor cost after a next-ability discount (a negative adjustment); never below 0.</summary>
        public static int Cost(int baseCost, int adjustment) => baseCost <= 0 ? 0 : Math.Max(0, baseCost + adjustment);

        /// <summary>
        /// The capacitor a refund returns: at most the cost paid less 1 and less what earlier refunds of the same use
        /// returned, as the ground's STM hit refunds (Combat.CalculateAbilityHitStaminaRestore).
        /// </summary>
        public static int Refund(int paid, int refunded, int requested) =>
            Math.Clamp(requested, 0, Math.Max(0, paid - 1 - Math.Max(0, refunded)));
    }
}
