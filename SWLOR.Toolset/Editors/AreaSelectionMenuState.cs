using System.ComponentModel;
using System.Windows.Input;
using Nwn.Preview.Areas;
using Nwn.Toolset.Avalonia.Areas;

namespace SWLOR.Toolset.Editors
{
    /// <summary>
    /// What the area selection menu reads and runs, taken from the area editor: the map's
    /// right-click menu and the Area Contents rows open menus over the same state.
    /// </summary>
    public sealed class AreaSelectionMenuState : IAreaSelectionContextMenuState, IAreaSelectionEditState, IDisposable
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

        public AreaSelectionMenuState(AreaEditorViewModel viewModel)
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
