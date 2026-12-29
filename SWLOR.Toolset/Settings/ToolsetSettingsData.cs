using System.Text.Json.Serialization;

namespace SWLOR.Toolset.Settings
{
    /// <summary>
    /// The on-disk shape of <see cref="ToolsetSettings"/>, persisted as JSON.
    /// </summary>
    internal sealed class ToolsetSettingsData
    {
        [JsonPropertyName("moduleRoot")]
        public string ModuleRoot { get; set; } = string.Empty;

        [JsonPropertyName("nwnInstallOverride")]
        public string NwnInstallOverride { get; set; } = string.Empty;

        [JsonPropertyName("gameClientPath")]
        public string GameClientPath { get; set; } = string.Empty;

        [JsonPropertyName("localServerPath")]
        public string LocalServerPath { get; set; } = string.Empty;

        [JsonPropertyName("recentModules")]
        public List<string> RecentModules { get; set; } = new();

        [JsonPropertyName("recentErfArchives")]
        public List<string> RecentErfArchives { get; set; } = new();

        [JsonPropertyName("windowWidth")]
        public double WindowWidth { get; set; }

        [JsonPropertyName("windowHeight")]
        public double WindowHeight { get; set; }

        // Nullable, not NaN: System.Text.Json refuses to serialize NaN by default, and because Save()
        // swallows its exceptions that turned every settings write into a silent no-op. NaN stays the
        // in-memory "no position" marker; on the wire, absent means absent.
        [JsonPropertyName("windowLeft")]
        public double? WindowLeft { get; set; }

        [JsonPropertyName("windowTop")]
        public double? WindowTop { get; set; }

        [JsonPropertyName("windowMaximized")]
        public bool WindowMaximized { get; set; }

        [JsonPropertyName("palettePreviewSize")]
        public double PalettePreviewSize { get; set; }

        [JsonPropertyName("paletteSelection")]
        public string PaletteSelection { get; set; } = string.Empty;

        [JsonPropertyName("paletteShowsStandard")]
        public bool PaletteShowsStandard { get; set; }

        [JsonPropertyName("moduleContentsTab")]
        public string ModuleContentsTab { get; set; } = string.Empty;

        [JsonPropertyName("tilePaintMode")]
        public string TilePaintMode { get; set; } = string.Empty;

        [JsonPropertyName("showAreaLighting")]
        public bool ShowAreaLighting { get; set; }

        [JsonPropertyName("showFog")]
        public bool ShowFog { get; set; }

        [JsonPropertyName("showCeilings")]
        public bool ShowCeilings { get; set; }

        // Defaults true, unlike the other display switches: material maps are what the game
        // renders, so a settings file from before the switch existed keeps them on.
        [JsonPropertyName("showMaterialMaps")]
        public bool ShowMaterialMaps { get; set; } = true;

        [JsonPropertyName("showShadows")]
        public bool ShowShadows { get; set; }

        [JsonPropertyName("dockProportions")]
        public Dictionary<string, double> DockProportions { get; set; } = new();

        [JsonPropertyName("paletteCategoryProportion")]
        public double PaletteCategoryProportion { get; set; }
    }
}
