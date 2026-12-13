using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// Capital construction at a station Shipyard (space revamp), opened from the Shipyard console: the Capital hulls under construction
    /// there, each one's progress, charge and escrow, depositing toward a hull, and its builder's claim, cancel and resume.
    /// </summary>
    public class CapitalConstructionDefinition : IGuiWindowDefinition
    {
        private readonly GuiWindowBuilder<CapitalConstructionViewModel> _builder = new();

        private const float ContentPanelWidth = 560f;
        private const float LabelHeight = 20f;
        private const float ButtonHeight = 32f;
        private const float ButtonWidth = 130f;
        private const float WrappedTextHeight = 44f;

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.CapitalConstruction)
                .SetInitialGeometry(0, 0, 610f, 660f)
                .SetTitle("Capital Construction")
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .DefinePartialView(CapitalConstructionViewModel.MainContentPartial, AddMainContent);

            window.AddStandardLayout(layout =>
            {
                layout.SetContentPartialElement(CapitalConstructionViewModel.ContentElement);
            });

            return _builder.Build();
        }

        private static void AddLabelRow(GuiColumn<CapitalConstructionViewModel> content,
            System.Linq.Expressions.Expression<System.Func<CapitalConstructionViewModel, string>> text,
            System.Linq.Expressions.Expression<System.Func<CapitalConstructionViewModel, bool>> visible = null,
            GuiColor color = null)
        {
            content.AddRow(row =>
            {
                var label = row.AddLabel()
                    .BindText(text)
                    .BindTooltip(text)
                    .SetHeight(LabelHeight)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                if (visible != null)
                    label.BindIsVisible(visible);
                if (color != null)
                    label.SetColor(color);
            });
        }

        /// <summary>A line that may run past the window's width: it wraps onto a second line instead of being cut off.</summary>
        private static void AddWrappedTextRow(GuiColumn<CapitalConstructionViewModel> content,
            System.Linq.Expressions.Expression<System.Func<CapitalConstructionViewModel, string>> text,
            GuiColor color = null)
        {
            content.AddRow(row =>
            {
                var line = row.AddText()
                    .BindText(text)
                    .SetShowBorder(false)
                    .SetScrollbars(NuiScrollbars.None)
                    .SetHeight(WrappedTextHeight);
                if (color != null)
                    line.SetColor(color);
            });
        }

        private static void AddMainContent(GuiGroup<CapitalConstructionViewModel> host)
        {
            host.AddColumn(col => col.AddRow(row => row.AddGroup(panel =>
            {
                panel.SetShowBorder(false);
                panel.SetScrollbars(NuiScrollbars.Auto);
                panel.AddColumn(content =>
                {
                    AddLabelRow(content, model => model.HeaderText, color: GuiColor.Cyan);
                    content.AddRow(row => row.AddText()
                        .SetText("A Capital hull is built over several days. Each UTC day paid from its escrow adds a work-day of progress, more " +
                                 "with a droid at the Shipyard. An unpaid day pauses the build until the escrow covers one. Anyone may deposit; " +
                                 "the credits are spent on the hull and only its builder gets back what is left, by cancelling or claiming.")
                        .SetShowBorder(false)
                        .SetScrollbars(NuiScrollbars.None)
                        .SetHeight(120f));

                    content.AddRow(row =>
                    {
                        row.AddLabel()
                            .SetText("Hull")
                            .SetWidth(50f)
                            .SetHorizontalAlign(NuiHorizontalAlign.Left);
                        row.AddComboBox()
                            .BindOptions(model => model.JobOptions)
                            .BindSelectedIndex(model => model.SelectedJobIndex)
                            .BindIsEnabled(model => model.HasJob)
                            .SetWidth(390f)
                            .SetHeight(ButtonHeight);
                        row.AddButton()
                            .SetText("Refresh")
                            .SetTooltip("Brings the hulls up to now: days pass while this window is open.")
                            .BindOnClicked(model => model.OnClickRefresh())
                            .SetWidth(90f)
                            .SetHeight(ButtonHeight);
                        row.AddSpacer();
                    });

                    AddLabelRow(content, model => model.BuilderText);
                    AddWrappedTextRow(content, model => model.StatusText, GuiColor.Cyan);
                    AddLabelRow(content, model => model.ProgressText);
                    AddLabelRow(content, model => model.ChargeText);
                    AddLabelRow(content, model => model.EscrowText);
                    AddLabelRow(content, model => model.DroidText);
                    AddWrappedTextRow(content, model => model.PaceText);

                    content.AddRow(row =>
                    {
                        row.AddButton()
                            .SetText("Deposit")
                            .BindIsEnabled(model => model.CanDeposit)
                            .SetTooltip("Adds credits to this hull's escrow, up to what it still needs. The credits are spent on the hull.")
                            .BindOnClicked(model => model.OnClickDeposit())
                            .SetWidth(ButtonWidth)
                            .SetHeight(ButtonHeight);
                        row.AddButton()
                            .SetText("Claim Deed")
                            .BindIsEnabled(model => model.CanClaim)
                            .SetTooltip("Builder only, once every work-day is done: the deed comes to your inventory.")
                            .BindOnClicked(model => model.OnClickClaim())
                            .SetWidth(ButtonWidth)
                            .SetHeight(ButtonHeight);
                        row.AddButton()
                            .SetText("Resume Here")
                            .BindIsEnabled(model => model.CanResume)
                            .SetTooltip("Builder only: moves a hull whose Shipyard was lost to this Shipyard, if it admits you. No second fee.")
                            .BindOnClicked(model => model.OnClickResume())
                            .SetWidth(ButtonWidth)
                            .SetHeight(ButtonHeight);
                        row.AddButton()
                            .SetText("Cancel Build")
                            .BindIsEnabled(model => model.CanCancel)
                            .SetTooltip("Builder only: ends the build. The escrow comes back; the paid days and the materials are lost.")
                            .BindOnClicked(model => model.OnClickCancel())
                            .SetWidth(ButtonWidth)
                            .SetHeight(ButtonHeight);
                        row.AddSpacer();
                    });

                    content.AddRow(row =>
                    {
                        row.AddText()
                            .BindText(model => model.OwnJobText)
                            .BindIsVisible(model => model.OwnJobVisible)
                            .SetShowBorder(false)
                            .SetScrollbars(NuiScrollbars.None)
                            .SetHeight(WrappedTextHeight);
                    });

                    content.AddRow(row =>
                    {
                        row.AddText()
                            .BindText(model => model.Instructions)
                            .BindColor(model => model.InstructionsColor)
                            .SetShowBorder(false)
                            .SetScrollbars(NuiScrollbars.None)
                            .SetHeight(WrappedTextHeight);
                    });
                });
            }).SetWidth(ContentPanelWidth)));
        }
    }
}
