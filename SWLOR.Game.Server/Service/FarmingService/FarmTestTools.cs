using System.Collections.Generic;
using System.Globalization;
using SWLOR.Game.Server.Service.EnzymeCultureService;
using SWLOR.Game.Server.Service.LivestockService;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.FarmingService
{
    /// <summary>
    /// The test-server farming shortcut: moves every clock on a tester's own farming records back, so the normal farming,
    /// livestock, farmhand and vat rules see that much time as already passed. No live timing changes.
    /// </summary>
    public static class FarmTestTools
    {
        public const int DefaultSkipHours = 24;

        /// <summary>Saplings, the slowest crop, ripen in this long, and animals take this long to grow up.</summary>
        public const int MaxSkipHours = 72;

        /// <summary>The hours named by the command's argument: none means <see cref="DefaultSkipHours"/>.</summary>
        public static bool TryParseHours(string[] args, out int hours)
        {
            hours = DefaultSkipHours;
            if (args == null || args.Length == 0 || string.IsNullOrWhiteSpace(args[0]))
                return true;

            return args.Length == 1 &&
                   int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours) &&
                   hours is >= 1 and <= MaxSkipHours;
        }

        public static void Age(GardenPlot plot, TimeSpan by)
        {
            plot.PlantedUtc -= by;
            plot.TendReadyUtc -= by;
            plot.RipeUtc -= by;
            plot.WitherUtc -= by;
            plot.LastProcessedUtc -= by;
        }

        public static void Age(Livestock animal, TimeSpan by)
        {
            animal.PlacedUtc -= by;
            animal.LastFedUtc -= by;
            animal.LastCollectedUtc -= by;
            animal.NoProductsUntilUtc -= by;
            animal.LastProcessedUtc -= by;
        }

        public static void Age(FermentationJob job, TimeSpan by)
        {
            job.StartedUtc -= by;
            job.CompleteUtc -= by;
        }

        public static void Age(Farmhand farmhand, TimeSpan by) => farmhand.LastProcessedUtc -= by;

        /// <summary>What the tester is told: how the farm stands after the skip, and what the skipped time cost.</summary>
        public static string Describe(
            int hours,
            IReadOnlyCollection<GardenPlot> plots,
            IReadOnlyCollection<Livestock> animals,
            IReadOnlyCollection<FermentationJob> jobs,
            int cropsLost,
            int animalsLost,
            DateTime now)
        {
            var ripe = 0;
            var growing = 0;
            foreach (var plot in plots)
            {
                if (FarmingRules.GetStage(plot, now) == GardenPlotStage.Ripe)
                    ripe++;
                else
                    growing++;
            }

            var adults = 0;
            foreach (var animal in animals)
            {
                if (LivestockRules.IsAdult(animal, now))
                    adults++;
            }

            var finished = 0;
            foreach (var job in jobs)
            {
                if (EnzymeCultureRules.IsComplete(job, now))
                    finished++;
            }

            var text = $"Skipped {hours} {(hours == 1 ? "hour" : "hours")} of your farming time. " +
                       $"Crops: {ripe} ripe, {growing} growing. " +
                       $"Animals: {adults} adult, {animals.Count - adults} young. " +
                       $"Vat batches: {finished} ready, {jobs.Count - finished} running.";
            if (cropsLost > 0)
                text += $" Withered in that time: {cropsLost}.";
            if (animalsLost > 0)
                text += $" Wandered off unfed: {animalsLost}.";

            return text;
        }
    }
}
