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
    }
}
