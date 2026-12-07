using System.Numerics;
using CommunityToolkit.Mvvm.Input;
using Nwn.Authoring.Areas.Editing;
using Nwn.Authoring.Areas.Placement;
using Nwn.Authoring.Documents.Native;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Preview.Areas;
using Nwn.Preview.Areas.Clipboard;
using Nwn.Toolset.Avalonia.Areas;
using SWLOR.NWN.Formats.Common;
using SWLOR.Toolset.Domain.Workspace;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// The edit actions on the map's right-click menu and the Area Contents panel: cut, copy, paste,
/// duplicate, delete, drop to ground, frame in the camera, and the blueprint actions (make a
/// blueprint from an object, re-apply its blueprint, select every object placed from it).
/// </summary>
public partial class AreaEditorViewModel
{
    /// <summary>How far a duplicate lands from its source, so it is visibly a second object.</summary>
    private static readonly Vector3 DuplicateOffset = new(1f, 1f, 0f);

    private Func<ResourceType, JsonGffStruct, string?>? _createBlueprintFromInstance;

    /// <summary>Every selected object: the multi-selection, or the single selected object.</summary>
    private IReadOnlyList<InstanceMarker> SelectedMarkers =>
        SelectedSceneInstances.Count > 0 ? SelectedSceneInstances
        : SelectedSceneInstance is { } instance ? new[] { instance }
        : Array.Empty<InstanceMarker>();

    public bool CanCutSelection => CanCopySelection;

    public bool CanCopySelection =>
        SelectedTiles.Count > 0 || SelectedMarkers.Any(marker => SectionForKind(marker.Kind) != null);

    public bool CanPasteSelection => _instanceClipboard.Content != null || _instanceClipboard.Tiles != null;

    /// <summary>
    /// Doors hang in a tile's doorway, so a door cannot be duplicated a metre away; the builder
    /// copies it and pastes it into another doorway instead.
    /// </summary>
    public bool CanDuplicateSelection =>
        SelectedMarkers.Count > 0 &&
        SelectedMarkers.All(marker => marker.Kind != InstanceMarkerKind.Door && SectionForKind(marker.Kind) != null);

    /// <summary>Only placed objects can be deleted; the player start and tiles cannot.</summary>
    public bool CanDeleteSelection => SelectedMarkers.Any(marker => MapKindToSectionType(marker.Kind) != null);

    public bool CanDropSelectionToGround =>
        SelectedSceneInstance is { Kind: not InstanceMarkerKind.Door } instance && SectionForKind(instance.Kind) != null;

    public bool CanFocusSelection => SelectedSceneInstance != null;

    public bool CanCreateBlueprintFromSelection =>
        _createBlueprintFromInstance != null && _mutationLock?.IsLocked != true &&
        SelectedMarkers.Count == 1 && SelectedSceneInstance is { } instance &&
        MapKindToSectionType(instance.Kind) is { } type && ModuleWorkspace.BlueprintTypes.Contains(type);

    public bool CanUpdateSelectionFromBlueprint =>
        SelectedMarkers.Count > 0 &&
        SelectedMarkers.All(marker => !string.IsNullOrWhiteSpace(marker.TemplateResRef) &&
                                      MapKindToSectionType(marker.Kind) is { } type &&
                                      CanResolveBlueprint(type, marker.TemplateResRef!));

    public bool CanSelectAllOfBlueprint =>
        SelectedSceneInstance is { } instance && !string.IsNullOrWhiteSpace(instance.TemplateResRef) &&
        MapKindToSectionType(instance.Kind) != null;

    /// <summary>The property names a selection or clipboard change can flip, for menu state.</summary>
    internal static readonly string[] SelectionEditStateNames =
    {
        nameof(CanCutSelection), nameof(CanCopySelection), nameof(CanPasteSelection),
        nameof(CanDuplicateSelection), nameof(CanDeleteSelection), nameof(CanDropSelectionToGround),
        nameof(CanFocusSelection), nameof(CanCreateBlueprintFromSelection),
        nameof(CanUpdateSelectionFromBlueprint), nameof(CanSelectAllOfBlueprint),
    };

    [RelayCommand]
    private void CutSelection() => CutSelectedSceneInstance();

    [RelayCommand]
    private void CopySelection() => CopySelectedSceneInstance();

    [RelayCommand]
    private void PasteSelection() => PasteCopiedSceneInstance();

    [RelayCommand]
    private void DeleteSelection() => DeleteSelectedSceneInstance();

    [RelayCommand]
    private void DropSelectionToGround() => DropSelectedSceneInstanceToGround();

    [RelayCommand]
    private void DuplicateSelection() => DuplicateSelectedSceneInstances();

    [RelayCommand]
    private void FocusSelection()
    {
        if (SelectedSceneInstance is { } instance)
            RequestCameraFocus(instance.Position);
    }

    [RelayCommand]
    private void CreateBlueprintFromSelection() => CreateBlueprintFromSelectedInstance();

    [RelayCommand]
    private void UpdateSelectionFromBlueprint() => UpdateSelectedInstancesFromBlueprint();

    [RelayCommand]
    private void SelectAllOfBlueprint() => SelectAllPlacedFromSelectedBlueprint();

    /// <summary>
    /// Places a copy of every selected object a metre away, as one undo step, and selects nothing
    /// so the next click picks the copy or the source deliberately. The clipboard is not touched.
    /// </summary>
    public bool DuplicateSelectedSceneInstances()
    {
        if (!CanDuplicateSelection)
            return false;

        var copies = BuildSelectionCopies();
        if (copies == null || copies.Count == 0)
            return false;

        CommitCopiedInstances(copies, copies[0].Preview.Position + DuplicateOffset);
        SceneStatus = copies.Count == 1 ? "Duplicated the object." : $"Duplicated {copies.Count} objects.";
        return true;
    }

    /// <summary>Duplicates placed objects named by kind and list index, for the Area Contents panel.</summary>
    public bool DuplicateInstances(IReadOnlyList<(ResourceType Type, int Index)> instances)
    {
        if (AreaScene is not { } scene)
            return false;

        var markers = new List<InstanceMarker>();
        foreach (var (type, index) in instances)
        {
            if (MapSectionTypeToKind(type) is not { } kind || kind == InstanceMarkerKind.Door)
                continue;
            var ofKind = scene.Instances.Where(marker => marker.Kind == kind).ToList();
            if (index >= 0 && index < ofKind.Count)
                markers.Add(ofKind[index]);
        }

        if (markers.Count == 0)
            return false;

        SelectSceneSelection(new AreaSelectionPick(markers, Array.Empty<(int, int)>(), false));
        return DuplicateSelectedSceneInstances();
    }

    /// <summary>
    /// Makes a new module blueprint from the selected object, as it is placed, and points the
    /// object at it, so later edits to the blueprint can be re-applied to it.
    /// </summary>
    public bool CreateBlueprintFromSelectedInstance()
    {
        if (!CanCreateBlueprintFromSelection || SelectedSceneInstance is not { } marker ||
            MapKindToSectionType(marker.Kind) is not { } type || SectionForKind(marker.Kind) is not { } section)
            return false;

        var index = IndexWithinKind(marker);
        var list = _gitSession.Document.Root.GetOrNull(section.ListFieldName)?.Elements;
        if (list == null || index < 0 || index >= list.Count)
            return false;

        var resRef = _createBlueprintFromInstance!(type, list[index]);
        if (resRef == null)
        {
            SceneStatus = "Could not make a blueprint from the object - see Output.";
            return false;
        }

        var templateField = InstanceFieldMap.GetInstanceTemplateField(type);
        // An embedded object can lack the template field; add it so the object is linked.
        if (!RunGitEdit($"Link {type.SingularDisplayName()} to blueprint {resRef}", () =>
                list[index].SetString(templateField, GffFieldType.ResRef, resRef)))
        {
            SceneStatus = $"Made blueprint {resRef}, but could not link the object to it - see Output.";
            return false;
        }

        RefreshInstanceSections();
        SceneStatus = $"Made blueprint {resRef} from the object.";
        return true;
    }

    /// <summary>
    /// Re-applies each selected object's blueprint as one undo step. Where an object was placed,
    /// how it faces and its own transform are kept; everything else comes from the blueprint.
    /// </summary>
    public bool UpdateSelectedInstancesFromBlueprint()
    {
        if (!CanUpdateSelectionFromBlueprint)
            return false;

        var changed = 0;
        var failed = new List<string>();
        foreach (var group in SelectedMarkers.GroupBy(marker => (marker.Kind, ResRef: marker.TemplateResRef!.ToLowerInvariant())))
        {
            var type = MapKindToSectionType(group.Key.Kind)!.Value;
            var blueprint = LoadBlueprintDocument(type, group.Key.ResRef);
            if (blueprint == null)
            {
                failed.Add(group.Key.ResRef);
                continue;
            }

            var indices = group.Select(IndexWithinKind).Where(index => index >= 0).ToList();
            try
            {
                changed += new AreaBlueprintUpdater(_documentEdits).UpdateInstances(
                    type, indices, blueprint, item => LoadBlueprintDocument(ResourceType.Uti, item));
            }
            catch (Exception ex)
            {
                _log.AppendLine($"Could not re-apply blueprint {group.Key.ResRef}: {ex.Message}");
                failed.Add(group.Key.ResRef);
            }
        }

        if (changed > 0)
            PublishBatchInstanceEdit();

        SceneStatus = failed.Count > 0
            ? $"Could not read blueprint {string.Join(", ", failed)} - see Output."
            : changed == 0
                ? "Already matches its blueprint."
                : changed == 1 ? "Re-applied the blueprint to 1 object." : $"Re-applied the blueprint to {changed} objects.";
        return changed > 0;
    }

    /// <summary>Selects every object in the area placed from the selected object's blueprint.</summary>
    public bool SelectAllPlacedFromSelectedBlueprint()
    {
        if (!CanSelectAllOfBlueprint || SelectedSceneInstance is not { } selected || AreaScene is not { } scene)
            return false;

        var matches = scene.Instances
            .Where(marker => marker.Kind == selected.Kind &&
                             string.Equals(marker.TemplateResRef, selected.TemplateResRef, StringComparison.OrdinalIgnoreCase))
            .ToList();
        SelectSceneSelection(new AreaSelectionPick(matches, Array.Empty<(int, int)>(), false));
        SceneStatus = matches.Count == 1
            ? "Selected the only object placed from this blueprint."
            : $"Selected {matches.Count} objects placed from {selected.TemplateResRef}.";
        return matches.Count > 0;
    }

    private JsonGffDocument? LoadBlueprintDocument(ResourceType type, string resRef)
    {
        try
        {
            if (_workspace.TryLoadBlueprint(type, resRef, out var module))
                return module.Document;
            return _workspace.TryLoadIndexedBlueprint(type, resRef, out var indexed) ? indexed.Document : null;
        }
        catch (Exception ex)
        {
            _log.AppendLine($"Could not read {type.Extension()} blueprint {resRef}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Raises every edit-state flag, after a change that may flip any of them.</summary>
    private void NotifySelectionEditState()
    {
        foreach (var name in SelectionEditStateNames)
            OnPropertyChanged(name);
    }
}
