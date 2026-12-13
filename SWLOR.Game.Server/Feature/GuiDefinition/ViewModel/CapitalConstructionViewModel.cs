using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.StationService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    /// <summary>
    /// The Shipyard console's Capital construction window: the hulls under construction at this Shipyard (and the viewer's own hull when its
    /// Shipyard was lost), with deposit for anyone and claim, cancel and resume for the builder.
    /// </summary>
    public class CapitalConstructionViewModel : GuiViewModelBase<CapitalConstructionViewModel, CapitalConstructionPayload>, IGuiAcceptsPriceChange
    {
        public const string ContentElement = "capital_construction_content";
        public const string MainContentPartial = "CAPITAL_CONSTRUCTION_MAIN";

        private const float DepositRefreshDelaySeconds = 1f;

        private string _buildingId = string.Empty;
        private List<string> _jobIds = new();
        private bool _loading;

        public string Instructions { get => Get<string>(); set => Set(value); }
        public GuiColor InstructionsColor { get => Get<GuiColor>(); set => Set(value); }
        public string HeaderText { get => Get<string>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> JobOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SelectedJobIndex
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    ShowSelected();
            }
        }

        public bool HasJob { get => Get<bool>(); set => Set(value); }
        public string BuilderText { get => Get<string>(); set => Set(value); }
        public string StatusText { get => Get<string>(); set => Set(value); }
        public string ProgressText { get => Get<string>(); set => Set(value); }
        public string ChargeText { get => Get<string>(); set => Set(value); }
        public string EscrowText { get => Get<string>(); set => Set(value); }
        public string DroidText { get => Get<string>(); set => Set(value); }
        public string PaceText { get => Get<string>(); set => Set(value); }
        public string OwnJobText { get => Get<string>(); set => Set(value); }
        public bool OwnJobVisible { get => Get<bool>(); set => Set(value); }
        public bool CanDeposit { get => Get<bool>(); set => Set(value); }
        public bool CanClaim { get => Get<bool>(); set => Set(value); }
        public bool CanCancel { get => Get<bool>(); set => Set(value); }
        public bool CanResume { get => Get<bool>(); set => Set(value); }

        protected override void Initialize(CapitalConstructionPayload initialPayload)
        {
            _loading = true;
            _buildingId = initialPayload?.BuildingId ?? string.Empty;

            Instructions = string.Empty;
            InstructionsColor = GuiColor.Green;
            HeaderText = string.Empty;
            JobOptions = new GuiBindingList<GuiComboEntry>();
            SelectedJobIndex = 0;
            HasJob = false;
            BuilderText = string.Empty;
            StatusText = string.Empty;
            ProgressText = string.Empty;
            ChargeText = string.Empty;
            EscrowText = string.Empty;
            DroidText = string.Empty;
            PaceText = string.Empty;
            OwnJobText = string.Empty;
            OwnJobVisible = false;
            CanDeposit = false;
            CanClaim = false;
            CanCancel = false;
            CanResume = false;

            WatchOnClient(model => model.SelectedJobIndex);

            Refresh(null);
            _loading = false;

            ChangePartialView(ContentElement, MainContentPartial);
        }

        private string SelectedJobId =>
            SelectedJobIndex >= 0 && SelectedJobIndex < _jobIds.Count ? _jobIds[SelectedJobIndex] : string.Empty;

        /// <summary>Reloads this Shipyard's jobs, settling each, and keeps <paramref name="preferredId"/> (or the current hull) selected.</summary>
        private void Refresh(string preferredId)
        {
            var wasLoading = _loading;
            _loading = true;
            preferredId ??= SelectedJobId;

            var building = string.IsNullOrEmpty(_buildingId) ? null : DB.Get<WorldProperty>(_buildingId);
            var station = StationBuildings.GetStation(building);
            HeaderText = station == null
                ? "This Shipyard is gone."
                : $"{station.CustomName} Shipyard: Capital construction";

            var playerId = GetObjectUUID(Player);
            var jobs = station == null ? new List<CapitalConstructionJob>() : CapitalConstruction.GetJobsAt(_buildingId);
            foreach (var job in jobs)
                CapitalConstruction.Settle(job);

            var own = CapitalConstruction.GetJob(playerId);
            if (own != null && own.ShipyardBuildingId != _buildingId)
            {
                CapitalConstruction.Settle(own);
                if (own.Status == CapitalConstructionStatus.Unassigned)
                    jobs.Add(own);
            }

            OwnJobVisible = own != null && !string.IsNullOrEmpty(own.ShipyardBuildingId) && own.ShipyardBuildingId != _buildingId;
            OwnJobText = OwnJobVisible
                ? $"Your {own.HullName} is under construction at the {own.StationName} Shipyard: fund, claim or cancel it there."
                : string.Empty;

            _jobIds = jobs.Select(x => x.Id).ToList();
            var options = new GuiBindingList<GuiComboEntry>();
            for (var index = 0; index < jobs.Count; index++)
            {
                var job = jobs[index];
                var builder = PlayerName.GetPlainDisplayNameByPlayerId(Player, job.PlayerId, job.BuilderName);
                var mine = job.PlayerId == playerId ? " (yours)" : string.Empty;
                options.Add(new GuiComboEntry($"{job.HullName} - {builder}{mine}", index));
            }

            if (options.Count == 0)
                options.Add(new GuiComboEntry("No Capital hull is under construction here.", 0));

            JobOptions = options;
            HasJob = _jobIds.Count > 0;
            var selected = _jobIds.IndexOf(preferredId ?? string.Empty);
            if (selected < 0)
            {
                // The viewer's own hull first, then the first one listed.
                selected = Math.Max(0, jobs.FindIndex(x => x.PlayerId == playerId));
            }

            SelectedJobIndex = selected;
            ShowSelected();
            _loading = wasLoading;
        }

        private void ShowSelected()
        {
            var jobId = SelectedJobId;
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            // Days pass while the window is open: the hull is brought up to now each time it is shown.
            if (job != null)
                CapitalConstruction.Settle(job);
            if (job == null)
            {
                BuilderText = string.Empty;
                StatusText = HasJob ? "That construction no longer exists." : "A Capital hull's construction begins when its deed is crafted at this Shipyard.";
                ProgressText = string.Empty;
                ChargeText = string.Empty;
                EscrowText = string.Empty;
                DroidText = string.Empty;
                PaceText = string.Empty;
                CanDeposit = false;
                CanClaim = false;
                CanCancel = false;
                CanResume = false;
                return;
            }

            var playerId = GetObjectUUID(Player);
            var isBuilder = job.PlayerId == playerId;
            var droid = CapitalConstruction.GetDroidPercent(job);
            var builder = PlayerName.GetPlainDisplayNameByPlayerId(Player, job.PlayerId, job.BuilderName);

            BuilderText = $"Builder: {builder}. Started {job.StartedUtc:yyyy-MM-dd} (UTC).";
            StatusText = CapitalConstructionRules.DescribeStatus(job, droid);
            ProgressText = $"Progress: {CapitalConstructionRules.FormatWorkDays(job.Progress)} of " +
                           $"{CapitalConstructionRules.FormatWorkDays(job.RequiredProgress)} work-days.";
            ChargeText = $"Charge: {job.DailyCharge:N0} credits per work-day; {job.TotalCharged:N0} spent, " +
                         $"{CapitalConstructionRules.RemainingCharge(job):N0} still to pay.";
            EscrowText = job.Status == CapitalConstructionStatus.Complete
                ? "Escrow: empty."
                : $"Escrow: {job.Escrow:N0} credits. Deposits still needed: {CapitalConstructionRules.StillNeeded(job):N0} credits.";
            DroidText = string.IsNullOrEmpty(job.ShipyardBuildingId)
                ? "Droid: none, until a Shipyard takes the hull."
                : droid > 0
                    ? $"Droid: +{droid}% progress per paid day."
                    : "Droid: none assigned to this Shipyard.";
            PaceText = job.Status == CapitalConstructionStatus.Complete
                ? $"Finished {job.CompletedUtc:yyyy-MM-dd} (UTC)."
                : job.Status == CapitalConstructionStatus.Building
                    ? $"Days to finish at this pace: {CapitalConstructionRules.DaysLeft(job, droid)}, counting today's paid day. A day starts each UTC midnight."
                    : $"Days to finish at this pace: {CapitalConstructionRules.DaysLeft(job, droid)}, each paid from the escrow. A day starts each UTC midnight.";

            var here = job.ShipyardBuildingId == _buildingId;
            CanDeposit = here && job.DeliverySequence == 0 && job.Status != CapitalConstructionStatus.Complete &&
                         CapitalConstructionRules.StillNeeded(job) > 0;
            CanClaim = here && isBuilder && job.Status == CapitalConstructionStatus.Complete;
            CanCancel = isBuilder && job.Status != CapitalConstructionStatus.Complete;
            CanResume = isBuilder && job.Status == CapitalConstructionStatus.Unassigned;
        }

        private void Report(string error, string success)
        {
            if (!string.IsNullOrEmpty(error))
            {
                Instructions = error;
                InstructionsColor = GuiColor.Red;
                return;
            }

            Instructions = success;
            InstructionsColor = GuiColor.Green;
        }

        /// <summary>Reloads the hulls, bringing each up to now, and keeps the selected one.</summary>
        public Action OnClickRefresh() => () =>
        {
            Instructions = string.Empty;
            Refresh(null);
        };

        public Action OnClickDeposit() => () =>
        {
            var jobId = SelectedJobId;
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            if (job == null)
            {
                Refresh(null);
                return;
            }

            var payload = new PriceSelectionPayload(GuiWindowType.CapitalConstruction, jobId, 0, string.Empty, "Deposit:", "Deposit Credits");
            Gui.TogglePlayerWindow(Player, GuiWindowType.PriceSelection, payload, TetherObject);
        };

        public void ChangePrice(string recordId, int amount)
        {
            var error = CapitalConstruction.Deposit(Player, recordId, amount);
            Report(error, $"Deposited {amount:N0} credits.");
            Refresh(recordId);
            if (!string.IsNullOrEmpty(error))
                return;

            // The escrow takes the deposit once the character file holds the payment, a moment after this script.
            var token = WindowToken;
            DelayCommand(DepositRefreshDelaySeconds, () =>
            {
                if (token == WindowToken && Gui.IsWindowOpen(Player, GuiWindowType.CapitalConstruction))
                    Refresh(recordId);
            });
        }

        public Action OnClickClaim() => () =>
        {
            var jobId = SelectedJobId;
            Report(CapitalConstruction.Claim(Player, jobId, _buildingId), "The deed is in your inventory.");
            Refresh(null);
        };

        public Action OnClickResume() => () =>
        {
            var jobId = SelectedJobId;
            Report(CapitalConstruction.Resume(Player, jobId, _buildingId), "The hull's construction moved to this Shipyard.");
            Refresh(jobId);
        };

        public Action OnClickCancel() => () =>
        {
            var jobId = SelectedJobId;
            var job = string.IsNullOrEmpty(jobId) ? null : DB.Get<CapitalConstructionJob>(jobId);
            if (job == null)
            {
                Refresh(null);
                return;
            }

            ShowModal($"Cancel the {job.HullName}? Its escrow ({job.Escrow:N0} credits) comes back to you; the {job.TotalCharged:N0} credits " +
                      "already spent and the materials are lost.",
                () =>
                {
                    Report(CapitalConstruction.Cancel(Player, jobId), $"The {job.HullName}'s construction was cancelled.");
                    Refresh(null);
                },
                confirmText: "Cancel Build",
                cancelText: "Keep Building");
        };
    }
}
