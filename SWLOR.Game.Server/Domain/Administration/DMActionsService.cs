using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Administration
{
    /// <summary>
    /// What the module does to the objects a DM spawns and to the DM commands it replaces: the logic that used to be static
    /// in <c>DMActions</c>, moved here unchanged. The event handlers run on the container's instance; static callers reach it
    /// through <c>GameServices.DMActions</c>. <see cref="MakeInventoryUndroppable"/> and <see cref="MarkDMSpawnedPlaceable"/>
    /// read no service and stay static.
    /// </summary>
    public class DMActionsService : IDMActionsService
    {
        private readonly IDBService _db;
        private readonly IGuiService _gui;

        public DMActionsService(IDBService db, IGuiService gui)
        {
            _db = db;
            _gui = gui;
        }

        [NWNEventHandler(ScriptName.OnDMSpawnObjectAfter)]
        public void OnDMSpawnObject()
        {
            var obj = StringToObject(EventsPlugin.GetEventData("OBJECT"));
            var type = GetObjectType(obj);
            var objectType = InternalObjectType.Invalid;
            if (int.TryParse(EventsPlugin.GetEventData("OBJECT_TYPE"), out var rawObjectType))
                objectType = (InternalObjectType)rawObjectType;

            if (type == ObjectType.Creature)
            {
                MakeInventoryUndroppable(obj);
            }

            // Track DM-spawned placeables so the DM tools NUI can list non-native objects.
            if (type == ObjectType.Placeable && objectType == InternalObjectType.Placeable)
            {
                var dm = OBJECT_SELF;
                if (GetIsDMPossessed(dm))
                    dm = GetMaster(dm);

                MarkDMSpawnedPlaceable(dm, obj);
            }
        }

        /// <summary>
        /// Keeps a DM-spawned creature's inventory from dropping as loot.
        /// </summary>
        /// <param name="creature">The spawned creature.</param>
        public static void MakeInventoryUndroppable(uint creature)
        {
            for (var item = GetFirstItemInInventory(creature); GetIsObjectValid(item); item = GetNextItemInInventory(creature))
            {
                SetDroppableFlag(item, false);
            }
        }

        /// <summary>
        /// Records which DM spawned a placeable so the DM tools window can list it.
        /// </summary>
        /// <param name="dm">The DM who spawned the placeable.</param>
        /// <param name="placeable">The spawned placeable.</param>
        public static void MarkDMSpawnedPlaceable(uint dm, uint placeable)
        {
            SetLocalInt(placeable, "DM_SPAWNED_PLACEABLE", 1);
            SetLocalString(placeable, "DM_SPAWNED_BY", GetObjectUUID(dm));
            SetLocalString(placeable, "DM_SPAWNED_BY_NAME", GetName(dm));
        }

        [NWNEventHandler(ScriptName.OnDMGiveXPBefore)]
        public void GrantRPXPViaDMCommand()
        {
            var dm = OBJECT_SELF;
            var target = StringToObject(EventsPlugin.GetEventData("OBJECT"));
            var amountStr = EventsPlugin.GetEventData("AMOUNT");
            int.TryParse(amountStr, out var amount);

            // Skip the vanilla DM command
            EventsPlugin.SkipEvent();

            if (amount < 0)
            {
                SendMessageToPC(dm, "The vanilla DM Take XP command is disabled. This command should not be used in SWLOR.");
                return;
            }

            // Give RP XP only to players
            if (GetIsPC(target) && !GetIsDM(target))
            {
                var playerId = GetObjectUUID(target);
                var dbPlayer = _db.Get<Player>(playerId);
                dbPlayer.UnallocatedXP += amount;
                _db.Set(dbPlayer);
                SendMessageToPC(target, $"A DM has awarded you with {amount} roleplay XP.");
                SendMessageToPC(dm, $"You award {GetName(target)} with {amount} roleplay XP.");
                _gui.PublishRefreshEvent(target, new RPXPRefreshEvent());
            }
            else
            {
                SendMessageToPC(dm, "Only players may be targeted with this command.");
            }
        }
        [NWNEventHandler(ScriptName.OnDMGiveLevelBefore)]
        public void DisableGiveLevel()
        {
            var dm = OBJECT_SELF;
            EventsPlugin.SkipEvent();
            SendMessageToPC(dm, "The vanilla DM Give/Take Level command is disabled. Use /giverpxp <amount> instead to give RP XP.");
        }

        [NWNEventHandler(ScriptName.OnDMJumpAllPlayersToPointBefore)]
        public void DisableTeleportAll()
        {
            var dm = OBJECT_SELF;
            EventsPlugin.SkipEvent();
            SendMessageToPC(dm, "The Teleport All command is permanently disabled and cannot be used.");
        }
    }
}
