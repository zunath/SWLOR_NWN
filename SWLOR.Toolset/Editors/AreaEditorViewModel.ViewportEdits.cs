using System.Numerics;
using Nwn.Authoring.Areas.Placement;
using Nwn.Authoring.Documents.Native;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Preview.Areas;
using Nwn.Toolset.Avalonia.Areas;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// Edits made directly on the map: reshaping a trigger by its corners, drawing a new trigger's
/// outline, and scaling the selection with Ctrl+wheel.
/// </summary>
public partial class AreaEditorViewModel
{
    private (string ResRef, bool UseIndexedBlueprint)? _pendingTriggerDraw;

    /// <summary>
    /// Asks the view to start drawing a trigger outline for the blueprint, as Aurora does when a
    /// trigger is picked from the palette: each click adds a corner, and closing the outline places it.
    /// </summary>
    public event Action<string>? TriggerDrawRequested;

    /// <summary>Whether the next drawn outline becomes a trigger.</summary>
    public bool IsTriggerDrawPending => _pendingTriggerDraw != null;

    /// <summary>Starts a trigger outline for a Palette trigger, instead of dropping a fixed square.</summary>
    private bool ArmTriggerDraw(string resRef, bool useIndexedBlueprint)
    {
        CancelPlacement();
        CancelTilePlacement();
        _pendingTriggerDraw = (resRef, useIndexedBlueprint);
        SceneStatus = "Click the trigger's corners on the map. Click the first corner, double-click or press Enter to finish; Esc cancels.";
        TriggerDrawRequested?.Invoke(resRef);
        return true;
    }

    /// <summary>Raised when an armed trigger draw is cancelled, so the view ends its outline too.</summary>
    public event Action? TriggerDrawEnded;

    /// <summary>Ends an armed trigger draw without placing anything.</summary>
    public void CancelTriggerDraw()
    {
        if (_pendingTriggerDraw == null)
            return;

        _pendingTriggerDraw = null;
        SceneStatus = string.Empty;
        TriggerDrawEnded?.Invoke();
    }

    /// <summary>
    /// Cancels whatever the next map click would place: a blueprint, a tile or a trigger outline.
    /// The shell calls it for Escape pressed outside the map, such as in the Palette.
    /// </summary>
    public bool CancelPendingPlacement()
    {
        var pending = IsPlacementPending || IsTilePlacementPending || IsTriggerDrawPending;
        CancelTriggerDraw();
        CancelPlacement();
        CancelTilePlacement();
        return pending;
    }

    /// <summary>
    /// Places the armed trigger over the drawn outline, as one undo step: the trigger sits at the
    /// outline's centre and its corners are stored relative to it.
    /// </summary>
    public bool CommitTriggerPolygon(IReadOnlyList<Vector3> worldPoints)
    {
        if (_pendingTriggerDraw is not { } pending ||
            Sections.FirstOrDefault(section => section.BlueprintType == ResourceType.Utt) is not { } section)
            return false;

        _pendingTriggerDraw = null;
        TriggerPolygonPlacement placement;
        JsonGffDocument? blueprint;
        try
        {
            placement = TriggerPolygon.FromWorldPolygon(worldPoints);
            blueprint = pending.UseIndexedBlueprint
                ? _workspace.TryLoadIndexedBlueprint(ResourceType.Utt, pending.ResRef, out var indexed) ? indexed.Document : null
                : LoadBlueprintDocument(ResourceType.Utt, pending.ResRef);
        }
        catch (Exception ex)
        {
            _log.AppendLine($"Could not place trigger {pending.ResRef}: {ex.Message}");
            SceneStatus = "Could not place the trigger - see Output.";
            return false;
        }

        if (blueprint == null)
        {
            SceneStatus = $"Could not read trigger blueprint {pending.ResRef}.";
            return false;
        }

        var listName = section.ListFieldName;
        var previousRevision = Volatile.Read(ref _sceneInputRevision);
        var canUpdateCurrentScene =
            _sceneBuildRequested &&
            AreaScene != null &&
            Volatile.Read(ref _builtSceneInputRevision) == previousRevision;
        var added = RunGitEdit($"Draw trigger {pending.ResRef}", () =>
        {
            var list = _gitSession.Document.Root.GetOrNull(listName);
            if (list == null)
            {
                list = JsonGffField.CreateList();
                _gitSession.Document.Root.Add(listName, list);
            }

            var instance = InstanceFieldMap.CreateInstance(ResourceType.Utt, blueprint, pending.ResRef,
                placement.Position.X, placement.Position.Y, placement.Position.Z);
            InstanceFieldMap.SetTriggerGeometry(instance, placement.LocalPoints);
            var at = list.Elements!.Count;
            list.InsertElement(at, instance);
            new GicDocument(_gicSession.Document).InsertBlankComment(listName, ResourceType.Utt, at, list.Elements.Count);
        });
        if (!added)
            return false;

        RefreshInstanceSections();
        SceneStatus = $"Placed trigger {pending.ResRef}.";

        // Like any other placement: add the one marker to the scene and select it, rather than
        // rebuilding the whole area. A full rebuild also raced the edit's own debounced refresh,
        // which won and dropped the new trigger's selection.
        var index = section.Rows.Count - 1;
        if (canUpdateCurrentScene && ApplyPlacementInPlace(section, index, previousRevision))
            return true;

        _sceneRefreshCts?.Cancel();
        _ = BuildSceneAsync((InstanceMarkerKind.Trigger, index));
        return true;
    }

    /// <summary>A trigger corner was dragged, added or removed on the map.</summary>
    public bool ReshapeTrigger(InstanceMarker trigger, IReadOnlyList<Vector3> localPoints)
    {
        var index = IndexWithinKind(trigger);
        if (trigger.Kind != InstanceMarkerKind.Trigger || index < 0 ||
            !_instanceEditor.SetTriggerGeometry(index, localPoints))
            return false;

        RefreshInstanceSections();
        RefreshGicDirty();
        Interlocked.Increment(ref _sceneInputRevision);
        AfterHistoryChange();
        RequestSceneRefresh(immediate: true);
        return true;
    }

    /// <summary>
    /// Ctrl+wheel settled on new sizes for the selected placeables and doors: written as one undo
    /// step into each object's visual transform, which the game draws at.
    /// </summary>
    public bool ScaleSelection(IReadOnlyList<InstanceScaleChange> changes)
    {
        var targets = new List<(JsonGffStruct Instance, double Scale)>();
        foreach (var change in changes)
        {
            if (MapKindToSectionType(change.Instance.Kind) is not { } type ||
                !InstanceVisualTransform.Supports(type) ||
                SectionForKind(change.Instance.Kind) is not { } section ||
                _gitSession.Document.Root.GetOrNull(section.ListFieldName)?.Elements is not { } list)
                continue;

            var index = IndexWithinKind(change.Instance);
            if (index >= 0 && index < list.Count && float.IsFinite(change.Scale) && change.Scale > 0)
                targets.Add((list[index], change.Scale));
        }

        if (targets.Count == 0)
            return false;

        var changed = RunGitEdit(targets.Count == 1 ? "Scale object" : $"Scale {targets.Count} objects", () =>
        {
            foreach (var (instance, scale) in targets)
                InstanceVisualTransform.SetUniformScale(instance, scale);
        });
        if (changed)
            RefreshInstanceSections();
        return changed;
    }
}
