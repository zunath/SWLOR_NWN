using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// One of the 50 player hulls of the space revamp: slots, base stats and percent changes.
    /// Rows come from the generated RevampShipCatalog.
    /// </summary>
    public class ShipHullEntry
    {
        public string Tag { get; set; }
        public string Name { get; set; }
        public ShipSize Size { get; set; }
        public ShipRole Role { get; set; }
        public ShipManufacturer Manufacturer { get; set; }
        public bool Advanced { get; set; }
        public int PilotingRank { get; set; }
        public AppearanceType Appearance { get; set; }
        public PropertyLayoutType Layout { get; set; }

        public int High { get; set; }
        public int Mid { get; set; }
        public int Low { get; set; }

        /// <summary>How many slots at the end of each row are crew-station slots.</summary>
        public int StationHigh { get; set; }
        public int StationMid { get; set; }
        public int StationLow { get; set; }

        public int Hull { get; set; }
        public int Shield { get; set; }

        /// <summary>
        /// Thirds of an HP step of hull and shield the hull holds built in at the pilot's Piloting rank: one for each
        /// Hull Plating and Shield Booster in its role's standard fit (<see cref="ShipBuiltInHpRules"/>).
        /// </summary>
        public int BuiltInHullThirds { get; set; }
        public int BuiltInShieldThirds { get; set; }

        public int Capacitor { get; set; }
        public double CapacitorRegen { get; set; }
        public double Speed { get; set; } = 1.0;
        public int Attack { get; set; }
        public int Accuracy { get; set; }
        public int Defense { get; set; }
        public int Evasion { get; set; }
        public int Cargo { get; set; }
        public int Interior { get; set; }
        public double RepairMultiplier { get; set; } = 1.0;
        public int ResistAll { get; set; }

        public int HullPercent { get; set; }
        public int ShieldPercent { get; set; }
        public int CapacitorPercent { get; set; }
        public int ShieldRegenPercent { get; set; }
        public int DamagePercent { get; set; }
        public int ExplosivePercent { get; set; }
        public int CriticalBonus { get; set; }

        public int TorpedoDamagePercent { get; set; }
        public int ThreatPercent { get; set; }
        public int RemoteRepairPercent { get; set; }
        public int RepairRangePercent { get; set; }
        public int CommandRangePercent { get; set; }
        public int AuraStrengthPercent { get; set; }
        public int TorpedoShieldStripPercent { get; set; }
        public int TorpedoResistanceIgnorePercent { get; set; }
        public ShipSize PointDefenseSize { get; set; }
        public int ShieldResistance { get; set; }
        public int RepairPercent { get; set; }
        public bool CleanseRepairSlow { get; set; }
        public int PointDefenseDamagePercent { get; set; }
        public int AllyDamageReductionPercent { get; set; }
        public int AllyAuraRange { get; set; }
        public int CommandRangeMeters { get; set; }
        public int OrderDurationPercent { get; set; }
        public int TorpedoCriticalBonus { get; set; }
        public int CriticalCapacitor { get; set; }
        public int WebbedTargetDamagePercent { get; set; }
        public int WebEvasionPenalty { get; set; }
        public int SweepRangePercent { get; set; }
        public int IdleShieldRegenPercent { get; set; }
        public int WeaponRangePercent { get; set; }
        public int RemoteHullRepairPercent { get; set; }
        public int AllySpeedPercent { get; set; }
        public int AllyExplosivePercent { get; set; }

        public float WeaponRange(float meters) => meters * (1 + WeaponRangePercent / 100f);
        public float RepairRange(float meters) => meters * (1 + RepairRangePercent / 100f);

        /// <summary>
        /// The hull's own ally aura: its radius and what it gives. A fixed-radius aura keeps its radius and values. One
        /// that reaches across command range is a command aura, so it takes the ship's command aura range
        /// (<paramref name="commandAuraRange"/>, already lengthened by the Command Ship role) and the role's aura strength.
        /// </summary>
        public (float Range, int Speed, int Explosive, int Reduction) AllyAura(float commandAuraRange)
        {
            if (AllyAuraRange > 0)
                return (AllyAuraRange, AllySpeedPercent, AllyExplosivePercent, AllyDamageReductionPercent);

            return (commandAuraRange,
                SpaceCombatMath.ScaleByPercent(AllySpeedPercent, AuraStrengthPercent),
                SpaceCombatMath.ScaleByPercent(AllyExplosivePercent, AuraStrengthPercent),
                SpaceCombatMath.ScaleByPercent(AllyDamageReductionPercent, AuraStrengthPercent));
        }

        public int RepairBonus(bool remote, bool hull) =>
            RepairPercent + (remote ? RemoteRepairPercent + (hull ? RemoteHullRepairPercent : 0) : 0);

        public string Signature { get; set; }
        public bool Store { get; set; }
        public RecipeType RecipeType { get; set; }
        public int RecipeLevel { get; set; }
        public (string Resref, int Quantity)[] Components { get; set; } = new (string Resref, int Quantity)[0];
    }
}
