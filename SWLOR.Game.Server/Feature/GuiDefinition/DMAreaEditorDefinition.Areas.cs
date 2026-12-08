using System.Linq.Expressions;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class DMAreaEditorDefinition
    {
        private const float AreaSizeCellWidth = 230f;
        private const float AreaLoadedCellWidth = 70f;
        private const float TerrainButtonWidth = 76f;
        private const float TerrainButtonHeight = 56f;
        private const float TerrainPictureSize = 48f;
        private const float TerrainPageButtonWidth = 32f;

        private static void AddAreasTab(GuiGroup<DMAreaEditorViewModel> host) => AddPanel(host, col =>
        {
            AddHeading(col, "Saved Areas");
            col.AddRow(header =>
            {
                header.AddLabel().SetText("Name").SetHorizontalAlign(NuiHorizontalAlign.Left).SetHeight(20f);
                header.AddLabel().SetText("Size and tileset").SetHorizontalAlign(NuiHorizontalAlign.Left)
                    .SetWidth(AreaSizeCellWidth).SetHeight(20f);
                header.AddLabel().SetText("State").SetHorizontalAlign(NuiHorizontalAlign.Left)
                    .SetWidth(AreaLoadedCellWidth).SetHeight(20f);
            });
            col.AddRow(listRow => listRow.AddList(template =>
                {
                    template.AddCell(cell => cell.AddToggleButton()
                        .BindText(model => model.AreaNames)
                        .BindIsToggled(model => model.AreaSelections)
                        .BindOnClicked(model => model.OnSelectArea()));
                    template.AddCell(cell =>
                    {
                        cell.SetIsVariable(false);
                        cell.SetWidth(AreaSizeCellWidth);
                        cell.AddLabel().BindText(model => model.AreaSizes).SetHorizontalAlign(NuiHorizontalAlign.Left);
                    });
                    template.AddCell(cell =>
                    {
                        cell.SetIsVariable(false);
                        cell.SetWidth(AreaLoadedCellWidth);
                        cell.AddLabel().BindText(model => model.AreaLoadedMarks).SetHorizontalAlign(NuiHorizontalAlign.Left);
                    });
                })
                .SetRowHeight(32f)
                .BindRowCount(model => model.AreaNames)
                .SetHeight(190f));
            AddPagination(col, model => model.AreaPageNumbers, model => model.AreaPageIndex,
                model => model.OnClickPreviousAreaPage(), model => model.OnClickNextAreaPage());
            AddBoundLine(col, model => model.AreaDetail);

            col.AddRow(row =>
            {
                AddButton(row, "Load", model => model.OnClickLoadArea(), model => model.CanLoadArea);
                AddButton(row, "Enter", model => model.OnClickEnterArea(), model => model.IsAreaLoaded);
                AddButton(row, "Save", model => model.OnClickSaveArea(), model => model.IsAreaLoaded);
                AddButton(row, "Unload", model => model.OnClickUnloadArea(), model => model.IsAreaLoaded);
                AddButton(row, "Map", model => model.OnClickAreaMap(), model => model.CanOpenAreaMap);
            });
            col.AddRow(row =>
            {
                AddButton(row, "Rename", model => model.OnClickRenameArea(), model => model.HasAreaSelection);
                AddButton(row, "Save Copy", model => model.OnClickSaveCopy(), model => model.IsAreaLoaded);
                AddButton(row, "Export", model => model.OnClickExportArea(), model => model.HasAreaSelection);
                AddButton(row, "Delete", model => model.OnClickDeleteArea(), model => model.HasAreaSelection);
            });
            col.AddRow(row => row.AddCheckBox()
                .SetText("Load when the server starts")
                .BindIsChecked(model => model.LoadAtBoot)
                .BindIsEnabled(model => model.HasAreaSelection));

            AddHeading(col, "New Area");
            col.AddRow(row =>
            {
                AddCaption(row, "Name");
                AddTextInput(row, model => model.NewAreaName, 32, model => model.CanCreateArea, "Area name", WideFieldWidth);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Tileset");
                row.AddComboBox()
                    .BindOptions(model => model.TilesetOptions)
                    .BindSelectedIndex(model => model.SelectedTilesetValue)
                    .SetWidth(WideFieldWidth)
                    .SetHeight(ButtonHeight)
                    .BindIsEnabled(model => model.CanCreateArea);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Start terrain");
                row.AddComboBox()
                    .BindOptions(model => model.TerrainOptions)
                    .BindSelectedIndex(model => model.SelectedTerrainValue)
                    .SetWidth(WideFieldWidth)
                    .SetHeight(ButtonHeight)
                    .BindIsEnabled(model => model.CanCreateArea);
                AddTerrainPageButton(row, "<", -1, model => model.CanPageTerrainsBack);
                AddTerrainPageButton(row, ">", 1, model => model.CanPageTerrainsForward);
            });
            col.AddRow(row =>
            {
                for (var cell = 0; cell < DMAreaEditorViewModel.TerrainPictureCount; cell++)
                    AddTerrainPicture(row, cell);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Width (1-32)");
                AddTextInput(row, model => model.NewAreaWidth, 2, model => model.CanCreateArea, width: 70f);
                AddCaption(row, "Height (1-32)", 110f);
                AddTextInput(row, model => model.NewAreaHeight, 2, model => model.CanCreateArea, width: 70f);
                row.AddSpacer();
                AddButton(row, "Create", model => model.OnClickCreateArea(), model => model.CanCreateArea);
            });
        });

        // Shows the terrain pictures before or after the ones shown; drawn only for a tileset with more
        // terrains than the picture row holds.
        private static void AddTerrainPageButton(
            GuiRow<DMAreaEditorViewModel> row,
            string text,
            int step,
            Expression<Func<DMAreaEditorViewModel, bool>> enabled)
        {
            row.AddButton()
                .SetText(text)
                .SetWidth(TerrainPageButtonWidth)
                .SetHeight(ButtonHeight)
                .SetTooltip(step < 0 ? "Earlier terrains" : "More terrains")
                .BindIsVisible(model => model.HasTerrainPages)
                .BindIsEnabled(enabled)
                .BindOnClicked(model => model.OnClickTerrainPage(step));
        }

        // One terrain of the New Area tileset: its map picture on a button, with its name beneath.
        private static void AddTerrainPicture(GuiRow<DMAreaEditorViewModel> row, int cell)
        {
            var visible = Bind<bool>($"Terrain{cell}Visible");
            row.AddColumn(column =>
            {
                column.AddRow(buttonRow => AddPictureButton(
                        buttonRow.AddButton(),
                        Bind<string>($"Terrain{cell}Image"),
                        Bind<bool>($"Terrain{cell}HasPicture"),
                        Bind<bool>($"Terrain{cell}Selected"),
                        TerrainButtonWidth,
                        TerrainButtonHeight,
                        TerrainPictureSize)
                    .SetId($"dmareaeditor_terrain_{cell}")
                    .BindTooltip(Bind<string>($"Terrain{cell}Label"))
                    .BindIsVisible(visible)
                    .BindIsEnabled(model => model.CanCreateArea)
                    .BindOnClicked(model => model.OnClickTerrainPicture(cell)));
                column.AddRow(labelRow => labelRow.AddLabel()
                    .BindText(Bind<string>($"Terrain{cell}Label"))
                    .BindIsVisible(visible)
                    .SetHorizontalAlign(NuiHorizontalAlign.Center)
                    .SetWidth(TerrainButtonWidth)
                    .SetHeight(16f));
            }).SetWidth(TerrainButtonWidth + 4f);
        }
    }
}
