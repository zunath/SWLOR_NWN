using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public partial class DMAreaEditorViewModel
    {
        private const int MaxFogAmount = 200;
        private const int MaxAmbientVolume = 127;

        // The saved area the settings fields were last read from; empty when they must be read again.
        private string _settingsLoadedFor = string.Empty;
        private IReadOnlyList<string> _climates = new List<string>();

        public int DayNightValue { get => Get<int>(); set => Set(value); }
        public int WeatherValue { get => Get<int>(); set => Set(value); }
        public int WindValue { get => Get<int>(); set => Set(value); }
        public int PvPValue { get => Get<int>(); set => Set(value); }
        public int SkyboxValue { get => Get<int>(); set => Set(value); }
        public int ClimateValue { get => Get<int>(); set => Set(value); }
        public int MusicDayValue { get => Get<int>(); set => Set(value); }
        public int MusicNightValue { get => Get<int>(); set => Set(value); }
        public int MusicBattleValue { get => Get<int>(); set => Set(value); }
        public int AmbientDayValue { get => Get<int>(); set => Set(value); }
        public int AmbientNightValue { get => Get<int>(); set => Set(value); }
        public int PresetValue { get => Get<int>(); set => Set(value); }

        public GuiBindingList<GuiComboEntry> SkyboxOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> ClimateOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> MusicDayOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> MusicNightOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> MusicBattleOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> AmbientDayOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> AmbientNightOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> PresetOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public string SunAmbientText { get => Get<string>(); set => Set(value); }
        public string SunDiffuseText { get => Get<string>(); set => Set(value); }
        public string MoonAmbientText { get => Get<string>(); set => Set(value); }
        public string MoonDiffuseText { get => Get<string>(); set => Set(value); }
        public string SunFogColorText { get => Get<string>(); set => Set(value); }
        public string MoonFogColorText { get => Get<string>(); set => Set(value); }
        public string SunFogAmountText { get => Get<string>(); set => Set(value); }
        public string MoonFogAmountText { get => Get<string>(); set => Set(value); }
        public string AmbientDayVolumeText { get => Get<string>(); set => Set(value); }
        public string AmbientNightVolumeText { get => Get<string>(); set => Set(value); }
        public string SettingsNotice { get => Get<string>(); set => Set(value); }
        public bool NoRest { get => Get<bool>(); set => Set(value); }

        private void InitializeSettings()
        {
            DayNightValue = 0;
            WeatherValue = 0;
            WindValue = 0;
            PvPValue = 0;
            SkyboxValue = 0;
            ClimateValue = 0;
            MusicDayValue = 0;
            MusicNightValue = 0;
            MusicBattleValue = 0;
            AmbientDayValue = 0;
            AmbientNightValue = 0;
            PresetValue = 0;

            SkyboxOptions = new GuiBindingList<GuiComboEntry>();
            ClimateOptions = new GuiBindingList<GuiComboEntry>();
            MusicDayOptions = new GuiBindingList<GuiComboEntry>();
            MusicNightOptions = new GuiBindingList<GuiComboEntry>();
            MusicBattleOptions = new GuiBindingList<GuiComboEntry>();
            AmbientDayOptions = new GuiBindingList<GuiComboEntry>();
            AmbientNightOptions = new GuiBindingList<GuiComboEntry>();

            var presets = new GuiBindingList<GuiComboEntry>();
            for (var index = 0; index < AreaEditorLightingPreset.All.Count; index++)
                presets.Add(new GuiComboEntry(AreaEditorLightingPreset.All[index].Name, index));
            PresetOptions = presets;

            SunAmbientText = string.Empty;
            SunDiffuseText = string.Empty;
            MoonAmbientText = string.Empty;
            MoonDiffuseText = string.Empty;
            SunFogColorText = string.Empty;
            MoonFogColorText = string.Empty;
            SunFogAmountText = string.Empty;
            MoonFogAmountText = string.Empty;
            AmbientDayVolumeText = string.Empty;
            AmbientNightVolumeText = string.Empty;
            NoRest = false;
            SettingsNotice = "Enter a custom area to edit its settings.";
        }

        private void WatchSettings()
        {
            WatchOnClient(model => model.DayNightValue);
            WatchOnClient(model => model.WeatherValue);
            WatchOnClient(model => model.WindValue);
            WatchOnClient(model => model.PvPValue);
            WatchOnClient(model => model.SkyboxValue);
            WatchOnClient(model => model.ClimateValue);
            WatchOnClient(model => model.MusicDayValue);
            WatchOnClient(model => model.MusicNightValue);
            WatchOnClient(model => model.MusicBattleValue);
            WatchOnClient(model => model.AmbientDayValue);
            WatchOnClient(model => model.AmbientNightValue);
            WatchOnClient(model => model.PresetValue);
            WatchOnClient(model => model.SunAmbientText);
            WatchOnClient(model => model.SunDiffuseText);
            WatchOnClient(model => model.MoonAmbientText);
            WatchOnClient(model => model.MoonDiffuseText);
            WatchOnClient(model => model.SunFogColorText);
            WatchOnClient(model => model.MoonFogColorText);
            WatchOnClient(model => model.SunFogAmountText);
            WatchOnClient(model => model.MoonFogAmountText);
            WatchOnClient(model => model.AmbientDayVolumeText);
            WatchOnClient(model => model.AmbientNightVolumeText);
            WatchOnClient(model => model.NoRest);
        }

        private void RepublishSettingsInputs()
        {
            foreach (var name in new[]
                     {
                         nameof(SkyboxOptions), nameof(ClimateOptions), nameof(MusicDayOptions), nameof(MusicNightOptions),
                         nameof(MusicBattleOptions), nameof(AmbientDayOptions), nameof(AmbientNightOptions),
                         nameof(PresetOptions), nameof(DayNightValue), nameof(WeatherValue), nameof(WindValue),
                         nameof(PvPValue), nameof(SkyboxValue), nameof(ClimateValue), nameof(MusicDayValue),
                         nameof(MusicNightValue), nameof(MusicBattleValue), nameof(AmbientDayValue),
                         nameof(AmbientNightValue), nameof(PresetValue), nameof(SunAmbientText), nameof(SunDiffuseText),
                         nameof(MoonAmbientText), nameof(MoonDiffuseText), nameof(SunFogColorText),
                         nameof(MoonFogColorText), nameof(SunFogAmountText), nameof(MoonFogAmountText),
                         nameof(AmbientDayVolumeText), nameof(AmbientNightVolumeText), nameof(NoRest)
                     })
            {
                OnPropertyChanged(name);
            }
        }

        // The values are read when the tab is first shown for an area, not on every visit,
        // so a DM's unapplied edits survive a trip to another tab.
        private void RefreshSettingsTab()
        {
            var session = CurrentSession(Player);
            if (session == null)
            {
                _settingsLoadedFor = string.Empty;
                return;
            }

            if (_settingsLoadedFor != session.Id)
                LoadSettings(session);
        }

        private void LoadSettings(AreaEditorSession session)
        {
            if (session == null)
            {
                _settingsLoadedFor = string.Empty;
                return;
            }

            var settings = AreaEditor.ReadSettings(session);
            _climates = AreaEditor.GetClimates();

            Quietly(() =>
            {
                SkyboxOptions = BuildOptions(AreaEditor.GetSkyboxes(), settings.Skybox);
                MusicDayOptions = BuildOptions(AreaEditor.GetMusicTracks(), settings.MusicDay);
                MusicNightOptions = BuildOptions(AreaEditor.GetMusicTracks(), settings.MusicNight);
                MusicBattleOptions = BuildOptions(AreaEditor.GetMusicTracks(), settings.MusicBattle);
                AmbientDayOptions = BuildOptions(AreaEditor.GetAmbientSounds(), settings.AmbientDay);
                AmbientNightOptions = BuildOptions(AreaEditor.GetAmbientSounds(), settings.AmbientNight);

                var climates = new GuiBindingList<GuiComboEntry>();
                for (var index = 0; index < _climates.Count; index++)
                    climates.Add(new GuiComboEntry(_climates[index], index));
                ClimateOptions = climates;

                DayNightValue = settings.DayNightCycle;
                WeatherValue = settings.Weather;
                WindValue = settings.WindPower;
                PvPValue = settings.PvP;
                SkyboxValue = settings.Skybox;
                MusicDayValue = settings.MusicDay;
                MusicNightValue = settings.MusicNight;
                MusicBattleValue = settings.MusicBattle;
                AmbientDayValue = settings.AmbientDay;
                AmbientNightValue = settings.AmbientNight;

                var climateIndex = _climates.ToList().FindIndex(c => string.Equals(c, settings.Climate, StringComparison.OrdinalIgnoreCase));
                ClimateValue = Math.Max(0, climateIndex);

                SunAmbientText = ToHex(settings.SunAmbientColor);
                SunDiffuseText = ToHex(settings.SunDiffuseColor);
                MoonAmbientText = ToHex(settings.MoonAmbientColor);
                MoonDiffuseText = ToHex(settings.MoonDiffuseColor);
                SunFogColorText = ToHex(settings.SunFogColor);
                MoonFogColorText = ToHex(settings.MoonFogColor);
                SunFogAmountText = settings.SunFogAmount.ToString(CultureInfo.InvariantCulture);
                MoonFogAmountText = settings.MoonFogAmount.ToString(CultureInfo.InvariantCulture);
                AmbientDayVolumeText = settings.AmbientDayVolume.ToString(CultureInfo.InvariantCulture);
                AmbientNightVolumeText = settings.AmbientNightVolume.ToString(CultureInfo.InvariantCulture);
                NoRest = settings.NoRest;
            });

            _settingsLoadedFor = session.Id;
            if (SelectedTabId == SettingsTabId)
                RepublishSettingsInputs();
        }

        public Action OnClickReloadSettings() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            LoadSettings(session);
            ShowStatus("Settings reloaded from the area.");
        };

        public Action OnClickUsePreset() => () =>
        {
            if (PresetValue < 0 || PresetValue >= AreaEditorLightingPreset.All.Count)
                return;

            var preset = AreaEditorLightingPreset.All[PresetValue];
            SunAmbientText = ToHex(preset.SunAmbient);
            SunDiffuseText = ToHex(preset.SunDiffuse);
            MoonAmbientText = ToHex(preset.MoonAmbient);
            MoonDiffuseText = ToHex(preset.MoonDiffuse);
            SunFogColorText = ToHex(preset.SunFogColor);
            MoonFogColorText = ToHex(preset.MoonFogColor);
            SunFogAmountText = preset.FogAmount.ToString(CultureInfo.InvariantCulture);
            MoonFogAmountText = preset.FogAmount.ToString(CultureInfo.InvariantCulture);
            ShowStatus($"Preset \"{preset.Name}\" copied into the fields. Press Apply to use it.");
        };

        public Action OnClickApplySettings() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            if (!TryBuildSettings(out var settings, out var error))
            {
                ShowStatus(error);
                return;
            }

            var message = AreaEditor.ApplySettings(Player, session, settings, out var changed);
            ShowStatus(message, changed ? "Settings applied. Save the area to keep them." : "The area already has these settings.");
        };

        private bool TryBuildSettings(out AreaEditorAreaSettings settings, out string error)
        {
            settings = new AreaEditorAreaSettings
            {
                DayNightCycle = DayNightValue,
                Weather = WeatherValue,
                WindPower = WindValue,
                PvP = PvPValue,
                Skybox = SkyboxValue,
                MusicDay = MusicDayValue,
                MusicNight = MusicNightValue,
                MusicBattle = MusicBattleValue,
                AmbientDay = AmbientDayValue,
                AmbientNight = AmbientNightValue,
                NoRest = NoRest,
                Climate = ClimateValue >= 0 && ClimateValue < _climates.Count ? _climates[ClimateValue] : "None"
            };

            error = string.Empty;
            if (!TryParseColor(SunAmbientText, "Sun ambient color", out var sunAmbient, out error)) return false;
            if (!TryParseColor(SunDiffuseText, "Sun diffuse color", out var sunDiffuse, out error)) return false;
            if (!TryParseColor(MoonAmbientText, "Moon ambient color", out var moonAmbient, out error)) return false;
            if (!TryParseColor(MoonDiffuseText, "Moon diffuse color", out var moonDiffuse, out error)) return false;
            if (!TryParseColor(SunFogColorText, "Sun fog color", out var sunFog, out error)) return false;
            if (!TryParseColor(MoonFogColorText, "Moon fog color", out var moonFog, out error)) return false;
            if (!TryParseRange(SunFogAmountText, "Sun fog level", MaxFogAmount, out var sunFogAmount, out error)) return false;
            if (!TryParseRange(MoonFogAmountText, "Moon fog level", MaxFogAmount, out var moonFogAmount, out error)) return false;
            if (!TryParseRange(AmbientDayVolumeText, "Day sound volume", MaxAmbientVolume, out var dayVolume, out error)) return false;
            if (!TryParseRange(AmbientNightVolumeText, "Night sound volume", MaxAmbientVolume, out var nightVolume, out error)) return false;

            settings.SunAmbientColor = sunAmbient;
            settings.SunDiffuseColor = sunDiffuse;
            settings.MoonAmbientColor = moonAmbient;
            settings.MoonDiffuseColor = moonDiffuse;
            settings.SunFogColor = sunFog;
            settings.MoonFogColor = moonFog;
            settings.SunFogAmount = sunFogAmount;
            settings.MoonFogAmount = moonFogAmount;
            settings.AmbientDayVolume = dayVolume;
            settings.AmbientNightVolume = nightVolume;
            return true;
        }

        private static bool TryParseColor(string text, string field, out int color, out string error)
        {
            var value = (text ?? string.Empty).Trim().TrimStart('#');
            if (value.Length == 6 &&
                int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color))
            {
                error = string.Empty;
                return true;
            }

            color = 0;
            error = $"{field} must be 6 hex digits, like FFFFFF. Nothing was applied.";
            return false;
        }

        private static bool TryParseRange(string text, string field, int max, out int value, out string error)
        {
            if (TryParseNumber(text, 0, max, out value))
            {
                error = string.Empty;
                return true;
            }

            error = $"{field} must be a number from 0 to {max}. Nothing was applied.";
            return false;
        }
    }
}
