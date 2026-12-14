using CommunityToolkit.Mvvm.Input;
using Nwn.Authoring.Documents.Native;
using Nwn.Toolset.Avalonia.Areas.Inspector;
using Nwn.Toolset.Avalonia.Areas.Tiles;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// The inspector docked beside the map: the selected object's editors, the area's settings and
/// the selected tiles' settings, each on its own tab, edited while the map stays in view.
/// </summary>
/// <remarks>
/// It replaces the old Properties tab, which hid the map while a builder edited what they were
/// looking at, and the Lighting panel, whose fields are now the Area tab's Lighting card.
/// </remarks>
public partial class AreaEditorViewModel
{
    /// <summary>The inspector's width when an area first opens.</summary>
    public const double DefaultInspectorWidth = 380;

    private bool _isInspectorOpen = true;
    private double _inspectorWidth = DefaultInspectorWidth;
    private AreaInspectorTab _inspectorTab = AreaInspectorTab.Area;
    private bool _previewNightLighting;
    private TileInspectorViewModel? _tileInspector;

    /// <summary>Whether the inspector is showing; closing it gives the map the whole width.</summary>
    public bool IsInspectorOpen
    {
        get => _isInspectorOpen;
        set => SetProperty(ref _isInspectorOpen, value);
    }

    /// <summary>The inspector's width in this open document, kept when the builder drags the splitter.</summary>
    public double InspectorWidth
    {
        get => _inspectorWidth;
        set => SetProperty(ref _inspectorWidth, value);
    }

    /// <summary>
    /// The inspector tab on show. Picking an object shows the Selection tab and picking a tile the
    /// Tile tab; the builder can still choose any tab themselves.
    /// </summary>
    public AreaInspectorTab InspectorTab
    {
        get => _inspectorTab;
        set => SetProperty(ref _inspectorTab, value);
    }

    /// <summary>The instance list whose row is selected, which the Selection tab edits; null for none.</summary>
    public InstanceListSectionViewModel? SelectedSection =>
        Sections.FirstOrDefault(section => section.SelectedRow != null);

    /// <summary>The Tile tab's editor for the selected tiles; null when the area has no tile editor.</summary>
    public TileInspectorViewModel? TileInspector => _tileInspector;

    /// <summary>Whether this area has tiles to inspect, which decides whether the Tile tab exists.</summary>
    public bool HasTileInspector => _tileInspector != null;

    /// <summary>
    /// Whether the area runs the day/night cycle, the only case where both its sun and its moon
    /// colours reach the game and the map can usefully show either.
    /// </summary>
    public bool CanPreviewNight => new AreDocument(_areSession.Document).DayNightCycle is > 0;

    /// <summary>
    /// Lights the map with the moon colours of a day/night cycle area, which otherwise opens on its
    /// day colours and would hide every moon colour edit. Only the scene build sees it; the area's
    /// own IsNight flag is never written.
    /// </summary>
    public bool PreviewNightLighting
    {
        get => _previewNightLighting;
        set
        {
            if (!SetProperty(ref _previewNightLighting, value))
                return;

            Interlocked.Increment(ref _sceneInputRevision);
            RequestSceneRefresh(immediate: true);
        }
    }

    [RelayCommand]
    private void ToggleInspector() => IsInspectorOpen = !IsInspectorOpen;

    /// <summary>Builds the Tile tab's editor once the tile editor exists.</summary>
    private void CreateTileInspector(ITileLightColorSource? lightColors)
    {
        if (_tileEditor == null || lightColors == null)
            return;

        _tileInspector = new TileInspectorViewModel(_tileEditor, lightColors, TileModelOf);
    }

    /// <summary>The model resref of a tile id in the area's tileset, shown for a single selected tile.</summary>
    private string? TileModelOf(int tileId) =>
        TilesetResRef is { Length: > 0 } resRef && ResolveTilesetForEditing(resRef) is { } tileset &&
        tileId >= 0 && tileId < tileset.Tiles.Count
            ? tileset.Tiles[tileId].Model
            : null;

    /// <summary>Follows a selection change: the Selection tab edits the newly selected object.</summary>
    private void OnInspectorSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedSection));
        if (SelectedSection != null)
            InspectorTab = AreaInspectorTab.Selection;
    }

    /// <summary>Follows a tile pick: the Tile tab edits the newly selected tiles.</summary>
    private void OnInspectorTileSelectionChanged()
    {
        if (_tileInspector != null && _selectedTile != null)
            InspectorTab = AreaInspectorTab.Tile;
    }

    /// <summary>
    /// The day/night preview applied to a scene build's private copy of the area document.
    /// </summary>
    private static void ApplyLightingPreview(AreDocument area, bool previewNight)
    {
        if (previewNight && area.DayNightCycle is > 0 && area.IsNight != true)
            area.IsNight = true;
    }
}
