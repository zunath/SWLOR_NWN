using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class DMAreaEditorDefinition
    {
        // The client draws each toggle 150 wide, whatever width its row is given: four fit the panel.
        private const float ToolToggleWidth = 620f;

        private static void AddTilesTab(GuiGroup<DMAreaEditorViewModel> host) => AddPanel(host, col =>
        {
            AddBoundLine(col, model => model.TilesNotice);

            AddHeading(col, "Tool");
            col.AddRow(row => row.AddToggles()
                .AddOption("Terrain")
                .AddOption("Roads and Walls")
                .AddOption("Raise")
                .AddOption("Lower")
                .BindSelectedValue(model => model.ToolRowA)
                .BindIsEnabled(model => model.HasSession)
                .SetWidth(ToolToggleWidth)
                .SetHeight(28f));
            col.AddRow(row => row.AddToggles()
                .AddOption("Place Tile")
                .AddOption("Rotate")
                .AddOption("Pick")
                .AddOption("Erase")
                .BindSelectedValue(model => model.ToolRowB)
                .BindIsEnabled(model => model.HasSession)
                .SetWidth(ToolToggleWidth)
                .SetHeight(28f));
            col.AddRow(row => row.AddToggles()
                .AddOption("Copy")
                .AddOption("Paste")
                .BindSelectedValue(model => model.ToolRowC)
                .BindIsEnabled(model => model.HasSession)
                .SetWidth(310f)
                .SetHeight(28f));
            col.AddRow(row =>
            {
                AddCaption(row, "Brush", 70f);
                row.AddToggles()
                    .AddOption("Corner")
                    .AddOption("Whole Tile")
                    .BindSelectedValue(model => model.BrushValue)
                    .BindIsEnabled(model => model.UsesBrush)
                    .SetWidth(310f)
                    .SetHeight(28f);
            });
            AddBoundLine(col, model => model.ToolHint);

            AddHeading(col, "Choices");
            col.AddRow(row =>
            {
                AddCaption(row, "Show", 50f);
                row.AddComboBox()
                    .AddOption("All", 0)
                    .AddOption("Tiles", 1)
                    .AddOption("Features", 2)
                    .AddOption("Groups", 3)
                    .BindSelectedIndex(model => model.PaletteKindValue)
                    .BindIsEnabled(model => model.IsTileTool)
                    .SetWidth(150f)
                    .SetHeight(ButtonHeight);
                AddTextInput(row, model => model.PaletteSearch, 40, model => model.IsTileTool, "Search tiles");
            });
            col.AddRow(listRow => listRow.AddList(template =>
                    template.AddCell(cell => cell.AddToggleButton()
                        .BindText(model => model.PaletteNames)
                        .BindIsToggled(model => model.PaletteSelections)
                        .BindOnClicked(model => model.OnSelectPaletteRow())))
                .SetRowHeight(32f)
                .BindRowCount(model => model.PaletteNames)
                .SetHeight(190f));
            AddPagination(col, model => model.PalettePageNumbers, model => model.PalettePageIndex,
                model => model.OnClickPreviousPalettePage(), model => model.OnClickNextPalettePage());

            col.AddRow(row =>
            {
                AddButton(row, "Turn", model => model.OnClickTurn(), model => model.IsTileTool);
                row.AddLabel()
                    .BindText(model => model.FacingText)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left)
                    .SetVerticalAlign(NuiVerticalAlign.Middle)
                    .SetHeight(ButtonHeight);
            });
            col.AddRow(row =>
            {
                AddButton(row, "Paint on Ground", model => model.OnClickPaintOnGround(), model => model.HasSession, 150f);
                AddButton(row, "Map", model => model.OnClickTilesMap(), model => model.HasSession);
                AddButton(row, "Undo", model => model.OnClickUndo(), model => model.CanUndo);
                AddButton(row, "Redo", model => model.OnClickRedo(), model => model.CanRedo);
                AddButton(row, "Fill Area", model => model.OnClickFillArea(), model => model.HasSession);
            });
        });
    }
}
