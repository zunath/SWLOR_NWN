using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// The Area Editor's map: an overview of the custom area the DM is standing in, each tile drawn with its map picture.
    /// Clicking a tile uses the DM's current tool there.
    /// </summary>
    public class DMAreaEditorMapDefinition : IGuiWindowDefinition
    {
        private readonly GuiWindowBuilder<DMAreaEditorMapViewModel> _builder = new();

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.DMAreaEditorMap)
                .SetInitialGeometry(780f, 40f, 420f, 480f)
                .SetTitle("Area Map")
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .SetKeepsOpenOnAreaChange(true)
                .DefinePartialView(DMAreaEditorMapViewModel.MapPartial, AddEmptyMap);

            window.AddStandardLayout(layout =>
            {
                layout.SetTabPanelHeight(44f);
                layout.AddTabRow(row =>
                {
                    row.AddLabel()
                        .BindText(model => model.StatusText)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left)
                        .SetVerticalAlign(NuiVerticalAlign.Middle)
                        .SetHeight(24f);
                });
                layout.SetContentPartialElement(DMAreaEditorMapViewModel.MapElement);
            });

            return _builder.Build();
        }

        // Shown while the DM is not in a custom area. The real map is built per area at run time and its
        // list reuses the canvas id, so this registration is what routes its clicks to the view model.
        private static void AddEmptyMap(GuiGroup<DMAreaEditorMapViewModel> host)
        {
            host.AddColumn(col =>
            {
                col.AddRow(row =>
                {
                    row.AddSpacer()
                        .SetId(DMAreaEditorMapViewModel.CanvasElement)
                        .SetWidth(64f)
                        .SetHeight(64f)
                        .BindOnMouseDown(model => model.OnMapMouseDown());
                });
            });
        }
    }
}
