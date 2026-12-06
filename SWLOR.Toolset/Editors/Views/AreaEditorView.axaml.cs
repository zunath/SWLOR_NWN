using Nwn.Authoring.Areas.Placement;
using Nwn.Toolset.Avalonia.Areas;
using Avalonia.Interactivity;
using System.ComponentModel;
using System.Numerics;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nwn.Toolset.Avalonia.Areas.Inspector;
using Nwn.Toolset.Avalonia.Areas.Properties.Views;
using Nwn.Toolset.Avalonia.Areas.Tiles;
using Nwn.Toolset.Avalonia.Areas.Tiles.Views;
using SWLOR.Toolset.Domain.Render;

namespace SWLOR.Toolset.Editors
{
    public partial class AreaEditorView : UserControl
    {
        private AreaEditorViewModel? _viewModel;
        private Viewport.SwlorAreaViewportMaterialProvider? _materialProvider;
        private SelectionContextMenuState? _selectionMenuState;
        private bool _viewportStateRestored;
        private readonly AreaSettingsView _areaSettings = new();
        private readonly AreaInstanceSelectionView _selectionView = new();
        private readonly TileInspectorView _tileView = new();
        private TileInspectorViewModel? _tileInspector;
        private AreaEditorSurface AreaView => SceneView.Surface;

        public AreaEditorView()
        {
            InitializeComponent();
            AreaView.ContextRequested += OnViewportContextRequested;
            AreaView.Viewport.InstancePicked += OnInstancePicked;
            AreaView.Viewport.InstanceMoved += OnInstanceMoved;
            AreaView.Viewport.InstanceRotated += OnInstanceRotated;
            AreaView.Viewport.PlacementPointPicked += OnPlacementPointPicked;
            AreaView.Viewport.PlacementCancelled += OnPlacementCancelled;
            AreaView.Viewport.TileCellPicked += OnTileCellPicked;
            AreaView.Viewport.TileCellSecondaryPicked += (column, row) => _viewModel?.CommitTileSecondary(column, row);
            AreaView.Viewport.TileEdgePicked += OnTileEdgePicked;
            AreaView.Viewport.TileSelected += OnTileSelected;
            AreaView.Viewport.TilePlacementCancelled += OnTilePlacementCancelled;
            AreaView.Viewport.TileRotateRequested += OnTileRotateRequested;
            AreaView.Viewport.TileVariantRequested += (column, row) => _viewModel?.CycleTileVariant(column, row);
            AreaView.Viewport.SelectionPicked += selection => _viewModel?.SelectSceneSelection(selection);
            AreaView.Viewport.TriggerGeometryEdited += edit => _viewModel?.ReshapeTrigger(edit.Instance, edit.LocalPoints);
            AreaView.Viewport.TriggerPolygonDrawn += result => _viewModel?.CommitTriggerPolygon(result.WorldPoints);
            AreaView.Viewport.TriggerDrawCancelled += () => _viewModel?.CancelTriggerDraw();
            AreaView.Viewport.SelectionScaled += OnSelectionScaled;
            InspectorSplitter.DragCompleted += (_, _) => RememberInspectorWidth();
            DataContextChanged += (_, _) => AttachViewModel();

            // Display switches are global, not per-area (Aurora treats them the same way), so the
            // view takes them straight from the shared options object rather than through its own
            // view model - two open areas disagreeing about fog would only be confusing.
            _display = Avalonia.Application.Current is App app ? app.Services?.GetService(
                typeof(AreaViewportDisplayOptions)) as AreaViewportDisplayOptions : null;
            ApplyDisplayOptions();
        }

        private readonly AreaViewportDisplayOptions? _display;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (_display != null)
                _display.PropertyChanged += OnDisplayPropertyChanged;

            ApplyDisplayOptions();
            AttachViewModel();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            if (_display != null)
                _display.PropertyChanged -= OnDisplayPropertyChanged;
            if (_viewModel != null)
            {
                SaveViewState(_viewModel);
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                _viewModel.CameraFocusRequested -= OnCameraFocusRequested;
                _viewModel.PaintRejected -= OnPaintRejected;
                _viewModel.TriggerDrawRequested -= OnTriggerDrawRequested;
                AreaView.Viewport.CancelTriggerDraw();
            }
            DetachSelectionContextMenu();
            DetachInspector();

            _viewModel = null;

            base.OnDetachedFromVisualTree(e);
        }

        private void OnDisplayPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            ApplyDisplayOptions();

        private void ApplyDisplayOptions()
        {
            if (_display != null)
                _display.ApplyTo(AreaView.Viewport);
        }

        private void AttachViewModel()
        {
            var next = DataContext as AreaEditorViewModel;
            if (ReferenceEquals(next, _viewModel))
                return;

            if (_viewModel != null)
            {
                SaveViewState(_viewModel);
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                _viewModel.CameraFocusRequested -= OnCameraFocusRequested;
                _viewModel.PaintRejected -= OnPaintRejected;
                _viewModel.TriggerDrawRequested -= OnTriggerDrawRequested;
                AreaView.Viewport.CancelTriggerDraw();
            }
            DetachSelectionContextMenu();
            DetachInspector();

            _viewModel = next;
            UpdateSceneOverlay();
            ApplyDisplayOptions();
            if (_viewModel == null)
                return;

            AttachInspector(_viewModel);

            _selectionMenuState = new SelectionContextMenuState(_viewModel);
            SceneView.SurfaceContextMenu = CreateSelectionContextMenu(_selectionMenuState);
            _viewportStateRestored = false;

            _materialProvider = _viewModel.ResourceIndex is { } resources
                ? new Viewport.SwlorAreaViewportMaterialProvider(resources)
                : null;
            AreaView.Viewport.MaterialProvider = _materialProvider;
            AreaView.Viewport.MeshMetadataProvider = _materialProvider;
            AreaView.Viewport.InvalidateGameResources();
            AreaView.Viewport.Scene = _viewModel.AreaScene;
            RestoreViewportStateWhenReady();
            AreaView.Viewport.SelectedInstance = _viewModel.SelectedSceneInstance;
            AreaView.Viewport.SelectedInstances = _viewModel.SelectedSceneInstances;
            AreaView.Viewport.SelectedTileCells = _viewModel.SelectedTiles;
            AreaView.Viewport.PlacementGhost = _viewModel.PlacementGhost;
            AreaView.Viewport.PlacementGhosts = _viewModel.PlacementGhosts;
            AreaView.Viewport.IsPlacementActive = _viewModel.IsPlacementPending;
            AreaView.Viewport.IsTilePlacementActive = _viewModel.IsTilePlacementPending;
            AreaView.Viewport.TilePlacementTargetsVertex = _viewModel.TilePlacementTargetsVertex;
            AreaView.Viewport.TilePlacementUsesRightClick = _viewModel.TilePlacementUsesRightClick;
            AreaView.Viewport.TilePlacementTargetsEdge = _viewModel.TilePlacementTargetsEdge;
            AreaView.Viewport.TilePlacementFootprint = _viewModel.TilePlacementFootprint;
            AreaView.Viewport.TilePlacementModels = _viewModel.TilePlacementModels;
            AreaView.Viewport.TilePlacementOrientations = _viewModel.TilePlacementOrientations;
            AreaView.Viewport.TilePlacementHeightOffsets = _viewModel.TilePlacementHeightOffsets;
            AreaView.Viewport.TilePlacementValidator = _viewModel.CanPlaceArmedTileAt;
            AreaView.Viewport.TilePlacementEdgeValidator = _viewModel.CanPlaceArmedCrosserAt;
            AreaView.Viewport.SelectedTileCell = _viewModel.SelectedTile;
            AreaView.Viewport.HiddenInstanceKinds = _viewModel.HiddenInstanceKinds;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.CameraFocusRequested += OnCameraFocusRequested;
            _viewModel.PaintRejected += OnPaintRejected;
            _viewModel.TriggerDrawRequested += OnTriggerDrawRequested;

            ConsumePendingCameraFocus();

            // Opening an area shows its map. Not gated on the 3D View tab being selected: it always is
            // (it is the first tab), and reading IsSelected here raced the TabControl's own setup - the
            // case where a second area opened to an empty viewport that never built.
            _viewModel.EnsureSceneBuilt();
        }

        private void SaveViewState(AreaEditorViewModel viewModel)
        {
            viewModel.ViewportState = AreaView.Viewport.CaptureViewportState() ?? viewModel.ViewportState;
            RememberInspectorWidth();
        }

        // ----- the inspector beside the map -----

        /// <summary>
        /// Points the inspector's tabs at this document: the area settings, the selected object's
        /// editors and the selected tiles' settings. The views are this view's own and are reused
        /// across documents; only their data changes.
        /// </summary>
        private void AttachInspector(AreaEditorViewModel viewModel)
        {
            _areaSettings.DataContext = viewModel.PropertiesPage;
            Inspector.AreaContent = _areaSettings;
            _tileInspector = viewModel.TileInspector;
            if (_tileInspector != null)
            {
                _tileView.DataContext = _tileInspector;
                _tileInspector.PropertyChanged += OnTileInspectorPropertyChanged;
            }

            UpdateLightingExtra();
            if (viewModel.PropertiesPage.CardFor(GeneralCardId) is { } general)
                general.Extra = CreateResizeButton();
            UpdateSelectionContent();
            UpdateTileContent();
            ApplyInspectorLayout();
        }

        private const string GeneralCardId = "Identity";

        /// <summary>The General card's way to change the area's size, which Aurora kept in Area Properties.</summary>
        private Button CreateResizeButton()
        {
            var button = new Button { Content = "Resize area...", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
            ToolTip.SetTip(button, "Change the area's width and height, choosing which part of the map stays put.");
            button.Click += async (_, _) =>
            {
                if (_viewModel is not { CanResizeArea: true } viewModel)
                    return;

                var (width, height) = viewModel.AreaSize;
                var request = await Shell.Views.AreaResizeDialog.ShowAsync(
                    viewModel.AreaResRef, width, height, viewModel.PreviewResize).ConfigureAwait(true);
                if (request != null && ReferenceEquals(_viewModel, viewModel))
                    viewModel.ResizeArea(request.Width, request.Height, request.Anchor);
            };
            return button;
        }

        private void DetachInspector()
        {
            if (_tileInspector != null)
                _tileInspector.PropertyChanged -= OnTileInspectorPropertyChanged;
            _tileInspector = null;
            if (_viewModel?.PropertiesPage.CardFor(LightingCardId) is { } lighting)
                lighting.Extra = null;
            if (_viewModel?.PropertiesPage.CardFor(GeneralCardId) is { } general)
                general.Extra = null;

            Inspector.AreaContent = null;
            Inspector.SelectionContent = null;
            Inspector.TileContent = null;
            _areaSettings.DataContext = null;
            _selectionView.DataContext = null;
            _tileView.DataContext = null;
        }

        private const string LightingCardId = "Lighting";

        /// <summary>
        /// The Lighting card's own switches above its fields: whether the map shows the area's
        /// light at all, and for a day/night area whether it shows the moon colours. Lighting is
        /// judged by looking at the map, so these sit where the colours are edited.
        /// </summary>
        private void UpdateLightingExtra()
        {
            if (_viewModel?.PropertiesPage.CardFor(LightingCardId) is not { } lighting)
                return;

            var panel = new StackPanel { Spacing = 2 };
            if (_display != null)
            {
                var showLighting = new CheckBox
                {
                    Content = "Light the map with these colours",
                    DataContext = _display,
                };
                showLighting.Bind(ToggleButton.IsCheckedProperty, new Avalonia.Data.Binding(
                    nameof(AreaViewportDisplayOptions.ShowAreaLighting)) { Mode = Avalonia.Data.BindingMode.TwoWay });
                ToolTip.SetTip(showLighting,
                    "The same switch as Display area lighting on the toolbar. Off, the map uses a flat work light.");
                panel.Children.Add(showLighting);
            }

            if (_viewModel.CanPreviewNight)
            {
                var night = new CheckBox { Content = "Show the night colours", DataContext = _viewModel };
                night.Bind(ToggleButton.IsCheckedProperty, new Avalonia.Data.Binding(
                    nameof(AreaEditorViewModel.PreviewNightLighting)) { Mode = Avalonia.Data.BindingMode.TwoWay });
                ToolTip.SetTip(night,
                    "This area runs the day/night cycle. Light the map with its moon colours instead of its sun colours. Nothing is saved.");
                panel.Children.Add(night);
            }

            lighting.Extra = panel.Children.Count == 0 ? null : panel;
        }

        /// <summary>The Selection tab edits the selected object; with nothing selected it says so.</summary>
        private void UpdateSelectionContent()
        {
            var section = _viewModel?.SelectedSection;
            _selectionView.DataContext = section;
            Inspector.SelectionContent = section == null ? null : _selectionView;
        }

        private void OnTileInspectorPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TileInspectorViewModel.HasSelection))
                UpdateTileContent();
        }

        /// <summary>The Tile tab edits the selected tiles; with none selected it says so.</summary>
        private void UpdateTileContent() =>
            Inspector.TileContent = _tileInspector?.HasSelection == true ? _tileView : null;

        /// <summary>
        /// Gives the inspector its column, or the map the whole width while it is closed. The
        /// column is sized here rather than bound because the splitter writes it directly.
        /// </summary>
        private void ApplyInspectorLayout()
        {
            var open = _viewModel?.IsInspectorOpen ?? true;
            var width = _viewModel?.InspectorWidth ?? AreaEditorViewModel.DefaultInspectorWidth;
            InspectorColumn.MinWidth = open ? MinimumInspectorWidth : 0;
            InspectorColumn.MaxWidth = open ? MaximumInspectorWidth : 0;
            InspectorColumn.Width = new GridLength(open ? Math.Clamp(width, MinimumInspectorWidth, MaximumInspectorWidth) : 0);
        }

        /// <summary>The inspector's column; a column definition gets no generated field.</summary>
        private ColumnDefinition InspectorColumn => EditorGrid.ColumnDefinitions[2];

        private const double MinimumInspectorWidth = 300;
        private const double MaximumInspectorWidth = 760;

        /// <summary>Keeps a dragged inspector width on the document, so switching tabs keeps it.</summary>
        private void RememberInspectorWidth()
        {
            if (_viewModel is { IsInspectorOpen: true } viewModel && InspectorColumn.ActualWidth > 0)
                viewModel.InspectorWidth = InspectorColumn.ActualWidth;
        }

        private void RestoreViewportStateWhenReady()
        {
            if (_viewportStateRestored || _viewModel?.AreaScene == null ||
                _viewModel.ViewportState is not { } state)
                return;

            AreaView.Viewport.RestoreViewportState(state);
            _viewportStateRestored = true;
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_viewModel == null)
                return;

            UpdateSceneOverlay();

            if (e.PropertyName == nameof(AreaEditorViewModel.IsInspectorOpen))
                ApplyInspectorLayout();
            else if (e.PropertyName == nameof(AreaEditorViewModel.SelectedSection))
                UpdateSelectionContent();
            else if (e.PropertyName == nameof(AreaEditorViewModel.CanPreviewNight))
                UpdateLightingExtra();
            else if (e.PropertyName == nameof(AreaEditorViewModel.AreaScene))
            {
                AreaView.Viewport.Scene = _viewModel.AreaScene;
                RestoreViewportStateWhenReady();
                ConsumePendingCameraFocus();
            }
            else if (e.PropertyName == nameof(AreaEditorViewModel.GameResourceRevision))
            {
                _materialProvider?.Invalidate();
                AreaView.Viewport.InvalidateGameResources();
            }
            else if (e.PropertyName == nameof(AreaEditorViewModel.SelectedSceneInstance))
                AreaView.Viewport.SelectedInstance = _viewModel.SelectedSceneInstance;
            else if (e.PropertyName == nameof(AreaEditorViewModel.SelectedSceneInstances))
                AreaView.Viewport.SelectedInstances = _viewModel.SelectedSceneInstances;
            else if (e.PropertyName == nameof(AreaEditorViewModel.SelectedTiles))
                AreaView.Viewport.SelectedTileCells = _viewModel.SelectedTiles;
            else if (e.PropertyName == nameof(AreaEditorViewModel.IsPlacementPending))
            {
                AreaView.Viewport.IsPlacementActive = _viewModel.IsPlacementPending;
                if (_viewModel.IsPlacementPending)
                    AreaView.Viewport.CancelTriggerDraw();
            }
            else if (e.PropertyName == nameof(AreaEditorViewModel.PlacementGhost))
            {
                AreaView.Viewport.PlacementGhost = _viewModel.PlacementGhost;
                AreaView.Viewport.PlacementGhosts = _viewModel.PlacementGhosts;
            }
            else if (e.PropertyName == nameof(AreaEditorViewModel.IsTilePlacementPending))
            {
                AreaView.Viewport.IsTilePlacementActive = _viewModel.IsTilePlacementPending;
                if (_viewModel.IsTilePlacementPending)
                    AreaView.Viewport.CancelTriggerDraw();
            }
            else if (e.PropertyName == nameof(AreaEditorViewModel.TilePlacementTargetsVertex))
                AreaView.Viewport.TilePlacementTargetsVertex = _viewModel.TilePlacementTargetsVertex;
            else if (e.PropertyName == nameof(AreaEditorViewModel.TilePlacementUsesRightClick))
                AreaView.Viewport.TilePlacementUsesRightClick = _viewModel.TilePlacementUsesRightClick;
            else if (e.PropertyName == nameof(AreaEditorViewModel.TilePlacementTargetsEdge))
                AreaView.Viewport.TilePlacementTargetsEdge = _viewModel.TilePlacementTargetsEdge;
            else if (e.PropertyName == nameof(AreaEditorViewModel.TilePlacementFootprint))
                AreaView.Viewport.TilePlacementFootprint = _viewModel.TilePlacementFootprint;
            else if (e.PropertyName == nameof(AreaEditorViewModel.TilePlacementModels) ||
                     e.PropertyName == nameof(AreaEditorViewModel.TilePlacementOrientations) ||
                     e.PropertyName == nameof(AreaEditorViewModel.TilePlacementHeightOffsets))
            {
                AreaView.Viewport.TilePlacementModels = _viewModel.TilePlacementModels;
                AreaView.Viewport.TilePlacementOrientations = _viewModel.TilePlacementOrientations;
                AreaView.Viewport.TilePlacementHeightOffsets = _viewModel.TilePlacementHeightOffsets;
            }
            else if (e.PropertyName == nameof(AreaEditorViewModel.HiddenInstanceKinds))
                AreaView.Viewport.HiddenInstanceKinds = _viewModel.HiddenInstanceKinds;
            else if (e.PropertyName == nameof(AreaEditorViewModel.SelectedTile))
                AreaView.Viewport.SelectedTileCell = _viewModel.SelectedTile;
        }

        /// <summary>The Area Contents tree asked for an object to be shown: send the camera.</summary>
        private void OnCameraFocusRequested(Vector3 _)
        {
            ConsumePendingCameraFocus();
        }

        /// <summary>
        /// Takes a retained request from the document only after its normal scene-change path has
        /// restored the area's saved camera. Until then the document keeps the position.
        /// </summary>
        private void ConsumePendingCameraFocus()
        {
            // Leave the request on the document until a scene exists. That makes it survive a tab
            // swap while a large area is still loading; the next view consumes it only after it has
            // restored this area's retained camera.
            if (AreaView.Viewport.Scene == null ||
                _viewModel?.TryTakePendingCameraFocus(out var position) != true)
                return;

            ApplyCameraFocus(position);
        }

        private void ApplyCameraFocus(Vector3 position) => AreaView.Viewport.FocusOn(position);

        /// <summary>
        /// Area-object shortcuts that remain after the focused control has had first refusal. Delete
        /// removes the selection; Ctrl+C snapshots it; Ctrl+V arms that snapshot on the map cursor.
        /// An inapplicable shortcut is not handled, so it may continue to a field or grid that wants it.
        /// </summary>
        /// <remarks>
        /// On the view rather than the GL control because the control is only hit-testable through
        /// the transparent input overlay and never takes focus from a click; this sees the key
        /// wherever it lands in the editor, and a focused TextBox has already consumed its own.
        /// </remarks>
        protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.Handled || _viewModel == null)
                return;

            if (e.Key != Avalonia.Input.Key.Escape && e.Source is Visual source &&
                (source is TextBox || source.FindAncestorOfType<TextBox>() != null))
                return;

            if (e.KeyModifiers == Avalonia.Input.KeyModifiers.Control)
            {
                if (e.Key == Avalonia.Input.Key.C)
                    e.Handled = _viewModel.CopySelectedSceneInstance();
                else if (e.Key == Avalonia.Input.Key.D)
                    e.Handled = _viewModel.DuplicateSelectedSceneInstances();
                else if (e.Key == Avalonia.Input.Key.V)
                    e.Handled = _viewModel.PasteCopiedSceneInstance();
                else if (e.Key == Avalonia.Input.Key.X)
                    e.Handled = _viewModel.CutSelectedSceneInstance();

                if (e.Handled)
                    return;
            }

            if (e.KeyModifiers != Avalonia.Input.KeyModifiers.None)
                return;

            if (e.Key == Avalonia.Input.Key.Delete)
                e.Handled = _viewModel.DeleteSelectedSceneInstance();
            else if (e.Key == Avalonia.Input.Key.Space)
                e.Handled = _viewModel.DropSelectedSceneInstanceToGround();
            else if (e.Key == Avalonia.Input.Key.F && _viewModel.CanFocusSelection)
            {
                _viewModel.FocusSelectionCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.Escape)
            {
                e.Handled = _viewModel.IsPlacementPending || _viewModel.IsTilePlacementPending ||
                            _viewModel.HasSceneSelection || _viewModel.HasTileSelection;
                _viewModel.CancelPlacement();
                _viewModel.CancelTilePlacement();
                _viewModel.SelectSceneInstance(null);
                _viewModel.SelectTile(null);
            }
        }

        /// <summary>
        /// A click in the 3D view selects the corresponding instance-list row (and vice
        /// versa - see AreaEditorViewModel.ApplySelection/OnSectionSelectionChanged). Routed through
        /// the view model rather than setting AreaView.Viewport.SelectedInstance directly here, so both
        /// selection directions funnel through the same re-entrancy-guarded code path.
        /// </summary>
        private void OnInstancePicked(InstanceMarker? instance) => _viewModel?.SelectSceneInstance(instance);

        /// <summary>The move gizmo released with a net change - commit it through the view model's InstanceFieldMap-based path.</summary>
        private void OnInstanceMoved(InstanceMarker instance, Vector3 newPosition) =>
            _viewModel?.MoveSelectedInstance(instance, newPosition);

        /// <summary>The rotate gizmo released with a net change.</summary>
        private void OnInstanceRotated(InstanceMarker instance, Vector2 newOrientation) =>
            _viewModel?.RotateSelectedInstance(instance, newOrientation);

        /// <summary>A pending placement resolved to a viewport click.</summary>
        private void OnPlacementPointPicked(PlacementPick pick) =>
            _viewModel?.CommitPlacement(pick.Position, pick.Orientation, pick.KeepBrush);

        /// <summary>A pending placement was cancelled (Esc or right-click in the viewport).</summary>
        private void OnPlacementCancelled() => _viewModel?.CancelPlacement();

        /// <summary>An armed tile stamp resolved to a grid cell - the anchor is its bottom-left corner.</summary>
        private void OnTileCellPicked(int column, int row) => _viewModel?.CommitTilePlacement(column, row);

        private void OnTileEdgePicked(int column, int row, bool vertical) =>
            _viewModel?.CommitCrosserPaint(column, row, vertical);

        /// <summary>A paint click the solver declined - answer it on the map, where the builder is looking.</summary>
        private void OnPaintRejected() => AreaView.Viewport.FlashPaintRejection();

        /// <summary>A click on open ground selected a grid cell (or cleared the selection).</summary>
        private void OnTileSelected((int Column, int Row)? cell) => _viewModel?.SelectTile(cell);

        /// <summary>An armed tile stamp was cancelled (Esc or right-click in the viewport).</summary>
        private void OnTilePlacementCancelled() => _viewModel?.CancelTilePlacement();

        /// <summary>R was pressed with a tile armed - turn it before it is stamped.</summary>
        private void OnTileRotateRequested() => _viewModel?.RotatePendingTile();

        private void UpdateSceneOverlay()
        {
            SceneView.Overlay = _viewModel is { } model ? new AreaSceneOverlay
            {
                IsBuildingScene = model.IsBuildingScene,
                SceneStatus = model.SceneStatus,
                HasSceneSelection = model.HasSceneSelection,
                HasTileSelection = model.HasTileSelection,
                TileSelectionStatus = model.TileSelectionStatus,
                PlacementStatus = model.PlacementStatus,
                CanRotateSelection = model.CanRotateSelection,
            } : new();
        }

        /// <summary>
        /// Opens the viewport's context menu only when the right-click actually landed on something.
        /// </summary>
        /// <remarks>
        /// The press handler has already resolved the pick by the time this runs, so the menu either
        /// describes the object under the cursor or must not open at all - a menu naming the previous
        /// selection would act on something the builder is no longer pointing at.
        /// </remarks>
        private void OnViewportContextRequested(object? sender, ContextRequestedEventArgs e)
        {
            if (_viewModel?.HasSceneSelection != true)
            {
                e.Handled = true;
                return;
            }

            // Paste follows a clipboard another area may have filled, so re-read every flag now.
            _selectionMenuState?.NotifyEditState();
        }

        private void OnTriggerDrawRequested(string resRef) => AreaView.Viewport.BeginTriggerDraw(resRef);

        /// <summary>Ctrl+wheel settled; a refused scale drops the viewport's preview.</summary>
        private void OnSelectionScaled(IReadOnlyList<InstanceScaleChange> changes)
        {
            if (_viewModel?.ScaleSelection(changes) != true)
                AreaView.Viewport.ClearScalePreview();
        }

        /// <summary>
        /// The shared selection menu plus SWLOR's own action: make the selected decor placeables
        /// static in one step.
        /// </summary>
        private static AreaSelectionContextMenu CreateSelectionContextMenu(SelectionContextMenuState state)
        {
            var menu = new AreaSelectionContextMenu(state);
            var makeStatic = new MenuItem { Header = "Make static" };
            ToolTip.SetTip(makeStatic,
                "Mark every selected decor placeable static, as part of the area's geometry. " +
                "Placeables with a behavior stay dynamic.");
            makeStatic.Bind(MenuItem.CommandProperty, new Avalonia.Data.Binding(nameof(SelectionContextMenuState.MakeStaticCommand)));
            makeStatic.Bind(MenuItem.IsEnabledProperty, new Avalonia.Data.Binding(nameof(SelectionContextMenuState.CanMakeStatic)));
            makeStatic.Bind(MenuItem.IsVisibleProperty, new Avalonia.Data.Binding(nameof(SelectionContextMenuState.HasPlaceableSelection)));
            menu.Items.Add(makeStatic);
            return menu;
        }

        private void DetachSelectionContextMenu()
        {
            _selectionMenuState?.Dispose();
            _selectionMenuState = null;
            SceneView.SurfaceContextMenu = null;
        }

        private sealed class SelectionContextMenuState : IAreaSelectionContextMenuState, IAreaSelectionEditState, IDisposable
        {
            private readonly AreaEditorViewModel _viewModel;
            public event PropertyChangedEventHandler? PropertyChanged;

            public string SelectionName => _viewModel.SelectionName;
            public string SelectionGlyph => _viewModel.SelectionGlyph;
            public string SelectionKindLabel => _viewModel.SelectionKindLabel;
            public string SelectionResRef => _viewModel.SelectionResRef;
            public bool CanOpenProperties => OpenPropertiesCommand.CanExecute(null);
            public bool CanEditBlueprint => EditBlueprintCommand.CanExecute(null);
            public bool CanEditCopy => EditCopyCommand.CanExecute(null);
            public ICommand OpenPropertiesCommand => _viewModel.OpenSelectedInstancePropertiesCommand;
            public ICommand EditBlueprintCommand => _viewModel.EditSelectedBlueprintCommand;
            public ICommand EditCopyCommand => _viewModel.EditCopySelectedBlueprintCommand;
            public ICommand MakeStaticCommand => _viewModel.MakeSelectedPlaceablesStaticCommand;
            public bool CanMakeStatic => _viewModel.CanMakeSelectedPlaceablesStatic;
            public bool CanCut => _viewModel.CanCutSelection;
            public bool CanCopy => _viewModel.CanCopySelection;
            public bool CanPaste => _viewModel.CanPasteSelection;
            public bool CanDuplicate => _viewModel.CanDuplicateSelection;
            public bool CanDelete => _viewModel.CanDeleteSelection;
            public bool CanDropToGround => _viewModel.CanDropSelectionToGround;
            public bool CanFocusCamera => _viewModel.CanFocusSelection;
            public bool CanCreateBlueprint => _viewModel.CanCreateBlueprintFromSelection;
            public bool CanUpdateFromBlueprint => _viewModel.CanUpdateSelectionFromBlueprint;
            public bool CanSelectAllOfBlueprint => _viewModel.CanSelectAllOfBlueprint;
            public ICommand CutCommand => _viewModel.CutSelectionCommand;
            public ICommand CopyCommand => _viewModel.CopySelectionCommand;
            public ICommand PasteCommand => _viewModel.PasteSelectionCommand;
            public ICommand DuplicateCommand => _viewModel.DuplicateSelectionCommand;
            public ICommand DeleteCommand => _viewModel.DeleteSelectionCommand;
            public ICommand DropToGroundCommand => _viewModel.DropSelectionToGroundCommand;
            public ICommand FocusCameraCommand => _viewModel.FocusSelectionCommand;
            public ICommand CreateBlueprintCommand => _viewModel.CreateBlueprintFromSelectionCommand;
            public ICommand UpdateFromBlueprintCommand => _viewModel.UpdateSelectionFromBlueprintCommand;
            public ICommand SelectAllOfBlueprintCommand => _viewModel.SelectAllOfBlueprintCommand;

            private static readonly string[] EditStateNames =
            {
                nameof(CanCut), nameof(CanCopy), nameof(CanPaste), nameof(CanDuplicate), nameof(CanDelete),
                nameof(CanDropToGround), nameof(CanFocusCamera), nameof(CanCreateBlueprint),
                nameof(CanUpdateFromBlueprint), nameof(CanSelectAllOfBlueprint),
            };

            /// <summary>Re-announces every edit flag, which the menu reads as it opens.</summary>
            public void NotifyEditState()
            {
                foreach (var name in EditStateNames)
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }

            public bool HasPlaceableSelection =>
                _viewModel.SelectedSceneInstance?.Kind == InstanceMarkerKind.Placeable ||
                _viewModel.SelectedSceneInstances.Any(marker => marker.Kind == InstanceMarkerKind.Placeable);

            public SelectionContextMenuState(AreaEditorViewModel viewModel)
            {
                _viewModel = viewModel;
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
                OpenPropertiesCommand.CanExecuteChanged += OnCommandCanExecuteChanged;
                EditBlueprintCommand.CanExecuteChanged += OnCommandCanExecuteChanged;
                EditCopyCommand.CanExecuteChanged += OnCommandCanExecuteChanged;
            }

            public void Dispose()
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                OpenPropertiesCommand.CanExecuteChanged -= OnCommandCanExecuteChanged;
                EditBlueprintCommand.CanExecuteChanged -= OnCommandCanExecuteChanged;
                EditCopyCommand.CanExecuteChanged -= OnCommandCanExecuteChanged;
            }

            private void OnCommandCanExecuteChanged(object? sender, EventArgs args)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanOpenProperties)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanEditBlueprint)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanEditCopy)));
            }

            private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
            {
                if (args.PropertyName is nameof(AreaEditorViewModel.SelectionName)
                    or nameof(AreaEditorViewModel.SelectionGlyph)
                    or nameof(AreaEditorViewModel.SelectionKindLabel)
                    or nameof(AreaEditorViewModel.SelectionResRef))
                    PropertyChanged?.Invoke(this, args);
                if (args.PropertyName is nameof(AreaEditorViewModel.SelectedSceneInstance)
                    or nameof(AreaEditorViewModel.SelectedSceneInstances)
                    or nameof(AreaEditorViewModel.SelectedTiles)
                    or nameof(AreaEditorViewModel.CanPasteSelection))
                    NotifyEditState();
                if (args.PropertyName is nameof(AreaEditorViewModel.CanMakeSelectedPlaceablesStatic))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanMakeStatic)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasPlaceableSelection)));
                }
            }
        }
    }
}
