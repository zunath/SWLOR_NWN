using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Service.CombatService;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The revamp ship stat rules (Design Bible "Starships (Revamp)", ship stat rules) as pure functions.
    /// </summary>
    public static class ShipStatCalculator
    {
        public const int CapacitorPerWillpower = 2;

        /// <summary>Output multiplier of a module's hull, shield, capacitor and capacitor regen on this hull size.</summary>
        public static double ModuleSizeMultiplier(ShipSize size) => size == ShipSize.Small || size == ShipSize.Invalid ? 1.0 : 1.1;

        /// <summary>Damage multiplier of a weapon that fires as the hull's size.</summary>
        public static double WeaponSizeMultiplier(ShipSize size) => size switch
        {
            ShipSize.Medium => 1.1,
            ShipSize.Large => 1.35,
            ShipSize.Capital => 1.35,
            _ => 1.0,
        };

        /// <summary>The hotbar feat slot number (1-30) of a slot: High 1-10, Low 11-20, Mid 21-30.</summary>
        public static int GetHotbarSlot(ShipModulePowerType row, int slot)
        {
            return row switch
            {
                ShipModulePowerType.High => slot,
                ShipModulePowerType.Low => 10 + slot,
                ShipModulePowerType.Mid => 20 + slot,
                _ => 0,
            };
        }

        /// <summary>
        /// Tags every slot of a hull. In each row the first slots are Helm and the last ones are station slots:
        /// High is Gunner, Low is Engineer, and Mid is Engineer except the last Mid station slot on a Capital hull,
        /// which is Sensors.
        /// </summary>
        public static Dictionary<int, ShipSlotTag> BuildSlotTags(ShipHullEntry hull)
        {
            var tags = new Dictionary<int, ShipSlotTag>();
            AddRow(tags, ShipModulePowerType.High, hull.High, hull.StationHigh, hull.Size);
            AddRow(tags, ShipModulePowerType.Mid, hull.Mid, hull.StationMid, hull.Size);
            AddRow(tags, ShipModulePowerType.Low, hull.Low, hull.StationLow, hull.Size);
            return tags;
        }

        private static void AddRow(Dictionary<int, ShipSlotTag> tags, ShipModulePowerType row, int count, int stations, ShipSize size)
        {
            stations = Math.Clamp(stations, 0, count);
            var firstStation = count - stations + 1;
            for (var slot = 1; slot <= count; slot++)
            {
                ShipSlotTag tag;
                if (slot < firstStation)
                    tag = ShipSlotTag.Helm;
                else if (row == ShipModulePowerType.High)
                    tag = ShipSlotTag.Gunner;
                else if (row == ShipModulePowerType.Mid && size == ShipSize.Capital && slot == count)
                    tag = ShipSlotTag.Sensors;
                else
                    tag = ShipSlotTag.Engineer;

                tags[GetHotbarSlot(row, slot)] = tag;
            }
        }

        /// <summary>The seat name shown to a player for a slot tag.</summary>
        public static string GetSeatName(ShipSlotTag tag) => tag switch
        {
            ShipSlotTag.Gunner => "Gunner",
            ShipSlotTag.Engineer => "Engineer",
            ShipSlotTag.Sensors => "Sensors",
            _ => "Helm",
        };

        /// <summary>Whether the tag is a crew station (anything other than the Helm).</summary>
        public static bool IsStation(ShipSlotTag tag) => tag != ShipSlotTag.Helm && tag != ShipSlotTag.Invalid;

        /// <summary>
        /// Works out a ship's stats. A hull's own traits (inherited by its deed from the components it was crafted from,
        /// <paramref name="hullTraits"/>) apply <see cref="ShipTraitRules.HullSum"/> of each stat to the ship's totals:
        /// hull, shield and capacitor as percent points of the hull's percent bonus, capacitor regen, Accuracy, Defense
        /// and resistances as a percent of the total, weapon damage as percent points, Evasion as points and speed as
        /// percent points. Modules in station slots add nothing until their seat is crewed: then
        /// <paramref name="stationEffectiveness"/> (hotbar slot to effectiveness, 0 for an empty seat) scales their
        /// hull, shield, capacitor and capacitor regen, as the balance model does. Their best-of Defense, Evasion
        /// and Accuracy, speed, resistances and damage bonuses apply in full while the seat works them. A module's Module
        /// Bonus adds <see cref="ShipTraitRules.ModuleBonusPercentPerPoint"/>% a point to its own numbers, with its traits (<see cref="ShipTraitRules.Apply"/>). With no
        /// <paramref name="stationEffectiveness"/>, every station slot is empty (a solo pilot runs the Helm only).
        /// The deed's starship enhancements (<paramref name="deedBonuses"/>) count flat on the matching stat: hull, shield
        /// and capacitor as points before the hull's percent bonuses, Accuracy and Evasion as points, damage as percent
        /// points of its type, defense as resistance points of its type, and Shield Recharge Rate as shield regen percent.
        /// The pilot's <paramref name="might"/> adds their base STM budget to max capacitor after the hull's percent
        /// bonuses (<see cref="ShipAbilityCapacitorRules.PilotCapacitor"/>), because Piloting abilities pay capacitor.
        /// The pilot's <paramref name="pilotingRank"/> sets the hull's built-in hull and shield
        /// (<see cref="ShipBuiltInHpRules.Points"/>), added with the module output multiplier before the hull's percent bonuses,
        /// and its built-in Defense and Evasion (<see cref="ShipBuiltInHpRules.Defense"/>, <see cref="ShipBuiltInHpRules.Evasion"/>),
        /// added beside the best Hull Plating's and Thrusters' (Defense before the hull's Defense trait percent).
        /// <paramref name="crewShare"/>, the crew working its stations (1 a player, a droid its base effectiveness;
        /// <see cref="SpaceCrew.GetCrewBonusShare"/>), sets the crew bonus (<see cref="ShipCrewSeats.GetCrewBonusPercent"/>): it multiplies max hull and max shield after every other
        /// bonus, and every weapon's own Dmg takes it when the ship fires (<see cref="ShipShotBuilder.Build"/>).
        /// </summary>
        public static ShipStatResult Calculate(
            ShipHullEntry hull,
            IEnumerable<ShipFittedModule> modules,
            int willpower,
            int might,
            int pilotingRank,
            Func<int, double> stationEffectiveness = null,
            IReadOnlyCollection<ShipComponentTraitType> hullTraits = null,
            ShipBonuses deedBonuses = null,
            double crewShare = 0)
        {
            var deed = deedBonuses ?? new ShipBonuses();
            var tags = BuildSlotTags(hull);
            var size = hull.Size == ShipSize.Invalid ? ShipSize.Small : hull.Size;
            var moduleMultiplier = ModuleSizeMultiplier(size);

            double hullPoints = hull.Hull + deed.Hull + ShipBuiltInHpRules.Points(hull.BuiltInHullThirds, pilotingRank, moduleMultiplier);
            double shieldPoints = hull.Shield + deed.Shield + ShipBuiltInHpRules.Points(hull.BuiltInShieldThirds, pilotingRank, moduleMultiplier);
            double capacitor = hull.Capacitor + deed.Capacitor + CapacitorPerWillpower * willpower;
            var capacitorRegen = hull.CapacitorRegen;

            var bestDefense = 0;
            var bestEvasion = 0;
            var evasionPenalty = 0;
            var bestAccuracy = 0;
            var speedPercent = 0;
            var resistAll = hull.ResistAll;
            var resistThermal = deed.ThermalDefense;
            var resistEm = deed.EMDefense;
            var resistExplosive = deed.ExplosiveDefense;
            var damageThermal = hull.DamagePercent + deed.ThermalDamage;
            var damageEm = hull.DamagePercent + deed.EMDamage;
            var damageExplosive = hull.DamagePercent + hull.ExplosivePercent + deed.ExplosiveDamage;

            var traitEvasion = 0;
            foreach (var fitted in modules ?? Enumerable.Empty<ShipFittedModule>())
            {
                if (fitted?.Step == null) continue;

                var hotbarSlot = GetHotbarSlot(fitted.Row, fitted.Slot);
                var effectiveness = 1.0;
                if (tags.TryGetValue(hotbarSlot, out var tag) && IsStation(tag))
                {
                    effectiveness = stationEffectiveness?.Invoke(hotbarSlot) ?? 0.0;
                    if (effectiveness <= 0.0)
                        continue;
                }

                // Component traits and Module Bonus change the module's own numbers, and the traits' Evasion and Speed add to the ship.
                var step = ShipTraitRules.Apply(fitted.Step, fitted.Traits, ShipTraitRules.ModuleBonus(fitted.ModuleBonus, fitted.Traits));
                traitEvasion += ShipTraitRules.Sum(fitted.Traits, ShipTraitStat.Evasion);
                speedPercent += ShipTraitRules.Sum(fitted.Traits, ShipTraitStat.Speed);

                var outputMultiplier = moduleMultiplier * effectiveness;
                hullPoints += Round(step.Hull * outputMultiplier);
                shieldPoints += Round(step.Shield * outputMultiplier);
                capacitor += Round(step.MaxCapacitor * outputMultiplier);
                capacitorRegen += step.CapacitorRegen * outputMultiplier;

                bestDefense = Math.Max(bestDefense, step.ModuleDefense);
                bestAccuracy = Math.Max(bestAccuracy, step.ModuleAccuracy);
                if (step.ModuleEvasion > 0)
                    bestEvasion = Math.Max(bestEvasion, step.ModuleEvasion);
                else
                    evasionPenalty += step.ModuleEvasion;

                speedPercent += step.SpeedPercent;

                // A Shield Hardener's resistance applies only while it cycles.
                if (step.Family != ShipModuleFamily.ShieldHardener)
                    resistAll += step.ResistAll;
                resistThermal += step.ResistThermal;
                resistEm += step.ResistEM;
                resistExplosive += step.ResistExplosive;

                damageThermal += step.DamageThermal + step.DamageAll;
                damageEm += step.DamageEM + step.DamageAll;
                damageExplosive += step.DamageExplosive + step.DamageAll;
            }

            // The hull's own traits.
            int H(ShipTraitStat stat) => ShipTraitRules.HullSum(hullTraits, stat);
            int Percent(int total, ShipTraitStat stat) => ShipTraitRules.Scale(total, H(stat));
            var hullDamage = H(ShipTraitStat.Damage);
            damageThermal += hullDamage;
            damageEm += hullDamage;
            damageExplosive += hullDamage;
            speedPercent += H(ShipTraitStat.Speed);
            capacitorRegen *= 1 + H(ShipTraitStat.CapacitorRegen) / 100.0;
            var crewBonusPercent = ShipCrewSeats.GetCrewBonusPercent(size, crewShare);
            var crewMultiplier = ShipCrewSeats.CrewBonusMultiplier(crewBonusPercent);

            return new ShipStatResult
            {
                Size = size,
                CapitalShip = size == ShipSize.Capital,
                MaxHull = (int)Round(hullPoints * (1 + (hull.HullPercent + H(ShipTraitStat.Hull)) / 100.0) * crewMultiplier),
                MaxShield = (int)Round(shieldPoints * (1 + (hull.ShieldPercent + H(ShipTraitStat.Shield)) / 100.0) * crewMultiplier),
                CrewBonusPercent = crewBonusPercent,
                MaxCapacitor = (int)Round(capacitor * (1 + (hull.CapacitorPercent + H(ShipTraitStat.Capacitor)) / 100.0)) +
                               ShipAbilityCapacitorRules.PilotCapacitor(might),
                CapacitorRegenPerSecond = capacitorRegen,
                Attack = hull.Attack,
                Accuracy = Percent(hull.Accuracy + bestAccuracy + deed.Accuracy, ShipTraitStat.Accuracy),
                Defense = Percent(hull.Defense + ShipBuiltInHpRules.Defense(pilotingRank) + bestDefense, ShipTraitStat.Defense),
                Evasion = hull.Evasion + ShipBuiltInHpRules.Evasion(pilotingRank) + bestEvasion + evasionPenalty + traitEvasion +
                          H(ShipTraitStat.Evasion) + deed.Evasion,
                ShieldRegenBonusPercent = hull.ShieldRegenPercent + deed.ShieldRechargeRate,
                CriticalBonus = hull.CriticalBonus,
                Speed = hull.Speed * (1 + speedPercent / 100.0),
                Resistances = new Dictionary<ResistanceType, int>
                {
                    [ResistanceType.Thermal] = Percent(resistAll + resistThermal, ShipTraitStat.Resistance),
                    [ResistanceType.EM] = Percent(resistAll + resistEm, ShipTraitStat.Resistance),
                    [ResistanceType.Explosive] = Percent(resistAll + resistExplosive, ShipTraitStat.Resistance),
                },
                DamageBonusPercent = new Dictionary<CombatDamageType, int>
                {
                    [CombatDamageType.Thermal] = damageThermal,
                    [CombatDamageType.EM] = damageEm,
                    [CombatDamageType.Explosive] = damageExplosive,
                },
                SlotTags = tags,
            };
        }

        /// <summary>
        /// Copies a result onto a ship status. Current hull, shield and capacitor are limited to the new
        /// maximums; with <paramref name="fill"/> (first registration) they start full. When the crew bonus changes (a
        /// player takes or leaves a crew station), current hull and shield first keep their share of the maximum
        /// (<see cref="ShipCrewSeats.KeepShare(int, int, int, ShipShareCarry)"/>), so crew boarding a full ship leave it full and a seat cannot be left
        /// and retaken to heal.
        /// </summary>
        public static void Apply(ShipStatResult result, ShipStatus status, bool fill)
        {
            var now = DateTime.UtcNow;
            var crewBonusChanged = status.CrewBonusPercent != result.CrewBonusPercent;
            var oldMaxHull = status.MaxHull;
            var oldMaxShield = status.GetEffectiveMaxShield(now);

            status.Size = result.Size;
            status.CapitalShip = result.CapitalShip;
            status.MaxHull = result.MaxHull;
            status.MaxShield = result.MaxShield;
            status.MaxCapacitor = result.MaxCapacitor;
            status.CapacitorRegenPerSecond = result.CapacitorRegenPerSecond;
            status.Attack = result.Attack;
            status.Accuracy = result.Accuracy;
            status.Defense = result.Defense;
            status.Evasion = result.Evasion;
            status.ShieldRegenBonusPercent = result.ShieldRegenBonusPercent;
            status.CriticalBonus = result.CriticalBonus;
            status.SpeedMultiplier = result.Speed;
            status.Resistances = new Dictionary<ResistanceType, int>(result.Resistances);
            status.DamageBonusPercent = new Dictionary<CombatDamageType, int>(result.DamageBonusPercent);
            status.SlotTags = new Dictionary<int, ShipSlotTag>(result.SlotTags);
            status.CrewBonusPercent = result.CrewBonusPercent;

            if (fill)
            {
                status.Hull = status.MaxHull;
                status.Shield = status.MaxShield;
                status.Capacitor = status.MaxCapacitor;
            }
            else
            {
                if (crewBonusChanged)
                {
                    status.HullShareCarry = ShipCrewSeats.KeepShare(status.Hull, oldMaxHull, status.MaxHull, status.HullShareCarry);
                    status.Hull = status.HullShareCarry.Value;
                    status.ShieldShareCarry = ShipCrewSeats.KeepShare(status.Shield, oldMaxShield,
                        status.GetEffectiveMaxShield(now), status.ShieldShareCarry);
                    status.Shield = status.ShieldShareCarry.Value;
                }

                status.Hull = Math.Min(status.Hull, status.MaxHull);
                // An active Bulwark aura keeps the shield it added: crew joining or leaving does not strip it.
                status.Shield = Math.Min(status.Shield, status.GetEffectiveMaxShield(now));
                status.Capacitor = Math.Min(status.Capacitor, status.MaxCapacitor);
            }
        }

        private static double Round(double value) => Math.Round(value);
    }
}
