using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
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
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;
            if (settings == null) return "Nothing to apply.";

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
            AreaPlugin.SetDayNightCycle(area, (DayNightCycle)Math.Clamp(settings.DayNightCycle, 0, 2));
            SetAreaLightColor(AreaLightColorType.SunAmbient, (FogColor)ToColor(settings.SunAmbientColor), area);
            SetAreaLightColor(AreaLightColorType.SunDiffuse, (FogColor)ToColor(settings.SunDiffuseColor), area);
            SetAreaLightColor(AreaLightColorType.MoonAmbient, (FogColor)ToColor(settings.MoonAmbientColor), area);
            SetAreaLightColor(AreaLightColorType.MoonDiffuse, (FogColor)ToColor(settings.MoonDiffuseColor), area);
            Weather.SetAreaLook(area, new WeatherAreaLook(Math.Max(0, settings.Skybox),
                Math.Clamp(settings.SunFogAmount, 0, 200), Math.Clamp(settings.MoonFogAmount, 0, 200),
                ToColor(settings.SunFogColor), ToColor(settings.MoonFogColor)));
            var weather = Math.Clamp(settings.Weather, 0, 2);
            SetWeather(area, (WeatherType)weather);
            SetLocalInt(area, WeatherVariable, weather + 1);
            AreaPlugin.SetWindPower(area, Math.Clamp(settings.WindPower, 0, 2));
            MusicBackgroundChangeDay(area, Math.Max(0, settings.MusicDay));
            MusicBackgroundChangeNight(area, Math.Max(0, settings.MusicNight));
            MusicBattleChange(area, Math.Max(0, settings.MusicBattle));
            AmbientSoundChangeDay(area, Math.Max(0, settings.AmbientDay));
            AmbientSoundChangeNight(area, Math.Max(0, settings.AmbientNight));
            AmbientSoundSetDayVolume(area, Math.Clamp(settings.AmbientDayVolume, 0, 127));
            AmbientSoundSetNightVolume(area, Math.Clamp(settings.AmbientNightVolume, 0, 127));
            AreaPlugin.SetPVPSetting(area, (PvPSetting)Math.Clamp(settings.PvP, 0, 3));
            AreaPlugin.SetNoRestingAllowed(area, settings.NoRest);

            var climate = GetClimates().Contains(settings.Climate) ? settings.Climate : NoWeatherClimate;
            if (climate == NoWeatherClimate && GetLocalString(area, WeatherClimateVariable) == climate) return;

            // The weather service keeps an area's conditions until the next front, so a new climate
            // would not show until then unless the area is worked out again. An area that keeps its
            // climate is worked out again too: a storm in progress has to cover the new sky and fog.
            SetLocalString(area, WeatherClimateVariable, climate);
            Weather.ResetArea(area);
        }

        // The engine reports the weather showing right now, which is always clear indoors,
        // so the weather a DM chose is kept on the area.
        private static int ReadWeather(uint area)
        {
            var chosen = GetLocalInt(area, WeatherVariable);
            return chosen > 0 ? chosen - 1 : Math.Clamp((int)GetWeather(area), 0, 2);
        }

        private static int ToColor(int color)
        {
            return color & 0xFFFFFF;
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
