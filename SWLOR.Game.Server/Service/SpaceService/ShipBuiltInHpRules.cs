namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The hull and shield a revamp hull holds built in (Design Bible "Starships (Revamp)", built-in hull and shield) as
    /// pure functions. Hull Plating and Shield Booster give 2/3 of the HP step; the hull holds the other third for each
    /// of them in its role's standard fit, at the pilot's Piloting rank, so a standard fit keeps its total and a bare or
    /// refitted hull keeps a third of it.
    /// </summary>
    public static class ShipBuiltInHpRules
    {
        /// <summary>
        /// The HP step rank a pilot's Piloting rank gives the built-in pool: rounded down to 5, at most
        /// <see cref="ShipHpSteps.MaximumBuiltInRank"/>. Named rank-50 modules stay a module-only bonus.
        /// </summary>
        public static int StepRank(int pilotingRank) =>
            Math.Clamp(pilotingRank / 5 * 5, 0, ShipHpSteps.MaximumBuiltInRank);

        /// <summary>
        /// The built-in hull or shield points: the HP step at the pilot's rank x <paramref name="thirds"/> / 3 x the
        /// hull's module output multiplier, rounded, before the hull's percent bonuses.
        /// </summary>
        public static double Points(int thirds, int pilotingRank, double moduleMultiplier) =>
            thirds <= 0 ? 0 : Math.Round(ShipHpSteps.ByRank[StepRank(pilotingRank)] * thirds / 3.0 * moduleMultiplier);
    }
}
