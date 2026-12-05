using CommunityToolkit.Mvvm.Input;
using Nwn.Authoring.Areas.Properties;
using Nwn.Authoring.Documents.Native;
using Nwn.Toolset.Avalonia.Fields;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// The Lighting panel beside the map: the area's lighting fields, edited where their effect can be
/// seen, instead of on the Properties tab that hides the map.
/// </summary>
public partial class AreaEditorViewModel
{
    private bool _isLightingPanelOpen;
    private bool _previewNightLighting;

    /// <summary>
    /// Whether the Lighting panel is open. While it is, the map is lit with the area's own colours
    /// whatever the Display area lighting switch says, since seeing them is what the panel is for.
    /// </summary>
    public bool IsLightingPanelOpen
    {
        get => _isLightingPanelOpen;
        set => SetProperty(ref _isLightingPanelOpen, value);
    }

    /// <summary>
    /// The Properties page's own Lighting fields. The panel shows the same field editors, so an
    /// edit in either place is the same edit, with one undo history.
    /// </summary>
    public IReadOnlyList<FieldViewModel> LightingFields
    {
        get
        {
            var title = PropertiesPage.Texts.GroupTitle(AreaPropertyGroupId.Lighting);
            return PropertiesPage.AreaPropertyGroups.FirstOrDefault(group => group.Title == title)?.Fields
                   ?? Array.Empty<FieldViewModel>();
        }
    }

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
    private void ToggleLightingPanel() => IsLightingPanelOpen = !IsLightingPanelOpen;

    /// <summary>
    /// The day/night preview applied to a scene build's private copy of the area document.
    /// </summary>
    private static void ApplyLightingPreview(AreDocument area, bool previewNight)
    {
        if (previewNight && area.DayNightCycle is > 0 && area.IsNight != true)
            area.IsNight = true;
    }
}
