using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Feature.DialogDefinition;
using SWLOR.Game.Server.Service.CityAffairsService;
using SWLOR.Game.Server.Service.CityStoreService;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.EdictService;
using SWLOR.Game.Server.Service.FarmingService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.LivestockService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.Game.Server.Service.TravelerService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Service
{
    public static class Property
    {
        private const string LastDescribedPropertyVariable = "PROPERTY_LAST_DESCRIBED";

        private static readonly Dictionary<StructureType, StructureAttribute> _activeStructures = new();
        private static readonly Dictionary<PropertyType, PropertyTypeAttribute> _propertyTypes = new();
        private static readonly Dictionary<PropertyLayoutType, PropertyLayout> _activeLayouts = new();
        private static readonly Dictionary<PropertyType, List<PropertyLayoutType>> _layoutsByPropertyType = new();
        private static readonly Dictionary<PropertyLayoutType, Vector4> _entrancesByLayout = new();
        private static readonly Dictionary<PropertyPermissionType, PropertyPermissionAttribute> _activePermissions = new();

        private static readonly Dictionary<string, uint> _instanceTemplates = new();
        private static readonly Dictionary<string, PropertyInstance> _propertyInstances = new();
        private static readonly Dictionary<string, PropertyLoadState> _propertyLoadStates = new();
        private static readonly Dictionary<string, string> _propertyLoadFailures = new();
        private static readonly Dictionary<string, HashSet<string>> _propertyLoadWaiters = new();
        private static readonly HashSet<string> _completedInstanceSpawnActions = new();
        private static readonly Dictionary<PropertyType, List<PropertyPermissionType>> _permissionsByPropertyType = new();

        private static readonly Dictionary<string, uint> _structurePropertyIdToPlaceable = new();
        private static readonly Dictionary<StructureType, Dictionary<StructureChangeType, Action<WorldProperty, uint>>> _structureChangedActions = StructureChangedAction.BuildSpawnActions();
        private static readonly ApplicationSettings _appSettings = ApplicationSettings.Get();
        private static readonly List<PropertyLoadJob> _propertyLoadJobs = new();
        private static readonly List<string> _pendingStartupWorldPropertyIds = new();
        private static readonly HashSet<string> _startupPropertyLoadIds = new();
        private static readonly HashSet<string> _completedStartupPropertyLoadIds = new();
        private static readonly HashSet<string> _failedStartupPropertyLoadIds = new();
        private static bool _propertyLoadProcessorScheduled;
        private static int _lastStartupPropertyLoadProgressLoaded = -1;
        private static int _lastStartupPropertyLoadProgressRemaining = -1;
        private static int _lastStartupPropertyLoadProgressFailed = -1;

        private static readonly Dictionary<int, int> _citizensRequired = new()
        {
            { 1, 5 }, // Level 1 requires a minimum of 5 citizens
            { 2, 10 }, // Level 2 requires a minimum of 10 citizens
            { 3, 15 }, // Level 3 requires a minimum of 15 citizens
            { 4, 20 }, // Level 4 requires a minimum of 20 citizens
            { 5, 25 }  // Level 5 requires a minimum of 25 citizens
        };

        private static readonly Dictionary<PropertyType, List<StructureType>> _structureTypesByPropertyType = new();
        private const int PropertyBroadcastColor = 5763719;
        private const int PropertyLoadBatchSize = 5;
        private const int PropertyLoadProgressReportInterval = 25;
        private static readonly TimeSpan PropertyLoadBatchDelay = TimeSpan.FromSeconds(0.2d);

        private enum PropertyLoadPriority
        {
            Startup = 0,
            PlayerRequest = 1,
            StaffRequest = 2
        }

        private enum PropertyLoadJobPhase
        {
            CreateArea = 0,
            SpawnStructures = 1
        }

        private sealed class PropertyLoadJob
        {
            public string PropertyId { get; set; }
            public PropertyLoadPriority Priority { get; set; }
            public PropertyLoadJobPhase Phase { get; set; }
            public WorldProperty Property { get; set; }
            public uint Area { get; set; }
            public List<WorldProperty> Structures { get; set; } = new();
            public int StructureIndex { get; set; }
            public int SkippedStructureCount { get; set; }
        }

        private static List<WorldProperty> GetSpawnableStructures(string propertyId, out int skipped)
        {
            var structures = UndefinedStructureRules.SplitDefined(GetPropertyStructures(propertyId), _activeStructures, out var undefined);
            skipped = undefined.Count;
            if (undefined.Count > 0)
                Log.Write(LogGroup.Property, UndefinedStructureRules.DescribeSkipped(propertyId, undefined));

            return structures;
        }

        /// <summary>
        /// Determines the number of hours before the city will be destroyed due to
        /// lack of citizens. This starts at the time of city hall placement for the initial check.
        /// At boot time, if the number of citizens is below the required amount, the player will have 18 hours
        /// to rectify it. Failure to do so will result in the city being lost upon the next server reboot.
        /// Note: Due to the cleanup occurring on server boot, which occurs once every 24 hours,
        ///       it's possible the player will have more time than the value specified here.
        ///       This is expected.
        /// </summary>
        public const int MinimumCitizensGracePeriodHours = 18;

        /// <summary>
        /// Determines the number of days citizens have to register for an election.
        /// </summary>
        public const int ElectionRegistrationDays = ElectionRules.RegistrationDays;

        /// <summary>
        /// Determines the number of days all citizens have to vote for an election.
        /// </summary>
        public const int ElectionVotingDays = ElectionRules.VotingDays;

        internal static void BroadcastPropertyEvent(WorldProperty city, string title, string details, int color = PropertyBroadcastColor)
        {
            CityGazette.RecordPropertyBroadcast(city, title, details);

            var url = _appSettings.PropertyBroadcastWebhookUrl;
            if (string.IsNullOrWhiteSpace(url))
                return;

            var level = city.Upgrades.ContainsKey(PropertyUpgradeType.CityLevel)
                ? city.Upgrades[PropertyUpgradeType.CityLevel]
                : 1;
            var description =
                $"**City**: {SanitizeDiscordText(city.CustomName)}\n" +
                $"**City Level**: {GetCityLevelName(level)} (Lvl. {level})\n\n" +
                SanitizeDiscordText(details);

            try
            {
                var enqueued = BackgroundJob.EnqueueDiscordWebhook(
                        url,
                        "SWLOR Property Broadcast",
                        description,
                        color,
                        SanitizeDiscordText(title))
                    .ConfigureAwait(false)
                    .GetAwaiter()
                    .GetResult();

                if (!enqueued)
                {
                    Log.Write(LogGroup.Error, $"Failed to queue property broadcast '{title}' for city '{city.CustomName}' ({city.Id}).");
                }
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Failed to queue property broadcast '{title}' for city '{city.CustomName}' ({city.Id}): {ex}");
            }
        }

        private static string FormatUtcDate(DateTime date)
        {
            return date.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        }

        public static string SanitizeDiscordText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            return text
                .Replace("@everyone", "(at)everyone")
                .Replace("@here", "(at)here")
                .Replace("@", "(at)")
                .Replace("`", "'");
        }

        public static void BroadcastCityUpkeepPaid(WorldProperty city)
        {
            // An Edict that resumed because of the payment adds its part-week to what the city owes next.
            var resumedEdictsText = city.Upkeep > 0
                ? $"**Owed For Resumed Edicts**: {city.Upkeep:N0} cr\n"
                : string.Empty;

            BroadcastPropertyEvent(
                city,
                "City Upkeep Paid",
                $"The outstanding city upkeep has been paid.\n" +
                resumedEdictsText +
                $"**Next Upkeep Check**: {FormatUtcDate(city.Dates[PropertyDateType.Upkeep])}");
        }

        /// <summary>
        /// When the module loads, cache all relevant data into memory.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public static void CacheData()
        {
            CachePropertyTypes();
            CachePropertyLayoutTypes();
            CachePermissions();
            CacheStructures();
            CacheInstanceTemplates();
            CacheStructuresByPropertyType();
        }

        /// <summary>
        /// When the module loads, clean up any deleted data, refreshes permissions and then load properties.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void OnModuleLoad()
        {
            RefreshPermissions();
            ProcessCities();
            CityProjects.ProcessAtServerStart();
            CleanUpData();
            LoadProperties();
        }

        private static void CachePropertyTypes()
        {
            var propertyTypes = Enum.GetValues(typeof(PropertyType)).Cast<PropertyType>();
            foreach (var type in propertyTypes)
            {
                var detail = type.GetAttribute<PropertyType, PropertyTypeAttribute>();
                _propertyTypes[type] = detail;
            }
        }

        private static void CachePropertyLayoutTypes()
        {
            var types = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IPropertyLayoutListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);

            foreach (var type in types)
            {
                var instance = (IPropertyLayoutListDefinition)Activator.CreateInstance(type);
                var layouts = instance.Build();

                foreach (var (layoutType, layout) in layouts)
                {
                    _activeLayouts[layoutType] = layout;

                    if (!_layoutsByPropertyType.ContainsKey(layout.PropertyType))
                        _layoutsByPropertyType[layout.PropertyType] = new List<PropertyLayoutType>();

                    _layoutsByPropertyType[layout.PropertyType].Add(layoutType);
                    _entrancesByLayout[layoutType] = GetEntrancePosition(layout.AreaInstanceResref);
                }
            }

            Console.WriteLine($"Loaded {_activeLayouts.Count} property layouts.");
        }

        private static void CachePermissions()
        {
            var permissionTypes = Enum.GetValues(typeof(PropertyPermissionType)).Cast<PropertyPermissionType>();
            foreach (var type in permissionTypes)
            {
                var permission = type.GetAttribute<PropertyPermissionType, PropertyPermissionAttribute>();

                if (permission.IsActive)
                {
                    _activePermissions[type] = permission;
                }
            }

            // Assign the list of permissions associated with each property type.
            _permissionsByPropertyType[PropertyType.Apartment] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ExtendLease,
                PropertyPermissionType.CancelLease,
                PropertyPermissionType.EnterProperty,
                PropertyPermissionType.ChangeDescription,
                PropertyPermissionType.EditCategories
            };

            _permissionsByPropertyType[PropertyType.CityHall] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription
            };

            _permissionsByPropertyType[PropertyType.Starship] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.EnterProperty,
                PropertyPermissionType.ChangeDescription,
                PropertyPermissionType.EditCategories,
                PropertyPermissionType.PilotShip,
                PropertyPermissionType.CrewStation,
                PropertyPermissionType.Dock,
                PropertyPermissionType.RefitShip
            };

            _permissionsByPropertyType[PropertyType.City] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.EnterProperty,
                PropertyPermissionType.ChangeDescription,
                PropertyPermissionType.TendGardens,
                PropertyPermissionType.EditTaxes,
                PropertyPermissionType.AccessTreasury,
                PropertyPermissionType.ManageUpgrades,
                PropertyPermissionType.ManageUpkeep,
                PropertyPermissionType.ManageEdicts,
                PropertyPermissionType.HandleCityAffairs
            };

            _permissionsByPropertyType[PropertyType.Category] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.AccessStorage
            };

            _permissionsByPropertyType[PropertyType.Bank] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription,
                PropertyPermissionType.EditCategories,
            };

            _permissionsByPropertyType[PropertyType.MedicalCenter] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription,
            };

            _permissionsByPropertyType[PropertyType.Starport] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription,
            };

            _permissionsByPropertyType[PropertyType.Cantina] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription,
            };

            _permissionsByPropertyType[PropertyType.House] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription,
                PropertyPermissionType.EnterProperty,
                PropertyPermissionType.EditCategories,
                PropertyPermissionType.TendGardens,
            };

            _permissionsByPropertyType[PropertyType.Lab] = new List<PropertyPermissionType>
            {
                PropertyPermissionType.EditStructures,
                PropertyPermissionType.RetrieveStructures,
                PropertyPermissionType.RenameProperty,
                PropertyPermissionType.ChangeDescription,
                PropertyPermissionType.EnterProperty,
                PropertyPermissionType.ManageIncubators
            };
        }

        /// <summary>
        /// When the module loads, read all structure types and store them into the cache.
        /// </summary>
        private static void CacheStructures()
        {
            var structureTypes = Enum.GetValues(typeof(StructureType)).Cast<StructureType>();
            foreach (var structure in structureTypes)
            {
                var detail = structure.GetAttribute<StructureType, StructureAttribute>();

                if (detail.IsActive)
                {
                    _activeStructures[structure] = detail;
                }
            }
        }

        /// <summary>
        /// When the module loads, iterate over all areas and cache any that are instance templates.
        /// </summary>
        private static void CacheInstanceTemplates()
        {
            var templateResrefs = _activeLayouts
                .Select(x => x.Value.AreaInstanceResref)
                .ToList();

            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                var resref = GetResRef(area);
                if (templateResrefs.Contains(resref))
                    _instanceTemplates[resref] = area;
            }
        }

        /// <summary>
        /// When the module loads, link structures back to their property types.
        /// </summary>
        private static void CacheStructuresByPropertyType()
        {
            foreach (var (structureType, detail) in _activeStructures)
            {
                if (detail.LayoutType == PropertyLayoutType.Invalid)
                    continue;

                var layout = GetLayoutByType(detail.LayoutType);
                if (!_structureTypesByPropertyType.ContainsKey(layout.PropertyType))
                    _structureTypesByPropertyType[layout.PropertyType] = new List<StructureType>();

                _structureTypesByPropertyType[layout.PropertyType].Add(structureType);
            }
        }

        /// <summary>
        /// Iterates over all areas to find the matching instance assigned to the specified resref.
        /// Then, the entrance waypoint is located and its coordinates are stored into cache.
        /// </summary>
        /// <param name="areaResref">The resref of the area to look for</param>
        /// <returns>X, Y, and Z coordinates of the entrance location</returns>
        private static Vector4 GetEntrancePosition(string areaResref)
        {
            var area = Area.GetAreaByResref(areaResref);

            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                if (GetTag(obj) != "PROPERTY_ENTRANCE") continue;

                var position = GetPosition(obj);
                return new Vector4(position, GetFacing(obj));
            }

            return new Vector4();
        }

        /// <summary>
        /// Assigns a property Id as a local variable to a specific object.
        /// </summary>
        /// <param name="obj">The object to assign</param>
        /// <param name="propertyId">The property Id to assign.</param>
        public static void AssignPropertyId(uint obj, string propertyId)
        {
            SetLocalString(obj, "PROPERTY_ID", propertyId);
        }

        /// <summary>
        /// Retrieves the assigned property Id assigned to a specific object.
        /// Returns an empty string if not found.
        /// </summary>
        /// <param name="obj">The object to check.</param>
        /// <returns>The property Id or an empty string if not found.</returns>
        public static string GetPropertyId(uint obj)
        {
            return GetLocalString(obj, "PROPERTY_ID");
        }

        /// <summary>
        /// The id of the city an area belongs to: the city's own land (a planet area or a station deck), or the interior of a building
        /// or house in it. Walks the instance, building, and city chain. An area outside any city, such as an apartment or a ship,
        /// gives an empty string.
        /// </summary>
        /// <param name="area">The area to look up.</param>
        public static string GetCityIdForArea(uint area)
        {
            if (!GetIsObjectValid(area))
                return string.Empty;

            return GetCityIdForProperty(GetPropertyId(area));
        }

        /// <summary>
        /// The id of the city a property belongs to: the city itself, a building or structure standing on its land, or the interior of a
        /// building or house in it. Walks the interior, building, and city chain. A property outside any city, such as an apartment or a
        /// ship, gives an empty string.
        /// </summary>
        /// <param name="propertyId">The property id.</param>
        public static string GetCityIdForProperty(string propertyId)
        {
            return PropertyHierarchyRules.FindCityId(propertyId, DB.Get<WorldProperty>);
        }

        /// <summary>
        /// Registers an area instance to a given property Id.
        /// </summary>
        /// <param name="propertyId">The property Id</param>
        /// <param name="instance">The area instance to register</param>
        public static void RegisterInstance(string propertyId, uint instance, PropertyLayoutType layoutType)
        {
            AssignPropertyId(instance, propertyId);
            _propertyInstances[propertyId] = new PropertyInstance(instance, layoutType);
        }

        /// <summary>
        /// Retrieves the current load state for an instanced property.
        /// </summary>
        /// <param name="propertyId">The property Id to check.</param>
        /// <returns>The current property load state.</returns>
        public static PropertyLoadState GetPropertyLoadState(string propertyId)
        {
            if (string.IsNullOrWhiteSpace(propertyId))
                return PropertyLoadState.Failed;

            if (_propertyLoadStates.TryGetValue(propertyId, out var state))
            {
                if (state != PropertyLoadState.Loaded)
                    return state;

                if (_propertyInstances.TryGetValue(propertyId, out var registeredInstance) &&
                    GetIsObjectValid(registeredInstance.Area))
                    return state;

                var dbProperty = DB.Get<WorldProperty>(propertyId);
                if (dbProperty == null)
                {
                    _propertyInstances.Remove(propertyId);
                    _completedInstanceSpawnActions.Remove(propertyId);
                    SetPropertyLoadState(propertyId, PropertyLoadState.Failed);
                    _propertyLoadFailures[propertyId] = "Property does not exist in the database.";
                    return PropertyLoadState.Failed;
                }

                if (_propertyTypes[dbProperty.PropertyType].SpawnType == PropertySpawnType.Instance)
                {
                    _propertyInstances.Remove(propertyId);
                    _completedInstanceSpawnActions.Remove(propertyId);
                    SetPropertyLoadState(propertyId, PropertyLoadState.Unloaded);
                    return PropertyLoadState.Unloaded;
                }

                return state;
            }

            if (_propertyInstances.TryGetValue(propertyId, out var existingInstance))
            {
                if (GetIsObjectValid(existingInstance.Area))
                    return PropertyLoadState.Loaded;

                _propertyInstances.Remove(propertyId);
                _completedInstanceSpawnActions.Remove(propertyId);
                return PropertyLoadState.Unloaded;
            }

            var property = DB.Get<WorldProperty>(propertyId);
            if (property == null)
                return PropertyLoadState.Failed;

            var detail = _propertyTypes[property.PropertyType];
            return detail.SpawnType == PropertySpawnType.Instance
                ? PropertyLoadState.Unloaded
                : PropertyLoadState.Loaded;
        }

        /// <summary>
        /// Retrieves the last failure associated with a property load.
        /// </summary>
        /// <param name="propertyId">The property Id to check.</param>
        /// <returns>The failure message or an empty string.</returns>
        public static string GetPropertyLoadFailure(string propertyId)
        {
            return _propertyLoadFailures.TryGetValue(propertyId, out var failure)
                ? failure
                : string.Empty;
        }

        /// <summary>
        /// Retrieves runtime load diagnostics for all instanced properties.
        /// </summary>
        /// <returns>A list of property load diagnostics.</returns>
        public static List<PropertyLoadDiagnostic> GetPropertyLoadDiagnostics()
        {
            var instanceTypes = _propertyTypes
                .Where(x => x.Value.SpawnType == PropertySpawnType.Instance)
                .Select(x => (int)x.Key)
                .ToList();
            var query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), instanceTypes);
            var count = (int)DB.SearchCount(query);
            var properties = DB.Search(query.AddPaging(count, 0));
            var diagnostics = new List<PropertyLoadDiagnostic>();

            foreach (var property in properties)
            {
                var detail = _propertyTypes[property.PropertyType];
                var job = _propertyLoadJobs.FirstOrDefault(x => x.PropertyId == property.Id);
                var state = GetPropertyLoadState(property.Id);
                // Saved children whose type this build does not define are never spawned, so they are counted apart.
                int expectedChildCount;
                int skippedChildCount;
                if (job?.Structures.Count > 0)
                {
                    expectedChildCount = job.Structures.Count;
                    skippedChildCount = job.SkippedStructureCount;
                }
                else
                {
                    expectedChildCount = UndefinedStructureRules.SplitDefined(
                        GetPropertyStructures(property.Id), _activeStructures, out var undefinedChildren).Count;
                    skippedChildCount = undefinedChildren.Count;
                }

                var spawnedChildCount = job != null
                    ? job.StructureIndex
                    : state == PropertyLoadState.Loaded
                        ? expectedChildCount
                        : 0;
                var isLoadedAreaValid = _propertyInstances.TryGetValue(property.Id, out var instance) &&
                                        GetIsObjectValid(instance.Area);
                diagnostics.Add(new PropertyLoadDiagnostic
                {
                    PropertyId = property.Id,
                    Name = property.CustomName,
                    OwnerPlayerId = property.OwnerPlayerId,
                    PropertyType = property.PropertyType,
                    LoadType = detail.LoadType,
                    State = state,
                    QueuePriority = job?.Priority.ToString() ?? string.Empty,
                    SpawnedChildCount = spawnedChildCount,
                    ExpectedChildCount = expectedChildCount,
                    SkippedChildCount = skippedChildCount,
                    IsLoadedAreaValid = isLoadedAreaValid,
                    LastPhase = job?.Phase.ToString() ?? state.ToString(),
                    Failure = GetPropertyLoadFailure(property.Id),
                    WaiterCount = _propertyLoadWaiters.TryGetValue(property.Id, out var waiters) ? waiters.Count : 0,
                    IsQueued = job != null
                });
            }

            return diagnostics
                .OrderBy(x => GetDiagnosticSortOrder(x.State))
                .ThenBy(x => x.PropertyType.ToString())
                .ThenBy(x => x.Name)
                .ToList();
        }

        private static int GetDiagnosticSortOrder(PropertyLoadState state)
        {
            return state switch
            {
                PropertyLoadState.Failed => 0,
                PropertyLoadState.Loading => 1,
                PropertyLoadState.Queued => 2,
                PropertyLoadState.Unloaded => 3,
                PropertyLoadState.Loaded => 4,
                _ => 5
            };
        }

        /// <summary>
        /// Retrieves a loaded property instance without throwing if it is not ready.
        /// </summary>
        /// <param name="propertyId">The property Id to retrieve.</param>
        /// <param name="instance">The loaded property instance.</param>
        /// <returns>true if the instance is fully loaded; otherwise false.</returns>
        public static bool TryGetLoadedInstance(string propertyId, out PropertyInstance instance)
        {
            instance = null;

            if (GetPropertyLoadState(propertyId) != PropertyLoadState.Loaded)
                return false;

            if (!_propertyInstances.TryGetValue(propertyId, out var registeredInstance))
                return false;

            if (!GetIsObjectValid(registeredInstance.Area))
                return false;

            instance = registeredInstance;
            return true;
        }

        /// <summary>
        /// Retrieves all area resrefs used by property instance templates.
        /// </summary>
        /// <returns>A list of area resrefs.</returns>
        public static List<string> GetAllInstanceAreaResrefs()
        {
            var resrefs = new List<string>();
            foreach (var (type, detail) in _propertyTypes)
            {
                if (detail.SpawnType != PropertySpawnType.Instance)
                    continue;

                var layouts = _layoutsByPropertyType.ContainsKey(type)
                    ? _layoutsByPropertyType[type]
                    : new List<PropertyLayoutType>();

                foreach (var layoutType in layouts)
                {
                    var layout = _activeLayouts[layoutType];
                    if (!string.IsNullOrWhiteSpace(layout.AreaInstanceResref) &&
                        !resrefs.Contains(layout.AreaInstanceResref))
                    {
                        resrefs.Add(layout.AreaInstanceResref);
                    }
                }
            }

            // A station's land is an instance too, although the city itself is an area property.
            foreach (var layout in _activeLayouts.Values)
            {
                if (layout.PropertyType == PropertyType.City &&
                    !string.IsNullOrWhiteSpace(layout.AreaInstanceResref) &&
                    !resrefs.Contains(layout.AreaInstanceResref))
                {
                    resrefs.Add(layout.AreaInstanceResref);
                }
            }

            return resrefs;
        }

        private static void SetPropertyLoadState(string propertyId, PropertyLoadState state)
        {
            if (string.IsNullOrWhiteSpace(propertyId))
                return;

            _propertyLoadStates[propertyId] = state;
        }

        private static bool IsPropertyOnDemand(WorldProperty property)
        {
            if (property == null)
                return false;

            var detail = _propertyTypes[property.PropertyType];
            return detail.SpawnType == PropertySpawnType.Instance &&
                   (detail.LoadType == PropertyLoadType.OnDemand ||
                    detail.PublicSetting == PropertyPublicType.Adjustable &&
                    !property.IsPubliclyAccessible);
        }

        private static bool IsPropertyStartupLoaded(WorldProperty property)
        {
            if (property == null)
                return false;

            var detail = _propertyTypes[property.PropertyType];
            return detail.SpawnType == PropertySpawnType.Instance &&
                   detail.LoadType == PropertyLoadType.Startup &&
                   !IsPropertyOnDemand(property);
        }

        private static void AddPropertyLoadWaiter(uint player, string propertyId)
        {
            if (!GetIsPC(player) || string.IsNullOrWhiteSpace(propertyId))
                return;

            if (!_propertyLoadWaiters.ContainsKey(propertyId))
                _propertyLoadWaiters[propertyId] = new HashSet<string>();

            _propertyLoadWaiters[propertyId].Add(GetObjectUUID(player));
        }

        private static void NotifyPropertyLoadWaiters(string propertyId, bool loaded)
        {
            if (!_propertyLoadWaiters.TryGetValue(propertyId, out var waiterIds) ||
                waiterIds.Count <= 0)
            {
                return;
            }

            var property = DB.Get<WorldProperty>(propertyId);
            var propertyName = property?.CustomName ?? "The property";
            var message = loaded
                ? $"{propertyName} is ready. Please try entering again."
                : $"{propertyName} could not be loaded. Please notify staff.";

            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (!waiterIds.Contains(GetObjectUUID(player)))
                    continue;

                SendMessageToPC(player, message);
            }

            _propertyLoadWaiters.Remove(propertyId);
        }

        public static void NotifyPropertyLoadWaitersForStaff(string propertyId)
        {
            var state = GetPropertyLoadState(propertyId);
            if (state == PropertyLoadState.Loaded ||
                state == PropertyLoadState.Failed)
            {
                NotifyPropertyLoadWaiters(propertyId, state == PropertyLoadState.Loaded);
                return;
            }

            NotifyPropertyLoadWaitersWithoutClearing(
                propertyId,
                "This property is still loading. Please try again shortly.");
        }

        private static void NotifyPropertyLoadWaitersWithoutClearing(string propertyId, string message)
        {
            if (!_propertyLoadWaiters.TryGetValue(propertyId, out var waiterIds) ||
                waiterIds.Count <= 0)
            {
                return;
            }

            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (!waiterIds.Contains(GetObjectUUID(player)))
                    continue;

                SendMessageToPC(player, message);
            }
        }

        private static void SendPropertyLoadingMessage(uint player)
        {
            SendMessageToPC(player, "This property is still loading. Please try again shortly.");
        }

        private static void SendPropertyLoadFailedMessage(uint player)
        {
            SendMessageToPC(player, "This property could not be loaded. Please notify staff.");
        }

        /// <summary>
        /// Retrieves a usable property instance or starts loading it if it is not ready.
        /// </summary>
        /// <param name="player">The player attempting to enter the property.</param>
        /// <param name="propertyId">The property Id to load.</param>
        /// <param name="instance">The loaded property instance.</param>
        /// <returns>true if the property is ready to enter; otherwise false.</returns>
        public static bool TryResolveEnterableInstance(uint player, string propertyId, out PropertyInstance instance)
        {
            instance = null;

            if (TryGetLoadedInstance(propertyId, out instance))
                return true;

            var state = GetPropertyLoadState(propertyId);
            if (state == PropertyLoadState.Failed)
            {
                SendPropertyLoadFailedMessage(player);
                return false;
            }

            var property = DB.Get<WorldProperty>(propertyId);
            if (property == null)
            {
                SendPropertyLoadFailedMessage(player);
                return false;
            }

            var detail = _propertyTypes[property.PropertyType];
            if (detail.SpawnType != PropertySpawnType.Instance)
            {
                SendPropertyLoadFailedMessage(player);
                return false;
            }

            AddPropertyLoadWaiter(player, propertyId);

            if (state == PropertyLoadState.Unloaded)
            {
                QueuePropertyLoad(propertyId, PropertyLoadPriority.PlayerRequest);
            }
            else if (state == PropertyLoadState.Queued)
            {
                PromotePropertyLoad(propertyId, PropertyLoadPriority.PlayerRequest);
            }

            SendPropertyLoadingMessage(player);
            return false;
        }

        /// <summary>
        /// Queues an unloaded instanced property to load with no player waiting on it, such as the interior of a ship
        /// docked aboard another that may need it later.
        /// </summary>
        /// <param name="propertyId">The property Id to load.</param>
        public static void RequestInstanceLoad(string propertyId)
        {
            if (GetPropertyLoadState(propertyId) == PropertyLoadState.Unloaded)
                QueuePropertyLoad(propertyId, PropertyLoadPriority.PlayerRequest);
        }

        private static bool QueuePropertyLoad(string propertyId, PropertyLoadPriority priority)
        {
            if (string.IsNullOrWhiteSpace(propertyId))
                return false;

            var property = DB.Get<WorldProperty>(propertyId);
            if (property == null)
            {
                SetPropertyLoadState(propertyId, PropertyLoadState.Failed);
                _propertyLoadFailures[propertyId] = "Property does not exist in the database.";
                return false;
            }

            var detail = _propertyTypes[property.PropertyType];
            if (detail.SpawnType != PropertySpawnType.Instance)
                return false;

            var state = GetPropertyLoadState(propertyId);
            if (state == PropertyLoadState.Loaded)
                return true;

            if (state == PropertyLoadState.Failed && priority != PropertyLoadPriority.StaffRequest)
                return false;

            TrackStartupPropertyLoadQueued(propertyId, priority);

            var existing = _propertyLoadJobs.FirstOrDefault(x => x.PropertyId == propertyId);
            if (existing != null)
            {
                if (priority > existing.Priority)
                    existing.Priority = priority;

                EnsurePropertyLoadProcessor();
                return true;
            }

            _propertyLoadFailures.Remove(propertyId);
            _failedStartupPropertyLoadIds.Remove(propertyId);
            SetPropertyLoadState(propertyId, PropertyLoadState.Queued);
            _propertyLoadJobs.Add(new PropertyLoadJob
            {
                PropertyId = propertyId,
                Priority = priority
            });

            EnsurePropertyLoadProcessor();
            return true;
        }

        private static void PromotePropertyLoad(string propertyId, PropertyLoadPriority priority)
        {
            var job = _propertyLoadJobs.FirstOrDefault(x => x.PropertyId == propertyId);
            if (job != null && priority > job.Priority)
                job.Priority = priority;
        }

        public static bool RetryPropertyLoad(string propertyId)
        {
            var property = DB.Get<WorldProperty>(propertyId);
            if (property == null)
                return false;

            var detail = _propertyTypes[property.PropertyType];
            if (detail.SpawnType != PropertySpawnType.Instance)
                return false;

            var state = GetPropertyLoadState(propertyId);
            if (state == PropertyLoadState.Loaded)
                return QueueExteriorStructuresForInterior(propertyId);

            if (state == PropertyLoadState.Loading)
            {
                return false;
            }

            if (state == PropertyLoadState.Queued)
            {
                PromotePropertyLoad(propertyId, PropertyLoadPriority.StaffRequest);
                EnsurePropertyLoadProcessor();
                return true;
            }

            _propertyLoadFailures.Remove(propertyId);
            SetPropertyLoadState(propertyId, PropertyLoadState.Unloaded);
            return QueuePropertyLoad(propertyId, PropertyLoadPriority.StaffRequest);
        }

        public static bool AbortQueuedPropertyLoad(string propertyId)
        {
            var job = _propertyLoadJobs.FirstOrDefault(x => x.PropertyId == propertyId);
            if (job == null || GetPropertyLoadState(propertyId) == PropertyLoadState.Loading)
                return false;

            _propertyLoadJobs.Remove(job);
            SetPropertyLoadState(propertyId, PropertyLoadState.Failed);
            _propertyLoadFailures[propertyId] = "Load aborted by staff before it started.";
            TrackStartupPropertyLoadFailed(propertyId);
            NotifyPropertyLoadWaiters(propertyId, false);
            LogStartupPropertyLoadProgress();
            return true;
        }

        private static void ResetStartupPropertyLoadProgress()
        {
            _startupPropertyLoadIds.Clear();
            _completedStartupPropertyLoadIds.Clear();
            _failedStartupPropertyLoadIds.Clear();
            _lastStartupPropertyLoadProgressLoaded = -1;
            _lastStartupPropertyLoadProgressRemaining = -1;
            _lastStartupPropertyLoadProgressFailed = -1;
        }

        private static void TrackStartupPropertyLoadQueued(string propertyId, PropertyLoadPriority priority)
        {
            if (priority == PropertyLoadPriority.Startup)
                _startupPropertyLoadIds.Add(propertyId);
        }

        private static void TrackStartupPropertyLoadCompleted(string propertyId)
        {
            if (!_startupPropertyLoadIds.Contains(propertyId))
                return;

            _completedStartupPropertyLoadIds.Add(propertyId);
            _failedStartupPropertyLoadIds.Remove(propertyId);
        }

        private static void TrackStartupPropertyLoadFailed(string propertyId)
        {
            if (!_startupPropertyLoadIds.Contains(propertyId))
                return;

            _failedStartupPropertyLoadIds.Add(propertyId);
            _completedStartupPropertyLoadIds.Remove(propertyId);
        }

        private static void LogStartupPropertyLoadProgress(bool force = false)
        {
            var total = _startupPropertyLoadIds.Count;
            if (total <= 0)
                return;

            var loaded = _completedStartupPropertyLoadIds.Count;
            var failed = _failedStartupPropertyLoadIds.Count;
            var remaining = Math.Max(total - loaded - failed, 0);
            var isMilestone = loaded == 0 ||
                              remaining == 0 ||
                              failed != _lastStartupPropertyLoadProgressFailed ||
                              loaded % PropertyLoadProgressReportInterval == 0;

            if (!force && !isMilestone)
                return;

            if (loaded == _lastStartupPropertyLoadProgressLoaded &&
                remaining == _lastStartupPropertyLoadProgressRemaining &&
                failed == _lastStartupPropertyLoadProgressFailed)
            {
                return;
            }

            _lastStartupPropertyLoadProgressLoaded = loaded;
            _lastStartupPropertyLoadProgressRemaining = remaining;
            _lastStartupPropertyLoadProgressFailed = failed;

            Log.Write(LogGroup.Property, $"Startup instance property load progress: {loaded} loaded, {remaining} remaining, {failed} failed ({total} total).", true);
        }

        private static void EnsurePropertyLoadProcessor()
        {
            if (_propertyLoadProcessorScheduled)
                return;

            _propertyLoadProcessorScheduled = true;
            Scheduler.Schedule(ProcessPropertyLoadQueue, PropertyLoadBatchDelay);
        }

        private static void ProcessPropertyLoadQueue()
        {
            _propertyLoadProcessorScheduled = false;

            var budget = PropertyLoadBatchSize;
            while (budget > 0)
            {
                if (_propertyLoadJobs.Count > 0)
                {
                    var job = _propertyLoadJobs
                        .OrderByDescending(x => x.Priority)
                        .First();

                    var consumed = ProcessPropertyLoadJob(job, budget);
                    budget -= Math.Max(consumed, 1);
                    continue;
                }

                if (_pendingStartupWorldPropertyIds.Count > 0)
                {
                    var consumed = ProcessStartupWorldProperties(budget);
                    if (consumed <= 0)
                        break;

                    budget -= consumed;
                    continue;
                }

                break;
            }

            if (_propertyLoadJobs.Count > 0 ||
                _pendingStartupWorldPropertyIds.Count > 0)
            {
                EnsurePropertyLoadProcessor();
            }
        }

        private static int ProcessPropertyLoadJob(PropertyLoadJob job, int budget)
        {
            try
            {
                job.Property ??= DB.Get<WorldProperty>(job.PropertyId);
                if (job.Property == null)
                {
                    FailPropertyLoad(job, "Property does not exist in the database.");
                    return 1;
                }

                SetPropertyLoadState(job.PropertyId, PropertyLoadState.Loading);

                if (job.Phase == PropertyLoadJobPhase.CreateArea)
                {
                    var layout = GetLayoutByType(job.Property.Layout);
                    uint targetArea;
                    if (!_propertyInstances.TryGetValue(job.PropertyId, out var instance) ||
                        !GetIsObjectValid(instance.Area))
                    {
                        targetArea = Area.CreateInstance(layout.AreaInstanceResref);
                        if (!GetIsObjectValid(targetArea))
                            throw new InvalidOperationException($"Unable to create property area from resref '{layout.AreaInstanceResref}'.");

                        RegisterInstance(job.Property.Id, targetArea, job.Property.Layout);

                        SetName(targetArea, "{PC} " + job.Property.CustomName);
                    }
                    else
                    {
                        targetArea = instance.Area;
                    }

                    if (!_completedInstanceSpawnActions.Contains(job.PropertyId))
                    {
                        layout.OnSpawnAction?.Invoke(targetArea);
                        _completedInstanceSpawnActions.Add(job.PropertyId);
                    }

                    job.Area = _propertyInstances[job.PropertyId].Area;
                    // Saved structures this build does not define are skipped and logged once; their records stay as saved.
                    job.Structures = GetSpawnableStructures(job.PropertyId, out var skipped);
                    job.SkippedStructureCount = skipped;
                    job.Phase = PropertyLoadJobPhase.SpawnStructures;
                    return Math.Max(budget, 1);
                }

                var consumed = SpawnPropertyStructures(job, budget);
                if (job.StructureIndex >= job.Structures.Count)
                {
                    CompletePropertyLoad(job);
                }

                return consumed;
            }
            catch (Exception ex)
            {
                FailPropertyLoad(job, ex.ToString());
                return 1;
            }
        }

        private static List<WorldProperty> GetPropertyStructures(string parentPropertyId)
        {
            var query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), parentPropertyId, false)
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Structure);
            var count = (int)DB.SearchCount(query);
            return DB.Search(query.AddPaging(count, 0)).ToList();
        }

        private static int SpawnPropertyStructures(PropertyLoadJob job, int budget)
        {
            var consumed = 0;
            while (job.StructureIndex < job.Structures.Count && consumed < budget)
            {
                SpawnIntoWorld(job.Structures[job.StructureIndex], job.Area);
                job.StructureIndex++;
                consumed++;
            }

            return consumed;
        }

        private static void CompletePropertyLoad(PropertyLoadJob job)
        {
            _propertyLoadJobs.Remove(job);
            _propertyLoadFailures.Remove(job.PropertyId);
            SetPropertyLoadState(job.PropertyId, PropertyLoadState.Loaded);
            TrackStartupPropertyLoadCompleted(job.PropertyId);
            QueueExteriorStructuresForInterior(job.PropertyId);
            NotifyPropertyLoadWaiters(job.PropertyId, true);
            LogStartupPropertyLoadProgress();

            Log.Write(LogGroup.Property, $"Property '{job.Property.CustomName}' ({job.PropertyId}) loaded on {job.Priority} queue.");
        }

        private static bool QueueExteriorStructuresForInterior(string interiorPropertyId)
        {
            var interior = DB.Get<WorldProperty>(interiorPropertyId);
            if (interior == null ||
                string.IsNullOrWhiteSpace(interior.ParentPropertyId))
            {
                return false;
            }

            var structure = DB.Get<WorldProperty>(interior.ParentPropertyId);
            if (structure == null ||
                structure.PropertyType != PropertyType.Structure ||
                !structure.ChildPropertyIds.ContainsKey(PropertyChildType.Interior) ||
                !structure.ChildPropertyIds[PropertyChildType.Interior].Contains(interiorPropertyId))
            {
                return false;
            }

            var parent = DB.Get<WorldProperty>(structure.ParentPropertyId);
            if (parent == null)
                return false;

            var parentDetail = _propertyTypes[parent.PropertyType];
            if (parentDetail.SpawnType == PropertySpawnType.Instance)
                return false;

            QueueStartupWorldProperty(structure);
            return true;
        }

        private static void FailPropertyLoad(PropertyLoadJob job, string failure)
        {
            _propertyLoadJobs.Remove(job);
            SetPropertyLoadState(job.PropertyId, PropertyLoadState.Failed);
            var property = job.Property ?? DB.Get<WorldProperty>(job.PropertyId);
            var structureId = job.Phase == PropertyLoadJobPhase.SpawnStructures &&
                              job.Structures != null &&
                              job.StructureIndex >= 0 &&
                              job.StructureIndex < job.Structures.Count
                ? job.Structures[job.StructureIndex].Id
                : string.Empty;
            var failureDetail =
                $"PropertyId: {job.PropertyId}; " +
                $"Type: {property?.PropertyType.ToString() ?? "Unknown"}; " +
                $"Layout: {property?.Layout.ToString() ?? "Unknown"}; " +
                $"Phase: {job.Phase}; " +
                $"StructureId: {structureId}; " +
                $"Error: {failure}";
            _propertyLoadFailures[job.PropertyId] = failureDetail;
            TrackStartupPropertyLoadFailed(job.PropertyId);
            NotifyPropertyLoadWaiters(job.PropertyId, false);
            LogStartupPropertyLoadProgress();

            Log.Write(LogGroup.Error, $"Property failed to load. {failureDetail}");
        }

        private static void QueueStartupWorldProperty(WorldProperty property)
        {
            if (property == null)
                return;

            if (!_pendingStartupWorldPropertyIds.Contains(property.Id))
                _pendingStartupWorldPropertyIds.Add(property.Id);

            EnsurePropertyLoadProcessor();
        }

        private static int ProcessStartupWorldProperties(int budget)
        {
            var consumed = 0;
            var scanned = 0;

            while (_pendingStartupWorldPropertyIds.Count > 0 &&
                   consumed < budget &&
                   scanned < _pendingStartupWorldPropertyIds.Count)
            {
                var propertyId = _pendingStartupWorldPropertyIds[0];
                var property = DB.Get<WorldProperty>(propertyId);
                if (property == null)
                {
                    _pendingStartupWorldPropertyIds.RemoveAt(0);
                    consumed++;
                    continue;
                }

                bool resolved;
                bool dependencyFailed;
                uint area;
                try
                {
                    resolved = TryResolveWorldStructureArea(property, out area, out dependencyFailed);
                }
                catch (Exception ex)
                {
                    _pendingStartupWorldPropertyIds.RemoveAt(0);
                    Log.Write(LogGroup.Error, $"World structure '{property.CustomName}' ({property.Id}) failed while resolving dependencies: {ex}");
                    consumed++;
                    continue;
                }

                if (!resolved)
                {
                    if (dependencyFailed)
                    {
                        _pendingStartupWorldPropertyIds.RemoveAt(0);
                        Log.Write(LogGroup.Error, $"World structure '{property.CustomName}' ({property.Id}) was not spawned because one of its property dependencies failed to load.");
                        consumed++;
                        continue;
                    }

                    _pendingStartupWorldPropertyIds.RemoveAt(0);
                    _pendingStartupWorldPropertyIds.Add(propertyId);
                    scanned++;
                    continue;
                }

                try
                {
                    SpawnIntoWorld(property, area);
                }
                catch (Exception ex)
                {
                    Log.Write(LogGroup.Error, $"World structure '{property.CustomName}' ({property.Id}) failed to spawn: {ex}");
                }

                _pendingStartupWorldPropertyIds.RemoveAt(0);
                consumed++;
            }

            return consumed;
        }

        private static bool TryResolveWorldStructureArea(WorldProperty property, out uint area, out bool dependencyFailed)
        {
            area = OBJECT_INVALID;
            dependencyFailed = false;

            var parent = DB.Get<WorldProperty>(property.ParentPropertyId);
            if (parent == null)
            {
                dependencyFailed = true;
                return false;
            }

            var parentDetail = _propertyTypes[parent.PropertyType];
            if (Station.IsStation(parent))
            {
                if (GetPropertyLoadState(parent.Id) == PropertyLoadState.Failed)
                {
                    dependencyFailed = true;
                    return false;
                }

                if (!TryGetLoadedInstance(parent.Id, out var deck))
                    return false;

                area = deck.Area;
            }
            else if (parentDetail.SpawnType == PropertySpawnType.Instance)
            {
                var state = GetPropertyLoadState(parent.Id);
                if (state == PropertyLoadState.Failed)
                {
                    dependencyFailed = true;
                    return false;
                }

                if (state == PropertyLoadState.Unloaded)
                    QueuePropertyLoad(parent.Id, PropertyLoadPriority.Startup);

                if (!TryGetLoadedInstance(parent.Id, out var instance))
                    return false;

                area = instance.Area;
            }
            else
            {
                area = Area.GetAreaByResref(parent.ParentPropertyId);
                if (!GetIsObjectValid(area))
                {
                    dependencyFailed = true;
                    return false;
                }
            }

            if (!property.ChildPropertyIds.ContainsKey(PropertyChildType.Interior))
                return true;

            var interiorId = property.ChildPropertyIds[PropertyChildType.Interior].SingleOrDefault();
            if (string.IsNullOrWhiteSpace(interiorId))
                return true;

            var interior = DB.Get<WorldProperty>(interiorId);
            if (interior == null)
            {
                dependencyFailed = true;
                return false;
            }

            var interiorDetail = _propertyTypes[interior.PropertyType];
            if (interiorDetail.SpawnType != PropertySpawnType.Instance)
                return true;

            var interiorState = GetPropertyLoadState(interiorId);
            if (interiorState == PropertyLoadState.Failed)
            {
                dependencyFailed = true;
                return false;
            }

            if (interiorState == PropertyLoadState.Unloaded && !IsPropertyOnDemand(interior))
                QueuePropertyLoad(interiorId, PropertyLoadPriority.Startup);

            return IsPropertyOnDemand(interior) ||
                   TryGetLoadedInstance(interiorId, out _);
        }

        /// <summary>
        /// When the module loads, remove all data marked for deletion and any properties with expired leases.
        /// </summary>
        private static void CleanUpData()
        {
            var now = DateTime.UtcNow;

            // Mark any properties with expired leases as queued for deletion. They will be picked up on the last
            // step of this method.
            var propertyTypesWithLeases = new[]
            {
                (int)PropertyType.Apartment,
            };
            var query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), propertyTypesWithLeases);
            var queryCount = (int)DB.SearchCount(query);
            var properties = DB.Search(query.AddPaging(queryCount, 0));

            foreach (var property in properties)
            {
                var lease = property.Dates[PropertyDateType.Lease];
                if (lease <= now)
                {
                    Log.Write(LogGroup.Property, $"Property '{property.CustomName}' has an expired lease. Expired on: {lease.ToString("G")}");

                    property.IsQueuedForDeletion = true;
                    DB.Set(property);
                }
            }

            // Remove any properties queued for deletion.
            query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.IsQueuedForDeletion), true);
            queryCount = (int)DB.SearchCount(query);
            properties = DB.Search(query.AddPaging(queryCount, 0));

            foreach (var property in properties)
            {
                Log.Write(LogGroup.Property, $"Property '{property.CustomName}' scheduled for deletion. Peforming delete now.");

                // A failed delete stays queued for the next boot and must not stop the remaining properties from loading.
                try
                {
                    DeleteProperty(property);
                }
                catch (Exception ex)
                {
                    Log.Write(LogGroup.Error, $"Failed to delete property '{property.CustomName}' ({property.Id}): {ex}");
                }
            }

            // Starship properties should have their current location wiped on every boot.
            // This ensures the player's ship doesn't get lost in space when they're thrown out of an instance.
            var starshipQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Starship);
            var starshipCount = (int)DB.SearchCount(starshipQuery);
            var starshipProperties = DB.Search(starshipQuery.AddPaging(starshipCount, 0));

            foreach (var property in starshipProperties)
            {
                if (property.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
                {
                    property.Positions.Remove(PropertyLocationType.CurrentPosition);
                }

                // A ship whose owner lost the right to use its Starport, and whose 7-day departure pass ran out, leaves it.
                StarportDeparture.ReturnStrandedShip(property);

                ReturnStarshipToSafeDock(property);

                DB.Set(property);
            }
        }

        /// <summary>
        /// Starships left in a ship-only location, at a player starport that no longer exists (probably destroyed
        /// by the previous cleanup) or is being retrieved, or without a dock return to the regular starport of the
        /// planet they are at, or to the last regular starport they docked at when it is in the same system.
        /// The caller saves the property.
        /// </summary>
        /// <param name="property">The starship property to update.</param>
        /// <param name="retrievedStarportId">A player starport interior being retrieved. Ships docked there return even though it still exists.</param>
        /// <param name="fallbackAreaResref">An area whose planet's starport receives the ship if it has no usable safe dock, such as the retrieved starport's city.</param>
        /// <returns>What happened to the starship's dock.</returns>
        public static StarshipDockReturnResult ReturnStarshipToSafeDock(WorldProperty property, string retrievedStarportId = "", string fallbackAreaResref = "")
        {
            static bool IsShipOnlyArea(string areaResref) =>
                StarshipDockReturn.IsShipOnlyArea(Area.GetAreaByResref(areaResref));

            if (StarshipDockReturn.RepairSafeDock(property.Positions, IsShipOnlyArea, GetPlanetStarport))
            {
                Log.Write(LogGroup.Property, $"Starship '{property.CustomName}' ({property.Id}) had a ship-only location recorded as its last NPC dock. It has been replaced with the planet's starport at '{property.Positions[PropertyLocationType.LastNPCDockPosition].AreaResref}'.");
            }

            property.Positions.TryGetValue(PropertyLocationType.DockPosition, out var previousDock);
            var result = StarshipDockReturn.ReturnToSafeDock(
                property.Positions,
                IsShipOnlyArea,
                starportId => starportId != retrievedStarportId && DB.Exists<WorldProperty>(starportId),
                GetPlanetStarport,
                fallbackAreaResref,
                GetOrbitStarport);

            var destination = property.Positions.TryGetValue(PropertyLocationType.DockPosition, out var dock)
                ? dock.AreaResref
                : string.Empty;
            switch (result)
            {
                case StarshipDockReturnResult.ReturnedFromShipOnlyLocation:
                    Log.Write(LogGroup.Property, $"Starship '{property.CustomName}' ({property.Id}) was docked at the ship-only location '{previousDock?.AreaResref}'. It has been returned to the NPC starport at '{destination}'.");
                    break;
                case StarshipDockReturnResult.ReturnedFromMissingStarport:
                    Log.Write(LogGroup.Property, previousDock?.InstancePropertyId == retrievedStarportId
                        ? $"Starship '{property.CustomName}' ({property.Id}) was docked at the retrieved player starport ({retrievedStarportId}). It has been relocated to the NPC starport at '{destination}'."
                        : $"Starship '{property.CustomName}' ({property.Id}) was docked at a non-existent player starport. It has been relocated to the NPC starport at '{destination}'.");
                    break;
                case StarshipDockReturnResult.RestoredMissingDock:
                    Log.Write(LogGroup.Property, $"Starship '{property.CustomName}' ({property.Id}) had no dock position. It has been placed at the NPC starport at '{destination}'.");
                    break;
                case StarshipDockReturnResult.ReturnedToPlanetStarport:
                    Log.Write(LogGroup.Property, $"Starship '{property.CustomName}' ({property.Id}) had to leave '{previousDock?.AreaResref}{previousDock?.InstancePropertyId}' without a last NPC dock position. It has been returned to the planet's starport at '{destination}'.");
                    break;
                case StarshipDockReturnResult.NoSafeDock:
                    Log.Write(LogGroup.Error, $"Starship '{property.CustomName}' ({property.Id}) needs to return to its last NPC dock position but none could be found. Dock position: '{previousDock?.AreaResref}{previousDock?.InstancePropertyId}'.");
                    break;
            }

            return result;
        }

        /// <summary>
        /// Retrieves the NPC starport landing and orbit of the planet an area belongs to.
        /// </summary>
        /// <param name="areaResref">The resref of the area.</param>
        /// <returns>The planet's landing and orbit locations, or null if the area has no planet or its waypoints are missing.</returns>
        private static (PropertyLocation Landing, PropertyLocation Orbit)? GetPlanetStarport(string areaResref)
        {
            return GetStarportOfPlanet(Planet.GetPlanetType(Area.GetAreaByResref(areaResref)));
        }

        /// <summary>
        /// Retrieves the NPC starport landing and orbit of the planet a saved orbit belongs to. Planet.GetPlanetType
        /// leaves space areas unresolved, and one orbit area can hold several planets' orbits, so the orbit resolves to
        /// the planet whose orbit waypoint is nearest. A Wild Space system has no planet: it resolves to the home port of
        /// its nearest station anchor, where a ship from a lost station there goes.
        /// </summary>
        /// <param name="orbit">A ship's saved orbit.</param>
        /// <returns>The planet's landing and orbit locations, or null if no planet's orbit is in that area or its waypoints are missing.</returns>
        private static (PropertyLocation Landing, PropertyLocation Orbit)? GetOrbitStarport(PropertyLocation orbit)
        {
            var planetOrbits = Planet.GetAllPlanets()
                .Select(planet => (Planet: planet.Key, Waypoint: GetWaypointByTag(planet.Value.SpaceOrbitWaypointTag)))
                .Where(planet => GetIsObjectValid(planet.Waypoint))
                .Select(planet => (planet.Planet, ToPropertyLocation(planet.Waypoint)));

            var stationHomes = StationTuning.Anchors
                .Select(anchor => (anchor.HomePlanet, new PropertyLocation { AreaResref = anchor.AreaResref, X = anchor.X, Y = anchor.Y }));

            return GetStarportOfPlanet(StarshipDockReturn.FindOrbitPlanet(orbit, planetOrbits, stationHomes));
        }

        private static (PropertyLocation Landing, PropertyLocation Orbit)? GetStarportOfPlanet(PlanetType planetType)
        {
            if (planetType == PlanetType.Invalid)
                return null;

            var planet = Planet.GetPlanetByType(planetType);
            var landingWaypoint = GetWaypointByTag(planet.LandingWaypointTag);
            var orbitWaypoint = GetWaypointByTag(planet.SpaceOrbitWaypointTag);
            if (!GetIsObjectValid(landingWaypoint) || !GetIsObjectValid(orbitWaypoint))
                return null;

            return (ToPropertyLocation(landingWaypoint), ToPropertyLocation(orbitWaypoint));
        }

        private static PropertyLocation ToPropertyLocation(uint waypoint)
        {
            var position = GetPosition(waypoint);
            return new PropertyLocation
            {
                AreaResref = GetResRef(GetArea(waypoint)),
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                Orientation = GetFacing(waypoint)
            };
        }

        /// <summary>
        /// Handles the processing of each individual city. The following will occur on each boot:
        /// 1.) Checking for the required number of citizens.
        ///     If this is the first reboot where they're under the requirement, 18 hours will be given to them for correction.
        ///     Otherwise if the timer has expired, the city will be destroyed.
        /// 2.) Processing elections. Moves the election process between stages and calculates votes at the end of the process.
        ///     If a new mayor is elected, the previous mayor's permissions are removed and given to the new one.
        /// </summary>
        private static void ProcessCities()
        {
            var cityQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.City)
                .AddFieldSearch(nameof(WorldProperty.IsQueuedForDeletion), false);
            var queryCount = (int)DB.SearchCount(cityQuery);
            var cities = DB.Search(cityQuery.AddPaging(queryCount, 0));
            var now = DateTime.UtcNow;

            // The travelers move to their hosts for the week first, so a situation drawn below sees who is where.
            Travelers.Rotate(now);

            foreach (var city in cities)
            {
                // Everything below can change what the Industrial Charter does (an election, disrepair, a tax debt, a level), so the
                // holdings of the city's citizens settle first, under the Charter as it stood.
                IndustrialCharter.SettleCity(city);

                ProcessCityCitizenRequirement(now, city);
                if (city.IsQueuedForDeletion)
                {
                    continue;
                }

                ProcessCityElections(now, city);

                // A recall that found nobody using the city queues it for deletion.
                if (city.IsQueuedForDeletion)
                {
                    continue;
                }

                // A week whose citizenship fees a restart interrupted is finished first, once per citizen.
                ProcessCitizenshipFees(city);

                // An Acting Mayor's term that ran out, and a step-down nobody accepted, end here.
                CitySuccession.Process(now, city);

                CityAffairs.Process(now, city);

                if (now < city.Dates[PropertyDateType.Upkeep])
                {
                    Log.Write(LogGroup.Property, $"City '{city.CustomName}' ({city.Id}) upkeep isn't ready yet.");
                    continue;
                }

                // The week's level, upkeep and next check date are saved together, and the citizenship fees are journaled in
                // the same save, so a restart part way through neither bills the week twice nor levels the city up twice.
                var week = city.Dates[PropertyDateType.Upkeep];
                var levelChanged = ProcessCityLevel(city);
                ProcessUpkeep(now, city);

                // Next upkeep check should be 7 days from the previous one.
                city.Dates[PropertyDateType.Upkeep] = week.AddDays(7);
                city.Dates[PropertyDateType.CitizenshipFeesDue] = week;
                DB.Set(city);

                if (levelChanged)
                    OnCityLevelSaved(city);

                ProcessCitizenshipFees(city);
            }
        }

        private static void ProcessCityCitizenRequirement(DateTime now, WorldProperty city)
        {
            var citizenQuery = new DBQuery<Player>()
                .AddFieldSearch(nameof(Player.CitizenPropertyId), city.Id, false)
                .AddFieldSearch(nameof(Player.IsDeleted), false);
            var citizenCount = (int)DB.SearchCount(citizenQuery);
            var citizens = DB.Search(citizenQuery.AddPaging(citizenCount, 0))
                .ToList();

            // City is below the number of citizens required to maintain the city.
            if (citizenCount < _citizensRequired[1])
            {
                if (city.Dates.ContainsKey(PropertyDateType.BelowRequiredCitizens))
                {
                    // The amount of time has elapsed. It's time to delete the city.
                    if (now >= city.Dates[PropertyDateType.BelowRequiredCitizens])
                    {
                        city.IsQueuedForDeletion = true;

                        Log.Write(LogGroup.Property, $"City '{city.CustomName}' in area '{city.ParentPropertyId}' has been queued for deletion because it fell under the required {_citizensRequired[1]} citizens needed to maintain it.");
                        BroadcastPropertyEvent(
                            city,
                            "City Expiration",
                            $"This city has been marked for removal because it remained below the required citizen count.\n" +
                            $"**Citizens Registered**: {citizenCount:N0}\n" +
                            $"**Citizens Required**: {_citizensRequired[1]:N0}",
                            15158332);
                    }
                    else
                    {
                        Log.Write(LogGroup.Property, $"City '{city.CustomName}' in area '{city.ParentPropertyId}' is below the required citizen count but time has not expired. Next check will occur on the next server reboot.");
                        BroadcastPropertyEvent(
                            city,
                            "City Citizen Warning",
                            $"This city is below the required citizen count and may expire on a future restart if the count is not restored.\n" +
                            $"**Citizens Registered**: {citizenCount:N0}\n" +
                            $"**Citizens Required**: {_citizensRequired[1]:N0}\n" +
                            $"**Grace Period Ends**: {FormatUtcDate(city.Dates[PropertyDateType.BelowRequiredCitizens])}",
                            15105570);
                    }
                }
                // This is the first restart where the city is below the required amount.
                else
                {
                    city.Dates[PropertyDateType.BelowRequiredCitizens] = now.AddHours(MinimumCitizensGracePeriodHours);

                    Log.Write(LogGroup.Property, $"City '{city.CustomName}' has fallen below the required {_citizensRequired[1]} citizens required to maintain a city. An expiration has been applied");
                    BroadcastPropertyEvent(
                        city,
                        "City Citizen Warning",
                        $"This city has fallen below the required citizen count.\n" +
                        $"**Citizens Registered**: {citizenCount:N0}\n" +
                        $"**Citizens Required**: {_citizensRequired[1]:N0}\n" +
                        $"**Grace Period Ends**: {FormatUtcDate(city.Dates[PropertyDateType.BelowRequiredCitizens])}",
                        15105570);
                }
            }
            // Otherwise they're at or above the required amount. Ensure the date is removed from the property.
            else
            {
                if (city.Dates.ContainsKey(PropertyDateType.BelowRequiredCitizens))
                {
                    city.Dates.Remove(PropertyDateType.BelowRequiredCitizens);
                }
            }

            DB.Set(city);
        }

        /// <summary>
        /// Moves a city's election through its calendar (Player City Revamp, "Election changes"). A regular election
        /// opens when the quiet period after the previous one ends; registration and voting close on the dates stored
        /// on the election; and a result is decided by <see cref="ElectionRules"/> from the Plan's outcome tables.
        /// Runs at server start, so anything due while the server was down resolves at the next start.
        /// </summary>
        private static void ProcessCityElections(DateTime now, WorldProperty city)
        {
            var incumbentMayorId = city.OwnerPlayerId;

            void TransferPermissions(string winnerPlayerId)
            {
                // A restart after this delete and before the city was saved finds the old mayor's permission already gone.
                var mayorPermissions = DB.Search(new DBQuery<WorldPropertyPermission>()
                        .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), incumbentMayorId, false)
                        .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), city.Id, false))
                    .ToList();

                foreach (var mayorPermission in mayorPermissions)
                    DB.Delete<WorldPropertyPermission>(mayorPermission.Id);

                var winnerPermission = DB.Search(new DBQuery<WorldPropertyPermission>()
                        .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), winnerPlayerId, false)
                        .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), city.Id, false))
                    .SingleOrDefault() ?? new WorldPropertyPermission
                {
                    PlayerId = winnerPlayerId,
                    PropertyId = city.Id
                };

                foreach (var permission in _permissionsByPropertyType[PropertyType.City])
                {
                    winnerPermission.Permissions[permission] = true;
                    winnerPermission.GrantPermissions[permission] = true;
                }

                DB.Set(winnerPermission);

                // Officers and the permissions the old mayor granted end with the old mayor's term.
                CityOfficers.EndAllOnNewMayor(city, winnerPlayerId);

                // The record of promises kept and broken belongs to the mayor who made them.
                city.MayorRecord = new MayorRecord();
            }

            // No reason to process deleted cities. Skip.
            if (city.IsQueuedForDeletion) return;

            Log.Write(LogGroup.Property, $"Election process starting for city {city.CustomName} ({city.Id})");
            var election = FindCurrentElection(now, city);

            // Election hasn't started yet. It's time to start the next regular election.
            if (election == null)
            {
                if (now >= city.Dates[PropertyDateType.ElectionStart])
                {
                    OpenElection(now, city, ElectionKind.Regular, null);
                }

                return;
            }

            // A restart can leave a step-down's snap election open with the step-down still pending.
            CitySuccession.RepairAfterRestart(city, election);

            AdvanceElection(now, city, election, TransferPermissions);
        }

        /// <summary>
        /// The city's open election. A boot that finds an election its result has already been posted for (the server
        /// stopped before the record was removed) removes it, and opens the snap election that result called for if
        /// that was never created.
        /// </summary>
        private static Election FindCurrentElection(DateTime now, WorldProperty city)
        {
            var elections = DB.Search(new DBQuery<Election>()
                    .AddFieldSearch(nameof(Election.PropertyId), city.Id, false))
                .ToList();
            var concluded = city.LastElectionResult;
            var finishedElections = concluded == null
                ? new List<Election>()
                : elections.Where(x => x.Id == concluded.Id).ToList();

            foreach (var finished in finishedElections)
            {
                DB.Delete<Election>(finished.Id);
                elections.Remove(finished);
                Log.Write(LogGroup.Property, $"Removed election '{finished.Id}' for city '{city.CustomName}' ({city.Id}) because its result had already been posted.");
            }

            if (finishedElections.Count > 0 && elections.Count == 0 && concluded.OpenedSnapElection)
            {
                return OpenElection(now, city, ElectionKind.SnapConfidence, GetSnapElectionId(concluded.Id));
            }

            if (finishedElections.Count > 0 && elections.Count == 0 && concluded.OpenedSecondRecall)
            {
                return OpenElection(now, city, ElectionKind.Recall, GetSecondRecallElectionId(concluded.Id));
            }

            return elections
                .OrderByDescending(x => x.RegistrationOpenedUtc)
                .FirstOrDefault();
        }

        /// <summary>
        /// A snap election's id comes from the election that called for it, so opening it twice after a restart
        /// replaces one record instead of creating two.
        /// </summary>
        private static string GetSnapElectionId(string concludedElectionId)
        {
            return $"{concludedElectionId}:snap";
        }

        /// <summary>The second recall's id comes from the empty recall that called for it, for the same reason.</summary>
        private static string GetSecondRecallElectionId(string concludedElectionId)
        {
            return $"{concludedElectionId}:recall";
        }

        /// <summary>
        /// Who counts as the incumbent in this election's result: the sitting mayor, or in a step-down snap election the
        /// interim holder, who becomes mayor wherever the incumbent would stay.
        /// </summary>
        internal static string GetElectionIncumbentId(WorldProperty city, Election election)
        {
            return CitySuccession.GetIncumbentId(city, election.Kind);
        }

        /// <summary>
        /// Opens an election for registration, with its stage dates fixed from now. Saves the election and the city.
        /// </summary>
        internal static Election OpenElection(DateTime now, WorldProperty city, ElectionKind kind, string electionId)
        {
            var registrationCloses = ElectionRules.GetRegistrationCloseUtc(now);
            var election = new Election
            {
                PropertyId = city.Id,
                Stage = ElectionStageType.Registration,
                Kind = kind,
                RegistrationOpenedUtc = now,
                RegistrationClosesUtc = registrationCloses,
                VotingClosesUtc = ElectionRules.GetVotingCloseUtc(registrationCloses)
            };
            if (!string.IsNullOrWhiteSpace(electionId))
                election.Id = electionId;

            DB.Set(election);

            // While an election is open, the city's election date is the day it opened.
            city.Dates[PropertyDateType.ElectionStart] = now;
            DB.Set(city);

            var opening = kind == ElectionKind.SnapConfidence
                ? "A snap mayoral election has opened for candidate registration after citizens voted No on the mayor."
                : kind == ElectionKind.SnapStepDown
                    ? "A snap mayoral election has opened for candidate registration because the mayor stepped down."
                    : kind == ElectionKind.Recall
                        ? "A recall election has opened for candidate registration."
                        : "A new mayoral election has opened for candidate registration.";
            BroadcastPropertyEvent(
                city,
                "City Election Open",
                $"{opening}\n" +
                $"**Registration Closes**: {FormatUtcDate(election.RegistrationClosesUtc)}\n" +
                $"**Voting Closes**: {FormatUtcDate(election.VotingClosesUtc)}");

            return election;
        }

        /// <summary>
        /// Takes an election through every step it is due for, using the dates stored on the election.
        /// </summary>
        private static void AdvanceElection(DateTime now, WorldProperty city, Election election, Action<string> transferPermissions)
        {
            while (true)
            {
                var action = ElectionRules.GetDueAction(election.Stage, now, election.RegistrationClosesUtc, election.VotingClosesUtc);
                var incumbentId = GetElectionIncumbentId(city, election);

                // Registration has closed. The ballot is fixed.
                if (action == ElectionStageAction.CloseRegistration)
                {
                    ElectionBallot.RemoveDepartedCandidates(election);
                    var registration = ElectionRules.GetRegistrationResult(election.CandidatePlayerIds.Count);

                    // Nobody ran. There is no vote and the incumbent stays.
                    if (registration == ElectionRegistrationResult.NoCandidates)
                    {
                        Log.Write(LogGroup.Property, $"No one ran for this election. Existing mayor '{incumbentId}' stays in power.");
                        ConcludeElection(now, city, election, ElectionRules.DecideNoCandidates(election.Kind, incumbentId), transferPermissions);
                        return;
                    }

                    // One candidate gets a Yes or No confidence vote. Two or more get a contested vote.
                    election.Stage = ElectionStageType.Voting;
                    election.IsConfidenceVote = registration == ElectionRegistrationResult.ConfidenceVote;
                    DB.Set(election);

                    Log.Write(LogGroup.Property, $"City '{city.CustomName}' ({city.Id}) has progressed into the Voting stage of the election.");
                    if (now < election.VotingClosesUtc)
                    {
                        BroadcastPropertyEvent(
                            city,
                            "City Election Voting Open",
                            (election.IsConfidenceVote
                                ? $"Candidate registration has closed with one candidate, so citizens now vote Yes or No.\n"
                                : $"Mayoral candidate registration has closed and voting is now open to citizens.\n") +
                            $"**Candidates**: {election.CandidatePlayerIds.Count:N0}\n" +
                            $"**Voting Closes**: {FormatUtcDate(election.VotingClosesUtc)}");
                    }

                    continue;
                }

                // Voting has closed. Count the votes.
                if (action == ElectionStageAction.CloseVoting)
                {
                    var (candidates, votes) = ElectionBallot.GetCountedBallot(election);
                    var outcome = ElectionRules.DecideVoting(election.Kind, election.IsConfidenceVote, incumbentId, candidates, votes);

                    Log.Write(LogGroup.Property, $"Vote counts for election '{election.Id}': {outcome.VotesCast} votes for {outcome.CandidateCount} candidates. Result: {outcome.Type}.");
                    ConcludeElection(now, city, election, outcome, transferPermissions);
                }

                return;
            }
        }

        /// <summary>
        /// Applies an election's result to the city, posts it, and schedules what follows: a snap election at once after
        /// a failed confidence vote, otherwise the next regular election after the quiet period.
        /// </summary>
        private static void ConcludeElection(
            DateTime now,
            WorldProperty city,
            Election election,
            ElectionOutcome outcome,
            Action<string> transferPermissions)
        {
            var endedUtc = ElectionRules.GetEndUtc(election.RegistrationClosesUtc, election.VotingClosesUtc, outcome.VoteWasHeld);
            var opensSnapElection = outcome.OpensSnapElection;
            var recallStep = CityRecall.Decide(city, election.Kind, outcome.IsEmpty, endedUtc);
            var opensSecondRecall = recallStep == RecallStep.OpenSecondRecall;
            DateTime? nextRegularUtc = opensSnapElection || opensSecondRecall
                ? null
                : ElectionRules.GetNextRegularElectionUtc(endedUtc);

            // Someone new takes the seat. This is also where a step-down snap election that ended with the status quo
            // seats the interim holder, so the new mayor path runs for them too.
            var seatChanged = !string.IsNullOrWhiteSpace(outcome.WinnerPlayerId) && outcome.WinnerPlayerId != city.OwnerPlayerId;
            if (seatChanged)
            {
                transferPermissions(outcome.WinnerPlayerId);
                city.OwnerPlayerId = outcome.WinnerPlayerId;
                Log.Write(LogGroup.Property, $"New mayor of {city.CustomName} is '{outcome.WinnerPlayerId}'");
            }

            // An election that seats a mayor ends the Acting Mayor's term, and the end of a step-down election ends the step-down.
            var successionChange = CitySuccession.ApplyElectionEnd(city, election.Kind, outcome.HasMandate, seatChanged);

            // Edicts the election lets resume pay for the rest of the week, measured against what was billed before the pauses
            // clear; holdings under the Industrial Charter settle up to the change first.
            var billedBefore = Edict.GetBilledTypes(city);
            IndustrialCharter.SettleCity(city);

            // Only an outright win ends a No confidence pause; ties, No results and empty elections leave things as they were.
            if (outcome.SetsNoConfidence && !city.NoConfidenceSinceUtc.HasValue)
                city.NoConfidenceSinceUtc = now;
            if (outcome.HasMandate)
                city.NoConfidenceSinceUtc = null;

            // Any election with a candidate and a vote ends a Neglect pause, whatever its result.
            if (outcome.ClearsNeglect)
                city.NeglectSinceUtc = null;

            // An empty recall opens the second, and an empty second recall removes the city or pauses it for neglect.
            CityRecall.Apply(now, city, election.Kind, outcome.ClearsNeglect, recallStep);

            // Only an outright win enacts a platform, replacing every Edict over its lock. It comes after the pauses the
            // election ends are cleared, so what still holds keeps the new Edicts paused. A winner with no platform (the
            // election opened before platforms) leaves the Edicts as they are; a new mayor's inherited ones stop counting as promises.
            var winnerPlatform = outcome.HasMandate
                ? ElectionPlatformRules.GetPlatformToEnact(election.Platforms, outcome.WinnerPlayerId)
                : null;
            var platformEnactment = winnerPlatform == null ? null : Edict.EnactPlatform(city, winnerPlatform, now);
            if (platformEnactment == null && seatChanged)
                EdictChanges.ClearPlatformOrigin(city);

            // Without a platform to replace them, the Edicts the cleared pauses let resume pay for the days left in the week.
            if (platformEnactment == null)
                Edict.AddResumedBilling(city, billedBefore, now);

            city.LastElectionResult = new ElectionResultRecord
            {
                Id = election.Id,
                Kind = election.Kind,
                Outcome = outcome.Type,
                WinnerPlayerId = outcome.WinnerPlayerId,
                CandidateCount = outcome.CandidateCount,
                VotesCast = outcome.VotesCast,
                OpenedSnapElection = opensSnapElection,
                OpenedSecondRecall = opensSecondRecall,
                NextElectionUtc = nextRegularUtc,
                PostedUtc = now
            };

            if (nextRegularUtc.HasValue)
                city.Dates[PropertyDateType.ElectionStart] = nextRegularUtc.Value;

            // The result is saved first, so a restart before the election record is removed cannot count it twice.
            DB.Set(city);
            CitySuccession.AnnounceElectionEnd(city.Id, successionChange);

            if (opensSnapElection)
                OpenElection(now, city, ElectionKind.SnapConfidence, GetSnapElectionId(election.Id));

            if (opensSecondRecall)
                OpenElection(now, city, ElectionKind.Recall, GetSecondRecallElectionId(election.Id));

            DB.Delete<Election>(election.Id);

            BroadcastElectionResult(city, outcome, nextRegularUtc);
            if (platformEnactment != null)
                Edict.AnnouncePlatform(city, platformEnactment, outcome.WinnerPlayerId);

            CityRecall.Announce(city, recallStep);
        }

        private static void BroadcastElectionResult(WorldProperty city, ElectionOutcome outcome, DateTime? nextRegularUtc)
        {
            string title;
            string summary;
            switch (outcome.Type)
            {
                case ElectionOutcomeType.NoCandidates:
                    title = "City Election Concluded";
                    summary = "The mayoral election has concluded. No candidates registered, so the incumbent mayor remains in office.";
                    break;
                case ElectionOutcomeType.NoVotes:
                    title = "City Election Concluded";
                    summary = "The mayoral election has concluded. No votes were cast, so the incumbent mayor remains in office.";
                    break;
                case ElectionOutcomeType.NewMayor:
                    title = "New Mayor Elected";
                    summary = "The mayoral election has concluded and a new mayor has been elected.";
                    break;
                case ElectionOutcomeType.IncumbentConfirmed:
                    title = "City Election Concluded";
                    summary = "The mayoral election has concluded. The incumbent mayor won and remains in office.";
                    break;
                case ElectionOutcomeType.ChallengerRejected:
                    title = "City Election Concluded";
                    summary = "The mayoral election has concluded. Citizens voted No on the lone candidate, so the incumbent mayor remains in office.";
                    break;
                case ElectionOutcomeType.NoConfidence:
                    title = "City Election Concluded";
                    summary = outcome.OpensSnapElection
                        ? "The mayoral election has concluded. Citizens voted No on the incumbent mayor, and a snap election has opened."
                        : "The mayoral election has concluded. Citizens voted No on the incumbent mayor, who remains in office until the next regular election.";
                    break;
                case ElectionOutcomeType.ConfidenceTie:
                    title = "City Election Concluded";
                    summary = "The mayoral election has concluded. Yes and No tied, so the incumbent mayor remains in office.";
                    break;
                default:
                    title = "City Election Concluded";
                    summary = "The mayoral election has concluded in a tie. The incumbent mayor remains in office.";
                    break;
            }

            // After a mayor stepped down, "the incumbent stays" means the interim holder takes the seat.
            if (outcome.Kind == ElectionKind.SnapStepDown)
            {
                var stepDownSummary = ElectionNoticeText.BuildStepDownSummary(outcome.Type);
                if (!string.IsNullOrEmpty(stepDownSummary))
                    summary = stepDownSummary;
            }

            var details = $"{summary}\n" +
                          $"**Candidates**: {outcome.CandidateCount:N0}\n" +
                          $"**Total Votes Cast**: {outcome.VotesCast:N0}";
            if (nextRegularUtc.HasValue)
                details += $"\n**Next Election Opens**: {FormatUtcDate(nextRegularUtc.Value)}";

            BroadcastPropertyEvent(city, title, details);
        }

        /// <summary>
        /// Sets the city's level for the week in memory; the weekly check saves it with the week's upkeep. Returns whether the
        /// level changed, so the street life follows once it is saved (<see cref="OnCityLevelSaved"/>).
        /// </summary>
        private static bool ProcessCityLevel(WorldProperty city)
        {
            Log.Write(LogGroup.Property, $"Processing city level for '{city.CustomName}' ({city.Id})...");

            var mayor = DB.Get<Player>(city.OwnerPlayerId);
            var citizenCount = DB.SearchCount(new DBQuery<Player>()
                .AddFieldSearch(nameof(Player.CitizenPropertyId), city.Id, false)
                .AddFieldSearch(nameof(Player.IsDeleted), false));
            var previousLevel = city.Upgrades[PropertyUpgradeType.CityLevel];
            var currentLevel = previousLevel;

            // A mayor whose record is gone supports only the first level.
            var mayorLevel = mayor != null && mayor.Perks.TryGetValue(PerkType.CityManagement, out var managementLevel)
                ? managementLevel + 1
                : 1;

            // Mayor's perk level has fallen below the city level.
            if (mayorLevel < currentLevel)
            {
                currentLevel = mayorLevel;
                Log.Write(LogGroup.Property, $"City level reduced to {currentLevel} because mayor's perk level is {mayorLevel}");
            }

            var maxLevelThisCycle = 1;
            for (var level = 1; level <= 5; level++)
            {
                // Mayor can't support a higher city level.
                if (level > mayorLevel)
                {
                    Log.Write(LogGroup.Property, $"Mayor cannot support city level {level} or higher.");
                    break;
                }

                // The citizen count requirements are met
                if (citizenCount >= _citizensRequired[level])
                {
                    maxLevelThisCycle = level;
                    Log.Write(LogGroup.Property, $"Meets citizen requirement for level {level} (Required amount: {_citizensRequired[level]})");
                }
            }

            // Current level is higher than max level this cycle. Drop it down that value.
            if (currentLevel > maxLevelThisCycle)
            {
                currentLevel = maxLevelThisCycle;
                Log.Write(LogGroup.Property, $"City level dropped to {maxLevelThisCycle}");
            }

            // Upkeep hasn't been paid. City isn't eligible to increase in level.
            if (city.Upkeep > 0)
            {
                Log.Write(LogGroup.Property, $"Unable to upgrade city because upkeep hasn't been fully paid.");
            }
            // The city can increase in level and upkeep has been paid. Perform the upgrade now.
            else if (currentLevel < maxLevelThisCycle)
            {
                currentLevel++;
                Log.Write(LogGroup.Property, $"City increased by one level this cycle.");
            }

            Log.Write(LogGroup.Property, $"City level changed to {currentLevel} from {city.Upgrades[PropertyUpgradeType.CityLevel]}");
            city.Upgrades[PropertyUpgradeType.CityLevel] = currentLevel;
            Edict.ApplyCityLevelPauses(city, DateTime.UtcNow, billResumes: false);

            // A smaller city can have fewer officers: the newest appointments above the new limit end.
            CityOfficers.EndAppointmentsAboveLimit(city);

            Log.Write(LogGroup.Property, $"Finished processing city level for '{city.CustomName}' ({city.Id})");
            return currentLevel != previousLevel;
        }

        /// <summary>Once a new city level is saved, the world follows it. Each step reads the saved city.</summary>
        private static void OnCityLevelSaved(WorldProperty city)
        {
            SpawnExclusion.InvalidateCity(city.Id);

            // The street life follows the current level: townsfolk, guards, and critters are added or removed to match.
            Townsfolk.OnCityChanged(city.Id);

            // A smaller city closes its newest market stalls above the new limit, and a larger one reopens them.
            MarketStalls.Refresh(city.Id);
        }

        private static void ProcessUpkeep(DateTime now, WorldProperty city)
        {
            Log.Write(LogGroup.Property, $"Processing city '{city.CustomName}' ({city.Id}) upkeep...");

            // If upkeep wasn't fully paid for this week, process the destruction date
            if (city.Upkeep > 0)
            {
                Log.Write(LogGroup.Property, $"City upkeep was not paid for the past week.");

                // This is a consecutive week in which upkeep wasn't paid. Check if it's time to destroy the city.
                if (city.Dates.ContainsKey(PropertyDateType.DisrepairDestruction))
                {
                    if (now >= city.Dates[PropertyDateType.DisrepairDestruction])
                    {
                        Log.Write(LogGroup.Property, $"City upkeep was not paid for 30 days. City is marked for destruction.");
                        city.IsQueuedForDeletion = true;
                        BroadcastPropertyEvent(
                            city,
                            "City Upkeep Expiration",
                            $"This city has been marked for removal because upkeep remained unpaid past the disrepair deadline.\n" +
                            $"**Upkeep Status**: Unpaid past deadline\n" +
                            $"**Disrepair Deadline**: {FormatUtcDate(city.Dates[PropertyDateType.DisrepairDestruction])}",
                            15158332);
                        return;
                    }
                    else
                    {
                        BroadcastPropertyEvent(
                            city,
                            "City Upkeep Warning",
                            $"This city still has unpaid upkeep and may expire if it is not paid before the disrepair deadline.\n" +
                            $"**Upkeep Status**: Unpaid\n" +
                            $"**Disrepair Deadline**: {FormatUtcDate(city.Dates[PropertyDateType.DisrepairDestruction])}",
                            15105570);
                    }
                }
                else
                {
                    city.Dates[PropertyDateType.DisrepairDestruction] = now.AddDays(30);
                    Log.Write(LogGroup.Property, $"This is the first week upkeep wasn't paid. Destruction will occur on {city.Dates[PropertyDateType.DisrepairDestruction]:yyyy-MM-dd hh:mm:ss}");
                    BroadcastPropertyEvent(
                        city,
                        "City Upkeep Warning",
                        $"This city has unpaid upkeep and has entered disrepair.\n" +
                        $"**Upkeep Status**: Unpaid\n" +
                        $"**Disrepair Deadline**: {FormatUtcDate(city.Dates[PropertyDateType.DisrepairDestruction])}",
                        15105570);
                }

            }
            // Otherwise upkeep has been paid. Remove the disrepair destruction date if it exists.
            else
            {
                if (city.Dates.ContainsKey(PropertyDateType.DisrepairDestruction))
                {
                    city.Dates.Remove(PropertyDateType.DisrepairDestruction);
                    Log.Write(LogGroup.Property, $"City upkeep was paid. Removing destruction date.");
                }
            }

            // Calculate new upkeep price for this week. A mayor whose record is gone has no Upkeep perk.
            var dbMayor = DB.Get<Player>(city.OwnerPlayerId);
            var upkeepPerkLevel = dbMayor != null && dbMayor.Perks.TryGetValue(PerkType.Upkeep, out var perkLevel)
                ? perkLevel
                : 0;
            var layout = GetLayoutByType(city.Layout);
            var weeklyUpkeep = CityUpkeepRules.GetWeeklyUpkeep(
                layout.PricePerDay,
                upkeepPerkLevel,
                city.Upgrades[PropertyUpgradeType.MedicalCenterLevel],
                city.Upgrades[PropertyUpgradeType.StarportLevel],
                city.Upgrades[PropertyUpgradeType.CantinaLevel],
                city.Upgrades.GetValueOrDefault(PropertyUpgradeType.JumpBeaconLevel, 1));

            // Edicts in effect, or paused only by a situation, add a full week. The check above already decided disrepair.
            var edictBill = Edict.GetWeeklyBill(city);
            var unbilledEdicts = EdictRules.GetUnbilledDescriptions(city.Edicts, Edict.GetConditions(city), now);

            Log.Write(LogGroup.Property, $"Weekly upkeep calcuated to be: {weeklyUpkeep} credits.");
            city.Upkeep += weeklyUpkeep;
            city.Upkeep += CityUpkeepRules.GetEdictUpkeep(edictBill);
            Log.Write(LogGroup.Property, $"Total upkeep owed: {city.Upkeep} credits.");
            BroadcastPropertyEvent(
                city,
                "City Upkeep Due",
                $"Weekly upkeep has been assessed for this city.\n" +
                $"**Upkeep Status**: Payment due\n" +
                CityUpkeepRules.BuildUpkeepBreakdownText(weeklyUpkeep, edictBill, unbilledEdicts, city.Upkeep) + "\n" +
                $"**Next Upkeep Check**: {FormatUtcDate(city.Dates[PropertyDateType.Upkeep].AddDays(7))}");

            Log.Write(LogGroup.Property, $"Finished processing city upkeep for '{city.CustomName}' ({city.Id})");
        }

        /// <summary>
        /// Charges the week's citizenship fee the weekly check journaled (<see cref="PropertyDateType.CitizenshipFeesDue"/>) to every
        /// citizen once: each citizen is marked with the week as their fee is saved, so a restart part way through skips those
        /// already charged. Does nothing when no week is due.
        /// </summary>
        private static void ProcessCitizenshipFees(WorldProperty city)
        {
            if (!city.Dates.TryGetValue(PropertyDateType.CitizenshipFeesDue, out var week))
                return;

            Log.Write(LogGroup.Property, $"Processing citizenship fees for '{city.CustomName}' ({city.Id})");

            var charge = CityUpkeepRules.GetCitizenshipFeeMark(city.Id, week);
            var citizenQuery = new DBQuery<Player>()
                .AddFieldSearch(nameof(Player.CitizenPropertyId), city.Id, false)
                .AddFieldSearch(nameof(Player.IsDeleted), false);
            var citizenCount = (int)DB.SearchCount(citizenQuery);
            var citizens = DB.Search(citizenQuery.AddPaging(citizenCount, 0))
                .ToList();

            foreach (var citizen in citizens)
            {
                if (citizen.CitizenshipFeeChargedFor == charge)
                    continue;

                citizen.PropertyOwedTaxes += city.Taxes[PropertyTaxType.Citizenship];
                citizen.CitizenshipFeeChargedFor = charge;
                Log.Write(LogGroup.Property, $"Citizen '{citizen.Name}' owes an additional {city.Taxes[PropertyTaxType.Citizenship]} credits for a total of {citizen.PropertyOwedTaxes} credits");
                DB.Set(citizen);
            }

            city.Dates.Remove(PropertyDateType.CitizenshipFeesDue);
            DB.Set(city);
            Log.Write(LogGroup.Property, $"Finished processing citizenship fees for '{city.CustomName}' ({city.Id})");
        }

        /// <summary>
        /// Deletes a property and its owned children, clears associated data and permissions,
        /// and revokes its citizens' membership and unpaid citizenship taxes.
        /// </summary>
        /// <param name="property">The property to delete.</param>
        public static void DeleteProperty(WorldProperty property)
        {
            if (property.PropertyType == PropertyType.Starship)
                UnregisterStarshipFromStarports(property);

            if (property.PropertyType == PropertyType.Structure && StationBuildingRules.IsStationBuilding(property.StructureType))
                StationBuildings.OnDeleted(property);

            if (property.PropertyType == PropertyType.Structure && property.StructureType == StructureType.DuelingRing)
                Tournaments.OnRingDeleted(property);

            // A traveler hosted by a city that loses its Lodge leaves it and has no host until next week.
            if (property.PropertyType == PropertyType.Structure && property.StructureType == StructureType.TravelersLodge)
                Travelers.OnLodgeDeleted(property);

            // Recursively clear any children properties tied to this property.
            // Children are also found by their parent Id because loading spawns structures that way,
            // so a stale child list can't leave orphaned buildings or interiors behind.
            var childIds = new HashSet<string>();
            foreach (var (childType, propertyIds) in property.ChildPropertyIds)
            {
                if (childType == PropertyChildType.RegisteredStarport ||
                    childType == PropertyChildType.Starship)
                    continue;

                childIds.UnionWith(propertyIds);
            }

            var childQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), property.Id, false);
            var childCount = (int)DB.SearchCount(childQuery);
            childIds.UnionWith(DB.Search(childQuery.AddPaging(childCount, 0)).Select(s => s.Id));
            childIds.Remove(property.Id);

            foreach (var childId in childIds)
            {
                var child = DB.Get<WorldProperty>(childId);
                if (child != null)
                    DeleteProperty(child);
            }

            // Clear permissions for the property.
            var permissionsQuery = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), property.Id, false);
            var permissionsCount = (int)DB.SearchCount(permissionsQuery);
            var permissions = DB.Search(permissionsQuery.AddPaging(permissionsCount, 0));

            foreach (var permission in permissions)
            {
                DB.Delete<WorldPropertyPermission>(permission.Id);
                Log.Write(LogGroup.Property, $"Deleted property permission for property '{permission.PropertyId}' and player '{permission.PlayerId}'.");
            }

            // Clear item categories and their permissions
            var categoriesQuery = new DBQuery<WorldPropertyCategory>()
                .AddFieldSearch(nameof(WorldPropertyCategory.ParentPropertyId), property.Id, false);
            var categoriesCount = (int)DB.SearchCount(categoriesQuery);
            var categories = DB.Search(categoriesQuery.AddPaging(categoriesCount, 0))
                .ToList();
            var categoryPropertyIds = categories.Select(s => s.Id).ToList();

            // Clear any permissions tied to categories.
            if (categoryPropertyIds.Count > 0)
            {
                permissionsQuery = new DBQuery<WorldPropertyPermission>()
                    .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), categoryPropertyIds);
                permissionsCount = (int)DB.SearchCount(permissionsQuery);
                permissions = DB.Search(permissionsQuery.AddPaging(permissionsCount, 0))
                    .ToList();

                foreach (var permission in permissions)
                {
                    DB.Delete<WorldPropertyPermission>(permission.Id);
                    Log.Write(LogGroup.Property, $"Deleted property permission for category '{permission.PropertyId}'.");
                }
            }

            // Clear the actual categories (and any associated items)
            foreach (var category in categories)
            {
                DB.Delete<WorldPropertyCategory>(category.Id);
                Log.Write(LogGroup.Property, $"Deleted property category '{category.Name}', id: '{category.Id}' from property '{category.ParentPropertyId}'");
            }

            // The city's citizens lose the Industrial Charter with their citizenship, so their holdings settle first.
            if (property.PropertyType == PropertyType.City)
                IndustrialCharter.SettleCity(property);

            // Clear any citizenship assignments on players who may be citizens of this property.
            var citizenQuery = new DBQuery<Player>()
                .AddFieldSearch(nameof(Player.CitizenPropertyId), property.Id, false);
            var citizenCount = (int)DB.SearchCount(citizenQuery);
            var citizens = DB.Search(citizenQuery.AddPaging(citizenCount, 0));

            foreach (var citizen in citizens)
            {
                Log.Write(LogGroup.Property, $"Citizenship revoked for player '{citizen.Name}' ({citizen.Id}) on property '{property.CustomName}' ({property.Id})");
                citizen.CitizenPropertyId = string.Empty;
                citizen.CitizenSinceUtc = null;
                citizen.PropertyOwedTaxes = 0;
                DB.Set(citizen);
            }

            if (property.PropertyType == PropertyType.City)
            {
                CityGazette.DeleteAll(property.Id);
                ElectionBallot.DeleteCityElections(property.Id);
                Edict.OnCityDeleted(property);
                Tournaments.OnCityDeleted(property);
                CityBounties.OnCityDeleted(property);
                CityProjects.OnCityDeleted(property);
                CityAffairs.DeleteCityData(property.Id);
                Townsfolk.OnCityDeleted(property.Id);
                Travelers.OnCityDeleted(property.Id);
                CityStockAllowances.DeleteAll(property.Id);
            }

            _propertyInstances.Remove(property.Id);
            _propertyLoadStates.Remove(property.Id);
            _propertyLoadFailures.Remove(property.Id);
            _propertyLoadWaiters.Remove(property.Id);
            _completedInstanceSpawnActions.Remove(property.Id);
            _propertyLoadJobs.RemoveAll(x => x.PropertyId == property.Id);
            _pendingStartupWorldPropertyIds.Remove(property.Id);
            _structurePropertyIdToPlaceable.Remove(property.Id);
            if (Station.IsStation(property))
                Station.DespawnExterior(property.Id);

            // Finally delete the entire property.
            DB.Delete<WorldProperty>(property.Id);
            Log.Write(LogGroup.Property, $"Property '{property.CustomName}' deleted.");

            // A deleted city, or a structure removed from one, changes where spawns may appear.
            SpawnExclusion.InvalidateCity(property.PropertyType == PropertyType.City ? property.Id : property.ParentPropertyId);

            // A building removed from a city changes where its street life walks.
            if (property.PropertyType == PropertyType.Structure)
                Townsfolk.OnStructureChanged(property);

            EventsPlugin.PushEventData("PROPERTY_ID", property.Id);
            EventsPlugin.SignalEvent("SWLOR_DELETE_PROPERTY", GetModule());
        }

        /// <summary>
        /// Removes a starship from the docked ship lists of the player starports it is registered to.
        /// </summary>
        /// <param name="starship">The starship being deleted.</param>
        private static void UnregisterStarshipFromStarports(WorldProperty starship)
        {
            if (!starship.ChildPropertyIds.TryGetValue(PropertyChildType.RegisteredStarport, out var starportIds))
                return;

            foreach (var starportId in starportIds)
            {
                var starport = DB.Get<WorldProperty>(starportId);
                if (starport == null ||
                    !starport.ChildPropertyIds.TryGetValue(PropertyChildType.Starship, out var starshipIds) ||
                    !starshipIds.Remove(starship.Id))
                    continue;

                DB.Set(starport);
                Log.Write(LogGroup.Property, $"Unregistered deleted starship '{starship.CustomName}' ({starship.Id}) from starport '{starport.CustomName}' ({starport.Id}).");
            }
        }

        /// <summary>
        /// When the module loads, update the permissions list on all properties to reflect any changes.
        /// </summary>
        private static void RefreshPermissions()
        {
            foreach (var (type, permissions) in _permissionsByPropertyType)
            {
                var propertyQuery = new DBQuery<WorldProperty>()
                    .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)type);
                var propertyCount = (int)DB.SearchCount(propertyQuery);
                var dbProperties = DB.Search(propertyQuery.AddPaging(propertyCount, 0))
                    .ToList();

                foreach (var property in dbProperties)
                {
                    var permissionQuery = new DBQuery<WorldPropertyPermission>()
                        .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), property.Id, false);
                    var permissionCount = (int)DB.SearchCount(permissionQuery);
                    var dbPropertyPermissions = DB.Search(permissionQuery.AddPaging(permissionCount, 0))
                        .ToList();

                    foreach (var propertyPermission in dbPropertyPermissions)
                    {
                        // Perform a refresh of permissions (adding/removing as needed)
                        // If changes occurred, save them.
                        if (RefreshPermissions(property.OwnerPlayerId, propertyPermission, permissions))
                        {
                            DB.Set(propertyPermission);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Modifies the permissions on an individual world property permission object.
        /// </summary>
        /// <param name="propertyOwnerId">The Id of the property owner.</param>
        /// <param name="dbPermission">The permission to modify.</param>
        /// <param name="masterList">The master list of permissions.</param>
        private static bool RefreshPermissions(string propertyOwnerId, WorldPropertyPermission dbPermission, List<PropertyPermissionType> masterList)
        {
            var hasChanges = false;
            // Remove any permissions that have been removed from the master list.
            for (var index = dbPermission.Permissions.Count - 1; index >= 0; index--)
            {
                // Permission no longer exists in master list. Remove it from this instance.
                var permission = dbPermission.Permissions.ElementAt(index).Key;
                if (!masterList.Contains(permission))
                {
                    dbPermission.Permissions.Remove(permission);
                    Log.Write(LogGroup.Property, $"Removing permission {permission} from property {dbPermission.PropertyId} for player Id {dbPermission.PlayerId}.");
                    hasChanges = true;
                }
            }
            for (var index = dbPermission.GrantPermissions.Count - 1; index >= 0; index--)
            {
                var grantPermission = dbPermission.GrantPermissions.ElementAt(index).Key;
                if (!masterList.Contains(grantPermission))
                {
                    dbPermission.GrantPermissions.Remove(grantPermission);
                    Log.Write(LogGroup.Property, $"Removing grant permission {grantPermission} from property {dbPermission.PropertyId} for player Id {dbPermission.PlayerId}.");
                    hasChanges = true;
                }
            }

            // Now add any new permissions
            var hasAccess = propertyOwnerId == dbPermission.PlayerId;
            foreach (var masterPermission in masterList)
            {
                if (!dbPermission.Permissions.ContainsKey(masterPermission))
                {
                    dbPermission.Permissions[masterPermission] = hasAccess;
                    Log.Write(LogGroup.Property, $"Adding permission {dbPermission.Permissions[masterPermission]} to property {dbPermission.PropertyId} for player Id {dbPermission.PlayerId}.");
                    hasChanges = true;
                }

                if (!dbPermission.GrantPermissions.ContainsKey(masterPermission))
                {
                    dbPermission.GrantPermissions[masterPermission] = hasAccess;
                    Log.Write(LogGroup.Property, $"Adding permission {dbPermission.Permissions[masterPermission]} to property {dbPermission.PropertyId} for player Id {dbPermission.PlayerId}.");
                    hasChanges = true;
                }
            }

            return hasChanges;
        }

        /// <summary>
        /// When the module loads, load all properties.
        /// </summary>
        private static void LoadProperties()
        {
            _propertyLoadJobs.Clear();
            _pendingStartupWorldPropertyIds.Clear();
            _propertyLoadStates.Clear();
            _propertyLoadFailures.Clear();
            _propertyLoadWaiters.Clear();
            _completedInstanceSpawnActions.Clear();
            ResetStartupPropertyLoadProgress();
            _propertyLoadProcessorScheduled = false;

            var instanceTypes = _propertyTypes
                .Where(x => x.Value.SpawnType == PropertySpawnType.Instance)
                .Select(s => (int)s.Key)
                .ToList();
            var worldTypes = _propertyTypes
                .Where(x => x.Value.SpawnType == PropertySpawnType.World)
                .Select(s => (int)s.Key)
                .ToList();
            var areaTypes = _propertyTypes
                .Where(x => x.Value.SpawnType == PropertySpawnType.Area)
                .Select(s => (int)s.Key)
                .ToList();

            var instanceQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), instanceTypes);
            var instancePropertiesCount = DB.SearchCount(instanceQuery);
            var instanceProperties = DB.Search(instanceQuery
                .AddPaging((int)instancePropertiesCount, 0))
                .ToList();

            var worldQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), worldTypes);
            var worldPropertiesCount = DB.SearchCount(worldQuery);
            var worldProperties = DB.Search(worldQuery
                .AddPaging((int)worldPropertiesCount, 0))
                .ToList();

            var areaQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.PropertyType), areaTypes);
            var areaPropertiesCount = DB.SearchCount(areaQuery);
            var areaProperties = DB.Search(areaQuery
                .AddPaging((int)areaPropertiesCount, 0))
                .ToList();

            foreach (var property in instanceProperties)
            {
                if (IsPropertyOnDemand(property))
                {
                    SetPropertyLoadState(property.Id, PropertyLoadState.Unloaded);
                    continue;
                }

                if (IsPropertyStartupLoaded(property))
                    QueuePropertyLoad(property.Id, PropertyLoadPriority.Startup);
            }

            foreach (var property in worldProperties)
            {
                var parent = DB.Get<WorldProperty>(property.ParentPropertyId);
                if (parent == null)
                {
                    Log.Write(LogGroup.Error, $"Error loading property '{property.Id}'. Its parent object '{property.ParentPropertyId}' does not exist in database.");
                    continue;
                }

                var parentDetail = _propertyTypes[parent.PropertyType];
                if (parentDetail.SpawnType == PropertySpawnType.Instance)
                    continue;

                QueueStartupWorldProperty(property);
            }

            foreach (var property in areaProperties)
            {
                var area = Area.GetAreaByResref(property.ParentPropertyId);
                SpawnIntoWorld(property, area);
            }


            Log.Write(LogGroup.Property, $"Queued {instanceProperties.Count(x => !IsPropertyOnDemand(x))} startup instanced properties.", true);
            Log.Write(LogGroup.Property, $"Deferred {instanceProperties.Count(IsPropertyOnDemand)} on-demand instanced properties.", true);
            Log.Write(LogGroup.Property, $"Queued {_pendingStartupWorldPropertyIds.Count} startup world properties.", true);
            Log.Write(LogGroup.Property, $"Loaded {areaProperties.Count} area properties.", true);
            LogStartupPropertyLoadProgress(true);
        }

        /// <summary>
        /// Creates a list of default item categories for use in freshly made properties.
        /// </summary>
        /// <returns>A list of categories</returns>
        private static List<WorldPropertyCategory> CreateDefaultCategories(string parentPropertyId)
        {
            return new List<WorldPropertyCategory>
            {
                new WorldPropertyCategory
                {
                    ParentPropertyId = parentPropertyId,
                    Name = "Weapons"
                },
                new WorldPropertyCategory
                {
                    ParentPropertyId = parentPropertyId,
                    Name = "Armor"
                },
                new WorldPropertyCategory
                {
                    ParentPropertyId = parentPropertyId,
                    Name = "Crafting"
                },
                new WorldPropertyCategory
                {
                    ParentPropertyId = parentPropertyId,
                    Name = "Miscellaneous"
                },
            };
        }

        private static WorldProperty CreateProperty(
            uint creatorPlayer,
            string ownerPlayerId,
            string propertyName,
            PropertyType type,
            PropertyLayoutType layout,
            uint targetArea = OBJECT_INVALID,
            Action<WorldProperty> constructionAction = null)
        {
            var creatorPlayerId = GetObjectUUID(creatorPlayer);
            var layoutDetail = GetLayoutByType(layout);
            var propertyDetail = _propertyTypes[type];

            var property = new WorldProperty
            {
                CustomName = propertyName,
                IsPubliclyAccessible = propertyDetail.PublicSetting == PropertyPublicType.AlwaysPublic,
                PropertyType = type,
                OwnerPlayerId = ownerPlayerId,
                Layout = layout,
                ItemStorageCount = layoutDetail.ItemStorageLimit
            };

            constructionAction?.Invoke(property);

            var ownerPermissions = new WorldPropertyPermission
            {
                PropertyId = property.Id,
                PlayerId = ownerPlayerId
            };

            var creatorPermissions = creatorPlayerId == ownerPlayerId
                ? null
                : new WorldPropertyPermission
                {
                    PropertyId = property.Id,
                    PlayerId = creatorPlayerId
                };

            foreach (var permission in _permissionsByPropertyType[type])
            {
                ownerPermissions.Permissions[permission] = true;
                ownerPermissions.GrantPermissions[permission] = true;

                if (creatorPermissions != null)
                {
                    creatorPermissions.Permissions[permission] = true;
                    creatorPermissions.GrantPermissions[permission] = true;
                }
            }

            DB.Set(property);
            DB.Set(ownerPermissions);
            if(creatorPermissions != null)
                DB.Set(creatorPermissions);

            if (propertyDetail.HasStorage)
            {
                // Create the default item storage categories and give permission to the owner for all categories.
                foreach (var category in CreateDefaultCategories(property.Id))
                {
                    DB.Set(category);

                    var categoryPermission = new WorldPropertyPermission
                    {
                        PropertyId = category.Id,
                        PlayerId = ownerPlayerId
                    };

                    foreach (var permission in _permissionsByPropertyType[PropertyType.Category])
                    {
                        categoryPermission.Permissions[permission] = true;
                        categoryPermission.GrantPermissions[permission] = true;
                    }

                    DB.Set(categoryPermission);
                }
            }

            if (IsPropertyOnDemand(property))
            {
                SetPropertyLoadState(property.Id, PropertyLoadState.Unloaded);
            }
            else
            {
                SpawnIntoWorld(property, targetArea);
            }

            Log.Write(LogGroup.Property, $"{GetName(creatorPlayer)} ({GetPCPlayerName(creatorPlayer)} / {GetPCPublicCDKey(creatorPlayer)}) placed {propertyDetail.Name}.");

            return property;
        }

        /// <summary>
        /// Creates a new apartment in the database for a given player.
        /// </summary>
        /// <param name="player">The player to associate the apartment with.</param>
        /// <param name="layout">The layout to use.</param>
        /// <returns>The new world property.</returns>
        public static WorldProperty CreateApartment(uint player, PropertyLayoutType layout)
        {
            var playerId = GetObjectUUID(player);
            var propertyName = "Apartment";
            return CreateProperty(player, playerId, propertyName, PropertyType.Apartment, layout, OBJECT_INVALID, property =>
            {
                property.Dates[PropertyDateType.Lease] = DateTime.UtcNow.AddDays(7);
            });
        }

        /// <summary>
        /// Creates a new starship in the database for a given player and returns the world property.
        /// </summary>
        /// <param name="player">The player to associate the starship with.</param>
        /// <param name="layout">The layout to use.</param>
        /// <param name="planetType">The planet where this starship is being created.</param>
        /// <param name="spaceLocation">Location of the space transfer point (when a player is converted to a ship)</param>
        /// <param name="landingLocation">Location of the ground transfer point (when a player is converted back to normal)</param>
        /// <returns>The new world property.</returns>
        public static WorldProperty CreateStarship(
            uint player,
            PropertyLayoutType layout,
            PlanetType planetType,
            Location spaceLocation,
            Location landingLocation)
        {
            var spacePosition = GetPositionFromLocation(spaceLocation);
            var spaceOrientation = GetFacingFromLocation(spaceLocation);
            var spaceArea = GetAreaFromLocation(spaceLocation);
            var spaceAreaResref = GetResRef(spaceArea);

            var landingPosition = GetPositionFromLocation(landingLocation);
            var landingOrientation = GetFacingFromLocation(landingLocation);
            var landingArea = GetAreaFromLocation(landingLocation);
            var landingAreaResref = GetResRef(landingArea);
            var landingPropertyId = GetPropertyId(landingArea);

            // In the event the starport a ship is located at is destroyed or otherwise disappears,
            // we need to know the location of the planet's NPC starport so the ship can be returned there.
            // If we don't capture this correctly, the ship will be lost in limbo and the players won't be
            // able to access it.
            var planet = Planet.GetPlanetByType(planetType);
            var npcLandingWaypoint = GetWaypointByTag(planet.LandingWaypointTag);
            var npcLandingPosition = GetPosition(npcLandingWaypoint);
            var npcLandingOrientation = GetFacing(npcLandingWaypoint);
            var npcLandingArea = GetArea(npcLandingWaypoint);
            var npcLandingResref = GetResRef(npcLandingArea);
            var npcOrbitWaypoint = GetWaypointByTag(planet.SpaceOrbitWaypointTag);
            var npcOrbitPosition = GetPosition(npcOrbitWaypoint);
            var npcOrbitOrientation = GetFacing(npcOrbitWaypoint);
            var npcOrbitResref = GetResRef(GetArea(npcOrbitWaypoint));

            var playerId = GetObjectUUID(player);
            var propertyName = "Starship";

            return CreateProperty(player, playerId, propertyName, PropertyType.Starship, layout, OBJECT_INVALID, property =>
            {
                property.Positions[PropertyLocationType.LastNPCDockPosition] = new PropertyLocation
                {
                    X = npcLandingPosition.X,
                    Y = npcLandingPosition.Y,
                    Z = npcLandingPosition.Z,
                    Orientation = npcLandingOrientation,
                    AreaResref = npcLandingResref
                };

                property.Positions[PropertyLocationType.LastNPCSpacePosition] = new PropertyLocation
                {
                    X = npcOrbitPosition.X,
                    Y = npcOrbitPosition.Y,
                    Z = npcOrbitPosition.Z,
                    Orientation = npcOrbitOrientation,
                    AreaResref = npcOrbitResref
                };

                property.Positions[PropertyLocationType.DockPosition] = new PropertyLocation
                {
                    X = landingPosition.X,
                    Y = landingPosition.Y,
                    Z = landingPosition.Z,
                    Orientation = landingOrientation,
                    AreaResref = string.IsNullOrWhiteSpace(landingPropertyId) ? landingAreaResref : string.Empty,
                    InstancePropertyId = !string.IsNullOrWhiteSpace(landingPropertyId) ? landingPropertyId : string.Empty
                };

                property.Positions[PropertyLocationType.SpacePosition] = new PropertyLocation
                {
                    X = spacePosition.X,
                    Y = spacePosition.Y,
                    Z = spacePosition.Z,
                    Orientation = spaceOrientation,
                    AreaResref = spaceAreaResref
                };
            });
        }

        /// <summary>
        /// Creates a new city in the specified area and assigns the specified player to become the owner.
        /// A city hall structure and interior will also be spawned at the specified location.
        /// The specified item will be destroyed.
        /// </summary>
        /// <param name="player">The player who will become mayor.</param>
        /// <param name="area">The area to claim.</param>
        /// <param name="item">The item used to place the city hall</param>
        /// <param name="location">The location to spawn city hall.</param>
        public static void CreateCity(uint player, uint area, uint item, Location location)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var propertyName = "Player City";
            var now = DateTime.UtcNow;
            var city = CreateProperty(player, playerId, propertyName, PropertyType.City, PropertyLayoutType.City, area, property =>
            {
                property.ParentPropertyId = GetResRef(area);
                AssignPropertyId(area, property.Id);
                InitializeNewCity(property, now);
            });

            CreateBuilding(
                player,
                item,
                city.Id,
                PropertyType.CityHall,
                PropertyLayoutType.CityHallStyle1,
                StructureType.CityHall,
                location);

            dbPlayer.CitizenPropertyId = city.Id;
            dbPlayer.CitizenSinceUtc = now;
            // A new citizenship must not inherit taxes from a previously deleted city.
            dbPlayer.PropertyOwedTaxes = 0;
            DB.Set(dbPlayer);

            Log.Write(LogGroup.Property, $"{GetName(player)} ({GetPCPlayerName(player)} / {GetPCPublicCDKey(player)}) founded a new city in {GetName(area)}.");
            BroadcastPropertyEvent(
                city,
                "New Player City Founded",
                $"A new player city has been founded.\n" +
                $"**First Upkeep Check**: {FormatUtcDate(city.Dates[PropertyDateType.Upkeep])}\n" +
                $"**First Election Opens**: {FormatUtcDate(city.Dates[PropertyDateType.ElectionStart])}\n" +
                $"**Citizen Requirement Grace Ends**: {FormatUtcDate(city.Dates[PropertyDateType.BelowRequiredCitizens])}");
        }

        /// <summary>
        /// Sets a new city's (or station's) first upkeep, election and citizen deadlines, taxes and upgrades.
        /// </summary>
        private static void InitializeNewCity(WorldProperty property, DateTime now)
        {
            // Maintenance fees will be collected one week from now.
            property.Dates[PropertyDateType.Upkeep] = now.AddDays(7);

            // The first voting cycle will begin three weeks from now.
            property.Dates[PropertyDateType.ElectionStart] = now.AddDays(21);

            // The property will be cleaned up on the first server reset after 18 hours have passed
            // if there are less than the required number of citizens registered.
            property.Dates[PropertyDateType.BelowRequiredCitizens] = now.AddHours(18);

            // Initialize taxes at zero.
            property.Taxes[PropertyTaxType.Citizenship] = 0;
            property.Taxes[PropertyTaxType.Transportation] = 0;
            property.Taxes[PropertyTaxType.Exchange] = 0;
            property.Taxes[PropertyTaxType.Sales] = 0;

            // Upgrades
            property.Upgrades[PropertyUpgradeType.CityLevel] = 1;
            property.Upgrades[PropertyUpgradeType.MedicalCenterLevel] = 1;
            property.Upgrades[PropertyUpgradeType.StarportLevel] = 1;
            property.Upgrades[PropertyUpgradeType.CantinaLevel] = 1;
        }

        /// <summary>
        /// Founds a player station at an anchor site (plan section 25) and makes the player its mayor. The station is a city
        /// whose land is a new deck instance; the Station Core (its City Hall) and its first Starport are built at their
        /// deck slots, and its exterior appears beside the anchor. The Station Core item is consumed.
        /// </summary>
        /// <param name="player">The player who will become mayor.</param>
        /// <param name="spaceArea">The space area the anchor site is in.</param>
        /// <param name="item">The Station Core item.</param>
        /// <param name="anchor">The free anchor site.</param>
        public static WorldProperty CreateStation(uint player, uint spaceArea, uint item, StationAnchor anchor,
            string pendingPaymentId = "", int pendingPaymentCredits = 0)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var now = DateTime.UtcNow;
            var station = CreateProperty(player, playerId, "Player Station", PropertyType.City, PropertyLayoutType.Station, spaceArea, property =>
            {
                property.ParentPropertyId = anchor.AreaResref;
                property.StationAnchorId = anchor.Id;
                InitializeNewCity(property, now);
                property.Upgrades[PropertyUpgradeType.JumpBeaconLevel] = 1;
                // The founding payment the station waits on is saved with it, before anything else is created.
                property.PendingPaymentId = pendingPaymentId ?? string.Empty;
                property.PendingPaymentCredits = pendingPaymentCredits;
            });

            if (!TryGetLoadedInstance(station.Id, out var deck))
                throw new InvalidOperationException($"Station '{station.Id}' has no deck instance.");

            Location SlotLocation(StationDeckSlotType slotType)
            {
                var slot = StationTuning.DeckSlots[slotType];
                return Location(deck.Area, Vector3(slot.X, slot.Y, 0f), 0f);
            }

            CreateBuilding(
                player,
                item,
                station.Id,
                PropertyType.CityHall,
                PropertyLayoutType.CityHallStyle1,
                StructureType.StationCore,
                SlotLocation(StationDeckSlotType.Core));

            // Docking goes only through a Starport, so the Core builds the station's first one.
            var starportItem = CreateObject(ObjectType.Item, "structure_5003", SlotLocation(StationDeckSlotType.Starport));
            CreateBuilding(
                player,
                starportItem,
                station.Id,
                PropertyType.Starport,
                PropertyLayoutType.StarportStyle1,
                StructureType.Starport,
                SlotLocation(StationDeckSlotType.Starport));

            dbPlayer.CitizenPropertyId = station.Id;
            dbPlayer.CitizenSinceUtc = now;
            // A new citizenship must not inherit taxes from a previously deleted city.
            dbPlayer.PropertyOwedTaxes = 0;
            DB.Set(dbPlayer);

            SendMessageToPC(player, $"Your station stands at the anchor site in {anchor.SystemName}. Use its docking point to dock at its Starport and go aboard.");
            Log.Write(LogGroup.Property, $"{GetName(player)} ({GetPCPlayerName(player)} / {GetPCPublicCDKey(player)}) founded a new station at anchor '{anchor.Id}' in {GetName(spaceArea)}.");
            BroadcastPropertyEvent(
                station,
                "New Player Station Founded",
                $"A new player station has been founded in {anchor.SystemName}.\n" +
                $"**First Upkeep Check**: {FormatUtcDate(station.Dates[PropertyDateType.Upkeep])}\n" +
                $"**First Election Opens**: {FormatUtcDate(station.Dates[PropertyDateType.ElectionStart])}\n" +
                $"**Citizen Requirement Grace Ends**: {FormatUtcDate(station.Dates[PropertyDateType.BelowRequiredCitizens])}");

            return station;
        }

        /// <summary>
        /// Creates a new structure and interior property associated with the building.
        /// </summary>
        /// <param name="player">The player to associate the building with.</param>
        /// <param name="parentCityId">The parent city Id.</param>
        /// <param name="propertyType">The type of property to create</param>
        /// <param name="layout">The layout to use.</param>
        /// <param name="item">The item used to create the building.</param>
        /// <param name="structureType">The type of structure to create.</param>
        /// <param name="location">The location to spawn the structure.</param>
        /// <returns>The new world property.</returns>
        public static void CreateBuilding(
            uint player,
            uint item,
            string parentCityId,
            PropertyType propertyType,
            PropertyLayoutType layout,
            StructureType structureType,
            Location location)
        {
            var layoutDetail = GetLayoutByType(layout);
            var propertyName = layoutDetail.Name;
            var city = DB.Get<WorldProperty>(parentCityId);

            // Hierarchy goes:
            //      City  (Top Level)
            //          -> Contains: Structure (buildings)
            //              -> Contains: Building interiors
            var buildingStructure = CreateStructure(parentCityId, item, structureType, location);

            var interior = CreateProperty(
                player,
                city.OwnerPlayerId,
                propertyName,
                propertyType,
                layout,
                OBJECT_INVALID,
                interiorProperty =>
            {
                interiorProperty.ParentPropertyId = buildingStructure.Id;
                interiorProperty.CustomName = buildingStructure.CustomName;
            });

            if (!buildingStructure.ChildPropertyIds.ContainsKey(PropertyChildType.Interior))
                buildingStructure.ChildPropertyIds[PropertyChildType.Interior] = new List<string>();

            buildingStructure.ChildPropertyIds[PropertyChildType.Interior].Add(interior.Id);
            DB.Set(buildingStructure);

            var buildingPlaceable = GetPlaceableByPropertyId(buildingStructure.Id);
            if (GetIsObjectValid(buildingPlaceable))
            {
                RunStructureChangedEvent(structureType, StructureChangeType.PositionChanged, buildingStructure, buildingPlaceable);
            }
        }

        /// <summary>
        /// Creates a structure inside a specific property.
        /// </summary>
        /// <param name="parentPropertyId">The parent property to associate this structure with.</param>
        /// <param name="item">The item used to spawn the structure.</param>
        /// <param name="type">The type of structure to spawn.</param>
        /// <param name="location">The location to spawn the structure at.</param>
        public static WorldProperty CreateStructure(
            string parentPropertyId,
            uint item,
            StructureType type,
            Location location)
        {
            var structureDetail = GetStructureByType(type);
            var area = GetAreaFromLocation(location);
            var areaResref = GetResRef(area);
            var position = GetPositionFromLocation(location);
            var parentProperty = DB.Get<WorldProperty>(parentPropertyId);
            var structureItemStorage = structureDetail.ItemStorage;

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) != ItemPropertyType.StructureBonus)
                    continue;

                structureItemStorage += GetItemPropertyCostTableValue(ip);
            }

            var structure = new WorldProperty
            {
                CustomName = structureDetail.Name,
                PropertyType = PropertyType.Structure,
                SerializedItem = ObjectPlugin.Serialize(item),
                OwnerPlayerId = parentProperty.OwnerPlayerId,
                ParentPropertyId = parentPropertyId,
                StructureType = type,
                ItemStorageCount = structureItemStorage
            };

            structure.Positions[PropertyLocationType.StaticPosition] = new PropertyLocation
            {
                AreaResref = areaResref,
                Orientation = 0.0f,
                X = position.X,
                Y = position.Y,
                Z = position.Z
            };

            if (!parentProperty.ChildPropertyIds.ContainsKey(PropertyChildType.Structure))
                parentProperty.ChildPropertyIds[PropertyChildType.Structure] = new List<string>();

            // The structure keeps the storage it can give; the property gains what it adds among the pieces that count.
            parentProperty.ChildPropertyIds[PropertyChildType.Structure].Add(structure.Id);
            parentProperty.ItemStorageCount += GetStorageGainedOnPlacement(parentProperty, structureItemStorage);

            DB.Set(structure);
            DB.Set(parentProperty);

            // Now spawn it within the game world.
            var placeable = CreateObject(ObjectType.Placeable, structureDetail.Resref, location);
            SetPlotFlag(placeable, true);
            AssignPropertyId(placeable, structure.Id);

            _structurePropertyIdToPlaceable[structure.Id] = placeable;

            DestroyObject(item);
            RunStructureChangedEvent(type, StructureChangeType.PositionChanged, structure, placeable);

            return structure;
        }

        /// <summary>How many pieces of furniture add storage in the property's layout; 0 when every piece does.</summary>
        public static int GetStoragePieceLimit(WorldProperty property) =>
            property != null && _activeLayouts.TryGetValue(property.Layout, out var layout) ? layout.StoragePieceLimit : 0;

        /// <summary>The storage each structure placed in the property can give, in a stable order.</summary>
        private static List<(string Id, int Storage)> GetPlacedStructureStorage(string parentPropertyId)
        {
            var query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), parentPropertyId, false)
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Structure);
            var count = (int)DB.SearchCount(query);
            return count <= 0
                ? new List<(string Id, int Storage)>()
                : DB.Search(query.AddPaging(count, 0)).Where(x => x != null).Select(x => (x.Id, x.ItemStorageCount)).ToList();
        }

        /// <summary>
        /// The item storage a property gains when a structure that can give <paramref name="storage"/> is placed: all of it,
        /// unless its layout counts only its best pieces (<see cref="FurnitureStorageRules"/>), when it is what the new
        /// piece adds among them. Called before the structure is saved.
        /// </summary>
        public static int GetStorageGainedOnPlacement(WorldProperty property, int storage)
        {
            var limit = GetStoragePieceLimit(property);
            if (limit <= 0)
                return storage;

            var placed = GetPlacedStructureStorage(property.Id).Select(x => x.Storage).ToList();
            return FurnitureStorageRules.GetStorageGained(placed, storage, limit);
        }

        /// <summary>
        /// The item storage a property loses when a placed structure is picked up: all it gives, unless its layout counts
        /// only its best pieces, when a counted piece is replaced by the best one that did not count.
        /// </summary>
        public static int GetStorageLostOnRetrieval(WorldProperty property, WorldProperty structure)
        {
            var limit = GetStoragePieceLimit(property);
            if (limit <= 0)
                return structure.ItemStorageCount;

            var placed = GetPlacedStructureStorage(property.Id);
            var index = placed.FindIndex(x => x.Id == structure.Id);
            return index < 0
                ? 0
                : FurnitureStorageRules.GetStorageLost(placed.Select(x => x.Storage).ToList(), index, limit);
        }

        /// <summary>
        /// The furniture placed in the property against its limit, and how many pieces add storage, for the windows and
        /// the placement message. Furniture is what counts against the structure limit (not buildings or research devices).
        /// </summary>
        public static string DescribeFurniture(WorldProperty property)
        {
            if (property == null || !_activeLayouts.TryGetValue(property.Layout, out var layout))
                return string.Empty;

            var query = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), property.Id, false)
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Structure);
            var count = (int)DB.SearchCount(query);
            var furniture = count <= 0
                ? 0
                : UndefinedStructureRules.CountFixtures(DB.Search(query.AddPaging(count, 0)), _activeStructures, StructureCategoryType.Structure);
            return FurnitureStorageRules.DescribeFurniture(furniture, layout.StructureLimit);
        }

        /// <summary>
        /// Retrieves a list of permissions associated with the item storage of a property for a given player.
        /// </summary>
        /// <param name="playerId">The player Id to search for</param>
        /// <param name="propertyId">The property Id to search for</param>
        /// <returns>A list of permissions</returns>
        public static List<WorldPropertyPermission> GetCategoryPermissions(string playerId, string propertyId)
        {
            var categoriesQuery = new DBQuery<WorldPropertyCategory>()
                .AddFieldSearch(nameof(WorldPropertyCategory.ParentPropertyId), propertyId, false);
            var categories = DB.Search(categoriesQuery).ToList();
            var categoryIds = categories.Select(s => s.Id).ToList();

            var permissionQuery = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), categoryIds)
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false);
            var permissions = DB.Search(permissionQuery);

            return permissions.ToList();
        }

        /// <summary>
        /// Retrieves a property layout by its type.
        /// </summary>
        /// <param name="type">The type of layout to retrieve.</param>
        /// <returns>A property layout</returns>
        public static PropertyLayout GetLayoutByType(PropertyLayoutType type)
        {
            return _activeLayouts[type];
        }

        /// <summary>
        /// Retrieves a structure detail by its type.
        /// </summary>
        /// <param name="structure"></param>
        /// <returns></returns>
        public static StructureAttribute GetStructureByType(StructureType structure)
        {
            return _activeStructures[structure];
        }

        /// <summary>
        /// Looks up a structure detail by its type. False for a saved type this build does not define or has retired,
        /// such as one left by a rollback that kept the database.
        /// </summary>
        public static bool TryGetStructureByType(StructureType structure, out StructureAttribute detail)
        {
            return _activeStructures.TryGetValue(structure, out detail);
        }

        /// <summary>
        /// Retrieves all layouts for a given property type.
        /// </summary>
        /// <param name="type">The type of property to search for</param>
        /// <returns>A list of layouts for the given property type.</returns>
        public static List<PropertyLayoutType> GetAllLayoutsByPropertyType(PropertyType type)
        {
            return _layoutsByPropertyType[type].ToList();
        }

        /// <summary>
        /// Retrieves the entrance point for a given layout.
        /// </summary>
        /// <param name="type">The layout type</param>
        /// <returns>The entrance position for the layout.</returns>
        public static Vector4 GetEntrancePosition(PropertyLayoutType type)
        {
            return _entrancesByLayout[type];
        }

        /// <summary>
        /// Retrieves the template area by a given layout type.
        /// </summary>
        /// <param name="type">The type to search for.</param>
        /// <returns>The instance template area associated with this type.</returns>
        public static uint GetInstanceTemplate(PropertyLayoutType type)
        {
            var layout = _activeLayouts[type];
            return _instanceTemplates[layout.AreaInstanceResref];
        }

        /// <summary>
        /// Retrieves the detail for a given permission type.
        /// </summary>
        /// <param name="permission">The type of permission to retrieve.</param>
        /// <returns>A permission detail</returns>
        public static PropertyPermissionAttribute GetPermissionByType(PropertyPermissionType permission)
        {
            return _activePermissions[permission];
        }

        /// <summary>
        /// Retrieves the list of available permissions for a given property type.
        /// </summary>
        /// <param name="type">The type of property</param>
        /// <returns>A list of available permissions</returns>
        public static List<PropertyPermissionType> GetPermissionsByPropertyType(PropertyType type)
        {
            return _permissionsByPropertyType[type];
        }

        /// <summary>
        /// Retrieves the property detail for a given type of property.
        /// </summary>
        /// <param name="type">The type of property to get.</param>
        /// <returns>A property detail for the given type.</returns>
        public static PropertyTypeAttribute GetPropertyDetail(PropertyType type)
        {
            return _propertyTypes[type];
        }

        /// <summary>
        /// Retrieves a placeable associated with a property Id.
        /// </summary>
        /// <param name="propertyId">The property Id to search for</param>
        /// <returns>A placeable or OBJECT_INVALID if not found.</returns>
        public static uint GetPlaceableByPropertyId(string propertyId)
        {
            return !_structurePropertyIdToPlaceable.ContainsKey(propertyId)
                ? OBJECT_INVALID
                : _structurePropertyIdToPlaceable[propertyId];
        }

        /// <summary>
        /// Retrieves a list of structures which have an interior with the specified property type.
        /// </summary>
        /// <param name="propertyType">The property type to search for.</param>
        /// <returns>A list of structure types.</returns>
        public static List<StructureType> GetStructuresByInteriorPropertyType(PropertyType propertyType)
        {
            if (!_structureTypesByPropertyType.ContainsKey(propertyType))
                return new List<StructureType>();

            return _structureTypesByPropertyType[propertyType].ToList();
        }

        /// <summary>
        /// When an apartment terminal is used, open the Apartment NUI
        /// </summary>
        [NWNEventHandler(ScriptName.OnApartmentTerminal)]
        public static void StartApartmentConversation()
        {
            var player = GetLastUsedBy();
            var terminal = OBJECT_SELF;

            Gui.TogglePlayerWindow(player, GuiWindowType.ManageApartment, null, terminal);
        }

        /// <summary>
        /// Determines whether a player has a specific permission.
        /// This will always return true for DMs.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <param name="propertyId">The property Id to check.</param>
        /// <param name="permission">The type of permission to check.</param>
        /// <returns>true if player has permission, false otherwise</returns>
        public static bool HasPropertyPermission(uint player, string propertyId, PropertyPermissionType permission)
        {
            // DMs always have permission.
            if (GetIsDM(player) || GetIsDMPossessed(player))
                return true;

            if (!GetIsPC(player))
                return false;

            var playerId = GetObjectUUID(player);
            var query = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false);
            var permissions = DB.Search(query).FirstOrDefault();

            // Player doesn't exist in the permissions list. No permission.
            if (permissions == null)
                return false;

            // Player exists, check their permission.
            return permissions.Permissions[permission];
        }

        /// <summary>
        /// Determines whether a player can GRANT a specific permission to another player.
        /// This will always return true for DMs.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <param name="propertyId">The property Id to check.</param>
        /// <param name="permission">The type of permission to check.</param>
        /// <returns>true if player can grant the permission, false otherwise</returns>
        public static bool CanGrantPermission(uint player, string propertyId, PropertyPermissionType permission)
        {
            // DMs always have permission.
            if (GetIsDM(player) || GetIsDMPossessed(player))
                return true;

            if (!GetIsPC(player))
                return false;

            var playerId = GetObjectUUID(player);
            var query = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false);
            var permissions = DB.Search(query).FirstOrDefault();

            // Player doesn't exist in the permissions list. No permission.
            if (permissions == null)
                return false;

            // Player exists, check their permission.
            return permissions.GrantPermissions[permission];
        }

        /// <summary>
        /// Sends a player to the template area of a particular layout.
        /// </summary>
        /// <param name="player">The player to send.</param>
        /// <param name="layout">The layout type to send them to.</param>
        public static void PreviewProperty(uint player, PropertyLayoutType layout)
        {
            var entrance = GetEntrancePosition(layout);
            var area = GetInstanceTemplate(layout);
            var position = new Vector3(entrance.X, entrance.Y, entrance.Z);
            var location = Location(area, position, entrance.W);

            StoreOriginalLocation(player);
            AssignCommand(player, () =>
            {
                JumpToLocation(location);
            });
        }

        /// <summary>
        /// When a player enters a property instance, add them to the list of players.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void EnterPropertyInstance()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            var propertyId = GetPropertyId(OBJECT_SELF);

            if (!_propertyInstances.ContainsKey(propertyId))
                return;

            if (GetPropertyLoadState(propertyId) != PropertyLoadState.Loaded)
                return;

            if (!_propertyInstances[propertyId].Players.Contains(player))
                _propertyInstances[propertyId].Players.Add(player);
        }

        /// <summary>
        /// Shows a property's description to a player arriving from outside it. Coming back to the property's area, such as after a
        /// reload, does not repeat it.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void ShowPropertyDescription()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            var propertyId = GetPropertyId(OBJECT_SELF);
            if (!_propertyInstances.ContainsKey(propertyId))
            {
                DeleteLocalString(player, LastDescribedPropertyVariable);
                return;
            }

            if (GetLocalString(player, LastDescribedPropertyVariable) == propertyId)
                return;

            SetLocalString(player, LastDescribedPropertyVariable, propertyId);

            var property = DB.Get<WorldProperty>(propertyId);
            var message = PropertyDescriptionText.Format(property?.CustomName, property?.CustomDescription);
            if (!string.IsNullOrEmpty(message))
                SendMessageToPC(player, ColorToken.Cyan(message));
        }

        /// <summary>
        /// Shows a structure's player-given name on its placeable. A structure that still has its catalog name keeps its template's.
        /// </summary>
        public static void ApplyStructureWorldName(uint placeable, WorldProperty structure)
        {
            var catalogName = TryGetStructureByType(structure.StructureType, out var detail) ? detail.Name : string.Empty;
            SetName(placeable, StructureWorldName.Resolve(structure.CustomName, catalogName));
        }

        /// <summary>
        /// When a player exits a property instance, remove them from the list of players.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaExit)]
        public static void ExitPropertyInstance()
        {
            // No GetIsPC check: it is false here for a player logging out, and the entry must still go, because
            // the player keeps the same object ID when they log back in.
            var player = GetExitingObject();

            var propertyId = GetPropertyId(OBJECT_SELF);

            if (!_propertyInstances.ContainsKey(propertyId))
                return;

            if (GetPropertyLoadState(propertyId) != PropertyLoadState.Loaded)
                return;

            _propertyInstances[propertyId].Players.Remove(player);
        }


        /// <summary>
        /// Sends a player to a specific property's instance.
        /// </summary>
        /// <param name="player">The player to send.</param>
        /// <param name="propertyId">The property Id</param>
        public static void EnterProperty(uint player, string propertyId)
        {
            if (!HasPropertyPermission(player, propertyId, PropertyPermissionType.EnterProperty))
            {
                FloatingTextStringOnCreature("You do not have permission to access that property.", player, false);
                return;
            }

            var property = DB.Get<WorldProperty>(propertyId);
            if (property == null)
            {
                SendPropertyLoadFailedMessage(player);
                return;
            }

            var entrance = _entrancesByLayout[property.Layout];
            if (!TryResolveEnterableInstance(player, property.Id, out var instance))
                return;

            var position = new Vector3(entrance.X, entrance.Y, entrance.Z);
            var location = Location(instance.Area, position, entrance.W);

            StoreOriginalLocation(player);
            AssignCommand(player, () =>
            {
                JumpToLocation(location);
            });
        }

        /// <summary>
        /// Stores the original location of a player, before being ported into a property instance.
        /// </summary>
        /// <param name="player">The player whose location will be stored.</param>
        public static void StoreOriginalLocation(uint player)
        {
            var position = GetPosition(player);
            var facing = GetFacing(player);
            var area = GetArea(player);

            SetLocalFloat(player, "PROPERTY_STORED_LOCATION_X", position.X);
            SetLocalFloat(player, "PROPERTY_STORED_LOCATION_Y", position.Y);
            SetLocalFloat(player, "PROPERTY_STORED_LOCATION_Z", position.Z);
            SetLocalFloat(player, "PROPERTY_STORED_LOCATION_FACING", facing);
            SetLocalObject(player, "PROPERTY_STORED_LOCATION_AREA", area);
        }

        /// <summary>
        /// Jumps player to their original location, which is where they were before entering a property instance.
        /// This will also clear the temporary data related to the original location.
        /// </summary>
        /// <param name="player">The player who will jump.</param>
        public static void JumpToOriginalLocation(uint player)
        {
            var position = Vector3(
                GetLocalFloat(player, "PROPERTY_STORED_LOCATION_X"),
                GetLocalFloat(player, "PROPERTY_STORED_LOCATION_Y"),
                GetLocalFloat(player, "PROPERTY_STORED_LOCATION_Z"));
            var facing = GetLocalFloat(player, "PROPERTY_STORED_LOCATION_FACING");
            var area = GetLocalObject(player, "PROPERTY_STORED_LOCATION_AREA");
            var location = Location(area, position, facing);

            AssignCommand(player, () => ActionJumpToLocation(location));

            DeleteLocalFloat(player, "PROPERTY_STORED_LOCATION_X");
            DeleteLocalFloat(player, "PROPERTY_STORED_LOCATION_Y");
            DeleteLocalFloat(player, "PROPERTY_STORED_LOCATION_Z");
            DeleteLocalFloat(player, "PROPERTY_STORED_LOCATION_FACING");
            DeleteLocalObject(player, "PROPERTY_STORED_LOCATION_AREA");
        }

        /// <summary>
        /// When the property menu feat is used, open the GUI window.
        /// </summary>
        [NWNEventHandler(ScriptName.OnFeatUseBefore)]
        public static void PropertyMenu()
        {
            var feat = (FeatType)Convert.ToInt32(EventsPlugin.GetEventData("FEAT_ID"));

            if (feat != FeatType.PropertyMenu) return;

            var player = OBJECT_SELF;

            if (Gui.IsWindowOpen(player, GuiWindowType.ManageStructures))
            {
                Gui.TogglePlayerWindow(player, GuiWindowType.ManageStructures);
                return;
            }

            var area = GetArea(player);
            var propertyId = GetPropertyId(area);

            if (string.IsNullOrWhiteSpace(propertyId))
            {
                FloatingTextStringOnCreature($"This menu can only be accessed within player properties.", player, false);
                return;
            }

            var playerId = GetObjectUUID(player);
            var permissionQuery = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false);
            var permission = DB.Search(permissionQuery).FirstOrDefault();

            var categoryQuery = new DBQuery<WorldPropertyCategory>()
                .AddFieldSearch(nameof(WorldPropertyCategory.ParentPropertyId), propertyId, false);
            var categoryIds = DB.Search(categoryQuery).Select(s => s.Id).ToList();
            long categoryPermissionCount = 0;

            if (categoryIds.Count > 0)
            {
                permissionQuery = new DBQuery<WorldPropertyPermission>()
                    .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false)
                    .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), categoryIds);
                categoryPermissionCount = DB.SearchCount(permissionQuery);
            }

            // Player can access this menu only if they have permission to manipulate structures,
            // retrieve structures, or access the property's item storage.
            if (permission == null ||
                !permission.Permissions[PropertyPermissionType.RetrieveStructures] &&
                !permission.Permissions[PropertyPermissionType.EditStructures] &&
                categoryPermissionCount <= 0)
            {
                FloatingTextStringOnCreature($"You do not have permission to access this property.", player, false);
                return;
            }

            Gui.TogglePlayerWindow(player, GuiWindowType.ManageStructures);
        }

        /// <summary>
        /// Retrieves the structure type from an item.
        /// Item's resref must start with 'structure_' and end with 4 numbers.
        /// I.E: 'structure_0004'
        /// Returns StructureType.Invalid on error.
        /// </summary>
        /// <param name="item">The item to retrieve from.</param>
        /// <returns>A structure type associated with the item.</returns>
        public static StructureType GetStructureTypeFromItem(uint item)
        {
            var resref = GetResRef(item);
            if (!resref.StartsWith("structure_")) return StructureType.Invalid;

            var id = resref.Substring(resref.Length - 4, 4);

            if (!int.TryParse(id, out var structureId))
            {
                return StructureType.Invalid;
            }

            return (StructureType)structureId;
        }

        /// <summary>
        /// Before an item is used, if it is a structure item, place it at the specified location.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemUseBefore)]
        public static void PlaceStructure()
        {
            var item = StringToObject(EventsPlugin.GetEventData("ITEM_OBJECT_ID"));
            if (!GetResRef(item).StartsWith("structure_"))
                return;

            EventsPlugin.SkipEvent();

            var player = OBJECT_SELF;
            var area = GetArea(player);
            var propertyId = GetPropertyId(area);
            var playerId = GetObjectUUID(player);
            var structureType = GetStructureTypeFromItem(item);
            var position = Vector3(
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_X")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Y")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Z")));

            // Special case: a Station Core founds a player station at an anchor site in space.
            if (structureType == StructureType.StationCore)
            {
                Station.BeginFounding(player, item, area, position);
                return;
            }

            // Special case: City Hall pulls up a menu with details about the land and an option to place it down, claiming the land.
            if (structureType == StructureType.CityHall)
            {
                if (!GetLocalBool(area, "IS_BUILDABLE"))
                {
                    FloatingTextStringOnCreature("Cities cannot be founded here.", player, false);
                    return;
                }

                SetLocalObject(player, "PROPERTY_CITY_HALL_ITEM", item);
                SetLocalFloat(player, "PROPERTY_CITY_HALL_X", position.X);
                SetLocalFloat(player, "PROPERTY_CITY_HALL_Y", position.Y);
                SetLocalFloat(player, "PROPERTY_CITY_HALL_Z", position.Z);
                ConversationMenu.Start(player, player, nameof(PlaceCityHallDialog));
                return;
            }

            if (structureType == StructureType.Invalid) return;

            // An item for a structure this build does not define (one kept through a rollback) stays as it is.
            if (!TryGetStructureByType(structureType, out var structureDetail))
            {
                FloatingTextStringOnCreature("This structure cannot be placed on this server version.", player, false);
                return;
            }

            // Must be in a player property.
            if (string.IsNullOrWhiteSpace(propertyId))
            {
                FloatingTextStringOnCreature($"Structures may only be placed within player properties.", player, false);
                return;
            }

            var query = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false);
            var permission = DB.Search(query).FirstOrDefault();

            // Player must have permission to edit structures.
            if (permission == null ||
                !permission.Permissions[PropertyPermissionType.EditStructures])
            {
                FloatingTextStringOnCreature($"You do not have permission to place structures within this property.", player, false);
                return;
            }

            // A ship listed on the market is locked until it sells or the listing ends (plan section 7).
            if (ShipTransfer.IsPropertyListedForSale(propertyId))
            {
                FloatingTextStringOnCreature("This ship is listed for sale. Its furniture cannot change until the listing ends.", player, false);
                return;
            }

            var property = DB.Get<WorldProperty>(propertyId);
            var layout = GetLayoutByType(property.Layout);
            int structureLimit;
            var structureQuery = new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), propertyId, false)
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Structure);
            var structureQueryCount = (int)DB.SearchCount(structureQuery);
            var structures = DB.Search(structureQuery.AddPaging(structureQueryCount, 0));
            int structureCount;
            string fixtureName;

            // Special Case: Cities differentiate between structures and buildings.
            // They use the BuildingLimit value for buildings and StructureLimit for everything else.
            // A building is a city-only structure with an interior, or a station building; open-ground city
            // structures (Dueling Ring, Market Stall, Corral, Traveler's Lodge) count as structures.
            if (property.PropertyType == PropertyType.City &&
                CityBuildingRules.CountsAsBuilding(structureType))
            {
                structureCount = UndefinedStructureRules.CountCityBuildings(structures, _activeStructures);
                structureLimit = layout.BuildingLimit;
                fixtureName = "Building";
            }
            else
            {
                if (structureDetail.Category == StructureCategoryType.Structure)
                {
                    structureCount = UndefinedStructureRules.CountFixtures(structures, _activeStructures, StructureCategoryType.Structure);
                    structureLimit = layout.StructureLimit;
                    fixtureName = "Structure";
                }
                else if (structureDetail.Category == StructureCategoryType.ResearchDevice)
                {
                    structureCount = UndefinedStructureRules.CountFixtures(structures, _activeStructures, StructureCategoryType.ResearchDevice);
                    structureLimit = layout.ResearchDeviceLimit;
                    fixtureName = "Research Device";
                }
                else
                {
                    FloatingTextStringOnCreature($"Unable to place structure in this property. Notify an admin.", player, false);
                    return;
                }
            }

            // Over the structure limit.
            if (structureCount >= structureLimit)
            {
                FloatingTextStringOnCreature($"{fixtureName} limit reached for this property.", player, false);
                return;
            }

            // Structure can't be placed within this type of property.
            if (!structureDetail.RestrictedPropertyTypes.HasFlag(property.PropertyType))
            {
                FloatingTextStringOnCreature($"This {fixtureName} cannot be placed within this type of property.", player, false);
                return;
            }

            // A city may place one market stall for each city level.
            if (structureType == StructureType.MarketStall)
            {
                var stallError = MarketStallRules.GetPlacementError(
                    property.Upgrades.GetValueOrDefault(PropertyUpgradeType.CityLevel, 1),
                    structures.Count(x => x.StructureType == StructureType.MarketStall && !x.IsQueuedForDeletion));
                if (!string.IsNullOrEmpty(stallError))
                {
                    FloatingTextStringOnCreature(stallError, player, false);
                    return;
                }
            }

            // A house holds a limited number of garden plots. A city's plots count against its structure limit alone.
            if (structureType == StructureType.GardenPlot)
            {
                var plotLimit = FarmingRules.GetPlotLimit(property.PropertyType, Farming.IsGreenhouse(property));
                if (structures.Count(x => x.StructureType == StructureType.GardenPlot) >= plotLimit)
                {
                    FloatingTextStringOnCreature($"This property holds at most {plotLimit} garden plots.", player, false);
                    return;
                }
            }

            // A city has one Traveler's Lodge.
            var lodgeError = TravelerRules.GetLodgePlacementError(
                structureType,
                structures.Count(x => x.StructureType == StructureType.TravelersLodge && !x.IsQueuedForDeletion));
            if (!string.IsNullOrWhiteSpace(lodgeError))
            {
                FloatingTextStringOnCreature(lodgeError, player, false);
                return;
            }

            // A Corral stands in a planet city's open ground, never on a station deck, and a city has 2 per city level.
            var corralError = LivestockRules.GetPlacementError(
                structureType,
                Station.IsStation(property),
                structures.Count(x => x.StructureType == StructureType.Corral),
                CityOfficers.GetCityLevel(property));
            if (!string.IsNullOrWhiteSpace(corralError))
            {
                FloatingTextStringOnCreature(corralError, player, false);
                return;
            }

            // The Shipyard, Asteroid Drill and Jump Beacon stand only on a station deck, and no beacon reaches Wild Space.
            var stationBuildingError = StationBuildingRules.GetPlacementError(
                structureType,
                Station.IsStation(property),
                Station.GetAnchor(property)?.IsWildSpace ?? false);
            if (!string.IsNullOrWhiteSpace(stationBuildingError))
            {
                FloatingTextStringOnCreature(stationBuildingError, player, false);
                return;
            }

            // On a station deck the civic buildings snap to their slots and everything else keeps clear of the slots.
            if (Station.IsStation(property))
            {
                var placement = StationDeckRules.GetPlacement(
                    structureType,
                    position.X,
                    position.Y,
                    StationDeckRules.GetOccupiedSlots(structures.Select(x => x.StructureType)));
                if (placement.Refusal != StationDeckRefusal.None)
                {
                    FloatingTextStringOnCreature(StationDeckRules.DescribeRefusal(placement), player, false);
                    return;
                }

                position = Vector3(placement.X, placement.Y, position.Z);
            }

            var location = Location(area, position, 0.0f);

            // If no interior layout is defined, this is a basic structure.
            if (structureDetail.LayoutType == PropertyLayoutType.Invalid)
            {
                CreateStructure(propertyId, item, structureType, location);
            }
            // Otherwise we have a layout which means an interior must be spawned.
            else
            {
                var structureLayout = GetLayoutByType(structureDetail.LayoutType);
                CreateBuilding(
                    player,
                    item,
                    propertyId,
                    structureLayout.PropertyType,
                    structureDetail.LayoutType,
                    structureType, location);
            }

            var storagePieces = GetStoragePieceLimit(property);
            // A ship names both caps: its furniture can outgrow the pieces that add storage.
            if (storagePieces > 0 && structureDetail.Category == StructureCategoryType.Structure)
            {
                var placedIn = DB.Get<WorldProperty>(propertyId);
                SendMessageToPC(player, $"{FurnitureStorageRules.DescribeFurniture(structureCount + 1, structureLimit)}. " +
                                        $"Item storage: {placedIn?.ItemStorageCount ?? 0} items.");
            }
            else
            {
                SendMessageToPC(player, $"{fixtureName} Limit: {structureCount+1} / {structureLimit}");
            }
        }

        /// <summary>
        /// Spawns the property into the game world.
        /// For structures, this means spawning a placeable at the location.
        /// For cities, starships, apartments, and buildings this means spawning area instances.
        /// </summary>
        /// <param name="property">The property to spawn into the world.</param>
        /// <param name="area">The area to spawn the property into. Leave OBJECT_INVALID if spawning an instance.</param>
        private static void SpawnIntoWorld(WorldProperty property, uint area)
        {
            var propertyDetail = _propertyTypes[property.PropertyType];

            // World spawns represent placeables within the game world such as furniture and buildings
            if (propertyDetail.SpawnType == PropertySpawnType.World)
            {
                if (_structurePropertyIdToPlaceable.TryGetValue(property.Id, out var existingPlaceable) &&
                    GetIsObjectValid(existingPlaceable))
                {
                    RunStructureChangedEvent(property.StructureType, StructureChangeType.PositionChanged, property, existingPlaceable);
                    return;
                }

                // A saved structure this build does not define is not spawned; its record stays as saved for a build that defines it.
                if (!TryGetStructureByType(property.StructureType, out var furniture))
                {
                    Log.Write(LogGroup.Property, $"Structure {property.Id} (StructureType {(int)property.StructureType}) was not spawned: this build does not define its type. Its saved record is kept unchanged.");
                    return;
                }

                var staticPosition = property.Positions[PropertyLocationType.StaticPosition];
                var position = Vector3(staticPosition.X, staticPosition.Y, staticPosition.Z);
                var location = Location(area, position, staticPosition.Orientation);

                var placeable = CreateObject(ObjectType.Placeable, furniture.Resref, location);
                SetPlotFlag(placeable, true);
                AssignPropertyId(placeable, property.Id);
                ApplyStructureWorldName(placeable, property);

                _structurePropertyIdToPlaceable[property.Id] = placeable;

                // Some structures have custom spawn-in actions which also need to be run
                // when brought into the world.
                RunStructureChangedEvent(property.StructureType, StructureChangeType.PositionChanged, property, placeable);
            }
            // Instance spawns are instanced areas that are spawned dynamically into the game world.
            else if(propertyDetail.SpawnType == PropertySpawnType.Instance)
            {
                var layout = GetLayoutByType(property.Layout);
                if (_propertyInstances.TryGetValue(property.Id, out var existingInstance) &&
                    GetIsObjectValid(existingInstance.Area))
                {
                    if (!_completedInstanceSpawnActions.Contains(property.Id))
                    {
                        layout.OnSpawnAction?.Invoke(existingInstance.Area);
                        _completedInstanceSpawnActions.Add(property.Id);
                    }

                    SetPropertyLoadState(property.Id, PropertyLoadState.Loaded);
                    return;
                }

                // If no interior layout is defined, the provided area will be used.
                var targetArea = Area.CreateInstance(layout.AreaInstanceResref);
                if (!GetIsObjectValid(targetArea))
                    throw new InvalidOperationException($"Unable to create property area from resref '{layout.AreaInstanceResref}'.");

                RegisterInstance(property.Id, targetArea, property.Layout);

                SetName(targetArea, "{PC} " + property.CustomName);

                if (layout.OnSpawnAction != null)
                {
                    layout.OnSpawnAction(targetArea);
                }

                _completedInstanceSpawnActions.Add(property.Id);
                SetPropertyLoadState(property.Id, PropertyLoadState.Loaded);
            }
            // Area spawns exist in a pre-built area.
            else if(propertyDetail.SpawnType == PropertySpawnType.Area)
            {
                // A station's land is its own deck instance; its exterior stands at its anchor site in space.
                if (Station.IsStation(property))
                {
                    try
                    {
                        SpawnStationDeck(property);
                    }
                    catch (Exception ex)
                    {
                        SetPropertyLoadState(property.Id, PropertyLoadState.Failed);
                        Log.Write(LogGroup.Error, $"Station '{property.CustomName}' ({property.Id}) failed to spawn: {ex}");
                    }

                    return;
                }

                AssignPropertyId(area, property.Id);
                SetPropertyLoadState(property.Id, PropertyLoadState.Loaded);
            }
        }

        /// <summary>
        /// Spawns a station's deck instance (the station's land) and its exterior in space.
        /// </summary>
        /// <param name="station">The station city.</param>
        private static void SpawnStationDeck(WorldProperty station)
        {
            if (!_propertyInstances.TryGetValue(station.Id, out var existing) ||
                !GetIsObjectValid(existing.Area))
            {
                var layout = GetLayoutByType(station.Layout);
                var deck = Area.CreateInstance(layout.AreaInstanceResref);
                if (!GetIsObjectValid(deck))
                    throw new InvalidOperationException($"Unable to create station deck from resref '{layout.AreaInstanceResref}'.");

                RegisterInstance(station.Id, deck, station.Layout);
                SetName(deck, "{PC} " + station.CustomName);
            }

            Station.SpawnExterior(station);
            SetPropertyLoadState(station.Id, PropertyLoadState.Loaded);
        }

        /// <summary>
        /// When a building entrance is used, port the player inside the instance if they have permission
        /// or display an error message saying they don't have permission to enter.
        /// </summary>
        [NWNEventHandler(ScriptName.OnEnterProperty)]
        public static void EnterBuilding()
        {
            var player = GetLastUsedBy();
            var playerId = GetObjectUUID(player);
            var door = OBJECT_SELF;

            // Buildings only ever have one child which is the interior area instance
            var buildingId = GetPropertyId(door);
            var building = DB.Get<WorldProperty>(buildingId);
            if (building == null ||
                !building.ChildPropertyIds.ContainsKey(PropertyChildType.Interior))
            {
                SendMessageToPC(player, "This building is not ready yet. Please try again shortly.");
                return;
            }

            var interiorIds = building.ChildPropertyIds[PropertyChildType.Interior];
            if (interiorIds.Count != 1)
            {
                SendMessageToPC(player, "This building is not ready yet. Please try again shortly.");
                return;
            }

            var interiorId = interiorIds.Single();
            var interior = DB.Get<WorldProperty>(interiorId);
            if (interior == null)
            {
                SendPropertyLoadFailedMessage(player);
                return;
            }

            var permission = DB.Search(new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), interiorId, false))
                .SingleOrDefault();

            // Building is publicly accessible or the player has permission to enter.
            if (interior.IsPubliclyAccessible ||
                !interior.IsPubliclyAccessible && permission != null && permission.Permissions[PropertyPermissionType.EnterProperty])
            {
                if (!TryResolveEnterableInstance(player, interior.Id, out var instance))
                    return;

                var entrance = GetEntrancePosition(interior.Layout);
                var position = Vector3(entrance.X, entrance.Y, entrance.Z);
                var location = Location(instance.Area, position, entrance.W);

                StoreOriginalLocation(player);
                AssignCommand(player, () => ActionJumpToLocation(location));
            }
            else
            {
                SendMessageToPC(player, "You do not have permission to enter.");
            }
        }

        /// <summary>
        /// If a structure changed action is registered, this will perform the action on the specified
        /// property and placeable. If not registered, nothing will happen.
        /// </summary>
        /// <param name="structureType">The type of structure</param>
        /// <param name="changeType">The type of change.</param>
        /// <param name="property">The world property to target</param>
        /// <param name="placeable">The placeable to target</param>
        public static void RunStructureChangedEvent(StructureType structureType, StructureChangeType changeType, WorldProperty property, uint placeable)
        {
            // A placed, moved or retrieved structure changes where spawns may appear in its city.
            SpawnExclusion.InvalidateCity(property?.ParentPropertyId);

            // A building changes where the city's street life walks.
            Townsfolk.OnStructureChanged(property);

            if (!_structureChangedActions.ContainsKey(structureType))
                return;

            if (!_structureChangedActions[structureType].ContainsKey(changeType))
                return;

            _structureChangedActions[structureType][changeType](property, placeable);
        }

        /// <summary>
        /// When the Citizenship terminal is used, open the Manage Citizenship UI.
        /// </summary>
        [NWNEventHandler(ScriptName.OnOpenCitizenship)]
        public static void OpenCitizenshipMenu()
        {
            var player = GetLastUsedBy();
            if (!GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player))
            {
                SendMessageToPC(player, "Only players may use this terminal.");
                return;
            }

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);

            var terminal = OBJECT_SELF;
            var area = GetArea(terminal);
            var propertyId = GetPropertyId(area);
            var dbProperty = DB.Get<WorldProperty>(propertyId);
            var dbBuilding = DB.Get<WorldProperty>(dbProperty.ParentPropertyId);

            // Player is a citizen of another city. Their citizenship needs to be revoked before
            // they can manage citizenship here, but anyone can read the Gazette.
            if (!string.IsNullOrWhiteSpace(dbPlayer.CitizenPropertyId) &&
                dbPlayer.CitizenPropertyId != Guid.Empty.ToString() &&
                dbBuilding.ParentPropertyId != dbPlayer.CitizenPropertyId)
            {
                SendMessageToPC(player, ColorToken.Red("You are a citizen of another city. You cannot manage citizenship here unless you revoke your citizenship first. You can read this city's Gazette."));
                CityGazette.OpenWindow(player, dbBuilding.ParentPropertyId, terminal);
            }
            else
            {
                Gui.TogglePlayerWindow(player, GuiWindowType.ManageCitizenship, null, terminal);
            }
        }

        /// <summary>
        /// When the City Management terminal is used, open the City Management UI.
        /// </summary>
        [NWNEventHandler(ScriptName.OnOpenCityManage)]
        public static void OpenCityManagementMenu()
        {
            var player = GetLastUsedBy();
            var playerId = GetObjectUUID(player);
            var terminal = OBJECT_SELF;
            var area = GetArea(terminal);
            var propertyId = GetPropertyId(area);
            var dbProperty = DB.Get<WorldProperty>(propertyId);
            var dbBuilding = DB.Get<WorldProperty>(dbProperty.ParentPropertyId);

            var dbCity = DB.Get<WorldProperty>(dbBuilding.ParentPropertyId);

            // The player holds a permission the window uses, is an Acting Mayor, or must answer a step-down. A mayor who
            // stepped down has no powers, whatever their permission record says.
            if (CityPowers.CanOpenManageCity(dbCity, playerId))
            {
                Gui.TogglePlayerWindow(player, GuiWindowType.ManageCity, null, terminal);
            }
            else
            {
                SendMessageToPC(player, ColorToken.Red("You do not have permission to access this terminal."));
            }
        }

        /// <summary>
        /// Retrieves the name of a particular city level.
        /// </summary>
        /// <param name="level">The level to retrieve</param>
        /// <returns>A string representing the city level.</returns>
        public static string GetCityLevelName(int level)
        {
            switch (level)
            {
                case 1:
                    return "Outpost";
                case 2:
                    return "Village";
                case 3:
                    return "Township";
                case 4:
                    return "City";
                case 5:
                    return "Metropolis";
            }

            return string.Empty;
        }

        /// <summary>
        /// Retrieves the number of citizens required for the next city level.
        /// If level isn't supported, -1 will be returned.
        /// </summary>
        /// <param name="level">The level to retrieve</param>
        /// <returns>The number of citizens required to level up the city.</returns>
        public static int GetCitizensRequiredForNextCityLevel(int level)
        {
            return _citizensRequired.ContainsKey(level)
                ? _citizensRequired[level]
                : -1;
        }

        /// <summary>
        /// Retrieves the effective upgrade level of a city, taking into account the city's overall level
        /// into the calculation.
        /// </summary>
        /// <param name="cityId">The property Id of the city.</param>
        /// <param name="upgradeType">The type of upgrade to check</param>
        /// <returns>A value ranging between 0 and 5.</returns>
        public static int GetEffectiveUpgradeLevel(string cityId, PropertyUpgradeType upgradeType)
        {
            if (string.IsNullOrWhiteSpace(cityId))
                return 0;

            var property = DB.Get<WorldProperty>(cityId);
            if (property == null)
                return 0;

            if (!property.Upgrades.ContainsKey(upgradeType))
                return 0;

            var cityLevel = property.Upgrades[PropertyUpgradeType.CityLevel];
            var upgradeLevel = property.Upgrades[upgradeType];
            var effectiveLevel = cityLevel < upgradeLevel ? cityLevel : upgradeLevel;
            var structureType = StructureType.Invalid;

            switch (upgradeType)
            {
                case PropertyUpgradeType.MedicalCenterLevel:
                    structureType = StructureType.MedicalCenter;
                    break;
                case PropertyUpgradeType.StarportLevel:
                    structureType = StructureType.Starport;
                    break;
                case PropertyUpgradeType.CantinaLevel:
                    structureType = StructureType.Cantina;
                    break;
                case PropertyUpgradeType.JumpBeaconLevel:
                    structureType = StructureType.JumpBeacon;
                    break;
            }

            if (structureType == StructureType.Invalid)
                return 0;

            // At least one building property of the given type must exist within the city.
            var buildingCount = DB.SearchCount(new DBQuery<WorldProperty>()
                .AddFieldSearch(nameof(WorldProperty.IsQueuedForDeletion), false)
                .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Structure)
                .AddFieldSearch(nameof(WorldProperty.StructureType), (int)structureType)
                .AddFieldSearch(nameof(WorldProperty.ParentPropertyId), cityId, false));

            if (buildingCount <= 0)
                return 0;

            return effectiveLevel;
        }
    }
}
