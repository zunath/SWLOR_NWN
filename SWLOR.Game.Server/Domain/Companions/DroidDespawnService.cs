using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Gameplay;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Despawning a droid: when its owner leaves the server, enters space or removes it from the party, and when it dies. The
    /// stay-part <see cref="DroidService"/> keeps the controller data and the personality table, which are reached through
    /// <see cref="IDroidService"/>; the returned-item pass and the saved item snapshot are on <see cref="IDroidInventoryService"/>.
    /// </summary>
    public class DroidDespawnService : IDroidDespawnService
    {
        private readonly ICompanionControlService _companionControl;
        private readonly IRecastService _recast;
        private readonly IGuiService _gui;
        private readonly IDroidService _droid;
        private readonly IDroidInventoryService _inventory;
        private readonly IServerRestartService _serverRestart;

        public DroidDespawnService(
            ICompanionControlService companionControl,
            IRecastService recast,
            IGuiService gui,
            IDroidService droid,
            IDroidInventoryService inventory,
            IServerRestartService serverRestart)
        {
            _companionControl = companionControl;
            _recast = recast;
            _gui = gui;
            _droid = droid;
            _inventory = inventory;
            _serverRestart = serverRestart;
        }

        /// <summary>
        /// When a player leaves the server, any droids they have actives are despawned.
        /// </summary>
        [PlayerSession(PlayerReload.LogoutOnly,
            "Despawns the player's droid; it stays in the world.")]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public void OnPlayerExit()
        {
            DespawnForLogout(GetExitingObject());
        }

        /// <summary>
        /// Puts the droid away when its owner logs out. A logout costs the controller cooldown, so relogging cannot reset a hurt droid,
        /// unless the restart warning has gone out: leaving before the restart is not choosing to dismiss the droid.
        /// </summary>
        public void DespawnForLogout(uint player)
        {
            DespawnDroid(player, applyRecastDelay: !_serverRestart.IsNearRestart(DateTime.UtcNow));
        }

        private void ClearTemporaryData(uint player, uint droid)
        {
            var item = _droid.GetControllerItem(droid);
            SetItemCursedFlag(item, false);

            DeleteLocalObject(player, DroidService.DroidObjectVariable);
            DeleteLocalObject(player, DroidService.DroidControlItemVariable);
            DeleteLocalObject(droid, DroidService.DroidControlItemVariable);
        }

        private void DespawnDroid(uint player, bool applyRecastDelay = true)
        {
            var droid = _droid.GetDroid(player);
            if (!GetIsObjectValid(droid))
                return;

            var item = _droid.GetControllerItem(droid);
            var droidDetails = _droid.LoadDroidItemPropertyDetails(item);
            var personality = _droid.GetPersonality(droidDetails.PersonalityType);

            AssignCommand(droid, () =>
            {
                SpeakString(personality.DismissedPhrase());
            });

            _companionControl.Clear(droid);
            _inventory.ReturnRejectedItems(droid, player);
            _inventory.SaveItemSnapshot(droid);
            DestroyObject(droid, 0.1f);
            ClearTemporaryData(player, droid);

            if (applyRecastDelay)
                _recast.ApplyRecastDelay(player, RecastGroup.DroidController, DroidService.RecastDelaySeconds);
            CloseAppearanceEditor(player);
        }

        private void CloseAppearanceEditor(uint player)
        {
            if(_gui.IsWindowOpen(player, GuiWindowType.AppearanceEditor))
                _gui.CloseWindow(player, GuiWindowType.AppearanceEditor, player);
        }

        /// <summary>
        /// When a player enters space, the droid gets despawned. The player did not choose this, so the controller does not go on cooldown.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSpaceEnter)]
        public void DespawnForSpace()
        {
            var player = OBJECT_SELF;
            DespawnDroid(player, applyRecastDelay: false);
        }

        /// <summary>
        /// When a player removes a droid from the party, the droid gets despawned and the controller goes on cooldown.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAssociateRemoveBefore)]
        public void RemoveAssociate()
        {
            var player = OBJECT_SELF;
            DespawnDroid(player);
        }

        [NWNEventHandler(ScriptName.OnDroidDeath)]
        public void DroidOnDeath()
        {
            var droid = OBJECT_SELF;
            var player = GetMaster(droid);
            _inventory.ReturnRejectedItems(droid, player);
            _inventory.SaveItemSnapshot(droid);
            _companionControl.Clear(droid);
            ExecuteScript("x2_hen_death", droid);

            var item = _droid.GetControllerItem(droid);
            var droidDetail = _droid.LoadDroidItemPropertyDetails(item);
            var personality = _droid.GetPersonality(droidDetail.PersonalityType);

            SpeakString(personality.DeathPhrase());
            ClearTemporaryData(player, droid);
            _recast.ApplyRecastDelay(player, RecastGroup.DroidController, DroidService.RecastDelaySeconds);
            CloseAppearanceEditor(player);
        }
    }
}
