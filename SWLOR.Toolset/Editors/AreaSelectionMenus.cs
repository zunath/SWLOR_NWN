using Avalonia.Controls;
using Nwn.Toolset.Avalonia.Areas;

namespace SWLOR.Toolset.Editors
{
    /// <summary>Builds the area selection menu the map and Area Contents both open.</summary>
    public static class AreaSelectionMenus
    {
        /// <summary>
        /// The shared selection menu plus SWLOR's own action: make the selected decor placeables
        /// static in one step.
        /// </summary>
        public static AreaSelectionContextMenu Create(AreaSelectionMenuState state)
        {
            var menu = new AreaSelectionContextMenu(state);
            var makeStatic = new MenuItem { Header = "Make static" };
            ToolTip.SetTip(makeStatic,
                "Mark every selected decor placeable static, as part of the area's geometry. " +
                "Placeables with a behavior stay dynamic.");
            makeStatic.Bind(MenuItem.CommandProperty, new Avalonia.Data.Binding(nameof(AreaSelectionMenuState.MakeStaticCommand)));
            makeStatic.Bind(MenuItem.IsEnabledProperty, new Avalonia.Data.Binding(nameof(AreaSelectionMenuState.CanMakeStatic)));
            makeStatic.Bind(MenuItem.IsVisibleProperty, new Avalonia.Data.Binding(nameof(AreaSelectionMenuState.HasPlaceableSelection)));
            menu.Items.Add(makeStatic);
            return menu;
        }

        /// <summary>
        /// A menu for one open, over its own state, which lets go of the editor when the menu closes:
        /// what an Area Contents row opens.
        /// </summary>
        public static AreaSelectionContextMenu CreateForOneOpen(AreaEditorViewModel viewModel)
        {
            var state = new AreaSelectionMenuState(viewModel);
            var menu = Create(state);
            menu.Closed += (_, _) => state.Dispose();
            return menu;
        }
    }
}
