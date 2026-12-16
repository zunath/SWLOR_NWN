namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The hull, shield, Defense and Evasion a revamp hull holds built in (Design Bible "Starships (Revamp)", built-in hull
    /// and shield, built-in Defense, built-in Evasion) as pure functions. Hull Plating and Shield Booster give 2/3 of the HP step; the hull holds
    /// the other third for each of them in its role's standard fit, at the pilot's Piloting rank, so a standard fit keeps
    /// its total and a bare or refitted hull keeps a third of it. Thrusters give 1/5 of the Evasion step (2 x rank) and
    /// every hull holds the other 4/5 the same way, so a ship without Thrusters is not hit at the 95% cap. Hull Plating
    /// gives 1/5 of the Defense step (1.8 x rank) and the hull holds the other 4/5, so a ship that fits Resist or Adaptive
    /// Plating in its place keeps most of its Defense.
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

        /// <summary>
        /// The built-in Defense: 4/5 of the Defense step at the pilot's rank (<see cref="ShipHpSteps.DefenseByRank"/>), the
        /// same on every hull and size. It is not a module number, so station effectiveness and Module Bonus leave it alone.
        /// </summary>
        public static int Defense(int pilotingRank) => ShipHpSteps.DefenseByRank[StepRank(pilotingRank)];

        /// <summary>
        /// The built-in Evasion: 4/5 of the Evasion step at the pilot's rank (<see cref="ShipHpSteps.EvasionByRank"/>), the
        /// same on every hull and size. It is not a module number, so station effectiveness and Module Bonus leave it alone.
        /// </summary>
        public static int Evasion(int pilotingRank) => ShipHpSteps.EvasionByRank[StepRank(pilotingRank)];
    }
}
