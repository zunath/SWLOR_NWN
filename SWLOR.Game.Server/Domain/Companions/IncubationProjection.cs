using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Read-only incubation math shared by the incubator window, the mutation roll and tests:
    /// which mutations a job qualifies for, the odds of each outcome, and how far a job is
    /// from a known recipe.
    /// </summary>
    public class IncubationProjection
    {
        public const int NumberOfStages = 3;
        public const int MaxStageIncrease = 100; // 10.0%
        public const int MaxPurity = 1000; // 100.0%

        /// <summary>How many enzyme stats share a line of an incubator enzyme slot.</summary>
        private const int EnzymeStatsPerLine = 2;

        private static readonly ImmutableList<IncubationStatType> MainPurityStatsItems = ImmutableList.Create<IncubationStatType>(
            IncubationStatType.AttackPurity,
            IncubationStatType.AccuracyPurity,
            IncubationStatType.EvasionPurity,
            IncubationStatType.LearningPurity,
            IncubationStatType.PhysicalDefensePurity,
            IncubationStatType.ForceDefensePurity,
            IncubationStatType.XPPenalty
        );

        public static IReadOnlyList<IncubationStatType> MainPurityStats => MainPurityStatsItems;

        private static readonly ImmutableList<IncubationStatType> ResistancePurityStatsItems = ImmutableList.Create<IncubationStatType>(
            IncubationStatType.FireResistancePurity,
            IncubationStatType.PoisonResistancePurity,
            IncubationStatType.ElectricalResistancePurity,
            IncubationStatType.IceResistancePurity,
            IncubationStatType.MindResistancePurity,
            IncubationStatType.MobilityResistancePurity,
            IncubationStatType.TraumaResistancePurity,
            IncubationStatType.DisruptionResistancePurity
        );

        public static IReadOnlyList<IncubationStatType> ResistancePurityStats => ResistancePurityStatsItems;

        private static readonly FrozenDictionary<IncubationStatType, (string Name, string Short, string Tooltip)> StatText = new Dictionary<IncubationStatType, (string Name, string Short, string Tooltip)>
        {
            { IncubationStatType.MutationChance, ("Mutation", "Mut", "Chance the egg becomes a different beast than its DNA.") },
            { IncubationStatType.AttackPurity, ("Attack", "Atk", "Improves the beast's attack rating.") },
            { IncubationStatType.AccuracyPurity, ("Accuracy", "Acc", "Improves the beast's accuracy.") },
            { IncubationStatType.EvasionPurity, ("Evasion", "Eva", "Improves the beast's evasion.") },
            { IncubationStatType.LearningPurity, ("Learning", "Lrn", "Increases the XP the beast earns from defeating enemies.") },
            { IncubationStatType.PhysicalDefensePurity, ("Phys. defense", "PDef", "Improves the beast's physical defense.") },
            { IncubationStatType.ForceDefensePurity, ("Force defense", "FDef", "Improves the beast's force defense.") },
            { IncubationStatType.FireResistancePurity, ("Fire res.", "Fire", "Improves the beast's fire resistance.") },
            { IncubationStatType.PoisonResistancePurity, ("Poison res.", "Pois", "Improves the beast's poison resistance.") },
            { IncubationStatType.ElectricalResistancePurity, ("Elec. res.", "Elec", "Improves the beast's electrical resistance.") },
            { IncubationStatType.IceResistancePurity, ("Ice res.", "Ice", "Improves the beast's ice resistance.") },
            { IncubationStatType.MindResistancePurity, ("Mind res.", "Mind", "Improves the beast's mind resistance.") },
            { IncubationStatType.MobilityResistancePurity, ("Mobility res.", "Mob", "Improves the beast's mobility resistance.") },
            { IncubationStatType.TraumaResistancePurity, ("Trauma res.", "Trau", "Improves the beast's trauma resistance.") },
            { IncubationStatType.DisruptionResistancePurity, ("Disruption res.", "Disr", "Improves the beast's disruption resistance.") },
            { IncubationStatType.XPPenalty, ("XP penalty", "XP pen", "Increases the XP the beast needs to level up.") },
        }.ToFrozenDictionary();

        private static readonly FrozenDictionary<IncubationStatType, ResistanceType> ResistanceByStat = new Dictionary<IncubationStatType, ResistanceType>
        {
            { IncubationStatType.FireResistancePurity, ResistanceType.Fire },
            { IncubationStatType.PoisonResistancePurity, ResistanceType.Poison },
            { IncubationStatType.ElectricalResistancePurity, ResistanceType.Electrical },
            { IncubationStatType.IceResistancePurity, ResistanceType.Ice },
            { IncubationStatType.MindResistancePurity, ResistanceType.Mind },
            { IncubationStatType.MobilityResistancePurity, ResistanceType.Mobility },
            { IncubationStatType.TraumaResistancePurity, ResistanceType.Trauma },
            { IncubationStatType.DisruptionResistancePurity, ResistanceType.Disruption },
        }.ToFrozenDictionary();

        private readonly IBeastIncubationService _beastIncubation;
        private readonly IncubationJob _baseJob;
        private readonly IncubationJob _projectedJob;
        private readonly int _openStages;

        private IncubationProjection(IBeastIncubationService beastIncubation, IncubationJob baseJob, IncubationJob projectedJob, int openStages)
        {
            _beastIncubation = beastIncubation;
            _baseJob = baseJob;
            _projectedJob = projectedJob;
            _openStages = openStages;
        }

        public static bool IsKnownStat(IncubationStatType stat) => StatText.ContainsKey(stat);
        public static string GetStatName(IncubationStatType stat) => StatText.TryGetValue(stat, out var text) ? text.Name : stat.ToString();
        public static string GetShortStatName(IncubationStatType stat) => StatText.TryGetValue(stat, out var text) ? text.Short : stat.ToString();
        public static string GetStatTooltip(IncubationStatType stat) => StatText.TryGetValue(stat, out var text) ? text.Tooltip : string.Empty;
        public static ResistanceType GetResistanceType(IncubationStatType stat) => ResistanceByStat[stat];

        /// <summary>
        /// Adds one stage's enzyme total for a stat to its current value. A stat rises by at most 10% per stage and
        /// never past 100%; whatever the enzymes offered beyond that is reported as over the cap. A bonus (Erratic
        /// Genius's mutation chance) is added after the stage cap, so only the 100% cap limits it. All values are in
        /// tenths of a percent: the new value, how much it rose, and how much of what was offered the caps discarded.
        /// </summary>
        public static (int Total, int Gain, int OverCap) ApplyStage(int baseValue, int enzymeTotal, int bonus = 0)
        {
            var offered = Math.Max(0, enzymeTotal);
            var extra = Math.Max(0, bonus);
            var total = Math.Min(baseValue + Math.Min(offered, MaxStageIncrease) + extra, MaxPurity);
            var gain = total - Math.Min(baseValue, MaxPurity);
            return (total, gain, offered + extra - gain);
        }

        /// <summary>
        /// The value, over-cap and tooltip text of one incubator purity row, from <see cref="ApplyStage"/>'s result.
        /// </summary>
        public static (string Text, string OverCap, string Tooltip) FormatPurityRow(string tooltip, (int Total, int Gain, int OverCap) stage)
        {
            return (FormatPurity(stage.Total / 10f, stage.Gain / 10f),
                FormatOverCap(stage.OverCap / 10f),
                stage.OverCap > 0 ? $"{tooltip} {DescribeLoss("Enzymes offer", stage.Gain, stage.OverCap)}" : tooltip);
        }

        /// <summary>
        /// The collapsed row that stands for the eight resistances: the value, gain and over-cap columns show their
        /// averages, and the tooltip gives the totals the caps discard.
        /// </summary>
        public static (string Text, string OverCap, string Tooltip) FormatResistanceSummaryRow(IReadOnlyList<(int Total, int Gain, int OverCap)> stages)
        {
            var gain = stages.Sum(x => x.Gain);
            var overCap = stages.Sum(x => x.OverCap);
            const string average = "Average of the eight resistance purities.";

            return (FormatPurity((float)stages.Average(x => x.Total) / 10f, gain / 10f / stages.Count),
                FormatOverCap(overCap / 10f / stages.Count),
                overCap > 0
                    ? $"{average} {DescribeLoss("In all, enzymes offer", gain, overCap)}"
                    : $"{average} Use Show resistances to see each one.");
        }

        /// <summary>The incubator's mutation chance line, from <see cref="ApplyStage"/>'s result.</summary>
        public static string FormatMutationChance((int Total, int Gain, int OverCap) stage)
        {
            var chance = $"Chance: {stage.Total / 10f:0.0}%";
            if (stage.OverCap > 0)
                return $"{chance} (+{stage.Gain / 10f:0.0}, {stage.OverCap / 10f:0.0} over cap)";

            return stage.Gain > 0 ? $"{chance} (+{stage.Gain / 10f:0.0} this stage)" : chance;
        }

        private static string FormatPurity(float percent, float gain)
        {
            return gain > 0f ? $"{percent:0.0}% (+{gain:0.0})" : $"{percent:0.0}%";
        }

        // An average can be above zero yet round to 0.0, so it shows as under 0.1 instead of vanishing.
        private static string FormatOverCap(float overCap)
        {
            if (overCap <= 0f)
                return string.Empty;

            return overCap < 0.05f ? "<0.1 over" : $"{overCap:0.0} over";
        }

        // Tooltips are one line that never wraps, so this stays short enough to fit a 1280-wide screen.
        private static string DescribeLoss(string lead, int gain, int overCap)
        {
            return $"{lead} +{(gain + overCap) / 10f:0.0}, the caps keep +{gain / 10f:0.0}, {overCap / 10f:0.0} is lost.";
        }

        /// <summary>
        /// Lists an enzyme's stats for its incubator slot, two to a line, for example "Atk+6.5 Eva+4.5". An enzyme's
        /// five stats take three lines.
        /// </summary>
        public static string FormatEnzymeStats(IEnumerable<(IncubationStatType Stat, int Value)> stats)
        {
            var lines = stats
                .Select(x => $"{GetShortStatName(x.Stat)}+{x.Value / 10f:0.0}")
                .Chunk(EnzymeStatsPerLine)
                .Select(line => string.Join(" ", line))
                .ToList();

            return lines.Count == 0 ? "No stats" : string.Join("\n", lines);
        }

        /// <summary>
        /// Builds a projection of a job (null for a job not started yet) plus the enzymes waiting in the
        /// incubator's slots for the next stage.
        /// </summary>
        public static IncubationProjection Create(
            IBeastIncubationService beastIncubation,
            IncubationJob job,
            EnzymeColorType pendingLyase,
            EnzymeColorType pendingIsomerase,
            EnzymeColorType pendingHydrolase,
            int projectedMutationChance,
            bool hasPendingStage)
        {
            var baseJob = CopyColors(job);
            var projected = CopyColors(job);
            projected.MutationChance = projectedMutationChance;

            if (hasPendingStage)
            {
                AddColor(projected.LyaseColors, pendingLyase);
                AddColor(projected.IsomeraseColors, pendingIsomerase);
                AddColor(projected.HydrolaseColors, pendingHydrolase);
            }

            var openStages = Math.Max(0, NumberOfStages - (job?.CurrentStage ?? 0));
            return new IncubationProjection(beastIncubation, baseJob, projected, openStages);
        }

        private static IncubationJob CopyColors(IncubationJob job)
        {
            var copy = new IncubationJob();
            if (job == null)
                return copy;

            copy.CurrentStage = job.CurrentStage;
            copy.MutationChance = job.MutationChance;
            foreach (var (color, count) in job.LyaseColors) copy.LyaseColors[color] = count;
            foreach (var (color, count) in job.IsomeraseColors) copy.IsomeraseColors[color] = count;
            foreach (var (color, count) in job.HydrolaseColors) copy.HydrolaseColors[color] = count;
            return copy;
        }

        private static void AddColor(Dictionary<EnzymeColorType, int> counts, EnzymeColorType color)
        {
            if (color == EnzymeColorType.Invalid)
                return;

            counts.TryGetValue(color, out var current);
            counts[color] = current + 1;
        }

        /// <summary>
        /// Checks a known recipe against this projection, one line per requirement, plus a short summary
        /// of what is still missing.
        /// </summary>
        public MutationRecipeReport Evaluate(MutationDetail mutation, DayOfWeek today)
        {
            var lines = new List<MutationRequirementLine>();
            var missingEnzymes = 0;
            var otherUnmet = false;
            var reachable = true;
            var dayMet = true;

            foreach (var requirement in mutation.Requirements)
            {
                switch (requirement)
                {
                    case MutationRequirementEnzyme enzyme:
                        reachable &= AddEnzymeLines(lines, ref missingEnzymes, "lyase", enzyme.LyaseEnzymeColors, _baseJob.LyaseColors, _projectedJob.LyaseColors);
                        reachable &= AddEnzymeLines(lines, ref missingEnzymes, "isomerase", enzyme.IsomeraseEnzymeColors, _baseJob.IsomeraseColors, _projectedJob.IsomeraseColors);
                        reachable &= AddEnzymeLines(lines, ref missingEnzymes, "hydrolase", enzyme.HydrolaseEnzymeColors, _baseJob.HydrolaseColors, _projectedJob.HydrolaseColors);
                        break;
                    case MutationRequirementDayOfWeek day:
                        dayMet = day.IsMetOn(today);
                        lines.Add(new MutationRequirementLine($"Complete {day.DescribeDays(true)} (UTC)", dayMet, true));
                        break;
                    default:
                        var met = string.IsNullOrWhiteSpace(_beastIncubation.CheckRequirements(requirement, _projectedJob));
                        lines.Add(new MutationRequirementLine(BeastIncubationService.GetRequirementDescription(requirement), met, false));
                        otherUnmet |= !met;
                        break;
                }
            }

            string summary;
            var ready = missingEnzymes == 0 && !otherUnmet && dayMet;
            if (!reachable)
                summary = "Out of reach for this job";
            else if (missingEnzymes > 0)
                summary = missingEnzymes == 1 ? "1 more enzyme needed" : $"{missingEnzymes} more enzymes needed";
            else if (otherUnmet)
                summary = "Not ready yet";
            else
                summary = dayMet ? "Requirements met" : "Enzymes met - wait for the day";

            return new MutationRecipeReport(lines, summary, ready);
        }

        private bool AddEnzymeLines(
            List<MutationRequirementLine> lines,
            ref int missingEnzymes,
            string typeName,
            Dictionary<EnzymeColorType, int> required,
            Dictionary<EnzymeColorType, int> baseCounts,
            Dictionary<EnzymeColorType, int> projectedCounts)
        {
            var neededFromOpenStages = 0;
            foreach (var (color, count) in required)
            {
                projectedCounts.TryGetValue(color, out var have);
                baseCounts.TryGetValue(color, out var already);
                var colorName = color.ToString().ToLower();

                lines.Add(new MutationRequirementLine($"{colorName} {typeName} {Math.Min(have, count)}/{count}", have >= count, false));
                missingEnzymes += Math.Max(0, count - have);

                neededFromOpenStages += Math.Max(0, count - already);
            }

            // Each stage takes one enzyme of each type, so the open stages cap how many more of a type can go in.
            return neededFromOpenStages <= _openStages;
        }

        /// <summary>
        /// The mutations a finished job qualifies for, judged at the current server time.
        /// </summary>
        public static List<MutationDetail> GetEligibleMutations(IBeastIncubationService beastIncubation, BeastDetail beast, IncubationJob job)
        {
            return beast.PossibleMutations
                .Where(mutation => mutation.Requirements.All(requirement =>
                    string.IsNullOrWhiteSpace(beastIncubation.CheckRequirements(requirement, job))))
                .ToList();
        }

        /// <summary>
        /// The chance of each possible result if the job is completed now: each eligible mutation's share of the
        /// mutation chance by weight, and the DNA's own beast for the rest.
        /// </summary>
        public static List<IncubationOutcome> GetOutcomes(IBeastIncubationService beastIncubation, BeastDetail beast, IncubationJob job, bool mutationAllowed)
        {
            var outcomes = new List<IncubationOutcome>();
            var eligible = mutationAllowed ? GetEligibleMutations(beastIncubation, beast, job) : new List<MutationDetail>();
            var totalWeight = eligible.Sum(x => Math.Max(0, x.Weight));
            var chance = Math.Clamp(job.MutationChance, 0, 1000) / 10f;

            if (totalWeight <= 0)
                chance = 0f;

            foreach (var mutation in eligible.Where(x => x.Weight > 0))
            {
                outcomes.Add(new IncubationOutcome(mutation.Type, chance * mutation.Weight / totalWeight));
            }

            outcomes.Add(new IncubationOutcome(job.BeastDNAType, 100f - chance));
            return outcomes;
        }
    }
}
