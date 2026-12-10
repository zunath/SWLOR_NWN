using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.UI.Component;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public class IncubatorDefinition : IGuiWindowDefinition
    {
        private const float ContentPanelWidth = 560f;
        private const float MutationRailWidth = 300f;
        private const float StageBoxHeight = 60f;
        private const float StageBoxWidth = 178f;
        private const float PurityRowHeight = 22f;
        private const float PurityRowPitch = 26f;
        private const int CollapsedPurityRows = 8;
        private const float PurityOverCapWidth = 76f;
        private const float ButtonHeight = 32f;
        // Room for three lines of enzyme stats: an enzyme rolls up to five, two to a line (IncubationProjection.FormatEnzymeStats).
        private const float EnzymeStatsHeight = 60f;

        private readonly GuiWindowBuilder<IncubatorViewModel> _builder = new();

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.Incubator)
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .SetInitialGeometry(0, 0, 920f, 690f)
                .SetTitle("Incubator")
                .BindOnClosed(model => model.OnWindowClosed())
                .DefinePartialView(IncubatorViewModel.NewJobPartial, host => AddBody(host, BuildNewJobSections))
                .DefinePartialView(IncubatorViewModel.InProgressJobPartial, host => AddBody(host, BuildInProgressSections))
                .DefinePartialView(IncubatorViewModel.StageCompleteJobPartial, host => AddBody(host, BuildStageCompleteSections))
                .DefinePartialView(IncubatorViewModel.CompleteJobPartial, host => AddBody(host, BuildCompleteSections));

            window.AddStandardLayout(layout =>
            {
                // The enzyme stats need the room the content groups' default margins would take.
                layout.SetCompactContent();
                layout.SetContentPartialElement(IncubatorViewModel.PartialElement);
                layout.AddSideColumn(BuildMutationRail, MutationRailWidth);
            });

            return _builder.Build();
        }

        private static void AddBody(GuiGroup<IncubatorViewModel> host, System.Action<GuiColumn<IncubatorViewModel>> buildSections)
        {
            host.AddColumn(col =>
            {
                col.AddRow(row =>
                {
                    row.AddGroup(panel =>
                    {
                        panel.SetShowBorder(false);
                        panel.SetMargin(0f);
                        panel.SetScrollbars(NuiScrollbars.None);
                        panel.AddColumn(content =>
                        {
                            BuildHeader(content);
                            BuildStageTracker(content);
                            buildSections(content);
                        });
                    }).SetWidth(ContentPanelWidth);
                });
            });
        }

        private static void BuildNewJobSections(GuiColumn<IncubatorViewModel> col)
        {
            BuildEnzymeSlots(col);
            BuildPurities(col);
            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.EstimatedTimeToCompletion)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                row.AddButton()
                    .SetText("Start stage 1")
                    .SetWidth(150f)
                    .SetHeight(ButtonHeight)
                    .BindOnClicked(model => model.OnClickStartJob())
                    .BindIsEnabled(model => model.IsStartJobEnabled)
                    .SetDisabledTooltip("Add DNA and all three enzymes first.");
            });
        }

        private static void BuildStageCompleteSections(GuiColumn<IncubatorViewModel> col)
        {
            BuildEnzymeSlots(col);
            BuildPurities(col);
            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.EstimatedTimeToCompletion)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                row.AddButton()
                    .SetText("Cancel job")
                    .SetWidth(120f)
                    .SetHeight(ButtonHeight)
                    .BindOnClicked(model => model.OnClickCancelJob());
                row.AddButton()
                    .BindText(model => model.ContinueButtonText)
                    .SetWidth(150f)
                    .SetHeight(ButtonHeight)
                    .BindOnClicked(model => model.OnClickContinueJob())
                    .BindIsEnabled(model => model.IsContinueJobEnabled)
                    .SetDisabledTooltip("Add all three enzymes first.");
            });
        }

        private static void BuildInProgressSections(GuiColumn<IncubatorViewModel> col)
        {
            BuildJobProgress(col);
            BuildPurities(col);
            col.AddRow(row =>
            {
                row.AddSpacer();
                row.AddButton()
                    .SetText("Cancel job")
                    .SetWidth(120f)
                    .SetHeight(ButtonHeight)
                    .BindOnClicked(model => model.OnClickCancelJob());
            });
        }

        private static void BuildCompleteSections(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.OutcomeHeader)
                    .SetHeight(22f)
                    .SetColor(GuiColor.Cyan)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                row.AddButton()
                    .SetText("Complete job")
                    .SetWidth(150f)
                    .SetHeight(ButtonHeight)
                    .SetTooltip("Hatch the egg. Shows the outcome odds before you confirm.")
                    .BindOnClicked(model => model.OnClickCompleteJob())
                    .BindIsEnabled(model => model.IsCompleteJobEnabled);
            });
            col.AddRow(row =>
            {
                row.AddList(template =>
                    {
                        template.AddCell(cell =>
                        {
                            cell.AddLabel()
                                .BindText(model => model.OutcomeNames)
                                .BindColor(model => model.OutcomeColors)
                                .SetHorizontalAlign(NuiHorizontalAlign.Left);
                        });
                        template.AddCell(cell =>
                        {
                            cell.SetIsVariable(false);
                            cell.AddLabel()
                                .BindText(model => model.OutcomeChances)
                                .BindColor(model => model.OutcomeColors)
                                .SetWidth(80f)
                                .SetHorizontalAlign(NuiHorizontalAlign.Right);
                        });
                    })
                    .BindRowCount(model => model.OutcomeNames)
                    .SetRowHeight(24f)
                    .SetHeight(84f);
            });
            BuildPurities(col);
        }

        private static void BuildHeader(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                row.AddButtonImage()
                    .BindImageResref(model => model.DNAItemResref)
                    .BindOnClicked(model => model.OnClickDNA())
                    .BindIsEnabled(model => model.IsDNASlotEnabled)
                    .BindTooltip(model => model.DNASlotTooltip)
                    .SetHeight(40f)
                    .SetWidth(40f);

                row.AddColumn(text =>
                {
                    text.AddRow(r => r.AddLabel()
                        .BindText(model => model.BeastName)
                        .SetHeight(22f)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left));
                    text.AddRow(r => r.AddLabel()
                        .BindText(model => model.BeastSubtitle)
                        .SetColor(GuiColor.Grey)
                        .SetHeight(20f)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left));
                });

                row.AddLabel()
                    .BindText(model => model.ServerDayText)
                    .SetColor(GuiColor.Grey)
                    .SetWidth(210f)
                    .SetHeight(40f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Right);
            });
        }

        private static void BuildStageTracker(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                AddStageBox(row, model => model.Stage1Title, model => model.Stage1Color, model => model.Stage1Detail);
                AddStageBox(row, model => model.Stage2Title, model => model.Stage2Color, model => model.Stage2Detail);
                AddStageBox(row, model => model.Stage3Title, model => model.Stage3Color, model => model.Stage3Detail);
            });

            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.EnzymeTotalsText)
                    .SetColor(GuiColor.Grey)
                    .SetHeight(20f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
            });
        }

        private static void AddStageBox(
            GuiRow<IncubatorViewModel> row,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, string>> title,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, GuiColor>> color,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, string>> detail)
        {
            row.AddGroup(group =>
            {
                group.SetShowBorder(true);
                group.SetScrollbars(NuiScrollbars.None);
                group.AddColumn(box =>
                {
                    box.AddRow(r => r.AddLabel()
                        .BindText(title)
                        .BindColor(color)
                        .SetHeight(20f)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left));
                    box.AddRow(r => r.AddLabel()
                        .BindText(detail)
                        .SetColor(GuiColor.Grey)
                        .SetHeight(20f)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left));
                });
            }).SetHeight(StageBoxHeight).SetWidth(StageBoxWidth);
        }

        private static void BuildEnzymeSlots(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.EnzymeSectionTitle)
                    .SetColor(GuiColor.Cyan)
                    .SetHeight(22f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
            });

            col.AddRow(row =>
            {
                AddEnzymeSlot(row, "Hydrolase",
                    model => model.HydrolaseTitle,
                    model => model.HydrolaseItemResref,
                    model => model.OnClickHydrolase(),
                    model => model.HydrolaseDetail);
                AddEnzymeSlot(row, "Lyase",
                    model => model.LyaseTitle,
                    model => model.LyaseItemResref,
                    model => model.OnClickLyase(),
                    model => model.LyaseDetail);
                AddEnzymeSlot(row, "Isomerase",
                    model => model.IsomeraseTitle,
                    model => model.IsomeraseItemResref,
                    model => model.OnClickIsomerase(),
                    model => model.IsomeraseDetail);
            });
        }

        private static void AddEnzymeSlot(
            GuiRow<IncubatorViewModel> row,
            string name,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, string>> title,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, string>> icon,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, System.Action>> onClick,
            System.Linq.Expressions.Expression<System.Func<IncubatorViewModel, string>> detail)
        {
            row.AddColumn(slot =>
            {
                slot.AddRow(top =>
                {
                    top.AddButtonImage()
                        .BindImageResref(icon)
                        .BindOnClicked(onClick)
                        .SetTooltip($"Add or remove a {name} enzyme")
                        .SetMargin(0f)
                        .SetHeight(40f)
                        .SetWidth(40f);
                    top.AddSpacer().SetWidth(6f);
                    // 32 plus the label's default margins stays within the icon's 40, so the title doesn't grow the row.
                    top.AddLabel()
                        .BindText(title)
                        .SetHeight(32f)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left);
                });
                // The stats sit under the icon so two of them fit on a line.
                slot.AddRow(stats => stats.AddText()
                    .BindText(detail)
                    .SetShowBorder(false)
                    .SetScrollbars(NuiScrollbars.None)
                    .SetMargin(0f)
                    .SetColor(GuiColor.Grey)
                    .SetHeight(EnzymeStatsHeight));
            });
        }

        private static void BuildJobProgress(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                row.AddProgressBar()
                    .BindValue(model => model.JobProgress)
                    .SetColor(0, 120, 0)
                    .AddDrawList(list =>
                    {
                        list.AddText(text =>
                        {
                            text.SetColor(255, 255, 255);
                            text.SetBounds(20, 10, 400, 100);
                            text.BindText(model => model.JobProgressTime);
                        });
                    });
            });
        }

        private static void BuildPurities(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.PurityHeader)
                    .SetTooltip("The number in brackets is this stage's gain. Each stat gains at most 10% per stage; enzyme value past that shows as over and is lost.")
                    .SetColor(GuiColor.Cyan)
                    .SetHeight(22f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                row.AddButton()
                    .BindText(model => model.ResistanceToggleText)
                    .BindOnClicked(model => model.OnClickToggleResistances())
                    .SetWidth(150f)
                    .SetHeight(ButtonHeight);
            });

            col.AddRow(row =>
            {
                row.AddList(template =>
                    {
                        template.AddCell(cell =>
                        {
                            cell.SetIsVariable(false);
                            cell.AddLabel()
                                .BindText(model => model.PurityNames)
                                .BindColor(model => model.PurityNameColors)
                                .BindTooltip(model => model.PurityTooltips)
                                .SetWidth(110f)
                                .SetHorizontalAlign(NuiHorizontalAlign.Left);
                        });
                        template.AddCell(cell =>
                        {
                            cell.AddProgressBar()
                                .BindValue(model => model.PurityValues);
                        });
                        template.AddCell(cell =>
                        {
                            cell.SetIsVariable(false);
                            cell.AddLabel()
                                .BindText(model => model.PurityTexts)
                                .BindColor(model => model.PurityNameColors)
                                .SetWidth(110f)
                                .SetHorizontalAlign(NuiHorizontalAlign.Right);
                        });
                        template.AddCell(cell =>
                        {
                            cell.SetIsVariable(false);
                            cell.AddLabel()
                                .BindText(model => model.PurityOverCapTexts)
                                .SetColor(IncubatorViewModel.OverCapColor)
                                .SetWidth(PurityOverCapWidth)
                                .SetHorizontalAlign(NuiHorizontalAlign.Center);
                        });
                    })
                    .BindRowCount(model => model.PurityNames)
                    .SetRowHeight(PurityRowHeight)
                    .SetHeight(PurityRowPitch * CollapsedPurityRows + 12f);
            });
        }

        private static void BuildMutationRail(GuiColumn<IncubatorViewModel> col)
        {
            col.AddRow(row =>
            {
                row.AddLabel()
                    .SetText("Mutation")
                    .SetColor(GuiColor.Cyan)
                    .SetHeight(22f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
            });

            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.MutationChanceText)
                    .BindColor(model => model.MutationChanceColor)
                    .SetHeight(22f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
            });

            col.AddRow(row =>
            {
                row.AddCheckBox()
                    .SetText(" Allow mutation")
                    .BindIsChecked(model => model.IsMutationAllowed)
                    .SetTooltip("When unchecked, this job keeps its DNA's beast type and only improves purities.")
                    .BindOnMouseUp(model => model.OnClickAllowMutationToggled());
            });

            col.AddRow(row =>
            {
                row.AddCheckBox()
                    .SetText(" Use Erratic Genius")
                    .BindIsChecked(model => model.IsErraticGeniusChecked)
                    .BindIsEnabled(model => model.IsErraticGeniusEnabled)
                    .BindTooltip(model => model.ErraticGeniusTooltip)
                    .BindOnMouseUp(model => model.OnClickErraticGeniusToggled());
            });

            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.RecipeHeader)
                    .SetColor(GuiColor.Cyan)
                    .SetHeight(22f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
            });

            col.AddRow(row =>
            {
                row.AddList(template =>
                    {
                        template.AddCell(cell =>
                        {
                            cell.AddLabel()
                                .BindText(model => model.RecipeLines)
                                .BindColor(model => model.RecipeLineColors)
                                .BindTooltip(model => model.RecipeLines)
                                .SetHorizontalAlign(NuiHorizontalAlign.Left);
                        });
                    })
                    .BindRowCount(model => model.RecipeLines)
                    .SetRowHeight(22f);
            });

            col.AddRow(row =>
            {
                row.AddLabel()
                    .BindText(model => model.UnknownRecipesText)
                    .SetColor(GuiColor.Grey)
                    .SetHeight(20f)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
            });
        }
    }
}
