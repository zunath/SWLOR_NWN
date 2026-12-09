using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Enumeration;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The ship target of a creature (a part of <c>Space</c>): the target marker and the target status window, set, read and
    /// cleared, and the two clicks that pick one (a ship through the attack input, a space object through its placeable). The
    /// space instances of the registered space objects are runtime state of this part. The ship status, the space mode check and
    /// the space object catalog come from the stay part (<c>ISpaceService</c>).
    /// </summary>
    public class SpaceTargetService : ISpaceTargetService
    {
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, ShipStatus> _spaceObjectInstances = new();

        private readonly IGuiService _gui;
        private readonly ISpaceService _space;

        public SpaceTargetService(IGuiService gui, ISpaceService space)
        {
            _gui = gui;
            _space = space;
        }

        /// <summary>
        /// Sets a player's current target.
        /// </summary>
        /// <param name="creature">The creature whose target will be set.</param>
        /// <param name="target">The target to set.</param>
        public void SetCurrentTarget(uint creature, uint target)
        {
            // Set the VFX to the new target if creature is a player.
            if (GetIsObjectValid(target) &&
                GetIsPC(creature))
            {
                PlayerPlugin.ApplyLoopingVisualEffectToObject(creature, target, VisualEffect.Vfx_Target_Marker);
            }
            SetLocalObject(creature, "SPACE_TARGET", target);

            if(GetIsPC(creature) && !_gui.IsWindowOpen(creature, GuiWindowType.TargetStatus) && _space.GetShipStatus(target) != null)
                _gui.TogglePlayerWindow(creature, GuiWindowType.TargetStatus);
        }

        /// <summary>
        /// Retrieves the currently selected target of a player. Returns OBJECT_INVALID if not set.
        /// </summary>
        /// <param name="player">The player whose target to retrieve.</param>
        /// <returns>The selected target or OBJECT_INVALID.</returns>
        public (uint, ShipStatus) GetCurrentTarget(uint player)
        {
            var target = GetLocalObject(player, "SPACE_TARGET");
            return (target, _space.GetShipStatus(target));
        }

        /// <summary>
        /// Clears a creature's current target.
        /// </summary>
        /// <param name="creature">The creature whose target will be cleared.</param>
        public void ClearCurrentTarget(uint creature)
        {
            // Remove the VFX from the current target if it exists.
            var (target, _) = GetCurrentTarget(creature);
            if (GetIsObjectValid(target) &&
                GetIsPC(creature))
            {
                PlayerPlugin.ApplyLoopingVisualEffectToObject(creature, target, VisualEffect.None);
            }

            DeleteLocalObject(creature, "SPACE_TARGET");

            if(GetIsPC(creature) && _gui.IsWindowOpen(creature, GuiWindowType.TargetStatus))
                _gui.TogglePlayerWindow(creature, GuiWindowType.TargetStatus);
        }

        /// <summary>
        /// Handles swapping a player's target to the object they attempted to attack using NWN's combat system.
        /// </summary>
        [NWNEventHandler(ScriptName.OnInputAttackObjectBefore)]
        public void SelectTarget()
        {
            var player = OBJECT_SELF;

            if (!_space.IsPlayerInSpaceMode(player)) return;
            EventsPlugin.SkipEvent();

            // Clicking enemies will cause this flag to be true (and we should proceed with target selection)
            // Being attacked by enemies will have this flag set to false (and we should exit without doing anything else)
            var clearAllActions = Convert.ToInt32(EventsPlugin.GetEventData("CLEAR_ALL_ACTIONS"));
            if (clearAllActions == 0) return;

            var target = StringToObject(EventsPlugin.GetEventData("TARGET"));
            var (currentTarget, _) = GetCurrentTarget(player);

            // Targeted the same object - remove it.
            if (currentTarget == target)
            {
                PlayerPlugin.PlaySound(player, ShipSound.TargetCancel, target);
                ClearCurrentTarget(player);
            }
            // Targeted something new. Remove existing target and pick the new one.
            else
            {
                ClearCurrentTarget(player);
                SetCurrentTarget(player, target);
                PlayerPlugin.PlaySound(player, ShipSound.TargetSelect, target);
            }
        }

        /// <summary>
        /// When a creature clicks on a space object, target that object.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSpaceTarget)]
        public void TargetSpaceObject()
        {
            var creature = GetPlaceableLastClickedBy();
            var self = OBJECT_SELF;

            var tag = GetTag(self);

            // Space object not registered with the system.
            if (!_space.IsRegisteredSpaceObject(tag)) return;

            // Register this instance into the cache.
            if (!_spaceObjectInstances.ContainsKey(self))
                _spaceObjectInstances[self] = new ShipStatus();

            var (target, _) = GetCurrentTarget(creature);
            AssignCommand(creature, () => ClearAllActions());

            // Targeted the same object - remove it.
            if (target == self)
            {
                ClearCurrentTarget(creature);
            }
            // Targeted something new. Remove existing target and pick the new one.
            else
            {
                ClearCurrentTarget(creature);
                SetCurrentTarget(creature, self);
            }
        }
    }
}
