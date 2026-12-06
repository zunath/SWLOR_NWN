using System.Linq.Expressions;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// The Area Editor: saved areas, tile tools, area settings and doors, sounds and links.
    /// The tabs are built in the partial files next to this one.
    /// </summary>
    public partial class DMAreaEditorDefinition : IGuiWindowDefinition
    {
        private readonly GuiWindowBuilder<DMAreaEditorViewModel> _builder = new();

        private const float TabRowHeight = 28f;
        // One toggle row plus the status line, with the margin allowance the standard layout needs.
        private const float TabPanelHeight = 76f;
        private const float ContentPanelWidth = 700f;
        private const float ButtonHeight = 32f;
        private const float ButtonWidth = 125f;
        private const float LabelWidth = 120f;
        private const float LineWidth = 640f;
        private const float WideFieldWidth = 390f;

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.DMAreaEditor)
                .SetInitialGeometry(0, 0, 760f, 640f)
                .SetTitle("Area Editor")
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .SetKeepsOpenOnAreaChange(true)
                .BindOnClosed(model => model.OnWindowClosed())
                .DefinePartialView(DMAreaEditorViewModel.AreasPartial, AddAreasTab)
                .DefinePartialView(DMAreaEditorViewModel.TilesPartial, AddTilesTab)
                .DefinePartialView(DMAreaEditorViewModel.SettingsPartial, AddSettingsTab)
                .DefinePartialView(DMAreaEditorViewModel.ObjectsPartial, AddObjectsTab);

            window.AddStandardLayout(layout =>
            {
                layout.SetTabPanelHeight(TabPanelHeight);
                layout.AddTabRow(row =>
                {
                    row.SetHeight(TabRowHeight);
                    row.AddToggles()
                        .AddOption("Areas")
                        .AddOption("Tiles")
                        .AddOption("Settings")
                        .AddOption("Objects")
                        .BindSelectedValue(model => model.TabToggleValue)
                        .SetWidth(520f)
                        .SetHeight(TabRowHeight);
                });
                layout.AddTabRow(row =>
                {
                    row.AddLabel()
                        .BindText(model => model.StatusText)
                        .SetHorizontalAlign(NuiHorizontalAlign.Left)
                        .SetVerticalAlign(NuiVerticalAlign.Middle)
                        .SetHeight(24f);
                });
                layout.SetContentPartialElement(DMAreaEditorViewModel.TabContentElement);
            });

            return _builder.Build();
        }

        // Each tab is a fixed-width borderless panel that scrolls itself: its content can be taller than the window.
        private static void AddPanel(GuiGroup<DMAreaEditorViewModel> host, Action<GuiColumn<DMAreaEditorViewModel>> content)
        {
            host.AddColumn(col => col.AddRow(row => row.AddGroup(panel =>
            {
                panel.SetShowBorder(false);
                panel.SetScrollbars(NuiScrollbars.Auto);
                panel.AddColumn(content);
            }).SetWidth(ContentPanelWidth)));
        }

        private static void AddLine(GuiColumn<DMAreaEditorViewModel> col, string text)
        {
            col.AddRow(row => row.AddLabel()
                .SetText(text)
                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                .SetHeight(20f));
        }

        private static void AddBoundLine(
            GuiColumn<DMAreaEditorViewModel> col,
            Expression<Func<DMAreaEditorViewModel, string>> text)
        {
            // A label with no width of its own is cut to the narrowest row of its tab.
            col.AddRow(row => row.AddLabel()
                .BindText(text)
                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                .SetWidth(LineWidth)
                .SetHeight(20f));
        }

        private static void AddHeading(GuiColumn<DMAreaEditorViewModel> col, string text)
        {
            col.AddRow(row => row.AddLabel()
                .SetText(text)
                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                .SetVerticalAlign(NuiVerticalAlign.Middle)
                .SetHeight(28f));
        }

        private static void AddCaption(GuiRow<DMAreaEditorViewModel> row, string text, float width = LabelWidth)
        {
            row.AddLabel()
                .SetText(text)
                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                .SetVerticalAlign(NuiVerticalAlign.Middle)
                .SetWidth(width)
                .SetHeight(ButtonHeight);
        }

        private static void AddButton(
            GuiRow<DMAreaEditorViewModel> row,
            string text,
            Expression<Func<DMAreaEditorViewModel, Action>> click,
            Expression<Func<DMAreaEditorViewModel, bool>> enabled,
            float width = ButtonWidth)
        {
            row.AddButton()
                .SetText(text)
                .SetWidth(width)
                .SetHeight(ButtonHeight)
                .BindOnClicked(click)
                .BindIsEnabled(enabled);
        }

        private static void AddTextInput(
            GuiRow<DMAreaEditorViewModel> row,
            Expression<Func<DMAreaEditorViewModel, string>> value,
            int maxLength,
            Expression<Func<DMAreaEditorViewModel, bool>> enabled,
            string placeholder = "",
            float width = 0f)
        {
            var edit = row.AddTextEdit()
                .BindValue(value)
                .SetMaxLength(maxLength)
                .SetHeight(ButtonHeight)
                .BindIsEnabled(enabled);
            if (!string.IsNullOrEmpty(placeholder))
                edit.SetPlaceholder(placeholder);
            if (width > 0f)
                edit.SetWidth(width);
        }

        private static void AddPagination(
            GuiColumn<DMAreaEditorViewModel> col,
            Expression<Func<DMAreaEditorViewModel, GuiBindingList<GuiComboEntry>>> pages,
            Expression<Func<DMAreaEditorViewModel, int>> selected,
            Expression<Func<DMAreaEditorViewModel, Action>> previous,
            Expression<Func<DMAreaEditorViewModel, Action>> next)
        {
            col.AddPagination(pages, selected, previous, next);
        }
    }
}
