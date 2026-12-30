using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A named starting point for an area's light and fog. Colours are 0xRRGGBB.
    /// </summary>
    public sealed class AreaEditorLightingPreset
    {
        public string Name { get; }
        public int SunAmbient { get; }
        public int SunDiffuse { get; }
        public int MoonAmbient { get; }
        public int MoonDiffuse { get; }
        public int SunFogColor { get; }
        public int MoonFogColor { get; }
        public int FogAmount { get; }

        public AreaEditorLightingPreset(string name, int sunAmbient, int sunDiffuse, int moonAmbient, int moonDiffuse,
            int sunFogColor, int moonFogColor, int fogAmount)
        {
            Name = name;
            SunAmbient = sunAmbient;
            SunDiffuse = sunDiffuse;
            MoonAmbient = moonAmbient;
            MoonDiffuse = moonDiffuse;
            SunFogColor = sunFogColor;
            MoonFogColor = moonFogColor;
            FogAmount = fogAmount;
        }

        /// <summary>
        /// The presets offered on the settings page.
        /// </summary>
        public static IReadOnlyList<AreaEditorLightingPreset> All { get; } = new[]
        {
            new AreaEditorLightingPreset("Clear day", 0x646464, 0xFFFFFF, 0x1E1E32, 0x6464C8, 0x90A8C8, 0x101828, 0),
            new AreaEditorLightingPreset("Overcast", 0x5A5A60, 0xB4B4BE, 0x18181E, 0x50506E, 0x8C8C96, 0x14141C, 6),
            new AreaEditorLightingPreset("Sunset", 0x644632, 0xFFA050, 0x1E1428, 0x6E5078, 0xC87850, 0x1E1420, 2),
            new AreaEditorLightingPreset("Desert noon", 0x786450, 0xFFF0C8, 0x282032, 0x7878B4, 0xDCC8A0, 0x1E1828, 1),
            new AreaEditorLightingPreset("Deep night", 0x0A0A14, 0x28283C, 0x0A0A14, 0x28283C, 0x05050A, 0x05050A, 4),
            new AreaEditorLightingPreset("Bright interior", 0x808080, 0xE6E6E6, 0x808080, 0xE6E6E6, 0x000000, 0x000000, 0),
            new AreaEditorLightingPreset("Dim interior", 0x323232, 0x787878, 0x323232, 0x787878, 0x000000, 0x000000, 2),
            new AreaEditorLightingPreset("Dark cave", 0x0F0F0F, 0x323232, 0x0F0F0F, 0x323232, 0x000000, 0x000000, 5),
            new AreaEditorLightingPreset("Red alert", 0x501010, 0xC83232, 0x501010, 0xC83232, 0x280000, 0x280000, 3),
            new AreaEditorLightingPreset("Cold blue", 0x1E2846, 0x7896DC, 0x1E2846, 0x7896DC, 0x0A1428, 0x0A1428, 3),
            new AreaEditorLightingPreset("Toxic green", 0x1E3C14, 0x78C850, 0x1E3C14, 0x78C850, 0x143C0A, 0x143C0A, 8),
            new AreaEditorLightingPreset("Thick fog", 0x505050, 0xA0A0A0, 0x282828, 0x5A5A64, 0xAAAAAA, 0x3C3C46, 20)
        };
    }
}
