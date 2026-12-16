using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.ShipComponentDefinition;
using SWLOR.Game.Server.Service.CraftService;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The component trait rules (plan section 14) as pure functions: what a module's traits do to its numbers, how
    /// items store them, and what a salvage cycle yields as salvaged components.
    /// </summary>
    public static class ShipTraitRules
    {
        /// <summary>The item local that stores an item's traits as comma-separated numbers.</summary>
        public const string TraitsVariable = "SHIP_COMPONENT_TRAITS";

        private static readonly Dictionary<ShipComponentTraitType, ShipComponentTrait> _traits =
            RevampComponentCatalog.Traits.ToDictionary(x => x.Type);

        private static readonly Dictionary<string, ShipComponentItem> _components =
            RevampComponentCatalog.Items.ToDictionary(x => x.Resref);

        private static readonly Dictionary<RecipeType, ShipComponentRecipe> _recipes =
            RevampComponentCatalog.Recipes.ToDictionary(x => x.RecipeType);

        public static ShipComponentTrait Get(ShipComponentTraitType type) =>
            _traits.TryGetValue(type, out var trait) ? trait : null;

        /// <summary>Whether the resref is a component item.</summary>
        public static bool IsComponent(string resref) => resref != null && _components.ContainsKey(resref);

        /// <summary>The family of a component item, or Invalid when the resref is not one.</summary>
        public static ShipComponentFamily FamilyOf(string resref) =>
            resref != null && _components.TryGetValue(resref, out var item) ? item.Family : ShipComponentFamily.Invalid;

        /// <summary>The component item of a family at a tier (clamped to 1-5).</summary>
        public static string ComponentResref(ShipComponentFamily family, int tier)
        {
            var clamped = Math.Clamp(tier, 1, 5);
            return RevampComponentCatalog.Items.Single(x => x.Family == family && x.Tier == clamped).Resref;
        }

        /// <summary>The trait a component recipe stamps on what it makes: its crafted variant, or None.</summary>
        public static ShipComponentTraitType VariantTrait(RecipeType recipe) =>
            _recipes.TryGetValue(recipe, out var row) ? row.Trait : ShipComponentTraitType.None;

        // Effects

        /// <summary>The summed value of one stat over the traits.</summary>
        public static int Sum(IEnumerable<ShipComponentTraitType> traits, ShipTraitStat stat)
        {
            var total = 0;
            foreach (var type in traits ?? Enumerable.Empty<ShipComponentTraitType>())
            {
                var trait = Get(type);
                if (trait == null) continue;
                total += trait.Effects.Where(x => x.Stat == stat).Sum(x => x.Value);
            }

            return total;
        }

        /// <summary>A value changed by a percent, rounded half away from zero.</summary>
        public static int Scale(int value, int percent) =>
            percent == 0 ? value : (int)Math.Round(value * (100 + percent) / 100.0, MidpointRounding.AwayFromZero);

        private static int ScaleKeepingOne(int value, int percent) =>
            value > 0 ? Math.Max(1, Scale(value, percent)) : Scale(value, percent);

        /// <summary>
        /// The percent each Module Bonus point adds to the module's own numbers, before the hull-size multiplier (Design
        /// Bible "Ship Modules (Revamp)", scaling rules). A percent keeps one point worth the same on every tier and stat:
        /// a top Module Bonus enhancement (+6) matches a crafted component trait (+6%).
        /// </summary>
        public const int ModuleBonusPercentPerPoint = 1;

        /// <summary>
        /// The module step as its traits and Module Bonus make it: a copy with the percent stats applied, or the step
        /// itself when the module has neither. Each Module Bonus point (<paramref name="moduleBonus"/>, after Yield
        /// traits, see <see cref="ModuleBonus"/>) adds <see cref="ModuleBonusPercentPerPoint"/>% to every number a percent
        /// trait changes, on top of the traits' own percents, and to the numbers no trait touches (Attack, Evasion, speed, E-War,
        /// Afterburner, probe, cargo and customs); capacitor use and penalties are left alone and a cloak's reveal range shrinks. Evasion, Speed, Yield and
        /// RareFind are not module numbers and are read separately.
        /// </summary>
        public static ShipModuleStep Apply(ShipModuleStep step, IReadOnlyCollection<ShipComponentTraitType> traits, int moduleBonus = 0)
        {
            var bonus = Math.Max(0, moduleBonus) * ModuleBonusPercentPerPoint;
            if (step == null || ((traits == null || traits.Count == 0) && bonus == 0))
                return step;

            int P(ShipTraitStat stat) => Sum(traits, stat) + bonus;
            var damage = P(ShipTraitStat.Damage);
            var accuracy = P(ShipTraitStat.Accuracy);
            var shield = P(ShipTraitStat.Shield);
            var capacitor = P(ShipTraitStat.Capacitor);
            var resistance = P(ShipTraitStat.Resistance);

            var s = step.Clone();
            s.Dmg = ScaleKeepingOne(step.Dmg, damage);
            s.DamageThermal = Scale(step.DamageThermal, damage);
            s.DamageEM = Scale(step.DamageEM, damage);
            s.DamageExplosive = Scale(step.DamageExplosive, damage);
            s.DamageAll = Scale(step.DamageAll, damage);
            s.Accuracy = Scale(step.Accuracy, accuracy);
            s.ModuleAccuracy = Scale(step.ModuleAccuracy, accuracy);
            s.AuraAccuracy = Scale(step.AuraAccuracy, accuracy);
            s.CapacitorCost = CapacitorCost(step.CapacitorCost, traits);
            s.Hull = Scale(step.Hull, P(ShipTraitStat.Hull));
            s.Shield = Scale(step.Shield, shield);
            s.AuraShieldPercent = Scale(step.AuraShieldPercent, shield);
            s.Repair = ScaleKeepingOne(step.Repair, P(ShipTraitStat.Repair));
            s.MaxCapacitor = Scale(step.MaxCapacitor, capacitor);
            s.CapacitorRestore = Scale(step.CapacitorRestore, capacitor);
            s.CapacitorRegen = Math.Round(step.CapacitorRegen * (100 + P(ShipTraitStat.CapacitorRegen)) / 100.0, 3);
            s.ModuleDefense = Scale(step.ModuleDefense, P(ShipTraitStat.Defense));
            // The Module Bonus also strengthens the numbers no trait touches, so every family gains from it: a weapon's
            // Attack, a module's own Evasion and speed (master added it to the Evasion modules), the E-War, Afterburner,
            // probe, Cargo Expander and Smuggling Compartment numbers, and a jam (a negative number) grows. A penalty,
            // such as plating's -4 Evasion or an expander's -5% speed, is a drawback and is left alone, and a cloak's
            // reveal range, where smaller is better, shrinks instead. Evasion and Speed traits add to the ship.
            s.Attack = Scale(step.Attack, bonus);
            s.ModuleEvasion = step.ModuleEvasion > 0 ? Scale(step.ModuleEvasion, bonus) : step.ModuleEvasion;
            s.SpeedPercent = step.SpeedPercent > 0 ? Scale(step.SpeedPercent, bonus) : step.SpeedPercent;
            s.WebPercent = Scale(step.WebPercent, bonus);
            s.InterdictRange = Scale(step.InterdictRange, bonus);
            s.TargetAccuracy = Scale(step.TargetAccuracy, bonus);
            s.PaintPercent = Scale(step.PaintPercent, bonus);
            s.AfterburnerPercent = Scale(step.AfterburnerPercent, bonus);
            s.ScanStrength = Scale(step.ScanStrength, bonus);
            s.SweepRange = Scale(step.SweepRange, bonus);
            s.RevealRange = Scale(step.RevealRange, -bonus);
            s.ScanReduction = Scale(step.ScanReduction, bonus);
            s.CargoPercent = Scale(step.CargoPercent, bonus);
            s.ResistAll = Scale(step.ResistAll, resistance);
            s.ResistThermal = Scale(step.ResistThermal, resistance);
            s.ResistEM = Scale(step.ResistEM, resistance);
            s.ResistExplosive = Scale(step.ResistExplosive, resistance);
            return s;
        }

        /// <summary>A module's capacitor use per cycle after its traits, never below 0.</summary>
        public static int CapacitorCost(int cost, IEnumerable<ShipComponentTraitType> traits) =>
            Math.Max(0, Scale(cost, Sum(traits, ShipTraitStat.CapacitorCost)));

        /// <summary>A fitted module's Module Bonus after its Yield traits, never below 0.</summary>
        public static int ModuleBonus(ShipStatus.ShipStatusModule module) =>
            module == null ? 0 : ModuleBonus(module.ModuleBonus, module.Traits);

        /// <summary>A module's Module Bonus after its Yield traits, never below 0.</summary>
        public static int ModuleBonus(int moduleBonus, IEnumerable<ShipComponentTraitType> traits) =>
            Math.Max(0, moduleBonus + Sum(traits, ShipTraitStat.Yield));

        // Hull traits

        /// <summary>
        /// The traits a Capital hull keeps from its scaled material bill (<see cref="RevampComponentCatalog.CapitalBillScale"/>):
        /// one copy of each trait per <paramref name="scale"/> copies its components carried (one per unit, as
        /// <c>ShipComponents.ApplyCraftedTraits</c> counts them), rounded half away from zero, so a bill <paramref name="scale"/>
        /// times larger weighs what the smaller one did. Traits keep their first-seen order.
        /// </summary>
        public static List<ShipComponentTraitType> ThinScaledBillTraits(IEnumerable<ShipComponentTraitType> traits, int scale)
        {
            var list = (traits ?? Enumerable.Empty<ShipComponentTraitType>()).ToList();
            if (scale <= 1)
                return list;

            var kept = new List<ShipComponentTraitType>();
            foreach (var group in list.GroupBy(x => x))
            {
                var copies = (int)Math.Round(group.Count() / (double)scale, MidpointRounding.AwayFromZero);
                kept.AddRange(Enumerable.Repeat(group.Key, copies));
            }

            return kept;
        }

        /// <summary>Whether a hull applies the stat: the module numbers (capacitor use, repair, Yield, rare find) it does not.</summary>
        public static bool IsHullStat(ShipTraitStat stat) => RevampComponentCatalog.HullTraitStats.Contains(stat);

        /// <summary>
        /// What a hull's traits add to one stat: <see cref="RevampComponentCatalog.HullTraitSharePercent"/> of the summed
        /// value, rounded half away from zero; 0 for a stat a hull does not apply.
        /// </summary>
        public static int HullSum(IEnumerable<ShipComponentTraitType> traits, ShipTraitStat stat)
        {
            if (!IsHullStat(stat))
                return 0;

            var share = Sum(traits, stat) * RevampComponentCatalog.HullTraitSharePercent / 100.0;
            return (int)Math.Round(share, MidpointRounding.AwayFromZero);
        }

        /// <summary>One trait's effects on a hull as players read them, for example "+3% hull, +3% resistances, -1% speed".</summary>
        public static string DescribeHullEffects(ShipComponentTrait trait) => DescribeHullEffects(trait, 1);

        /// <summary>What <paramref name="copies"/> copies of one trait add to a hull together, as players read it.</summary>
        public static string DescribeHullEffects(ShipComponentTrait trait, int copies)
        {
            var text = DescribeHullTotals(Enumerable.Repeat(trait.Type, Math.Max(1, copies)));
            return text.Length == 0 ? "no effect on a hull" : text;
        }

        /// <summary>
        /// What the traits add to a hull together, one part per hull stat in the order the traits first name it, for example
        /// "+6% speed, +12 Evasion"; empty when they add nothing. Each stat is summed before rounding, as the hull applies it.
        /// </summary>
        private static string DescribeHullTotals(IEnumerable<ShipComponentTraitType> traits)
        {
            var list = traits.ToList();
            var stats = list.Select(Get).Where(x => x != null)
                .SelectMany(x => x.Effects.Select(e => e.Stat)).Distinct();
            var parts = new List<string>();
            foreach (var stat in stats)
            {
                var value = HullSum(list, stat);
                if (value == 0)
                    continue;

                var unit = stat is ShipTraitStat.Evasion ? string.Empty : "%";
                parts.Add($"{(value > 0 ? "+" : string.Empty)}{value}{unit} {HullStatText(stat)}");
            }

            return string.Join(", ", parts);
        }

        private static string HullStatText(ShipTraitStat stat) => stat switch
        {
            ShipTraitStat.Damage => "weapon damage",
            ShipTraitStat.Accuracy => "Accuracy",
            ShipTraitStat.Hull => "max hull",
            ShipTraitStat.Shield => "max shield",
            ShipTraitStat.Capacitor => "max capacitor",
            ShipTraitStat.CapacitorRegen => "capacitor regen",
            ShipTraitStat.Defense => "Defense",
            ShipTraitStat.Resistance => "resistances",
            ShipTraitStat.Evasion => "Evasion",
            ShipTraitStat.Speed => "speed",
            _ => stat.ToString(),
        };

        /// <summary>
        /// One examine line per hull trait, with what it does on the hull. Copies of one trait share a line with their
        /// count and what they add together, for example "Lightweight x6: +6% speed, +12 Evasion".
        /// </summary>
        public static List<string> DescribeHullLines(IEnumerable<ShipComponentTraitType> traits) =>
            Counted(traits)
                .Select(x => $"{CountedName(x.Trait, x.Copies)}: {DescribeHullEffects(x.Trait, x.Copies)}")
                .ToList();

        /// <summary>The known traits in first-seen order, each with how many copies the list holds.</summary>
        private static List<(ShipComponentTrait Trait, int Copies)> Counted(IEnumerable<ShipComponentTraitType> traits) =>
            (traits ?? Enumerable.Empty<ShipComponentTraitType>())
                .GroupBy(x => x)
                .Select(g => (Trait: Get(g.Key), Copies: g.Count()))
                .Where(x => x.Trait != null)
                .ToList();

        private static string CountedName(ShipComponentTrait trait, int copies) =>
            copies > 1 ? $"{trait.Name} x{copies}" : trait.Name;

        /// <summary>The trait names in first-seen order, copies counted: "Reinforced, Lightweight x6".</summary>
        private static List<string> CountedNames(IEnumerable<ShipComponentTraitType> traits) =>
            Counted(traits).Select(x => CountedName(x.Trait, x.Copies)).ToList();

        // Item storage

        /// <summary>Reads the stored trait numbers; unknown numbers are dropped.</summary>
        public static List<ShipComponentTraitType> Parse(string stored)
        {
            var traits = new List<ShipComponentTraitType>();
            if (string.IsNullOrWhiteSpace(stored))
                return traits;

            foreach (var part in stored.Split(','))
            {
                if (int.TryParse(part.Trim(), out var id) && _traits.ContainsKey((ShipComponentTraitType)id))
                    traits.Add((ShipComponentTraitType)id);
            }

            return traits;
        }

        public static string Format(IEnumerable<ShipComponentTraitType> traits) =>
            string.Join(",", (traits ?? Enumerable.Empty<ShipComponentTraitType>())
                .Where(x => x != ShipComponentTraitType.None).Select(x => ((int)x).ToString()));

        /// <summary>
        /// The item's name with its traits, for example "Laser Cannon Mk III [Focused]" or, for a deed holding copies of one
        /// trait, "Ship Deed: Czerka Armored Transport [Lightweight x6]".
        /// </summary>
        public static string DecoratedName(string baseName, IEnumerable<ShipComponentTraitType> traits)
        {
            var names = CountedNames(traits);
            return names.Count == 0 ? baseName : $"{baseName} [{string.Join(", ", names)}]";
        }

        /// <summary>
        /// A fitted module's tooltip in Ship Management: its name with its traits, then what each trait does, on one line
        /// (a NUI tooltip shows a line break as '?'), for example "Laser Cannon Mk III [Focused] - Focused: +6% Accuracy, -3% DMG".
        /// </summary>
        public static string ModuleTooltip(string name, IEnumerable<ShipComponentTraitType> traits)
        {
            var lines = DescribeLines(traits);
            return lines.Count == 0
                ? name
                : DecoratedName(name, traits) + " - " + string.Join("; ", lines);
        }

        /// <summary>
        /// Ship Management's hull trait line: "Hull traits: Reinforced, Lightweight x6", or "Hull traits: none". Copies of
        /// one trait are counted rather than repeated.
        /// </summary>
        public static string HullTraitsText(IEnumerable<ShipComponentTraitType> traits)
        {
            var names = CountedNames(traits);
            return names.Count == 0 ? "Hull traits: none" : $"Hull traits: {string.Join(", ", names)}";
        }

        /// <summary>The Ship HUD's Hull Traits value: the hull's trait names with copies counted, or "None" (W11k).</summary>
        public static string HullTraitNames(IEnumerable<ShipComponentTraitType> traits)
        {
            var names = CountedNames(traits);
            return names.Count == 0 ? "None" : string.Join(", ", names);
        }

        /// <summary>
        /// Ship Management's hull trait tooltip: what all the hull's traits add together, on one line (a NUI tooltip shows a
        /// line break as '?'), for example "Together: +6% speed, +12 Evasion, -18% max hull, -18% resistances".
        /// </summary>
        public static string HullTraitsTooltip(IEnumerable<ShipComponentTraitType> traits)
        {
            var list = (traits ?? Enumerable.Empty<ShipComponentTraitType>()).Where(x => Get(x) != null).ToList();
            if (list.Count == 0)
                return "A hull built from traited components inherits their traits at half value.";

            var effects = DescribeHullTotals(list);
            return effects.Length == 0 ? "Together: no effect on a hull." : $"Together: {effects}";
        }

        /// <summary>One examine line per trait, for example "Focused: +6% Accuracy, -3% DMG".</summary>
        public static List<string> DescribeLines(IEnumerable<ShipComponentTraitType> traits) =>
            (traits ?? Enumerable.Empty<ShipComponentTraitType>())
                .Select(Get).Where(x => x != null)
                .Select(x => $"{x.Name}{(x.Kind == ShipTraitKind.Rare ? " (rare)" : string.Empty)}: {x.Description}")
                .ToList();

        // Salvage

        /// <summary>The chance per salvage cycle (0-100) that a wreck also yields one salvaged component.</summary>
        public static int SalvagedComponentPercent(WreckDifficulty difficulty) =>
            RevampComponentCatalog.SalvagedComponentPercent.TryGetValue(difficulty, out var percent) ? percent : 0;

        /// <summary>The chance (0-100) a salvaged component's trait is rare: the wreck's chance plus Trait Hunter's points.</summary>
        public static int RareTraitPercent(WreckDifficulty difficulty, int traitHunterBonus)
        {
            var basePercent = RevampComponentCatalog.RareTraitPercent.TryGetValue(difficulty, out var percent) ? percent : 0;
            return Math.Clamp(basePercent + Math.Max(0, traitHunterBonus), 0, 100);
        }

        /// <summary>The traits of one kind a family's components can carry.</summary>
        public static List<ShipComponentTrait> Pool(ShipComponentFamily family, ShipTraitKind kind) =>
            RevampComponentCatalog.Traits.Where(x => x.Kind == kind && x.Families.Contains(family)).ToList();

        /// <summary>
        /// Rolls one salvage cycle's salvaged component. <paramref name="next"/> returns a number from 0 to its
        /// argument minus 1. Returns null when the cycle yields none. The component is of the wreck's tier (tier 6
        /// wrecks give tier 5) and a random salvage family, and carries a trait: a rare one at
        /// <see cref="RareTraitPercent"/>, otherwise one of the family's common traits. A family with neither (life
        /// support, whose variants only crafting makes) comes plain.
        /// </summary>
        public static (string Resref, ShipComponentTraitType Trait)? RollSalvagedComponent(
            int wreckTier,
            WreckDifficulty difficulty,
            int traitHunterBonus,
            Func<int, int> next)
        {
            if (next(100) >= SalvagedComponentPercent(difficulty))
                return null;

            var families = RevampComponentCatalog.SalvageFamilies;
            var family = families[next(families.Count)];
            var rare = next(100) < RareTraitPercent(difficulty, traitHunterBonus);
            var pool = Pool(family, rare ? ShipTraitKind.Rare : ShipTraitKind.Common);
            if (pool.Count == 0)
                pool = Pool(family, ShipTraitKind.Common);

            return (ComponentResref(family, wreckTier), pool.Count == 0 ? ShipComponentTraitType.None : pool[next(pool.Count)].Type);
        }
    }
}
