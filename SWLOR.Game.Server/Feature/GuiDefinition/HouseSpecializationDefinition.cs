using System.Linq.Expressions;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// A house's specialization: what it is now, what each choice does, and when it can change next. Anyone in the house can read it;
    /// only the owner can pick a Workshop (with its crafting skill), a Storehouse or a Greenhouse, once every 30 days.
    /// </summary>
    /// <remarks>
    /// The page leaves its width unset so it fills the window, and every sentence is wrapped text: a label with no width of its own
    /// is cut to the narrowest row of its column, which squeezed the whole page into the width of one button. Each text box is tall
    /// enough for its lines at the default width, so the window never gets narrower than that (see the view model).
    /// </remarks>
    public class HouseSpecializationDefinition : IGuiWindowDefinition
    {
        private readonly GuiWindowBuilder<HouseSpecializationViewModel> _builder = new();

        /// <summary>The window's default width, and the narrowest it can be made.</summary>
        public const float WindowWidth = 560f;
        public const float WindowHeight = 680f;

        private const float OneLineTextHeight = 26f;
        private const float TwoLineTextHeight = 44f;
        private const float EffectTextHeight = 136f;
        private const float SkillRowHeight = 28f;
        // Room for the five crafting skills: the client spaces list rows 4 pixels apart and pads the list.
        private const float SkillListHeight = 5 * (SkillRowHeight + 4f) + 12f;
        private const float ChoiceButtonWidth = 150f;
        private const float ChoiceButtonHeight = 32f;

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.HouseSpecialization)
                .SetInitialGeometry(0, 0, WindowWidth, WindowHeight)
                .SetTitle("House Specialization")
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .DefinePartialView(HouseSpecializationViewModel.MainContentPartial, AddMainContent);

            window.AddStandardLayout(layout => layout.SetContentPartialElement(HouseSpecializationViewModel.MainContentElement));

            return _builder.Build();
        }

        private static void AddMainContent(GuiGroup<HouseSpecializationViewModel> host)
        {
            host.AddColumn(col =>
            {
                col.AddRow(row =>
                {
                    row.AddGroup(panel =>
                    {
                        panel.SetShowBorder(false);
                        panel.SetScrollbars(NuiScrollbars.Auto);
                        panel.AddColumn(AddContent);
                    });
                });
            });
        }

        private static void AddContent(GuiColumn<HouseSpecializationViewModel> content)
        {
            AddWrappedText(content, model => model.HeaderText, TwoLineTextHeight, GuiColor.Cyan);
            AddWrappedText(content, model => model.CurrentText, OneLineTextHeight);
            AddWrappedText(content, model => model.NextChangeText, OneLineTextHeight);
            AddWrappedText(content, model => model.EffectText, EffectTextHeight);
            AddWrappedText(content, model => model.MessageText, TwoLineTextHeight);
            AddWrappedText(content, model => model.SkillHeaderText, OneLineTextHeight, GuiColor.Cyan);

            content.AddRow(line =>
            {
                line.AddList(template =>
                {
                    template.AddCell(cell =>
                    {
                        cell.AddToggleButton()
                            .BindText(model => model.SkillNames)
                            .BindIsToggled(model => model.SkillToggles)
                            .BindOnClicked(model => model.OnClickSkill());
                    });
                })
                    .BindRowCount(model => model.SkillNames)
                    .SetRowHeight(SkillRowHeight)
                    .SetHeight(SkillListHeight);
            });

            content.AddRow(line =>
            {
                line.AddButton()
                    .SetText("Make a Workshop")
                    .BindIsEnabled(model => model.CanSetWorkshop)
                    .BindDisabledTooltip(model => model.WorkshopTooltip)
                    .BindOnClicked(model => model.OnClickWorkshop())
                    .SetWidth(ChoiceButtonWidth)
                    .SetHeight(ChoiceButtonHeight);

                line.AddButton()
                    .SetText("Make a Storehouse")
                    .BindIsEnabled(model => model.CanSetStorehouse)
                    .BindDisabledTooltip(model => model.StorehouseTooltip)
                    .BindOnClicked(model => model.OnClickStorehouse())
                    .SetWidth(ChoiceButtonWidth)
                    .SetHeight(ChoiceButtonHeight);

                line.AddButton()
                    .SetText("Make a Greenhouse")
                    .BindIsEnabled(model => model.CanSetGreenhouse)
                    .BindDisabledTooltip(model => model.GreenhouseTooltip)
                    .BindOnClicked(model => model.OnClickGreenhouse())
                    .SetWidth(ChoiceButtonWidth)
                    .SetHeight(ChoiceButtonHeight);

                line.AddSpacer();
            });
        }

        private static void AddWrappedText(
            GuiColumn<HouseSpecializationViewModel> content,
            Expression<System.Func<HouseSpecializationViewModel, string>> text,
            float height,
            GuiColor color = null)
        {
            content.AddRow(line =>
            {
                var box = line.AddText()
                    .BindText(text)
                    .SetHeight(height)
                    .SetShowBorder(false)
                    .SetScrollbars(NuiScrollbars.None);

                if (color != null)
                    box.SetColor(color);
            });
        }
    }
}
