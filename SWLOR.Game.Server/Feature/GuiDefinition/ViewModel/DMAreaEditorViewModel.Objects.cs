using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public partial class DMAreaEditorViewModel
    {
        private const int ObjectsPerPage = 20;
        private const int DoorKind = 0;

        private IReadOnlyList<DMBlueprint> _doorBlueprints;
        private IReadOnlyList<DMBlueprint> _soundBlueprints;
        private List<DMBlueprint> _objectResults = new();
        private string _selectedObjectResref = string.Empty;
        private IReadOnlyList<AreaEditorLink> _links = new List<AreaEditorLink>();

        public int ObjectKindValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                RemoveNearestText = value == DoorKind ? "Remove Nearest Door" : "Remove Nearest Sound";
                if (!_loading)
                {
                    _selectedObjectResref = string.Empty;
                    BuildObjectList(true);
                }
            }
        }

        public string ObjectSearch
        {
            get => Get<string>();
            set
            {
                Set(value);
                if (!_loading)
                    BuildObjectList(true);
            }
        }

        public GuiBindingList<string> ObjectNames { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> ObjectCategories { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> ObjectSelections { get => Get<GuiBindingList<bool>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> ObjectPageNumbers { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int ObjectPageIndex
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    ShowObjectPage();
            }
        }

        public string ObjectsNotice { get => Get<string>(); set => Set(value); }
        public string ObjectCounts { get => Get<string>(); set => Set(value); }

        // The removal button follows the kind shown: it removes the nearest door or the nearest sound.
        public string RemoveNearestText { get => Get<string>(); set => Set(value); }
        public string LinkState { get => Get<string>(); set => Set(value); }
        public bool CanPlaceObject { get => Get<bool>(); set => Set(value); }
        public bool IsOutsideArea { get => Get<bool>(); set => Set(value); }
        public GuiBindingList<string> LinkTexts { get => Get<GuiBindingList<string>>(); set => Set(value); }

        private void InitializeObjects()
        {
            ObjectKindValue = DoorKind;
            ObjectSearch = string.Empty;
            ObjectNames = new GuiBindingList<string>();
            ObjectCategories = new GuiBindingList<string>();
            ObjectSelections = new GuiBindingList<bool>();
            ObjectPageNumbers = new GuiBindingList<GuiComboEntry>();
            ObjectPageIndex = 0;
            ObjectsNotice = "Enter a custom area to place doors and sounds.";
            ObjectCounts = "Doors: 0  Sounds: 0";
            LinkState = "No outside spot marked.";
            CanPlaceObject = false;
            IsOutsideArea = true;
            LinkTexts = new GuiBindingList<string>();
        }

        private void WatchObjects()
        {
            WatchOnClient(model => model.ObjectKindValue);
            WatchOnClient(model => model.ObjectSearch);
            WatchOnClient(model => model.ObjectPageIndex);
        }

        private void RepublishObjectInputs()
        {
            OnPropertyChanged(nameof(ObjectKindValue));
            OnPropertyChanged(nameof(ObjectSearch));
            OnPropertyChanged(nameof(ObjectPageNumbers));
            OnPropertyChanged(nameof(ObjectPageIndex));
        }

        private void RefreshObjectsTab()
        {
            RefreshObjectSession(CurrentSession(Player));
        }

        private void RefreshObjectSession(AreaEditorSession session)
        {
            ObjectsNotice = session == null ? "Enter a custom area to place doors and sounds." : string.Empty;
            IsOutsideArea = session == null;
            RefreshCounts(session);
            RefreshLinks(session);
            RefreshLinkState();

            // The blueprint catalogs are read when the tab is first needed.
            if (session == null || SelectedTabId == ObjectsTabId)
                BuildObjectList(false);
        }

        private void RefreshCounts(AreaEditorSession session)
        {
            if (session == null)
            {
                ObjectCounts = "Doors: 0  Sounds: 0";
                return;
            }

            var (doors, sounds) = AreaEditor.CountDoorsAndSounds(session);
            ObjectCounts = $"Doors: {doors}  Sounds: {sounds}";
        }

        private void RefreshLinks(AreaEditorSession session)
        {
            _links = session == null ? new List<AreaEditorLink>() : AreaEditor.GetLinks(session.Id);

            var texts = new GuiBindingList<string>();
            foreach (var link in _links)
            {
                texts.Add($"{link.OutsideAreaResref} ({link.OutsideX.ToString("0", CultureInfo.InvariantCulture)}, " +
                          $"{link.OutsideY.ToString("0", CultureInfo.InvariantCulture)}) <-> " +
                          $"({link.InsideX.ToString("0", CultureInfo.InvariantCulture)}, " +
                          $"{link.InsideY.ToString("0", CultureInfo.InvariantCulture)})");
            }

            LinkTexts = texts;
        }

        private void RefreshLinkState()
        {
            LinkState = AreaEditor.GetToolState(Player).HasPendingLink ? "Outside spot marked." : "No outside spot marked.";
        }

        private void BuildObjectList(bool resetPage)
        {
            _objectResults = new List<DMBlueprint>();
            if (CurrentSession(Player) != null)
            {
                IReadOnlyList<DMBlueprint> source;
                if (ObjectKindValue == DoorKind)
                    source = _doorBlueprints ??= AreaEditor.GetDoorBlueprints();
                else
                    source = _soundBlueprints ??= AreaEditor.GetSoundBlueprints();

                var search = (ObjectSearch ?? string.Empty).Trim();
                _objectResults = source
                    .Where(blueprint => search.Length == 0 ||
                                        (blueprint.Name ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        (blueprint.CategoryPath ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        (blueprint.Resref ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
            }

            if (resetPage)
                Quietly(() => ObjectPageIndex = 0);

            ShowObjectPage();
        }

        private void ShowObjectPage()
        {
            var pagination = GuiPaginationState.Create(_objectResults.Count, ObjectsPerPage, ObjectPageIndex);
            Quietly(() =>
            {
                ObjectPageNumbers = pagination.PageNumbers;
                ObjectPageIndex = pagination.SelectedPageIndex;
            });

            var names = new GuiBindingList<string>();
            var categories = new GuiBindingList<string>();
            var selections = new GuiBindingList<bool>();
            foreach (var blueprint in _objectResults.Skip(pagination.SelectedPageIndex * ObjectsPerPage).Take(ObjectsPerPage))
            {
                names.Add(blueprint.Name);
                categories.Add(blueprint.CategoryPath);
                selections.Add(blueprint.Resref == _selectedObjectResref);
            }

            ObjectNames = names;
            ObjectCategories = categories;
            ObjectSelections = selections;
            CanPlaceObject = !string.IsNullOrEmpty(_selectedObjectResref) &&
                             _objectResults.Any(blueprint => blueprint.Resref == _selectedObjectResref);
        }

        public Action OnSelectObject() => () =>
        {
            var index = ObjectPageIndex * ObjectsPerPage + NuiGetEventArrayIndex();
            if (index < 0 || index >= _objectResults.Count)
                return;

            _selectedObjectResref = _objectResults[index].Resref;
            ShowObjectPage();
        };

        public Action OnClickPreviousObjectPage() => () =>
        {
            ObjectPageIndex = Math.Max(0, ObjectPageIndex - 1);
        };

        public Action OnClickNextObjectPage() => () =>
        {
            ObjectPageIndex = Math.Min(ObjectPageNumbers.Count - 1, ObjectPageIndex + 1);
        };

        public Action OnClickPlaceObject() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null || string.IsNullOrEmpty(_selectedObjectResref))
                return;

            var message = ObjectKindValue == DoorKind
                ? AreaEditor.PlaceDoor(Player, session, _selectedObjectResref)
                : AreaEditor.PlaceSound(Player, session, _selectedObjectResref);
            RefreshCounts(session);
            ShowStatus(message, ObjectKindValue == DoorKind ? "Door placed here." : "Sound placed here.");
        };

        public Action OnClickRemoveNearest() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            var message = ObjectKindValue == DoorKind
                ? AreaEditor.RemoveNearestDoor(Player, session)
                : AreaEditor.RemoveNearestSound(Player, session);
            RefreshCounts(session);

            // The engine removes the object once this script has run, so the counts are read again afterwards.
            DelayCommand(0.1f, () =>
            {
                if (Gui.IsWindowOpen(Player, GuiWindowType.DMAreaEditor))
                    RefreshCounts(CurrentSession(Player));
            });
            ShowStatus(message, ObjectKindValue == DoorKind ? "Removed the nearest door." : "Removed the nearest sound.");
        };

        public Action OnClickMarkLink() => () =>
        {
            var message = AreaEditor.MarkLinkOutside(Player);
            RefreshLinkState();
            ShowStatus(message, "Outside spot marked.");
        };

        public Action OnClickCreateLink() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            var message = AreaEditor.CreateLink(Player, session);
            RefreshLinks(session);
            RefreshLinkState();
            ShowStatus(message, "Link created.");
        };

        public Action OnClickRemoveLink() => () =>
        {
            var index = NuiGetEventArrayIndex();
            if (index < 0 || index >= _links.Count)
                return;

            var linkId = _links[index].Id;
            ShowModal("Remove this link? Walking onto either end will stop sending characters through.",
                () => RemoveLinkById(linkId), null, "Remove", "Cancel");
        };

        private void RemoveLinkById(string linkId)
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            var message = AreaEditor.RemoveLink(Player, session.Id, linkId);
            RefreshLinks(session);
            ShowStatus(message, "Link removed.");
        }
    }
}
