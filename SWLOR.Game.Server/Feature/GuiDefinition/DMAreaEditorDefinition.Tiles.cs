using System.Linq.Expressions;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class DMAreaEditorDefinition
    {
        // The menu down the left of the tab: what to place, then the editing tools. In the client the row
        // that holds the menu took its height from the column beside it, and a taller menu was drawn over
        // the buttons that followed the row. So the menu stays shorter than that column, and the tab's
        // other buttons sit in that column instead of in a row beneath.
        private const float MenuWidth = 120f;
        private const float MenuButtonHeight = 24f;

        // One palette choice: a button showing the choice's map picture, with its name beneath.
        private const float PaletteButtonWidth = 90f;
        private const float PaletteButtonHeight = 58f;
        private const float PalettePictureSize = 50f;
        private const float PalettePagerWidth = 216f;

        private static readonly GuiColor SelectionColor = new GuiColor(255, 215, 80);

        private static void AddTilesTab(GuiGroup<DMAreaEditorViewModel> host) => AddPanel(host, col =>
        {
            AddBoundLine(col, model => model.ToolHint);

            col.AddRow(row =>
            {
                row.AddColumn(menu =>
                {
                    AddMenuHeading(menu, "Place");
                    for (var index = 0; index < AreaEditorToolMenu.Items.Count; index++)
                    {
                        if (index == AreaEditorToolMenu.PlaceCount)
                            AddMenuHeading(menu, "Tools");

                        AddMenuButton(menu, index);
                    }
                }).SetWidth(MenuWidth + 8f);

                row.AddColumn(work =>
                {
                    work.AddRow(find =>
                    {
                        AddTextInput(find, model => model.PaletteSearch, 40, model => model.HasSession, "Search all", 160f);
                        find.AddColumn(pager => pager.AddPagination(
                                model => model.PalettePageNumbers,
                                model => model.PalettePageIndex,
                                model => model.OnClickPreviousPalettePage(),
                                model => model.OnClickNextPalettePage())
                            .SetPageSelectorWidth(110f)).SetWidth(PalettePagerWidth);
                    });

                    work.AddRow(choices =>
                    {
                        choices.AddColumn(AddPaletteGrid);
                        choices.AddColumn(AddPreview).SetWidth(DMAreaEditorViewModel.PreviewPanelSize + 8f);
                    });

                    work.AddRow(actions =>
                    {
                        AddButton(actions, "Paint on Ground", model => model.OnClickPaintOnGround(), model => model.HasSession, 140f);
                        AddButton(actions, "Map", model => model.OnClickTilesMap(), model => model.HasSession, 70f);
                        AddButton(actions, "Undo", model => model.OnClickUndo(), model => model.CanUndo, 80f);
                        AddButton(actions, "Redo", model => model.OnClickRedo(), model => model.CanRedo, 80f);
                        AddButton(actions, "Fill Area", model => model.OnClickFillArea(), model => model.HasSession, 100f);
                    });
                });
            });
        });

        private static void AddMenuHeading(GuiColumn<DMAreaEditorViewModel> menu, string text)
        {
            menu.AddRow(row => row.AddLabel()
                .SetText(text)
                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                .SetVerticalAlign(NuiVerticalAlign.Middle)
                .SetWidth(MenuWidth)
                .SetHeight(20f));
        }

        // One line of the menu: pressed in while it is the one in use, greyed out when the tileset lacks it.
        private static void AddMenuButton(GuiColumn<DMAreaEditorViewModel> menu, int index)
        {
            menu.AddRow(row => row.AddToggleButton()
                .SetText(AreaEditorToolMenu.Items[index].Label)
                .SetId($"dmareaeditor_menu_{index}")
                .SetWidth(MenuWidth)
                .SetHeight(MenuButtonHeight)
                .BindIsToggled(Bind<bool>($"Menu{index}Toggled"))
                .BindIsEnabled(Bind<bool>($"Menu{index}Enabled"))
                .BindDisabledTooltip(Bind<string>($"Menu{index}Why"))
                .BindOnClicked(model => model.OnClickMenu(index)));
        }

        // Each line of choices is a row of pictures over a row of names.
        private static void AddPaletteGrid(GuiColumn<DMAreaEditorViewModel> grid)
        {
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
        }

        // The chosen item as it will be placed, north at the top, with the options of the tool in use.
        private static void AddPreview(GuiColumn<DMAreaEditorViewModel> preview)
        {
            // The drawing is set at run time.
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
            preview.AddRow(caption => caption.AddLabel()
                .SetText("Brush")
                .SetHorizontalAlign(NuiHorizontalAlign.Center)
                .SetVerticalAlign(NuiVerticalAlign.Bottom)
                .SetWidth(DMAreaEditorViewModel.PreviewPanelSize)
                .SetHeight(20f));
            preview.AddRow(brush => brush.AddComboBox()
                .AddOption("Corner", 0)
                .AddOption("Whole Tile", 1)
                .BindSelectedIndex(model => model.BrushValue)
                .BindIsEnabled(model => model.UsesBrush)
                .SetWidth(DMAreaEditorViewModel.PreviewPanelSize)
                .SetHeight(ButtonHeight));
        }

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
