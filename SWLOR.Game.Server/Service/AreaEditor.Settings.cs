using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.WeatherService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;

namespace SWLOR.Game.Server.Service
{
    // The look, sound and rules of a custom area.
    public static partial class AreaEditor
    {
        private static List<AreaEditorOption> _skyboxes;
        private static List<AreaEditorOption> _musicTracks;
        private static List<AreaEditorOption> _ambientSounds;
        private static List<string> _climates;

        // How long the light takes to change when a DM switches an area between day and night.
        private const float DayNightFadeSeconds = 2f;

        /// <summary>
        /// The skyboxes an area can use, from skyboxes.2da.
        /// </summary>
        public static IReadOnlyList<AreaEditorOption> GetSkyboxes()
        {
            return _skyboxes ??= ReadOptions("skyboxes", "LABEL", string.Empty);
        }

        /// <summary>
        /// The music tracks an area can play, from ambientmusic.2da.
        /// </summary>
        public static IReadOnlyList<AreaEditorOption> GetMusicTracks()
        {
            return _musicTracks ??= ReadOptions("ambientmusic", "Resource", "Description");
        }

        /// <summary>
        /// The background sounds an area can play, from ambientsound.2da.
        /// </summary>
        public static IReadOnlyList<AreaEditorOption> GetAmbientSounds()
        {
            return _ambientSounds ??= ReadOptions("ambientsound", "Resource", "Description");
        }

        /// <summary>
        /// The climates an area can follow: "None" first, then every planet climate.
        /// </summary>
        public static IReadOnlyList<string> GetClimates()
        {
            if (_climates != null) return _climates;

            _climates = new List<string> { NoWeatherClimate };
            _climates.AddRange(WeatherPlanetDefinitions.GetPlanetClimates().Keys
                .Select(planet => planet.ToString())
                .OrderBy(name => name, StringComparer.Ordinal));
            return _climates;
        }

        /// <summary>
        /// Reads a loaded custom area's current settings.
        /// </summary>
        public static AreaEditorAreaSettings ReadSettings(AreaEditorSession session)
        {
            var area = session.Area;
            var climate = GetLocalString(area, WeatherClimateVariable);
            // In a storm the area shows the storm's sky and fog; the settings are the look underneath.
            var look = Weather.GetAreaLook(area);
            return new AreaEditorAreaSettings
            {
                DayNightCycle = (int)AreaPlugin.GetDayNightCycle(area),
                SunAmbientColor = GetAreaLightColor(AreaLightColorType.SunAmbient, area),
                SunDiffuseColor = GetAreaLightColor(AreaLightColorType.SunDiffuse, area),
                MoonAmbientColor = GetAreaLightColor(AreaLightColorType.MoonAmbient, area),
                MoonDiffuseColor = GetAreaLightColor(AreaLightColorType.MoonDiffuse, area),
                SunFogColor = look.SunFogColor,
                MoonFogColor = look.MoonFogColor,
                SunFogAmount = look.SunFogAmount,
                MoonFogAmount = look.MoonFogAmount,
                Skybox = look.Skybox,
                Weather = ReadWeather(area),
                WindPower = AreaPlugin.GetWindPower(area),
                MusicDay = MusicBackgroundGetDayTrack(area),
                MusicNight = MusicBackgroundGetNightTrack(area),
                MusicBattle = MusicBackgroundGetBattleTrack(area),
                AmbientDay = AreaPlugin.GetAmbientSoundDay(area),
                AmbientNight = AreaPlugin.GetAmbientSoundNight(area),
                AmbientDayVolume = AreaPlugin.GetAmbientSoundDayVolume(area),
                AmbientNightVolume = AreaPlugin.GetAmbientSoundNightVolume(area),
                PvP = (int)AreaPlugin.GetPVPSetting(area),
                NoRest = AreaPlugin.GetNoRestingAllowed(area),
                Climate = string.IsNullOrEmpty(climate) ? NoWeatherClimate : climate
            };
        }

        /// <summary>
        /// Applies settings to a loaded custom area. Everyone inside sees and hears the change at once.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string ApplySettings(uint dm, AreaEditorSession session, AreaEditorAreaSettings settings)
        {
            return ApplySettings(dm, session, settings, out _);
        }

        /// <summary>
        /// Applies settings to a loaded custom area. Everyone inside sees and hears the change at once.
        /// Settings the area already has change nothing: they are not unsaved work and do not make the DM
        /// the area's editor.
        /// </summary>
        /// <param name="changed">Whether any setting was different from what the area had.</param>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string ApplySettings(uint dm, AreaEditorSession session, AreaEditorAreaSettings settings,
            out bool changed)
        {
            changed = false;
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;
            if (settings == null) return "Nothing to apply.";

            if (settings.Normalized(GetClimates()).SameAs(ReadSettings(session))) return string.Empty;

            changed = true;
            ApplySettingsToArea(session.Area, settings);

            session.IsDirty = true;
            NoteChange(dm, session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} changed the settings of custom area '{session.Name}' ({session.Id}).");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, SettingsChanged = true });
            return string.Empty;
        }

        // Settings are stored beside the area and applied again at load: some of them, such as the
        // weather, are live state the area's own data does not carry.
        private static void ApplySettingsToArea(uint area, AreaEditorAreaSettings settings)
        {
            settings = settings.Normalized(GetClimates());
            var dayNight = (DayNightCycle)settings.DayNightCycle;
            var dayNightChanged = AreaPlugin.GetDayNightCycle(area) != dayNight;
            AreaPlugin.SetDayNightCycle(area, dayNight);
            if (dayNightChanged) ShowDayOrNight(area, dayNight);
            SetAreaLightColor(AreaLightColorType.SunAmbient, (FogColor)settings.SunAmbientColor, area);
            SetAreaLightColor(AreaLightColorType.SunDiffuse, (FogColor)settings.SunDiffuseColor, area);
            SetAreaLightColor(AreaLightColorType.MoonAmbient, (FogColor)settings.MoonAmbientColor, area);
            SetAreaLightColor(AreaLightColorType.MoonDiffuse, (FogColor)settings.MoonDiffuseColor, area);
            Weather.SetAreaLook(area, new WeatherAreaLook(settings.Skybox, settings.SunFogAmount, settings.MoonFogAmount,
                settings.SunFogColor, settings.MoonFogColor));
            SetWeather(area, (WeatherType)settings.Weather);
            SetLocalInt(area, WeatherVariable, settings.Weather + 1);
            AreaPlugin.SetWindPower(area, settings.WindPower);
            MusicBackgroundChangeDay(area, settings.MusicDay);
            MusicBackgroundChangeNight(area, settings.MusicNight);
            MusicBattleChange(area, settings.MusicBattle);
            AmbientSoundChangeDay(area, settings.AmbientDay);
            AmbientSoundChangeNight(area, settings.AmbientNight);
            AmbientSoundSetDayVolume(area, settings.AmbientDayVolume);
            AmbientSoundSetNightVolume(area, settings.AmbientNightVolume);
            AreaPlugin.SetPVPSetting(area, (PvPSetting)settings.PvP);
            AreaPlugin.SetNoRestingAllowed(area, settings.NoRest);

            var climate = settings.Climate;
            if (climate == NoWeatherClimate && GetLocalString(area, WeatherClimateVariable) == climate) return;

            // The weather service keeps an area's conditions until the next front, so a new climate
            // would not show until then unless the area is worked out again. An area that keeps its
            // climate is worked out again too: a storm in progress has to cover the new sky and fog.
            SetLocalString(area, WeatherClimateVariable, climate);
            Weather.ResetArea(area);
        }

        // A change of the setting does not reach the clients already inside (see AreaDayNight), so each
        // of them is told now and the light changes in front of them.
        private static void ShowDayOrNight(uint area, DayNightCycle dayNight)
        {
            var isDay = dayNight == DayNightCycle.AlwaysBright ||
                        (dayNight == DayNightCycle.CycleDayNight && (GetIsDay() || GetIsDawn()));
            AreaDayNight.Show(area, isDay, DayNightFadeSeconds);
        }

        // The engine reports the weather showing right now, which is always clear indoors,
        // so the weather a DM chose is kept on the area.
        private static int ReadWeather(uint area)
        {
            var chosen = GetLocalInt(area, WeatherVariable);
            return chosen > 0 ? chosen - 1 : Math.Clamp((int)GetWeather(area), 0, 2);
        }

        // Reads id and name pairs from a 2DA: the name is the text of nameStrRefColumn when it has one,
        // else the label column. Rows without a label are unused and skipped; row 0 stays as "None".
        private static List<AreaEditorOption> ReadOptions(string twoDA, string labelColumn, string nameStrRefColumn)
        {
            var options = new List<AreaEditorOption> { new AreaEditorOption(0, "None") };
            var rows = Get2DARowCount(twoDA);
            for (var row = 1; row < rows; row++)
            {
                var label = Get2DAString(twoDA, labelColumn, row);
                if (string.IsNullOrWhiteSpace(label)) continue;

                var name = string.Empty;
                if (!string.IsNullOrEmpty(nameStrRefColumn) &&
                    int.TryParse(Get2DAString(twoDA, nameStrRefColumn, row), out var strRef) && strRef > 0)
                    name = GetStringByStrRef(strRef);

                options.Add(new AreaEditorOption(row, string.IsNullOrWhiteSpace(name) ? label : name));
            }

            return options;
        }
    }
}
