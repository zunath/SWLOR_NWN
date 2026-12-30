using System.Collections.Generic;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// Revamp ship stats and the support auras of the capital arrays (plan sections 7 and 8).
    /// </summary>
    public static partial class Space
    {
        /// <summary>
        /// The revamp modules fitted to a ship, with their rows and slots. Modules that are not revamp modules
        /// are left out.
        /// </summary>
        public static List<ShipFittedModule> GetFittedRevampModules(ShipStatus status)
        {
            var fitted = new List<ShipFittedModule>();
            AddFitted(fitted, ShipModulePowerType.High, status.HighPowerModules);
            AddFitted(fitted, ShipModulePowerType.Mid, status.MidPowerModules);
            AddFitted(fitted, ShipModulePowerType.Low, status.LowPowerModules);
            return fitted;
        }

        private static void AddFitted(
            List<ShipFittedModule> fitted,
            ShipModulePowerType row,
            Dictionary<int, ShipStatus.ShipStatusModule> modules)
        {
            foreach (var (slot, module) in modules)
            {
                if (!_shipModules.TryGetValue(module.ItemTag, out var detail) || detail.Step == null)
                    continue;

                fitted.Add(new ShipFittedModule { Row = row, Slot = slot, Step = detail.Step, Traits = module.Traits, ModuleBonus = module.ModuleBonus });
            }
        }

        /// <summary>
        /// Works out a revamp ship's stats from its hull, fitted modules and the pilot's WIL, MGT and Piloting rank and
        /// stores them on the status. Current hull, shield and capacitor are limited to the new maximums; with
        /// <paramref name="fill"/> they start full. Station slots count only through
        /// <paramref name="stationEffectiveness"/> (see <see cref="ShipStatCalculator.Calculate"/>); without it they
        /// are empty. <paramref name="crewShare"/>, the crew working its stations (<see cref="SpaceCrew.GetCrewBonusShare"/>), sets the crew bonus. Does
        /// nothing for a legacy ship.
        /// </summary>
        /// <param name="pilot">The creature flying the ship, or the owner when nobody flies it.</param>
        /// <returns>true when the ship is a revamp ship and was recalculated.</returns>
        public static bool RecalculateShipStats(
            ShipStatus status,
            uint pilot,
            bool fill = false,
            Func<int, double> stationEffectiveness = null,
            double crewShare = 0)
        {
            var result = CalculateShipStats(status, pilot, stationEffectiveness, crewShare);
            if (result == null)
                return false;

            ShipStatCalculator.Apply(result, status, fill);
            return true;
        }

        /// <summary>
        /// The max hull and shield a revamp ship would have with this pilot at the helm, worked out without changing
        /// the ship; the saved maximums for a legacy ship. Station slots count as empty, as in the fitting window.
        /// </summary>
        public static (int MaxHull, int MaxShield) GetShipMaximumsFor(ShipStatus status, uint pilot)
        {
            var result = CalculateShipStats(status, pilot, null, 0);
            return result == null
                ? (status?.MaxHull ?? 0, status?.MaxShield ?? 0)
                : (result.MaxHull, result.MaxShield);
        }

        private static ShipStatResult CalculateShipStats(ShipStatus status, uint pilot, Func<int, double> stationEffectiveness, double crewShare)
        {
            if (status == null || !_shipTypes.TryGetValue(status.ItemTag ?? string.Empty, out var detail) || detail.Hull == null)
                return null;

            return ShipStatCalculator.Calculate(detail.Hull, GetFittedRevampModules(status),
                GetAbilityScore(pilot, AbilityType.Willpower), GetAbilityScore(pilot, AbilityType.Might),
                Skill.GetCreatureSkillRank(pilot, SkillType.Piloting), stationEffectiveness, status.HullTraits, status.DeedBonuses, crewShare);
        }

        /// <summary>
        /// Raises an ally's max shield by a percent until the aura lapses and fills the added shield at once. With
        /// overlapping generators the strongest aura counts, and only max shield the aura newly adds is filled
        /// (<see cref="ShipShieldAuraRules.Refresh"/>). Used by the Bulwark Shield Generator.
        /// </summary>
        public static void ApplyShieldAura(uint ally, ShipStatus allyStatus, int percent, double seconds)
        {
            var now = DateTime.UtcNow;
            var added = ShipShieldAuraRules.Refresh(allyStatus, percent, now.AddSeconds(seconds), now);
            if (added > 0)
                RestoreShield(ally, allyStatus, added);

            SaveShipStatus(ally, allyStatus);
            ExecuteScript("pc_target_upd", ally);
        }

        /// <summary>Restores shield to another ship and saves it.</summary>
        public static void RestoreAllyShield(uint ally, ShipStatus allyStatus, int amount)
        {
            RestoreShield(ally, allyStatus, amount);
            SaveShipStatus(ally, allyStatus);
            ExecuteScript("pc_target_upd", ally);
        }

        /// <summary>
        /// Lowers an enemy ship's Accuracy for a while. Used by the E-War Array; it overlaps with Jammers, and the
        /// strongest active penalty counts (<see cref="ShipElectronicWarfareRules.Jam"/>).
        /// </summary>
        public static void ApplyAccuracyPenalty(uint enemy, ShipStatus enemyStatus, int penalty, double seconds)
        {
            ShipElectronicWarfareRules.Jam(enemyStatus, penalty, seconds, DateTime.UtcNow);

            SaveShipStatus(enemy, enemyStatus);
        }
    }
}
