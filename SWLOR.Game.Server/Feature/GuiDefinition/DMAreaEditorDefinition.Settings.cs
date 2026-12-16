using System.Linq.Expressions;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class DMAreaEditorDefinition
    {
        private const float SettingsCaptionWidth = 110f;
        private const float SettingsFieldWidth = 215f;

        private static void AddSettingsTab(GuiGroup<DMAreaEditorViewModel> host) => AddPanel(host, col =>
        {
            AddBoundLine(col, model => model.SettingsNotice);

            AddHeading(col, "Sky and Rules");
            col.AddRow(row =>
            {
                AddCaption(row, "Day and night", SettingsCaptionWidth);
                AddFixedCombo(row, model => model.DayNightValue, "Day and night cycle", "Always day", "Always night");
                AddCaption(row, "Weather", SettingsCaptionWidth);
                AddFixedCombo(row, model => model.WeatherValue, "Clear", "Rain", "Snow");
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Wind", SettingsCaptionWidth);
                AddFixedCombo(row, model => model.WindValue, "None", "Weak", "Strong");
                AddCaption(row, "Skybox", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.SkyboxOptions, model => model.SkyboxValue);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "PvP", SettingsCaptionWidth);
                AddFixedCombo(row, model => model.PvPValue, "None", "Party", "Full", "Server default");
                AddCaption(row, "Climate", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.ClimateOptions, model => model.ClimateValue);
            });
            col.AddRow(row => row.AddCheckBox()
                .SetText("No resting in this area")
                .BindIsChecked(model => model.NoRest)
                .BindIsEnabled(model => model.HasSession));
            AddLine(col, "A climate other than None hands sky, fog and weather to that planet's weather.");

            AddHeading(col, "Music and Sound");
            col.AddRow(row =>
            {
                AddCaption(row, "Music (day)", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.MusicDayOptions, model => model.MusicDayValue);
                AddCaption(row, "Music (night)", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.MusicNightOptions, model => model.MusicNightValue);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Music (battle)", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.MusicBattleOptions, model => model.MusicBattleValue);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Sound (day)", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.AmbientDayOptions, model => model.AmbientDayValue);
                AddCaption(row, "Sound (night)", SettingsCaptionWidth);
                AddBoundCombo(row, model => model.AmbientNightOptions, model => model.AmbientNightValue);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Day volume", SettingsCaptionWidth);
                AddTextInput(row, model => model.AmbientDayVolumeText, 3, model => model.HasSession, width: SettingsFieldWidth);
                AddCaption(row, "Night volume", SettingsCaptionWidth);
                AddTextInput(row, model => model.AmbientNightVolumeText, 3, model => model.HasSession, width: SettingsFieldWidth);
            });
            AddLine(col, "Volumes run from 0 to 127.");

            AddHeading(col, "Light and Fog");
            col.AddRow(row =>
            {
                AddCaption(row, "Lighting preset", SettingsCaptionWidth);
                row.AddComboBox()
                    .BindOptions(model => model.PresetOptions)
                    .BindSelectedIndex(model => model.PresetValue)
                    .SetWidth(SettingsFieldWidth)
                    .SetHeight(ButtonHeight)
                    .BindIsEnabled(model => model.HasSession);
                AddButton(row, "Use Preset", model => model.OnClickUsePreset(), model => model.HasSession);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Sun ambient", SettingsCaptionWidth);
                AddTextInput(row, model => model.SunAmbientText, 7, model => model.HasSession, width: SettingsFieldWidth);
                AddCaption(row, "Sun diffuse", SettingsCaptionWidth);
                AddTextInput(row, model => model.SunDiffuseText, 7, model => model.HasSession, width: SettingsFieldWidth);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Moon ambient", SettingsCaptionWidth);
                AddTextInput(row, model => model.MoonAmbientText, 7, model => model.HasSession, width: SettingsFieldWidth);
                AddCaption(row, "Moon diffuse", SettingsCaptionWidth);
                AddTextInput(row, model => model.MoonDiffuseText, 7, model => model.HasSession, width: SettingsFieldWidth);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Sun fog color", SettingsCaptionWidth);
                AddTextInput(row, model => model.SunFogColorText, 7, model => model.HasSession, width: SettingsFieldWidth);
                AddCaption(row, "Moon fog color", SettingsCaptionWidth);
                AddTextInput(row, model => model.MoonFogColorText, 7, model => model.HasSession, width: SettingsFieldWidth);
            });
            col.AddRow(row =>
            {
                AddCaption(row, "Sun fog level", SettingsCaptionWidth);
                AddTextInput(row, model => model.SunFogAmountText, 3, model => model.HasSession, width: SettingsFieldWidth);
                AddCaption(row, "Moon fog level", SettingsCaptionWidth);
                AddTextInput(row, model => model.MoonFogAmountText, 3, model => model.HasSession, width: SettingsFieldWidth);
            });
            AddLine(col, "Colors are 6 hex digits, RRGGBB (FFFFFF is white). Fog levels run from 0 to 200.");

            col.AddRow(row =>
            {
                AddButton(row, "Apply", model => model.OnClickApplySettings(), model => model.HasSession);
                AddButton(row, "Reload", model => model.OnClickReloadSettings(), model => model.HasSession);
            });
        });

        private static void AddFixedCombo(
            GuiRow<DMAreaEditorViewModel> row,
            Expression<Func<DMAreaEditorViewModel, int>> selected,
            params string[] names)
        {
            var combo = row.AddComboBox();
            for (var index = 0; index < names.Length; index++)
                combo.AddOption(names[index], index);

            combo.BindSelectedIndex(selected)
                .SetWidth(SettingsFieldWidth)
                .SetHeight(ButtonHeight)
                .BindIsEnabled(model => model.HasSession);
        }

        private static void AddBoundCombo(
            GuiRow<DMAreaEditorViewModel> row,
            Expression<Func<DMAreaEditorViewModel, GuiBindingList<GuiComboEntry>>> options,
            Expression<Func<DMAreaEditorViewModel, int>> selected)
        {
            row.AddComboBox()
                .BindOptions(options)
                .BindSelectedIndex(selected)
                .SetWidth(SettingsFieldWidth)
                .SetHeight(ButtonHeight)
                .BindIsEnabled(model => model.HasSession);
        }
    }
}
