using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// A city's public log, newest entry first. Anyone can read it, visitors included. The panel fills the window, so a wider
    /// window wraps entries onto fewer lines. Every row has the same height and a list row's text cannot scroll, so picking
    /// an entry's date shows the whole entry in a box below the list, which scrolls.
    /// </summary>
    public class CityGazetteDefinition : IGuiWindowDefinition
    {
        private readonly GuiWindowBuilder<CityGazetteViewModel> _builder = new();

        private const float LabelHeight = 20f;
        private const float DateWidth = 100f;
        private const float OfficialWidth = 150f;
        private const float EntryRowHeight = 72f;
        private const float EntryTextHeight = 64f;
        // The list takes the height the reading box leaves, so the window keeps its default size as a minimum (as Events
        // does); a smaller window would leave the list no rows.
        private const float ReaderHeight = 120f;
        public const float MinimumWindowWidth = 760f;
        public const float MinimumWindowHeight = 560f;

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.CityGazette)
                .SetInitialGeometry(0, 0, MinimumWindowWidth, MinimumWindowHeight)
                .SetTitle("City Gazette")
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .DefinePartialView(CityGazetteViewModel.MainContentPartial, AddMainContent);

            window.AddStandardLayout(layout => layout.SetContentPartialElement(CityGazetteViewModel.MainContentElement));

            return _builder.Build();
        }

        private static void AddMainContent(GuiGroup<CityGazetteViewModel> host)
        {
            host.AddColumn(col =>
            {
                col.AddRow(row =>
                {
                    row.AddGroup(panel =>
                    {
                        panel.SetShowBorder(false);
                        panel.SetScrollbars(NuiScrollbars.None);
                        panel.AddColumn(content =>
                        {
                            content.AddRow(line =>
                            {
                                line.AddLabel()
                                    .BindText(model => model.HeaderText)
                                    .SetColor(GuiColor.Cyan)
                                    .SetHeight(LabelHeight)
                                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                            });

                            content.AddRow(line =>
                            {
                                line.AddSpacer();
                                line.AddButton()
                                    .SetText("City Projects")
                                    .SetWidth(150f)
                                    .BindOnClicked(model => model.OpenCityProjects());
                            });

                            content.AddRow(line =>
                            {
                                line.AddLabel()
                                    .BindText(model => model.EmptyText)
                                    .BindIsVisible(model => model.IsEmpty)
                                    .SetHeight(LabelHeight)
                                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                            });

                            content.AddRow(line =>
                            {
                                line.AddLabel().SetText("Date").SetWidth(DateWidth).SetHeight(LabelHeight).SetHorizontalAlign(NuiHorizontalAlign.Left).SetColor(GuiColor.Cyan);
                                line.AddLabel().SetText("Official").SetWidth(OfficialWidth).SetHeight(LabelHeight).SetHorizontalAlign(NuiHorizontalAlign.Left).SetColor(GuiColor.Cyan);
                                line.AddLabel().SetText("Entry").SetHeight(LabelHeight).SetHorizontalAlign(NuiHorizontalAlign.Left).SetColor(GuiColor.Cyan);
                            });

                            content.AddRow(line =>
                            {
                                line.AddList(template =>
                                {
                                    template.AddCell(cell =>
                                    {
                                        cell.SetIsVariable(false);
                                        cell.SetWidth(DateWidth);
                                        cell.AddToggleButton()
                                            .BindText(model => model.RowDates)
                                            .BindIsToggled(model => model.RowToggles)
                                            .BindOnClicked(model => model.SelectEntry())
                                            .SetTooltip("Read this entry in full below.");
                                    });
                                    template.AddCell(cell =>
                                    {
                                        cell.SetIsVariable(false);
                                        cell.SetWidth(OfficialWidth);
                                        cell.AddText()
                                            .BindText(model => model.RowOfficials)
                                            .SetShowBorder(false)
                                            .SetScrollbars(NuiScrollbars.None)
                                            .SetHeight(EntryTextHeight);
                                    });
                                    template.AddCell(cell =>
                                    {
                                        cell.AddText()
                                            .BindText(model => model.RowTexts)
                                            .SetShowBorder(false)
                                            .SetScrollbars(NuiScrollbars.None)
                                            .SetHeight(EntryTextHeight);
                                    });
                                })
                                    .BindRowCount(model => model.RowTexts)
                                    .SetRowHeight(EntryRowHeight);
                            });

                            content.AddRow(line =>
                            {
                                line.BindIsVisible(model => model.HasSelectedEntry);
                                line.AddLabel()
                                    .BindText(model => model.SelectedEntryHeading)
                                    .SetColor(GuiColor.Cyan)
                                    .SetHeight(LabelHeight)
                                    .SetHorizontalAlign(NuiHorizontalAlign.Left);
                            });

                            content.AddRow(line =>
                            {
                                line.BindIsVisible(model => model.HasSelectedEntry);
                                line.AddText()
                                    .BindText(model => model.SelectedEntryText)
                                    .SetScrollbars(NuiScrollbars.Y)
                                    .SetHeight(ReaderHeight);
                            });
                        });
                    });
                });
            });
        }
    }
}
