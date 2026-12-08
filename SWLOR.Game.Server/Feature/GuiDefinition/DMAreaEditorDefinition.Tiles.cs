using System.Linq.Expressions;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class DMAreaEditorDefinition
    {
        // The client draws each toggle 150 wide, whatever width its row is given: four fit the panel.
        private const float ToolToggleWidth = 620f;

        // One palette choice: a button showing the choice's map picture, with its name beneath.
        private const float PaletteButtonWidth = 90f;
        private const float PaletteButtonHeight = 62f;
        private const float PalettePictureSize = 54f;
        private const float PalettePagerWidth = 216f;

        private static readonly GuiColor SelectionColor = new GuiColor(255, 215, 80);

        private static void AddTilesTab(GuiGroup<DMAreaEditorViewModel> host) => AddPanel(host, col =>
        {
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
            col.AddRow(row =>
            {
                row.AddToggles()
                    .AddOption("Copy")
                    .AddOption("Paste")
                    .BindSelectedValue(model => model.ToolRowC)
                    .BindIsEnabled(model => model.HasSession)
                    .SetWidth(310f)
                    .SetHeight(28f);
                AddCaption(row, "Brush", 50f);
                row.AddToggles()
                    .AddOption("Corner")
                    .AddOption("Whole Tile")
                    .BindSelectedValue(model => model.BrushValue)
                    .BindIsEnabled(model => model.UsesBrush)
                    .SetWidth(310f)
                    .SetHeight(28f);
            });
            AddBoundLine(col, model => model.ToolHint);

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
                    .SetWidth(120f)
                    .SetHeight(ButtonHeight);
                AddTextInput(row, model => model.PaletteSearch, 40, model => model.IsTileTool, "Search tiles", 190f);
                row.AddColumn(pager => pager.AddPagination(
                        model => model.PalettePageNumbers,
                        model => model.PalettePageIndex,
                        model => model.OnClickPreviousPalettePage(),
                        model => model.OnClickNextPalettePage())
                    .SetPageSelectorWidth(110f)).SetWidth(PalettePagerWidth);
            });

            col.AddRow(row =>
            {
                row.AddColumn(grid =>
                {
                    // Each line of choices is a row of pictures over a row of names.
                    for (var line = 0; line < DMAreaEditorViewModel.PaletteRows; line++)
                    {
                        var first = line * DMAreaEditorViewModel.PaletteColumns;
                        grid.AddRow(cells =>
                        {
                            for (var column = 0; column < DMAreaEditorViewModel.PaletteColumns; column++)
                                AddPaletteButton(cells, first + column);
                        });
                        grid.AddRow(cells =>
                        {
                            for (var column = 0; column < DMAreaEditorViewModel.PaletteColumns; column++)
                                AddPaletteLabel(cells, first + column);
                        });
                    }
                });
                row.AddColumn(preview =>
                {
                    // The chosen item as it will be placed, north at the top. Its drawing is set at run time.
                    preview.AddRow(canvas => canvas.AddPartialView(DMAreaEditorViewModel.PreviewElement)
                        .SetWidth(DMAreaEditorViewModel.PreviewPanelSize)
                        .SetHeight(DMAreaEditorViewModel.PreviewPanelSize));
                    preview.AddRow(name => name.AddLabel()
                        .BindText(model => model.PreviewName)
                        .SetHorizontalAlign(NuiHorizontalAlign.Center)
                        .SetWidth(DMAreaEditorViewModel.PreviewPanelSize)
                        .SetHeight(20f));
                    preview.AddRow(facing => facing.AddLabel()
                        .BindText(model => model.FacingText)
                        .SetHorizontalAlign(NuiHorizontalAlign.Center)
                        .SetWidth(DMAreaEditorViewModel.PreviewPanelSize)
                        .SetHeight(20f));
                    preview.AddRow(turn => turn.AddButton()
                        .SetText("Turn")
                        .SetWidth(DMAreaEditorViewModel.PreviewPanelSize)
                        .SetHeight(ButtonHeight)
                        .BindOnClicked(model => model.OnClickTurn())
                        .BindIsEnabled(model => model.IsTileTool));
                }).SetWidth(DMAreaEditorViewModel.PreviewPanelSize + 8f);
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

        private static void AddPaletteButton(GuiRow<DMAreaEditorViewModel> cells, int cell)
        {
            AddPictureButton(
                    cells.AddButton(),
                    Bind<string>($"Palette{cell}Image"),
                    Bind<bool>($"Palette{cell}HasPicture"),
                    Bind<bool>($"Palette{cell}Selected"),
                    PaletteButtonWidth,
                    PaletteButtonHeight,
                    PalettePictureSize)
                .SetId($"dmareaeditor_palette_{cell}")
                .BindTooltip(Bind<string>($"Palette{cell}Label"))
                .BindIsVisible(Bind<bool>($"Palette{cell}Visible"))
                .BindOnClicked(model => model.OnClickPaletteCell(cell));
        }

        private static void AddPaletteLabel(GuiRow<DMAreaEditorViewModel> cells, int cell)
        {
            cells.AddLabel()
                .BindText(Bind<string>($"Palette{cell}Label"))
                .BindIsVisible(Bind<bool>($"Palette{cell}Visible"))
                .SetHorizontalAlign(NuiHorizontalAlign.Center)
                .SetVerticalAlign(NuiVerticalAlign.Top)
                .SetWidth(PaletteButtonWidth)
                .SetHeight(18f);
        }

        // A button that shows one of the game's images, stretched to a square, and an outline while it is the chosen one.
        private static GuiButton<DMAreaEditorViewModel> AddPictureButton(
            GuiButton<DMAreaEditorViewModel> button,
            Expression<Func<DMAreaEditorViewModel, string>> image,
            Expression<Func<DMAreaEditorViewModel, bool>> hasPicture,
            Expression<Func<DMAreaEditorViewModel, bool>> selected,
            float width,
            float height,
            float pictureSize)
        {
            return button
                .SetText(string.Empty)
                .SetWidth(width)
                .SetHeight(height)
                .AddDrawList(list => list
                    .AddImage(picture => picture
                        .BindResref(image)
                        .BindIsEnabled(hasPicture)
                        .SetPosition((width - pictureSize) / 2f, (height - pictureSize) / 2f, pictureSize, pictureSize)
                        .SetAspect(NuiAspect.Stretch))
                    .AddPolyLine(outline => outline
                        .AddPoint(1.5f, 1.5f)
                        .AddPoint(width - 1.5f, 1.5f)
                        .AddPoint(width - 1.5f, height - 1.5f)
                        .AddPoint(1.5f, height - 1.5f)
                        .AddPoint(1.5f, 1.5f)
                        .BindIsEnabled(selected)
                        .SetColor(SelectionColor)
                        .SetLineThickness(3f)));
        }

        private static Expression<Func<DMAreaEditorViewModel, TValue>> Bind<TValue>(string propertyName)
        {
            var model = Expression.Parameter(typeof(DMAreaEditorViewModel), "model");
            return Expression.Lambda<Func<DMAreaEditorViewModel, TValue>>(Expression.Property(model, propertyName), model);
        }
    }
}
