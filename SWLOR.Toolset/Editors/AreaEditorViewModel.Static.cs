using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nwn.Authoring.Documents.Native;
using Nwn.Authoring.Documents.NimGff;
using SWLOR.Toolset.Domain.Placeables;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// Make static, on the map's right-click menu: marks every selected decor placeable static in one
/// edit, instead of opening each one's properties.
/// </summary>
public partial class AreaEditorViewModel
{
    private const string PlaceableListField = "Placeable List";

    /// <summary>Whether the selection holds a decor placeable that is not static yet.</summary>
    public bool CanMakeSelectedPlaceablesStatic => SelectedPlaceablesToMakeStatic().Count > 0;

    /// <summary>
    /// Sets Static on every selected placeable that is plain decor. A placeable with a behavior
    /// (a scavenge point, a door control, anything with scripts) has to stay dynamic to be used, so
    /// it is left alone and the status line says how many were skipped.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMakeSelectedPlaceablesStatic))]
    private void MakeSelectedPlaceablesStatic()
    {
        var targets = SelectedPlaceablesToMakeStatic();
        if (targets.Count == 0 ||
            _gitSession.Document.Root.GetOrNull(PlaceableListField)?.Elements is not { } placeables)
            return;

        var description = targets.Count == 1 ? "Make placeable static" : $"Make {targets.Count} placeables static";
        if (!RunGitEdit(description, () =>
            {
                foreach (var index in targets)
                    placeables[index].SetInt("Static", GffFieldType.Byte, 1);
            }))
            return;

        RefreshInstanceSections();
        var skipped = SelectedPlaceableIndices().Count(index => !IsDecor(placeables[index]));
        SceneStatus = skipped == 0
            ? $"{Plural(targets.Count, "placeable")} made static."
            : $"{Plural(targets.Count, "placeable")} made static. {Plural(skipped, "placeable")} with a behavior left dynamic.";
        MakeSelectedPlaceablesStaticCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanMakeSelectedPlaceablesStatic));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(SelectedSceneInstance) or nameof(SelectedSceneInstances))
        {
            MakeSelectedPlaceablesStaticCommand.NotifyCanExecuteChanged();
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(CanMakeSelectedPlaceablesStatic)));
        }
    }

    /// <summary>The selected placeables' indices in the area's placeable list.</summary>
    private IReadOnlyList<int> SelectedPlaceableIndices()
    {
        var selected = SelectedSceneInstances.Count > 0 ? SelectedSceneInstances :
            SelectedSceneInstance is { } instance ? new[] { instance } : Array.Empty<InstanceMarker>();
        var count = _gitSession.Document.Root.GetOrNull(PlaceableListField)?.Elements?.Count ?? 0;
        return selected
            .Where(marker => marker.Kind == InstanceMarkerKind.Placeable)
            .Select(IndexWithinKind)
            .Where(index => index >= 0 && index < count)
            .Distinct()
            .ToList();
    }

    private IReadOnlyList<int> SelectedPlaceablesToMakeStatic()
    {
        if (_gitSession.Document.Root.GetOrNull(PlaceableListField)?.Elements is not { } placeables)
            return Array.Empty<int>();

        return SelectedPlaceableIndices()
            .Where(index => IsDecor(placeables[index]) && placeables[index].GetIntOrNull("Static") is not (> 0))
            .ToList();
    }

    /// <summary>Plain decor: the only placeables whose Static flag the placeable editor offers.</summary>
    private static bool IsDecor(JsonGffStruct placeable) =>
        PlaceableBehaviorDetector.Detect(placeable) == PlaceableBehaviorCatalog.None;

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
