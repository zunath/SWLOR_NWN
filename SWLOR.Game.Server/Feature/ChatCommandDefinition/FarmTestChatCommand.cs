using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.FarmingService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.LogService;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    /// <summary>
    /// Test-server shortcut for farming: skip hours of your own crops, animals, vat batch and farmhands, so a whole farm loop
    /// fits in one sitting. It exists only where <see cref="TestServerCommandRules"/> allows it.
    /// </summary>
    public class FarmTestChatCommand: IChatCommandListDefinition
    {
        private readonly ChatCommandBuilder _builder = new();

        public Dictionary<string, ChatCommandDetail> BuildChatCommands()
        {
            var settings = ApplicationSettings.Get();
            return BuildChatCommands(settings.ServerEnvironment, settings.ServerEnvironmentIsExplicit);
        }

        public Dictionary<string, ChatCommandDetail> BuildChatCommands(ServerEnvironmentType environment, bool environmentIsExplicit)
        {
            if (!TestServerCommandRules.IsAvailable(environment, environmentIsExplicit))
                return new Dictionary<string, ChatCommandDetail>();

            SkipTime();

            return _builder.Build();
        }

        private void SkipTime()
        {
            _builder.Create("farmskip", "fskip")
                .Description($"Test server: skips hours of your crops, animals, vat batch and farmhands, such as /farmskip 20. No number skips {FarmTestTools.DefaultSkipHours}. Unfed animals and ripe crops can be lost, as in real time.")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) => FarmTestTools.TryParseHours(args, out _)
                    ? string.Empty
                    : $"Name 1 to {FarmTestTools.MaxSkipHours} hours, such as /farmskip 20.")
                .Action((user, target, location, args) =>
                {
                    FarmTestTools.TryParseHours(args, out var hours);
                    var playerId = GetObjectUUID(user);

                    // Bring everything up to now first, so only the skipped hours are replayed afterwards.
                    Settle(playerId, DateTime.UtcNow);
                    var plots = Plots(playerId);
                    var animals = Animals(playerId);
                    var jobs = Jobs(playerId);
                    var farmhands = OwnFarmhands(playerId);
                    if (plots.Count == 0 && animals.Count == 0 && jobs.Count == 0 && farmhands.Count == 0)
                    {
                        SendMessageToPC(user, "You have no crops, animals, vat batch or farmhand to skip time for.");
                        return;
                    }

                    var by = TimeSpan.FromHours(hours);
                    foreach (var plot in plots)
                    {
                        FarmTestTools.Age(plot, by);
                        DB.Set(plot);
                    }
                    foreach (var animal in animals)
                    {
                        FarmTestTools.Age(animal, by);
                        DB.Set(animal);
                    }
                    foreach (var job in jobs)
                    {
                        FarmTestTools.Age(job, by);
                        DB.Set(job);
                    }
                    foreach (var farmhand in farmhands)
                    {
                        FarmTestTools.Age(farmhand, by);
                        DB.Set(farmhand);
                    }

                    var now = DateTime.UtcNow;
                    Settle(playerId, now);
                    var plotsLeft = Plots(playerId);
                    var animalsLeft = Animals(playerId);
                    foreach (var plot in plotsLeft)
                        Farming.RefreshName(plot.PlotId);

                    // The open window would keep showing the old countdown.
                    Gui.CloseWindow(user, GuiWindowType.GardenPlot, user);
                    Log.Write(LogGroup.Property, $"Test command: '{GetName(user)}' ({playerId}) skipped {hours} farming hours.");
                    SendMessageToPC(user, FarmTestTools.Describe(
                        hours, plotsLeft, animalsLeft, jobs, plots.Count - plotsLeft.Count, animals.Count - animalsLeft.Count, now));
                });
        }

        /// <summary>Runs the farmhands, and removes the crops that withered and the animals that wandered off.</summary>
        private static void Settle(string playerId, DateTime now)
        {
            foreach (var farmhand in OwnFarmhands(playerId))
                Farmhands.CatchUp(farmhand.TargetId);
            foreach (var plot in Plots(playerId))
                Farming.RemoveWitheredCrop(plot.PlotId, now);
            foreach (var animal in Animals(playerId))
                Corrals.LoadAnimal(animal.Id, now);
        }

        private static List<GardenPlot> Plots(string playerId) =>
            Search(new DBQuery<GardenPlot>().AddFieldSearch(nameof(GardenPlot.PlanterPlayerId), playerId, false));

        private static List<Livestock> Animals(string playerId) =>
            Search(new DBQuery<Livestock>().AddFieldSearch(nameof(Livestock.OwnerPlayerId), playerId, false));

        private static List<FermentationJob> Jobs(string playerId) =>
            Search(new DBQuery<FermentationJob>().AddFieldSearch(nameof(FermentationJob.OwnerPlayerId), playerId, false));

        private static List<Farmhand> OwnFarmhands(string playerId) =>
            Search(new DBQuery<Farmhand>().AddFieldSearch(nameof(Farmhand.OwnerPlayerId), playerId, false));

        private static List<T> Search<T>(DBQuery<T> query) where T : EntityBase
        {
            var count = checked((int)DB.SearchCount(query));
            return count <= 0 ? new List<T>() : DB.Search(query.AddPaging(count, 0)).ToList();
        }
    }
}
