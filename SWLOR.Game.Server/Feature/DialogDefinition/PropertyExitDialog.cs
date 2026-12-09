using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Domain.Space;

namespace SWLOR.Game.Server.Feature.DialogDefinition
{
    public class PropertyExitDialog: ConversationMenuDefinition
    {
        private IAreaService Area { get; }
        private IDBService DB { get; }
        private IPropertyService Property { get; }
        private IPropertyAccessService PropertyAccess { get; }
        private ISpaceLaunchService SpaceLaunch { get; }

        public PropertyExitDialog(IAreaService area, IDBService db, IPropertyService property, IPropertyAccessService propertyAccess, ISpaceLaunchService spaceLaunch)
        {
            Area = area;
            DB = db;
            Property = property;
            PropertyAccess = propertyAccess;
            SpaceLaunch = spaceLaunch;
        }

        private const string MainPageId = "MAIN_PAGE";

        public override ConversationMenuSpec Build()
        {
            var builder = new ConversationMenuBuilder()
                .AddPage(MainPageId, MainPageInit);


            return builder.Build();
        }

        private bool ReturnToLastDockedPosition(uint player, PropertyLocation propertyLocation)
        {
            uint returningArea;
            if (string.IsNullOrWhiteSpace(propertyLocation.AreaResref))
            {
                if (!Property.TryResolveEnterableInstance(player, propertyLocation.InstancePropertyId, out var instance))
                    return false;

                returningArea = instance.Area;
            }
            else
            {
                returningArea = Area.GetAreaByResref(propertyLocation.AreaResref);
            }

            if (!GetIsObjectValid(returningArea))
            {
                SendMessageToPC(player, "The destination is not available. Please try again shortly.");
                return false;
            }

            var location = Location(
                returningArea,
                Vector3(propertyLocation.X, propertyLocation.Y, propertyLocation.Z),
                propertyLocation.Orientation);

            AssignCommand(player, () => ActionJumpToLocation(location));
            return true;
        }

        private void MainPageInit(ConversationMenuPage page)
        {
            var player = Player;
            var area = GetArea(player);
            var propertyId = Property.GetPropertyId(area);
            var property = DB.Get<WorldProperty>(propertyId);

            page.Header = $"What would you like to do?";

            // The existence of a current position means this is a starship currently in space.
            // Players should only have the "Emergency Exit" option.
            if (property != null &&
                property.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
            {
                page.Header += "\nYou may perform an emergency exit to return to the last dock at which this ship landed. If you are the last person on board, the ship will be towed back, damaging the ship's shields and hull.";

                page.AddResponse(ColorToken.Red("Emergency Exit"), () =>
                {
                    var propertyLocation = property.Positions[PropertyLocationType.DockPosition];
                    if (ReturnToLastDockedPosition(player, propertyLocation))
                    {
                        SpaceLaunch.PerformEmergencyExit(area);
                    }
                });
            }
            // The existence of a "Last Docked" position means this is a starship currently docked at a starport.
            else if (property != null &&
                     property.Positions.ContainsKey(PropertyLocationType.DockPosition))
            {
                page.AddResponse("Exit", () =>
                {
                    var propertyLocation = property.Positions[PropertyLocationType.DockPosition];
                    ReturnToLastDockedPosition(player, propertyLocation);
                });
            }
            // For all other scenarios, the player should be jumped to their original location.
            else
            {
                page.AddResponse("Exit", () =>
                {
                    // Building interiors will have a location set identifying where their doors are located.
                    // Jump to this location if it's set.
                    if (GetLocalBool(area, "BUILDING_EXIT_SET"))
                    {
                        var location = GetLocalLocation(area, "BUILDING_EXIT_LOCATION");
                        AssignCommand(player, () => ActionJumpToLocation(location));
                    }
                    // Otherwise jump the player to their original location.
                    else
                    {
                        PropertyAccess.JumpToOriginalLocation(player);
                    }
                });
            }
        }
    }
}
