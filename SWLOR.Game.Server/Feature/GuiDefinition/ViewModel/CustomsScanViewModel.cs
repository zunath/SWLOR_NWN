using System;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.TradeService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class CustomsScanViewModel : GuiViewModelBase<CustomsScanViewModel, CustomsScanPayload>
    {
        public const string MainContentElement = "customsscan_content";
        public const string MainContentPartial = "CUSTOMSSCAN_MAIN";

        private string _scanId = string.Empty;
        private int _countdownVersion;

        public string PatrolText { get => Get<string>(); set => Set(value); }
        public string FoundText { get => Get<string>(); set => Set(value); }
        public string FineText { get => Get<string>(); set => Set(value); }
        public string DeadlineText { get => Get<string>(); set => Set(value); }
        public bool CanPay { get => Get<bool>(); set => Set(value); }
        public bool IsPending { get => Get<bool>(); set => Set(value); }
        public bool CanSlice { get => Get<bool>(); set => Set(value); }
        public string PayDisabledTooltip { get => Get<string>(); set => Set(value); }
        public string SliceDisabledTooltip { get => Get<string>(); set => Set(value); }

        protected override void Initialize(CustomsScanPayload initialPayload)
        {
            _scanId = initialPayload?.ScanId ?? string.Empty;
            _countdownVersion++;
            var scan = GetScan();
            if (scan == null)
            {
                PatrolText = "Customs Scan";
                FoundText = "The patrol has no further business with you.";
                FineText = string.Empty;
                DeadlineText = string.Empty;
                CanPay = false;
                IsPending = false;
                CanSlice = false;
                PayDisabledTooltip = string.Empty;
                SliceDisabledTooltip = string.Empty;
            }
            else
            {
                var authority = CustomsRules.GetAuthorityName(scan.Authority);
                var gold = GetGold(Player);
                PatrolText = $"{authority} customs patrol";
                FoundText = $"The patrol's scan found goods the {authority} bans: {CustomsRules.Describe(scan.Goods)}. " +
                            "Pay the fine and surrender them, or run.";
                FineText = $"Fine: {scan.Fine} credits. You carry {gold}.";
                DeadlineText = CustomsRules.DeadlineText(scan.AnswerBy, DateTime.UtcNow);
                PayDisabledTooltip = CustomsRules.PayRefusal(gold, scan.Fine, scan.IsBeingSliced);
                CanPay = string.IsNullOrEmpty(PayDisabledTooltip);
                IsPending = !scan.IsBeingSliced;
                SliceDisabledTooltip = CustomsRules.TooltipText(Trade.GetCustomsSliceError(Player, out _, out _, out _));
                CanSlice = string.IsNullOrEmpty(SliceDisabledTooltip);
                TickDeadline(_countdownVersion);
            }

            ChangePartialView(MainContentElement, MainContentPartial);
        }

        /// <summary>Counts the answer deadline down each second while the hail is open.</summary>
        private void TickDeadline(int version)
        {
            DelayCommand(1f, () =>
            {
                if (version != _countdownVersion || !GetIsObjectValid(Player) ||
                    !Gui.IsWindowOpen(Player, GuiWindowType.CustomsScan))
                    return;

                var scan = GetScan();
                if (scan == null)
                    return;

                DeadlineText = CustomsRules.DeadlineText(scan.AnswerBy, DateTime.UtcNow);
                TickDeadline(version);
            });
        }

        private CustomsScan GetScan()
        {
            var scan = Trade.GetCustomsScan(Player);
            return scan != null && scan.Id == _scanId ? scan : null;
        }

        public Action OnClickPay() => () =>
        {
            if (GetScan() != null)
                Trade.PayCustomsFine(Player);
        };

        public Action OnClickSlice() => () =>
        {
            if (GetScan() != null)
                Trade.SliceCustomsScan(Player);
        };

        public Action OnClickRun() => () =>
        {
            if (GetScan() != null)
                Trade.RunFromCustoms(Player, false);
        };
    }
}
