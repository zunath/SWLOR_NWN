using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.PropertyService
{
    public static class StructureChangedAction
    {
        /// <summary>Local object on a building's placeable naming the entrance door placeable spawned for it.</summary>
        public const string DoorVariable = "PROPERTY_DOOR";

        private static readonly Dictionary<StructureType, Dictionary<StructureChangeType, Action<WorldProperty, uint>>> _actions = new();

        /// <summary>
        /// Builds the actions which are run when certain structures are changed in the game world.
        /// </summary>
        /// <returns>A dictionary of spawn actions.</returns>
        public static Dictionary<StructureType, Dictionary<StructureChangeType, Action<WorldProperty, uint>>> BuildSpawnActions()
        {
            // Structure position changed actions
            Assign(StructureType.CityHall, StructureChangeType.PositionChanged, ChangeCityHall());
            Assign(StructureType.StationCore, StructureChangeType.PositionChanged, ChangeCityHall());
            Assign(StructureType.Bank, StructureChangeType.PositionChanged, ChangeBank());
            Assign(StructureType.MedicalCenter, StructureChangeType.PositionChanged, ChangeMedicalCenter());
            Assign(StructureType.Starport, StructureChangeType.PositionChanged, ChangeStarport());
            Assign(StructureType.Cantina, StructureChangeType.PositionChanged, ChangeCantina());
            Assign(StructureType.SmallHouseStyle1, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.SmallHouseStyle2, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.SmallHouseStyle3, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.SmallHouseStyle4, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.MediumHouseStyle1, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.MediumHouseStyle2, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.MediumHouseStyle3, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.MediumHouseStyle4, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.LargeHouseStyle1, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.LargeHouseStyle2, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.LargeHouseStyle3, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.LargeHouseStyle4, StructureChangeType.PositionChanged, ChangeHouse());
            Assign(StructureType.LabStyle1, StructureChangeType.PositionChanged, ChangeLab());
            Assign(StructureType.Shipyard, StructureChangeType.PositionChanged, StationBuildings.OnPositionChanged);
            Assign(StructureType.AsteroidDrill, StructureChangeType.PositionChanged, StationBuildings.OnPositionChanged);
            Assign(StructureType.JumpBeacon, StructureChangeType.PositionChanged, StationBuildings.OnPositionChanged);
            Assign(StructureType.DuelingRing, StructureChangeType.PositionChanged, Duels.OnRingPlaced);
            Assign(StructureType.MarketStall, StructureChangeType.PositionChanged, MarketStalls.OnStallPlaced);
            Assign(StructureType.TravelersLodge, StructureChangeType.PositionChanged, Travelers.OnLodgePlaced);
            Assign(StructureType.GardenPlot, StructureChangeType.PositionChanged, Farming.OnPlotSpawned);
            Assign(StructureType.Corral, StructureChangeType.PositionChanged, Corrals.OnCorralSpawned);
            Assign(StructureType.FermentationVat, StructureChangeType.PositionChanged, FermentationVats.OnVatSpawned);

            // Structure retrieved actions
            Assign(StructureType.CityHall, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.StationCore, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.Bank, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.MedicalCenter, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.Starport, StructureChangeType.Retrieved, RetrieveStarport());
            Assign(StructureType.Cantina, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.SmallHouseStyle1, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.SmallHouseStyle2, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.SmallHouseStyle3, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.SmallHouseStyle4, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.MediumHouseStyle1, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.MediumHouseStyle2, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.MediumHouseStyle3, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.MediumHouseStyle4, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.LargeHouseStyle1, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.LargeHouseStyle2, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.LargeHouseStyle3, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.LargeHouseStyle4, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.LabStyle1, StructureChangeType.Retrieved, ClearDoor());
            Assign(StructureType.Shipyard, StructureChangeType.Retrieved, StationBuildings.OnRetrieved);
            Assign(StructureType.AsteroidDrill, StructureChangeType.Retrieved, StationBuildings.OnRetrieved);
            Assign(StructureType.JumpBeacon, StructureChangeType.Retrieved, StationBuildings.OnRetrieved);
            Assign(StructureType.DuelingRing, StructureChangeType.Retrieved, Duels.OnRingRetrieved);
            Assign(StructureType.MarketStall, StructureChangeType.Retrieved, MarketStalls.OnStallRetrieved);
            Assign(StructureType.GardenPlot, StructureChangeType.Retrieved, Farming.OnPlotRetrieved);
            Assign(StructureType.Corral, StructureChangeType.Retrieved, Corrals.OnCorralRetrieved);

            return _actions;
        }

        private static void Assign(StructureType structureType, StructureChangeType changeType, Action<WorldProperty, uint> action)
        {
            if (!_actions.ContainsKey(structureType))
                _actions[structureType] = new Dictionary<StructureChangeType, Action<WorldProperty, uint>>();

            _actions[structureType][changeType] = action;
        }

        private static Location GetDoorLocation(uint building, float orientationAdjustment, float sqrtAdjustment)
        {
            var area = GetArea(building);
            var location = GetLocation(building);

            var position = GetPositionFromLocation(location);
            var orientation = GetFacingFromLocation(location);

            orientation = orientation + orientationAdjustment;
            if (orientation > 360.0)
                orientation -= 360.0f;

            var mod = sqrt(sqrtAdjustment) * sin(orientation);
            position.X += mod;

            mod = sqrt(sqrtAdjustment) * cos(orientation);
            position.Y -= mod;
            var doorLocation = Location(area, position, orientation);
            return doorLocation;
        }

        /// <summary>
        /// A door standing at an offset from its building: the offset and facing are given for the building at facing 0 and turn
        /// with it.
        /// </summary>
        private static Location GetDoorLocationAtOffset(uint building, float offsetX, float offsetY, float facingAdjustment)
        {
            var position = GetPosition(building);
            var facing = GetFacing(building);
            var radians = facing * MathF.PI / 180f;
            var (cos, sin) = (MathF.Cos(radians), MathF.Sin(radians));
            position.X += offsetX * cos - offsetY * sin;
            position.Y += offsetX * sin + offsetY * cos;

            return Location(GetArea(building), position, (facing + facingAdjustment) % 360f);
        }

        private static void SpawnDoor(uint building, Location location, string name)
        {
            DestroyDoor(building);
            var door = CreateObject(ObjectType.Placeable, "building_ent1", location);
            SetLocalObject(building, DoorVariable, door);

            Property.AssignPropertyId(door, Property.GetPropertyId(building));
            SetName(door, name);
            AssignExitLocationToInstance(building, GetLocation(door));
        }

        private static void AssignExitLocationToInstance(uint building, Location location)
        {
            var propertyId = Property.GetPropertyId(building);
            var dbBuilding = DB.Get<WorldProperty>(propertyId);

            if (!dbBuilding.ChildPropertyIds.ContainsKey(PropertyChildType.Interior))
                return;

            var instancePropertyId = dbBuilding.ChildPropertyIds[PropertyChildType.Interior].Single();
            if (!Property.TryGetLoadedInstance(instancePropertyId, out var instance))
                return;

            SetLocalLocation(instance.Area, "BUILDING_EXIT_LOCATION", location);
            SetLocalBool(instance.Area, "BUILDING_EXIT_SET", true);
        }

        private static void DestroyDoor(uint building)
        {
            var door = GetLocalObject(building, DoorVariable);
            if (GetIsObjectValid(door))
                DestroyObject(door);
        }

        private static void AdjustBuildingName(WorldProperty property)
        {
            // If the interior has been linked, also update its name.
            var interiorId = property.ChildPropertyIds.ContainsKey(PropertyChildType.Interior)
                ? property.ChildPropertyIds[PropertyChildType.Interior].SingleOrDefault()
                : null;
            if (!string.IsNullOrWhiteSpace(interiorId))
            {
                var interior = DB.Get<WorldProperty>(interiorId);
                interior.CustomName = property.CustomName;
                DB.Set(interior);

                if (Property.TryGetLoadedInstance(interiorId, out var instance))
                    SetName(instance.Area, "{PC} " + property.CustomName);
            }
        }

        private static Action<WorldProperty, uint> ClearDoor()
        {
            return (property, building) =>
            {
                DestroyDoor(building);
            };
        }

        private static Action<WorldProperty, uint> RetrieveStarport()
        {
            uint GetLandingWaypoint(uint area)
            {
                var referenceObject = GetFirstObjectInArea(area);

                if (GetTag(referenceObject) == "STARSHIP_DOCKPOINT")
                    return referenceObject;

                return GetNearestObjectByTag("STARSHIP_DOCKPOINT", referenceObject);
            }

            return (property, building) =>
            {
                DestroyDoor(building);

                // If a starport is picked up, all of the player ships which are currently docked
                // there need to be relocated back to the last safe NPC dock they visited.
                var interiorId = property.ChildPropertyIds[PropertyChildType.Interior].SingleOrDefault();
                if (string.IsNullOrWhiteSpace(interiorId))
                    return;

                // The dock point needs to be unregistered from the space service so it no longer displays in the list
                // of docking points.
                Space.RemoveLandingPointByPropertyId(interiorId);
                Station.RemoveDockPoint(interiorId);

                var dbInterior = DB.Get<WorldProperty>(interiorId);
                if (dbInterior == null)
                    return;

                var dbCity = DB.Get<WorldProperty>(property.ParentPropertyId);

                if (dbInterior.ChildPropertyIds.ContainsKey(PropertyChildType.Starship))
                {
                    foreach (var starshipId in dbInterior.ChildPropertyIds[PropertyChildType.Starship])
                    {
                        var dbStarship = DB.Get<WorldProperty>(starshipId);
                        if (dbStarship == null)
                            continue;

                        // A stale entry may belong to a ship now registered at another starport. Keep that registration.
                        if (dbStarship.ChildPropertyIds.TryGetValue(PropertyChildType.RegisteredStarport, out var registeredStarports))
                            registeredStarports.Remove(dbInterior.Id);

                        // Returns the ship to its last NPC dock and that dock's orbit, so it launches from the
                        // starport it is docked at rather than from the retrieved starport's orbit.
                        // A ship with no safe dock goes to the starport of the planet the city is on.
                        Property.ReturnStarshipToSafeDock(dbStarship, dbInterior.Id, dbCity == null ? string.Empty : Station.GetCityPlanetAreaResref(dbCity));

                        DB.Set(dbStarship);
                    }
                }

                if (dbCity == null)
                    return;

                var cityArea = Area.GetAreaByResref(dbCity.ParentPropertyId);

                if (!Property.TryGetLoadedInstance(interiorId, out var instance))
                    return;

                var dockPoint = GetLandingWaypoint(instance.Area);

                Space.RemoveLandingPoint(dockPoint, cityArea);
            };
        }

        private static Action<WorldProperty, uint> ChangeCityHall()
        {
            return (property, building) =>
            {
                var location = GetDoorLocation(building, 245f, 95f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }

        private static Action<WorldProperty, uint> ChangeBank()
        {
            return (property, building) =>
            {
                // On a station deck the Bank's porch opens into a pocket the district's buildings close off, so the entrance
                // stands on open floor beside the porch instead.
                var location = Station.IsStation(DB.Get<WorldProperty>(property.ParentPropertyId))
                    ? GetDoorLocationAtOffset(building, StationTuning.BankDoorOffsetX, StationTuning.BankDoorOffsetY, StationTuning.BankDoorFacing)
                    : GetDoorLocation(building, 205f, 55f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }

        private static Action<WorldProperty, uint> ChangeMedicalCenter()
        {
            return (property, building) =>
            {
                var location = GetDoorLocation(building, 312f, 145f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }

        private static Action<WorldProperty, uint> ChangeStarport()
        {
            return (property, building) =>
            {
                var location = GetDoorLocation(building, 90f, 220f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }

        private static Action<WorldProperty, uint> ChangeCantina()
        {
            return (property, building) =>
            {
                var location = GetDoorLocation(building, 90f, 50f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }

        private static Action<WorldProperty, uint> ChangeHouse()
        {
            return (property, building) =>
            {
                var location = GetDoorLocation(building, 198f, 13.0f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }

        private static Action<WorldProperty, uint> ChangeLab()
        {
            return (property, building) =>
            {
                var location = GetDoorLocation(building, 270f, 65f);
                SpawnDoor(building, location, property.CustomName);
                AdjustBuildingName(property);
            };
        }
    }
}
