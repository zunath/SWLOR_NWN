using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.CityBountyService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// The Bounties tab of City Affairs: the city's open bounties, withdrawing one, and posting a bounty on an online player
    /// who shows the PvP flag.
    /// </summary>
    public partial class CityAffairsDefinition
    {
        private const float BountyRowHeight = 28f;
        private const float BountyListHeight = 112f;
        // Four lines: the treasury, the bounty's length, and who can never collect it.
        private const float BountyNoteHeight = 86f;
        private const float BountyHeaderWidth = 130f;
        private const float RewardWidth = 200f;

        /// <summary>The bounty target picker's explanation, on its caption.</summary>
        public const string BountyTargetTooltip = "Players you can see in the Player List with the PvP flag. A disguise counts as its own identity.";

        private static void AddBountiesTab(GuiGroup<CityAffairsViewModel> host)
        {
            AddPanel(host, content =>
            {
                AddInstructions(content);

                content.AddRow(row =>
                {
                    row.AddText()
                        .BindText(model => model.BountyStatusText)
                        .SetShowBorder(false)
                        .SetScrollbars(NuiScrollbars.None)
                        .SetHeight(BountyNoteHeight);
                });

                // The empty-list note shares the heading's row, so the page stays short enough for Post Bounty to show
                // without scrolling at the default window size.
                content.AddRow(row =>
                {
                    row.AddLabel()
                        .SetText("Open bounties")
                        .SetColor(GuiColor.Cyan)
                        .SetWidth(BountyHeaderWidth)
                        .SetHeight(LabelHeight)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left);
                    row.AddLabel()
                        .BindIsVisible(model => model.IsBountyListEmpty)
                        .SetText("The city has no open bounties.")
                        .SetHeight(LabelHeight)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left);
                });

                content.AddRow(row =>
                {
                    row.AddList(template =>
                        {
                            template.AddCell(cell =>
                            {
                                cell.AddToggleButton()
                                    .BindText(model => model.BountyNames)
                                    .BindIsToggled(model => model.BountyToggles)
                                    .BindOnClicked(model => model.SelectBounty());
                            });
                        })
                        .BindRowCount(model => model.BountyNames)
                        .SetRowHeight(BountyRowHeight);
                    row.SetHeight(BountyListHeight);
                });

                content.AddRow(row =>
                {
                    row.AddSpacer();
                    row.AddButton()
                        .SetText("Withdraw Bounty")
                        .BindIsEnabled(model => model.CanWithdrawBounty)
                        .SetTooltip("Withdraws the bounty picked in the list. The reward returns to the treasury.")
                        .BindOnClicked(model => model.OnClickWithdrawBounty())
                        .SetHeight(ButtonHeight);
                    row.AddSpacer();
                });

                content.AddRow(row =>
                {
                    row.AddLabel()
                        .SetText("Post a bounty")
                        .SetColor(GuiColor.Cyan)
                        .SetHeight(LabelHeight)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left);
                });

                content.AddRow(row =>
                {
                    row.AddText()
                        .SetText($"Online players showing the PvP flag. Rewards start at {BountyRules.FormatCredits(BountyRules.MinimumReward)} credits.")
                        .SetShowBorder(false)
                        .SetScrollbars(NuiScrollbars.None)
                        .SetHeight(WrappedLineHeight);
                });

                content.AddRow(row =>
                {
                    // The explanation sits on the caption: a combo box with a tooltip never opens its list (layout rule R9).
                    row.AddLabel()
                        .SetText("Target")
                        .SetTooltip(BountyTargetTooltip)
                        .SetWidth(PickerCaptionWidth)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left);
                    row.AddComboBox()
                        .BindOptions(model => model.TargetOptions)
                        .BindSelectedIndex(model => model.SelectedTargetIndex)
                        .BindIsEnabled(model => model.CanPostBounty)
                        .SetWidth(ComboWidth)
                        .SetHeight(ButtonHeight);
                    row.AddSpacer();
                });

                content.AddRow(row =>
                {
                    row.AddText()
                        .BindText(model => model.TargetStatusText)
                        .BindColor(model => model.TargetStatusColor)
                        .SetShowBorder(false)
                        .SetScrollbars(NuiScrollbars.None)
                        .SetHeight(WrappedLineHeight);
                });

                content.AddRow(row =>
                {
                    row.AddTextEdit()
                        .BindValue(model => model.RewardInput)
                        .BindIsEnabled(model => model.CanPostBounty)
                        .SetPlaceholder("Reward in credits")
                        .SetMaxLength(12)
                        .SetWidth(RewardWidth);
                    row.AddSpacer();
                    row.AddButton()
                        .SetText("Post Bounty")
                        .BindIsEnabled(model => model.CanPostBounty)
                        .SetTooltip("Holds the reward out of the treasury until someone collects it or it runs out after 7 days. The bounty is public in the Gazette, and the player is told.")
                        .BindOnClicked(model => model.OnClickPostBounty())
                        .SetHeight(ButtonHeight);
                });
            });
        }
    }
}
