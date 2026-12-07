using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class DMAreaEditorDefinition
    {
        private const float ObjectCategoryCellWidth = 260f;
        private const float RemoveLinkWidth = 90f;

        private static void AddObjectsTab(GuiGroup<DMAreaEditorViewModel> host) => AddPanel(host, col =>
        {
            AddBoundLine(col, model => model.ObjectsNotice);

            AddHeading(col, "Doors and Sounds");
            col.AddRow(row =>
            {
                AddCaption(row, "Show", 50f);
                row.AddToggles()
                    .AddOption("Doors")
                    .AddOption("Sounds")
                    .BindSelectedValue(model => model.ObjectKindValue)
                    .BindIsEnabled(model => model.HasSession)
                    .SetWidth(310f)
                    .SetHeight(28f);
                AddTextInput(row, model => model.ObjectSearch, 40, model => model.HasSession, "Search by name or category");
            });
            col.AddRow(header =>
            {
                header.AddLabel().SetText("Name").SetHorizontalAlign(NuiHorizontalAlign.Left).SetHeight(20f);
                header.AddLabel().SetText("Category").SetHorizontalAlign(NuiHorizontalAlign.Left)
                    .SetWidth(ObjectCategoryCellWidth).SetHeight(20f);
            });
            col.AddRow(listRow => listRow.AddList(template =>
                {
                    template.AddCell(cell => cell.AddToggleButton()
                        .BindText(model => model.ObjectNames)
                        .BindIsToggled(model => model.ObjectSelections)
                        .BindOnClicked(model => model.OnSelectObject()));
                    template.AddCell(cell =>
                    {
                        cell.SetIsVariable(false);
                        cell.SetWidth(ObjectCategoryCellWidth);
                        cell.AddLabel().BindText(model => model.ObjectCategories).SetHorizontalAlign(NuiHorizontalAlign.Left);
                    });
                })
                .SetRowHeight(32f)
                .BindRowCount(model => model.ObjectNames)
                .SetHeight(190f));
            AddPagination(col, model => model.ObjectPageNumbers, model => model.ObjectPageIndex,
                model => model.OnClickPreviousObjectPage(), model => model.OnClickNextObjectPage());
            col.AddRow(row =>
            {
                AddButton(row, "Place Here", model => model.OnClickPlaceObject(), model => model.CanPlaceObject);
                row.AddButton()
                    .BindText(model => model.RemoveNearestText)
                    .SetWidth(190f)
                    .SetHeight(ButtonHeight)
                    .BindOnClicked(model => model.OnClickRemoveNearest())
                    .BindIsEnabled(model => model.HasSession);
                row.AddLabel()
                    .BindText(model => model.ObjectCounts)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left)
                    .SetVerticalAlign(NuiVerticalAlign.Middle)
                    .SetHeight(ButtonHeight);
            });
            AddLine(col, "Creatures, placeables, items, stores, waypoints, triggers and encounters are placed");
            AddLine(col, "with the DM Creator and removed with the Chooser. Creatures are never saved.");

            AddHeading(col, "Links");
            col.AddRow(row =>
            {
                AddButton(row, "Mark This Spot", model => model.OnClickMarkLink(), model => model.IsOutsideArea, 150f);
                AddButton(row, "Link To Here", model => model.OnClickCreateLink(), model => model.HasSession, 150f);
                row.AddLabel()
                    .BindText(model => model.LinkState)
                    .SetHorizontalAlign(NuiHorizontalAlign.Left)
                    .SetVerticalAlign(NuiVerticalAlign.Middle)
                    .SetHeight(ButtonHeight);
            });
            col.AddRow(listRow => listRow.AddList(template =>
                {
                    template.AddCell(cell => cell.AddLabel()
                        .BindText(model => model.LinkTexts)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left));
                    template.AddCell(cell =>
                    {
                        cell.SetIsVariable(false);
                        cell.AddButton()
                            .SetText("Remove")
                            .SetWidth(RemoveLinkWidth)
                            .BindOnClicked(model => model.OnClickRemoveLink());
                    });
                })
                .SetRowHeight(32f)
                .BindRowCount(model => model.LinkTexts)
                .SetHeight(130f));
            AddLine(col, "A link is a two-way walk-through between a regular area and this one. Mark the outside");
            AddLine(col, "spot first, then come here and press Link To Here.");
            AddLine(col, "Players walk through a link. As a DM, click it: it lights up under the cursor.");
        });
    }
}
