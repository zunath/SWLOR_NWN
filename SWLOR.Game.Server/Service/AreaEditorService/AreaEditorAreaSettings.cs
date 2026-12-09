using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The look, sound and rules of a custom area, as shown on the Area Editor's settings page.
    /// Colours are 0xRRGGBB.
    /// </summary>
    public sealed class AreaEditorAreaSettings
    {
        // 0 = day and night cycle, 1 = always day, 2 = always night.
        public int DayNightCycle { get; set; }

        public int SunAmbientColor { get; set; }
        public int SunDiffuseColor { get; set; }
        public int MoonAmbientColor { get; set; }
        public int MoonDiffuseColor { get; set; }

        public int SunFogColor { get; set; }
        public int MoonFogColor { get; set; }
        public int SunFogAmount { get; set; }
        public int MoonFogAmount { get; set; }

        // Row of skyboxes.2da; 0 = none.
        public int Skybox { get; set; }

        // 0 = clear, 1 = rain, 2 = snow.
        public int Weather { get; set; }

        // 0 = none, 1 = weak, 2 = strong.
        public int WindPower { get; set; }

        // Rows of ambientmusic.2da.
        public int MusicDay { get; set; }
        public int MusicNight { get; set; }
        public int MusicBattle { get; set; }

        // Rows of ambientsound.2da, and volumes 0-127.
        public int AmbientDay { get; set; }
        public int AmbientNight { get; set; }
        public int AmbientDayVolume { get; set; }
        public int AmbientNightVolume { get; set; }

        // 0 = none, 1 = party, 2 = full, 3 = server default.
        public int PvP { get; set; }
        public bool NoRest { get; set; }

        // "None" keeps the settings above; a planet name hands sky, fog and weather to that planet's climate.
        public string Climate { get; set; } = "None";

        /// <summary>
        /// These settings as an area takes them: every number inside its range, colours without an alpha
        /// byte, and a climate the game knows ("None" otherwise).
        /// </summary>
        /// <param name="climates">The climates an area can follow.</param>
        public AreaEditorAreaSettings Normalized(IEnumerable<string> climates)
        {
            return new AreaEditorAreaSettings
            {
                DayNightCycle = Math.Clamp(DayNightCycle, 0, 2),
                SunAmbientColor = SunAmbientColor & 0xFFFFFF,
                SunDiffuseColor = SunDiffuseColor & 0xFFFFFF,
                MoonAmbientColor = MoonAmbientColor & 0xFFFFFF,
                MoonDiffuseColor = MoonDiffuseColor & 0xFFFFFF,
                SunFogColor = SunFogColor & 0xFFFFFF,
                MoonFogColor = MoonFogColor & 0xFFFFFF,
                SunFogAmount = Math.Clamp(SunFogAmount, 0, 200),
                MoonFogAmount = Math.Clamp(MoonFogAmount, 0, 200),
                Skybox = Math.Max(0, Skybox),
                Weather = Math.Clamp(Weather, 0, 2),
                WindPower = Math.Clamp(WindPower, 0, 2),
                MusicDay = Math.Max(0, MusicDay),
                MusicNight = Math.Max(0, MusicNight),
                MusicBattle = Math.Max(0, MusicBattle),
                AmbientDay = Math.Max(0, AmbientDay),
                AmbientNight = Math.Max(0, AmbientNight),
                AmbientDayVolume = Math.Clamp(AmbientDayVolume, 0, 127),
                AmbientNightVolume = Math.Clamp(AmbientNightVolume, 0, 127),
                PvP = Math.Clamp(PvP, 0, 3),
                NoRest = NoRest,
                Climate = climates != null && climates.Contains(Climate) ? Climate : "None"
            };
        }

        /// <summary>
        /// True when every setting has the same value in both.
        /// </summary>
        public bool SameAs(AreaEditorAreaSettings other)
        {
            if (other == null) return false;

            return typeof(AreaEditorAreaSettings).GetProperties()
                .All(property => Equals(property.GetValue(this), property.GetValue(other)));
        }
    }
}
