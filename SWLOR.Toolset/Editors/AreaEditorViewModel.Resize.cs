using Nwn.Authoring.Areas.Editing;
using Nwn.Authoring.Areas.Tiles;
using Nwn.Authoring.Documents.Native;

namespace SWLOR.Toolset.Editors;

/// <summary>
/// Changing an area's size after it was made, as Aurora's Area Properties allowed: the tile grid
/// grows or shrinks on the side away from the anchor, and the placed objects and the player start
/// move with the map.
/// </summary>
/// <remarks>
/// The resize is one step on the area's undo history, but it also moves and deletes objects in
/// the .git and comments in the .gic. Those files' own histories never see it, so whether they
/// need saving is decided by comparing their bytes with what was last saved.
/// </remarks>
public partial class AreaEditorViewModel
{
    private AreaResizeEditor? _resizeEditor;
    private byte[] _savedGitBytes = Array.Empty<byte>();
    private bool _gitBytesDirty;
    private bool _areaHistoryTouchesInstances;

    /// <summary>The area's width and height in tiles.</summary>
    public (int Width, int Height) AreaSize
    {
        get
        {
            var area = new AreDocument(_areSession.Document);
            return (AreaTiles.Width(area), AreaTiles.Height(area));
        }
    }

    public bool CanResizeArea => _resizeEditor != null && _mutationLock?.IsLocked != true;

    /// <summary>What a resize would do, without doing it; null when the area cannot be resized.</summary>
    public AreaResizePreview? PreviewResize(int width, int height, AreaResizeAnchor anchor)
    {
        try
        {
            return _resizeEditor?.Preview(width, height, anchor);
        }
        catch (Exception ex)
        {
            _log.AppendLine($"Could not preview the resize of {_areResRef}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Resizes the area as one undo step and rebuilds the map.</summary>
    public AreaTileEditOutcome ResizeArea(int width, int height, AreaResizeAnchor anchor)
    {
        if (!CanResizeArea)
            return AreaTileEditOutcome.NoChange;

        PropertiesPage.CommitPendingEdits();
        AreaTileEditOutcome outcome;
        try
        {
            outcome = _resizeEditor!.Apply(width, height, anchor);
        }
        catch (Exception ex)
        {
            _log.AppendLine($"Could not resize {_areResRef}: {ex.Message}");
            SceneStatus = "Could not resize the area - see Output.";
            return AreaTileEditOutcome.NoChange;
        }

        if (outcome == AreaTileEditOutcome.MissingTileset)
            SceneStatus = "Growing the area needs its tileset, which could not be read.";
        if (outcome != AreaTileEditOutcome.Changed)
            return outcome;

        _areaHistoryTouchesInstances = true;
        // The player start moved with the map when the module starts here, so module.ifo saves too.
        _startLocationEdited = true;
        ApplySelection(null);
        SelectTile(null);
        AfterInstancesChangedByAreaHistory();
        RefreshAreaPropertyFields();
        Interlocked.Increment(ref _sceneInputRevision);
        RequestSceneRefresh(immediate: true);
        AfterHistoryChange();
        OnPropertyChanged(nameof(AreaSize));
        SceneStatus = $"Resized the area to {width} x {height}.";
        return outcome;
    }

    private void CreateResizeEditor()
    {
        _resizeEditor = new AreaResizeEditor(_documentEdits, ResolveTilesetForEditing, _tileEditor, _moduleEntry);
        _savedGitBytes = _gitSession.ToBytes();
    }

    /// <summary>
    /// After an area undo, redo or resize that may have moved objects: the lists, the comment and
    /// object dirty flags. Skipped until a resize happened, since encoding the .git is not free.
    /// </summary>
    private void AfterInstancesChangedByAreaHistory()
    {
        if (!_areaHistoryTouchesInstances)
            return;

        RefreshInstanceSections();
        RefreshGicDirty();
        _gitBytesDirty = !_savedGitBytes.AsSpan().SequenceEqual(_gitSession.ToBytes());
        OnPropertyChanged(nameof(IsDirty));
    }

    /// <summary>The .git was written or reloaded: its bytes are the new baseline.</summary>
    private void MarkGitBytesSaved()
    {
        _savedGitBytes = _gitSession.ToBytes();
        _gitBytesDirty = false;
    }
}
