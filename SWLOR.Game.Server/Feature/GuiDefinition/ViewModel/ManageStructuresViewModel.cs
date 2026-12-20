using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class ManageStructuresViewModel: GuiViewModelBase<ManageStructuresViewModel, GuiPayloadBase>
    {
        private const int StructuresPerPage = 20;
        private int SelectedStructureIndex { get; set; }
        private bool _skipPaginationSearch;

        private readonly List<string> _structurePropertyIds = new();

        private Vector3 _currentPosition;
        private float _currentFacing;

        public string Instructions
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiColor InstructionColor
        {
            get => Get<GuiColor>();
            set => Set(value);
        }

        public GuiBindingList<string> StructureNames
        {
            get => Get<GuiBindingList<string>>();
            set => Set(value);
        }

        public GuiBindingList<bool> StructureToggles
        {
            get => Get<GuiBindingList<bool>>();
            set => Set(value);
        }

        public GuiBindingList<GuiComboEntry> PageNumbers
        {
            get => Get<GuiBindingList<GuiComboEntry>>();
            set => Set(value);
        }

        public int SelectedPageIndex
        {
            get => Get<int>();
            set
            {
                Set(value);

                if (!_skipPaginationSearch)
                {
                    DiscardChanges();
                    ClearStructureHighlight();
                    Search();
                }
            }
        }

        public string StructureName
        {
            get => Get<string>();
            set => Set(value);
        }

        public string FurnitureCount
        {
            get => Get<string>();
            set => Set(value);
        }

        public string ItemStorageText
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsFurnitureCountVisible
        {
            get => Get<bool>();
            set => Set(value);
        }


        /// <summary>
        /// Shows the furniture placed against its limit (on a ship, with how many pieces add storage) and the items stored
        /// against the storage. Cities and stations count buildings and structures instead, so they show neither.
        /// </summary>
        private void RefreshFurnitureCount(WorldProperty property)
        {
            IsFurnitureCountVisible = property != null &&
                                      property.PropertyType != PropertyType.City &&
                                      property.Layout != PropertyLayoutType.Station;
            if (!IsFurnitureCountVisible)
            {
                FurnitureCount = string.Empty;
                ItemStorageText = string.Empty;
                return;
            }

            var query = new DBQuery<WorldPropertyCategory>()
                .AddFieldSearch(nameof(WorldPropertyCategory.ParentPropertyId), property.Id, false);
            var itemCount = DB.Search(query).Sum(x => x.Items.Count);
            FurnitureCount = Property.DescribeFurniture(property);
            ItemStorageText = FurnitureStorageRules.DescribeItemStorage(itemCount, property.ItemStorageCount);
        }

        public bool IsManagePropertyEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsOpenStorageEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        /// <summary>Whether the property is a house in a city, which has a specialization anyone inside can read and its owner can change.</summary>
        public bool IsHouseSpecializationVisible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsRetrieveStructureEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsEditStructureEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsAreaDescriptionEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string ManageButtonText
        {
            get => Get<string>();
            set => Set(value);
        }

        private bool HasValidSelection =>
            SelectedStructureIndex >= 0 &&
            SelectedStructureIndex < _structurePropertyIds.Count;

        // Returns null when nothing is selected or the selection no longer matches the list,
        // such as a click the client sent for a row from a page that has since been replaced.
        // Also null for a structure whose type this build does not define (kept through a rollback): it is not
        // in the world, so it cannot be moved, renamed or retrieved, and its saved record stays as it is.
        private WorldProperty GetStructure()
        {
            var structure = GetSelectedRecord();
            return structure != null && Property.TryGetStructureByType(structure.StructureType, out _)
                ? structure
                : null;
        }

        private const string UnavailableStructureMessage = "Not available on this server version.";

        private WorldProperty GetSelectedRecord()
        {
            if (!HasValidSelection)
                return null;

            var propertyId = _structurePropertyIds[SelectedStructureIndex];
            return DB.Get<WorldProperty>(propertyId);
        }

        private void UpdatePagination(long totalRecordCount)
        {
            _skipPaginationSearch = true;
            var pagination = GuiPaginationState.Create(
                totalRecordCount,
                StructuresPerPage,
                SelectedPageIndex);
            PageNumbers = pagination.PageNumbers;
            SelectedPageIndex = pagination.SelectedPageIndex;

            _skipPaginationSearch = false;
        }

        private void Search()
        {
            var area = GetArea(Player);
            var propertyId = Property.GetPropertyId(area);

            SelectedStructureIndex = -1;

            var structureNames = new GuiBindingList<string>();
            var structureToggles = new GuiBindingList<bool>();
            var query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), propertyId, false)
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Structure);
            var structureCount = DB.SearchCount(query);
            UpdatePagination(structureCount);

            query.AddPaging(StructuresPerPage, SelectedPageIndex * StructuresPerPage);
            var structures = DB.Search(query);
            _structurePropertyIds.Clear();
            RefreshFurnitureCount(DB.Get<WorldProperty>(propertyId));

            foreach (var structure in structures)
            {
                _structurePropertyIds.Add(structure.Id);
                structureNames.Add(structure.CustomName);
                structureToggles.Add(false);
            }

            StructureNames = structureNames;
            StructureToggles = structureToggles;

            LoadStructure();
        }

        private WorldPropertyPermission GetPermission()
        {
            var playerId = GetObjectUUID(Player);
            var area = GetArea(Player);
            var propertyId = Property.GetPropertyId(area);
            var query = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false);
            return DB.Search(query).FirstOrDefault();
        }

        private void LoadPropertyPermissions(WorldProperty property)
        {
            var permission = GetPermission();
            IsEditStructureEnabled = false;
            IsManagePropertyEnabled = false;
            IsRetrieveStructureEnabled = false;
            var canEditCategories = false;

            if (permission != null)
            {
                // Has one of the permissions found on the Manage Property window or
                // can grant other players permissions.
                IsManagePropertyEnabled = permission.Permissions.ContainsKey(PropertyPermissionType.CancelLease) && permission.Permissions[PropertyPermissionType.CancelLease] ||
                                          permission.Permissions.ContainsKey(PropertyPermissionType.ExtendLease) && permission.Permissions[PropertyPermissionType.ExtendLease] ||
                                          permission.Permissions[PropertyPermissionType.RenameProperty] ||
                                          permission.Permissions[PropertyPermissionType.ChangeDescription] ||
                                          permission.GrantPermissions.Any(x => x.Value);

                canEditCategories = permission.Permissions.ContainsKey(PropertyPermissionType.EditCategories) &&
                                    permission.Permissions[PropertyPermissionType.EditCategories];
            }

            // Item storage permissions
            var area = GetArea(Player);
            var propertyId = Property.GetPropertyId(area);
            var playerId = GetObjectUUID(Player);
            var permissions = Property.GetCategoryPermissions(playerId, propertyId);
            var propertyTypeDetail = Property.GetPropertyDetail(property.PropertyType);

            IsOpenStorageEnabled = propertyTypeDetail.HasStorage &&
                                   (permissions.Count > 0 || canEditCategories);
        }

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            _skipPaginationSearch = true;
            Instructions = string.Empty;
            FurnitureCount = string.Empty;
            ItemStorageText = string.Empty;
            IsFurnitureCountVisible = false;
            InstructionColor = GuiColor.Green;

            var area = GetArea(Player);
            var propertyId = Property.GetPropertyId(area);

            // Safety check to ensure we've got a property Id.
            if (string.IsNullOrWhiteSpace(propertyId))
            {
                Gui.TogglePlayerWindow(Player, GuiWindowType.ManageStructures);
                return;
            }

            var property = DB.Get<WorldProperty>(propertyId);
            IsAreaDescriptionEnabled = property.PropertyType != PropertyType.City &&
                                       Property.HasPropertyPermission(Player, propertyId, PropertyPermissionType.ChangeDescription);
            ManageButtonText = property.PropertyType == PropertyType.Apartment
                ? "Manage Property"
                : "Permissions";
            IsHouseSpecializationVisible = property.PropertyType == PropertyType.House && HouseSpecializations.IsInCity(property);
            StructureName = string.Empty;
            SelectedPageIndex = 0;
            LoadPropertyPermissions(property);
            Search();

            WatchOnClient(model => model.SelectedPageIndex);
            WatchOnClient(model => model.StructureName);
            _skipPaginationSearch = false;
        }

        private void LoadStructure()
        {
            var structure = GetStructure();
            if (structure == null)
            {
                if (GetSelectedRecord() != null)
                {
                    // An unavailable structure stays selected, so its row shows which structure the warning is about.
                    // Edit and retrieve stay off: GetStructure returns null for it.
                    Instructions = UnavailableStructureMessage;
                    InstructionColor = GuiColor.Red;
                }
                else
                {
                    if (Instructions == UnavailableStructureMessage)
                    {
                        // Nothing selected (a page change or search clears the selection): the warning no longer applies.
                        Instructions = string.Empty;
                        InstructionColor = GuiColor.Green;
                    }

                    if (HasValidSelection)
                        StructureToggles[SelectedStructureIndex] = false;

                    SelectedStructureIndex = -1;
                }

                StructureName = string.Empty;
                IsEditStructureEnabled = false;
                IsRetrieveStructureEnabled = false;
                _currentPosition = new Vector3();
                _currentFacing = 0f;
            }
            else
            {
                var placeable = Property.GetPlaceableByPropertyId(structure.Id);
                var permission = GetPermission();
                var structureDetail = Property.GetStructureByType(structure.StructureType);

                Highlight(placeable, VisualEffect.Vfx_Dur_Aura_Green);
                _currentPosition = GetPosition(placeable);
                _currentFacing = GetFacing(placeable);

                StructureName = structure.CustomName;
                if (Instructions == UnavailableStructureMessage)
                {
                    Instructions = string.Empty;
                    InstructionColor = GuiColor.Green;
                }

                IsEditStructureEnabled = permission.Permissions[PropertyPermissionType.EditStructures];
                IsRetrieveStructureEnabled = permission.Permissions[PropertyPermissionType.RetrieveStructures] && structureDetail.CanBeRetrieved;
            }
        }

        private void ClearStructureHighlight()
        {
            if (!HasValidSelection)
                return;

            var propertyId = _structurePropertyIds[SelectedStructureIndex];
            var placeable = Property.GetPlaceableByPropertyId(propertyId);
            // An unavailable structure that stays selected has no placeable to clear.
            if (!GetIsObjectValid(placeable))
                return;

            Highlight(placeable, VisualEffect.None);
        }

        /// <summary>A garden plot's crop is a model of its own standing in the plot, so it lights up with the plot.</summary>
        private void Highlight(uint placeable, VisualEffect effect)
        {
            PlayerPlugin.ApplyLoopingVisualEffectToObject(Player, placeable, effect);
            var cropModel = Farming.GetCropModel(placeable);
            if (GetIsObjectValid(cropModel))
                PlayerPlugin.ApplyLoopingVisualEffectToObject(Player, cropModel, effect);
        }

        public Action OnCloseWindow() => () =>
        {
            ClearStructureHighlight();
            DiscardChanges();
        };

        public Action OnSelectStructure() => () =>
        {
            SelectStructure(NuiGetEventArrayIndex());
        };

        private void SelectStructure(int index)
        {
            // The client can send a row index from a list it has not refreshed yet
            // (for example right after a page change). Ignore rows that no longer exist.
            if (index < 0 || index >= _structurePropertyIds.Count)
                return;

            if (HasValidSelection)
            {
                StructureToggles[SelectedStructureIndex] = false;
                ClearStructureHighlight();
                DiscardChanges();
            }

            SelectedStructureIndex = index;
            StructureToggles[SelectedStructureIndex] = true;

            LoadStructure();
        }

        public Action OnPreviousPage() => () =>
        {
            _skipPaginationSearch = true;
            var newPage = SelectedPageIndex - 1;
            if (newPage < 0)
                newPage = 0;

            SelectedPageIndex = newPage;

            DiscardChanges();
            ClearStructureHighlight();
            Search();
            _skipPaginationSearch = false;
        };

        public Action OnNextPage() => () =>
        {
            _skipPaginationSearch = true;
            var newPage = SelectedPageIndex + 1;
            if (newPage > PageNumbers.Count - 1)
                newPage = PageNumbers.Count - 1;

            SelectedPageIndex = newPage;

            DiscardChanges();
            ClearStructureHighlight();
            Search();
            _skipPaginationSearch = false;
        };

        public Action OnOpenHouseSpecialization() => () =>
        {
            var propertyId = Property.GetPropertyId(GetArea(Player));
            if (string.IsNullOrWhiteSpace(propertyId))
                return;

            Gui.TogglePlayerWindow(Player, GuiWindowType.HouseSpecialization, new HouseSpecializationPayload(propertyId));
        };

        public Action OnManageProperty() => () =>
        {
            var area = GetArea(Player);
            var propertyId = Property.GetPropertyId(area);
            var property = DB.Get<WorldProperty>(propertyId);

            // Apartments have their own management menu.
            if (property.PropertyType == PropertyType.Apartment)
            {
                var payload = new ManageApartmentPayload(propertyId);
                Gui.TogglePlayerWindow(Player, GuiWindowType.ManageApartment, payload);
            }
            // Cities use the same permissions menu as all other buildings,
            // but the city Id is located on themselves instead of the parent building's parent.
            else if (property.PropertyType == PropertyType.City)
            {
                var payload = new PropertyPermissionPayload(property.PropertyType, propertyId, propertyId, false);
                Gui.TogglePlayerWindow(Player, GuiWindowType.PermissionManagement, payload);
            }
            else if (property.PropertyType == PropertyType.Starship)
            {
                var payload = new PropertyPermissionPayload(property.PropertyType, propertyId, string.Empty, false);
                Gui.TogglePlayerWindow(Player, GuiWindowType.PermissionManagement, payload);
            }
            // Buildings look at their parent's parent to determine the city Id.
            else
            {
                var parentBuilding = DB.Get<WorldProperty>(property.ParentPropertyId);
                var cityId = parentBuilding.ParentPropertyId;
                var payload = new PropertyPermissionPayload(property.PropertyType, propertyId, cityId, false);
                Gui.TogglePlayerWindow(Player, GuiWindowType.PermissionManagement, payload);
            }
        };

        public Action OnOpenAreaDescription() => () =>
        {
            Gui.TogglePlayerWindow(Player, GuiWindowType.PropertyAreaDescription);
        };

        public Action OnOpenStorage() => () =>
        {
            Gui.TogglePlayerWindow(Player, GuiWindowType.PropertyItemStorage);
        };

        public Action OnRetrieveStructure() => () =>
        {
            ShowModal($"Are you sure you want to retrieve this structure? WARNING: Any structures, items, research jobs, etc. contained inside will be permanently lost.", () =>
            {
                var structure = GetStructure();
                if (structure == null)
                    return;

                var parentProperty = DB.Get<WorldProperty>(structure.ParentPropertyId);
                var placeable = Property.GetPlaceableByPropertyId(structure.Id);
                var permission = GetPermission();

                // Permissions are missing now.
                if (permission == null || !permission.Permissions[PropertyPermissionType.RetrieveStructures])
                {
                    Instructions = $"No permission!";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                var structureDetail = Property.GetStructureByType(structure.StructureType);

                // A ship listed on the market is locked until it sells or the listing ends (plan section 7).
                if (ShipTransfer.IsPropertyListedForSale(structure.ParentPropertyId))
                {
                    Instructions = "This ship is listed for sale.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                if (!structureDetail.CanBeRetrieved)
                {
                    Instructions = "This structure cannot be retrieved.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                var corralError = structure.StructureType == StructureType.Corral
                    ? Corrals.GetRetrieveError(structure, GetObjectUUID(Player))
                    : string.Empty;
                if (!string.IsNullOrEmpty(corralError))
                {
                    Instructions = corralError;
                    InstructionColor = GuiColor.Red;
                    return;
                }

                if (structure.StructureType == StructureType.Starport &&
                    Station.IsStation(parentProperty) &&
                    Station.CountStarports(parentProperty.Id) <= 1)
                {
                    Instructions = "A station must keep a Starport.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                // Removing this structure would reduce the item storage cap below the number of items actually
                // in storage.
                var query = new DBQuery<WorldPropertyCategory>()
                    .AddFieldSearch(nameof(WorldPropertyCategory.ParentPropertyId), structure.ParentPropertyId, false);
                var categories = DB.Search(query).ToList();
                var itemCount = categories.Sum(x => x.Items.Count);

                // A ship counts only its best pieces of furniture for storage, so picking up one may cost less than it gives.
                var storageLost = Property.GetStorageLostOnRetrieval(parentProperty, structure);
                if (itemCount > parentProperty.ItemStorageCount - storageLost)
                {
                    Instructions = $"Remove items from storage first.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                var item = ObjectPlugin.Deserialize(structure.SerializedItem);

                // A Fermentation Vat takes the colors it has copied with it, on the item, and gives them back when it is placed again.
                if (structure.StructureType == StructureType.FermentationVat)
                    FermentationVats.WriteStarters(structure.Id, item);

                if (!Item.TryAcquireItem(Player, item))
                {
                    Instructions = Item.InventoryFullShortMessage;
                    InstructionColor = GuiColor.Red;
                    return;
                }

                // Remove the structure from the parent's child list.
                parentProperty.ChildPropertyIds[PropertyChildType.Structure].Remove(structure.Id);
                parentProperty.ItemStorageCount -= storageLost;

                DB.Set(parentProperty);

                // Some structures have specific logic which must be run when they're picked up. Do that now.
                Property.RunStructureChangedEvent(structure.StructureType, StructureChangeType.Retrieved, structure, placeable);

                Property.DeleteProperty(structure);

                StructureNames.RemoveAt(SelectedStructureIndex);
                StructureToggles.RemoveAt(SelectedStructureIndex);
                _structurePropertyIds.RemoveAt(SelectedStructureIndex);
                SelectedStructureIndex = -1;

                DestroyObject(placeable);
                RefreshFurnitureCount(parentProperty);
                LoadStructure();
            });
        };

        public Action OnSaveChanges() => () =>
        {
            if (StructureName.Length <= 0)
            {
                Instructions = $"Name is required.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            _currentFacing = GetFacing(placeable);
            _currentPosition = GetPosition(placeable);

            structure.Positions[PropertyLocationType.StaticPosition] = new PropertyLocation
            {
                X = _currentPosition.X,
                Y = _currentPosition.Y,
                Z = _currentPosition.Z,
                Orientation = _currentFacing,
                AreaResref = string.Empty
            };

            structure.CustomName = StructureName;

            DB.Set(structure);
            Property.ApplyStructureWorldName(placeable, structure);

            StructureNames[SelectedStructureIndex] = StructureName;

            Instructions = $"Structure saved!";
            InstructionColor = GuiColor.Green;

            Property.RunStructureChangedEvent(structure.StructureType, StructureChangeType.PositionChanged, structure, placeable);
        };

        private void DiscardChanges()
        {
            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            StructureName = structure.CustomName;

            // Copy the values since there is a delay before the action is fired and another
            // structure may have been selected by the user by that point.
            var facing = _currentFacing;
            var position = new Vector3(_currentPosition.X, _currentPosition.Y, _currentPosition.Z);
            AssignCommand(placeable, () =>
            {
                SetFacing(facing);
                ObjectPlugin.SetPosition(placeable, position);
            });
            FollowStructure(placeable);
        }

        /// <summary>
        /// A garden plot's crop is a model of its own, so it takes each change of the plot's position or facing with it. The facing
        /// changes run as the placeable's own commands, so this is queued after them.
        /// </summary>
        private static void FollowStructure(uint placeable)
        {
            AssignCommand(placeable, () => Farming.MatchCropModel(placeable));
        }

        public Action OnDiscardChanges() => () =>
        {
            DiscardChanges();
        };

        public Action OnRotateClockwise() => () =>
        {
            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            var facing = GetFacing(placeable) + 20f;

            facing = GameMath.NormalizeDegrees(facing);

            AssignCommand(placeable, () => SetFacing(facing));
            FollowStructure(placeable);
        };

        public Action OnRotateCounterClockwise() => () =>
        {
            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            var facing = GetFacing(placeable) - 20f;

            facing = GameMath.NormalizeDegrees(facing);

            AssignCommand(placeable, () => SetFacing(facing));
            FollowStructure(placeable);
        };

        private void AdjustFacing(float facing)
        {
            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            AssignCommand(placeable, () => SetFacing(facing));
            FollowStructure(placeable);
        }

        public Action OnSetFacingNorth() => () =>
        {
            AdjustFacing(90f);
        };

        public Action OnSetFacingSouth() => () =>
        {
            AdjustFacing(270f);
        };

        public Action OnSetFacingEast() => () =>
        {
            AdjustFacing(0f);
        };

        public Action OnSetFacingWest() => () =>
        {
            AdjustFacing(180f);
        };

        private void AdjustPosition(float x, float y, float z)
        {
            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            var position = GetPosition(placeable);
            position.X += x;
            position.Y += y;
            position.Z += z;

            ObjectPlugin.SetPosition(placeable, position);
            FollowStructure(placeable);
        }

        public Action OnYAxisUp() => () =>
        {
            AdjustPosition(0f, 0.1f, 0f);
        };

        public Action OnYAxisDown() => () =>
        {
            AdjustPosition(0f, -0.1f, 0f);
        };

        public Action OnXAxisUp() => () =>
        {
            AdjustPosition(0.1f, 0f, 0f);
        };


        public Action OnXAxisDown() => () =>
        {
            AdjustPosition(-0.1f, 0f, 0f);
        };

        public Action OnZAxisUp() => () =>
        {
            AdjustPosition(0f, 0f, 0.1f);
        };

        public Action OnZAxisDown() => () =>
        {
            AdjustPosition(0f, 0f, -0.1f);
        };

        public Action OnZAxisReset() => () =>
        {
            var structure = GetStructure();
            if (structure == null)
                return;

            var placeable = Property.GetPlaceableByPropertyId(structure.Id);
            var location = GetLocation(placeable);
            var position = GetPosition(placeable);
            var z = GetGroundHeight(location);

            if (z == -6f)
                return;

            position.Z = z;
            ObjectPlugin.SetPosition(placeable, position);
            FollowStructure(placeable);
        };
    }
}
