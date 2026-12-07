using Nwn.Preview.Areas;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// Object kinds the builder has hidden from the map with the Area Contents eye toggles, so a
/// crowded area can be worked on one kind at a time. Hidden objects are neither drawn nor picked,
/// and nothing about them is saved.
/// </summary>
public partial class AreaEditorViewModel
{
    private readonly HashSet<InstanceMarkerKind> _hiddenInstanceKinds = new();

    /// <summary>The kinds the map leaves out.</summary>
    public IReadOnlySet<InstanceMarkerKind> HiddenInstanceKinds => _hiddenInstanceKinds;

    public bool IsInstanceKindHidden(ResourceType type) =>
        MapSectionTypeToKind(type) is { } kind && _hiddenInstanceKinds.Contains(kind);

    /// <summary>Hides or shows one kind; a hidden kind's selection is dropped so nothing invisible stays selected.</summary>
    public void SetInstanceKindHidden(ResourceType type, bool hidden)
    {
        if (MapSectionTypeToKind(type) is not { } kind ||
            (hidden ? !_hiddenInstanceKinds.Add(kind) : !_hiddenInstanceKinds.Remove(kind)))
            return;

        if (hidden && SelectedMarkers.Any(marker => marker.Kind == kind))
            ApplySelection(null);
        OnPropertyChanged(nameof(HiddenInstanceKinds));
    }
}
