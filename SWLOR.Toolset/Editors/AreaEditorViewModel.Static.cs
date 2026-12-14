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
    /// Sets Static on every selected placeable that is plain decor. A placeable that is usable or
    /// has a behavior (a scavenge point, a door control, anything with scripts) has to stay dynamic
    /// to be used, so it is left alone and the status line says how many were skipped.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMakeSelectedPlaceablesStatic))]
    private void MakeSelectedPlaceablesStatic()
    {
        var targets = SelectedPlaceablesToMakeStatic();
        if (targets.Count == 0 ||
            _gitSession.Document.Root.GetOrNull(PlaceableListField)?.Elements is not { } placeables)
            return;

        // Counted before the edit: the scene the selection's markers belong to is rebuilt after it.
        var skipped = SelectedPlaceableIndices().Count(index => !IsDecor(placeables[index]));

        var description = targets.Count == 1 ? "Make placeable static" : $"Make {targets.Count} placeables static";
        if (!RunGitEdit(description, () =>
            {
                foreach (var index in targets)
                    placeables[index].SetInt("Static", GffFieldType.Byte, 1);
            }))
            return;

        RefreshInstanceSections();
        SceneStatus = skipped == 0
            ? $"{Plural(targets.Count, "placeable")} made static."
            : $"{Plural(targets.Count, "placeable")} made static. " +
              $"{Plural(skipped, "usable placeable")} left dynamic.";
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

    /// <summary>
    /// Plain decor: no behavior and not usable. Static placeables cannot be interacted with, so a
    /// placeable a builder marked Useable keeps working even when it carries no scripts.
    /// </summary>
    private static bool IsDecor(JsonGffStruct placeable) =>
        placeable.GetIntOrNull("Useable") is not (> 0) &&
        PlaceableBehaviorDetector.Detect(placeable) == PlaceableBehaviorCatalog.None;

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
