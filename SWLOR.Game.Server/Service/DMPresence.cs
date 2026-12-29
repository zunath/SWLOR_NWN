using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NWN.Native.API;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using Vector = NWN.Native.API.Vector;
using Vector2 = System.Numerics.Vector2;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// DM avatar visibility and movement used by the NUI DM toolbar windows.
    /// </summary>
    public static class DMPresence
    {
        // How far from its target the engine's jump action looks for a safe point.
        private const float JumpSearchRadius = 20f;

        private static readonly Dictionary<(string DMId, GuiWindowType Type), uint> _windowTargets = new();
        private static readonly DMAvatarFadeReplies _avatarFadeReplies = new();

        /// <summary>
        /// Returns true when the DM's avatar is visible to players (the native "Appear" state).
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        public static bool GetIsManifested(uint dm)
        {
            dm = GetDM(dm);
            var creature = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(dm);
            return creature?.m_pStats != null && creature.m_pStats.m_bDMManifested != 0;
        }

        /// <summary>
        /// Shows or hides the DM's avatar from players, matching the native Appear and Disappear buttons.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="isManifested">true to appear to players, false to disappear.</param>
        public static void SetIsManifested(uint dm, bool isManifested)
        {
            dm = GetDM(dm);
            // A possessing DM's avatar no longer passes GetIsDM.
            if (!IsControlledByDM(dm))
                return;

            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var creature = server.GetCreatureByGameObjectID(dm);
            if (creature?.m_pStats == null)
                return;

            creature.m_pStats.m_bDMManifested = isManifested ? 1 : 0;
            if (!isManifested)
                creature.PacifyCreature();

            RefreshAvatarFade(dm);

            Log.Write(LogGroup.DM, $"{DescribeDM(dm)} {(isManifested ? "appeared" : "disappeared")} in {GetResRef(GetArea(dm))}.");
        }

        /// <summary>
        /// Fades the DM's avatar on their own screen, or shows it, to match whether players can see it. Nothing is
        /// sent while the DM possesses a creature, so call this again once they return to their avatar.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        public static void RefreshAvatarFade(uint dm)
        {
            dm = GetDM(dm);
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            // The server never tells the DM's client about the change itself. The login state message runs the
            // client's own Appear/Disappear handler, which fades the avatar on the DM's screen like the native button.
            // The client applies it to whatever the DM controls, and this lookup finds no client while they possess one.
            var player = server.GetClientObjectByObjectId(dm);
            if (player == null)
                return;

            var isManifested = GetIsManifested(dm);
            _avatarFadeReplies.Expect(dm, isManifested, Environment.TickCount64);
            server.GetNWSMessage().SendServerToPlayerDungeonMasterLoginState(player, 1, isManifested ? 1 : 0);
        }

        /// <summary>
        /// Returns true when an Appear or Disappear command is the DM's client answering <see cref="RefreshAvatarFade"/>
        /// rather than the DM's own choice. Each message is answered once.
        /// </summary>
        /// <param name="actor">The DM avatar or the creature they possess.</param>
        /// <param name="isManifested">true for an Appear command, false for a Disappear command.</param>
        public static bool IsAvatarFadeReply(uint actor, bool isManifested)
        {
            var dm = GetDM(actor);
            if (!_avatarFadeReplies.IsReply(dm, isManifested, Environment.TickCount64))
                return false;

            // The last reply tells what the DM's screen shows. It is out of date when the DM used a native command
            // while the message it answers was on its way.
            if (!_avatarFadeReplies.IsReplyExpected(dm) && isManifested != GetIsManifested(dm))
                RefreshAvatarFade(dm);

            return true;
        }

        /// <summary>
        /// Moves the DM, or the creature they possess, to a location.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="location">The destination.</param>
        /// <param name="destination">What the DM jumped to, for the DM log.</param>
        public static void JumpTo(uint dm, Location location, string destination)
        {
            var area = GetAreaFromLocation(location);
            var position = GetPositionFromLocation(location);
            var facing = GetFacingFromLocation(location);
            var nearby = DMJumpSpots
                .GetSpotsAround(new Vector2(position.X, position.Y))
                .Select(spot => Location(area, new Vector3(spot.X, spot.Y, position.Z), facing));

            JumpToFirstLanding(dm, nearby.Prepend(location), destination);
        }

        /// <summary>
        /// Moves the DM, or the creature they possess, into an area, wherever in it the engine allows them to land.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="area">The area to jump to.</param>
        /// <param name="destination">What the DM jumped to, for the DM log.</param>
        public static void JumpToArea(uint dm, uint area, string destination)
        {
            JumpToFirstLanding(dm, DMObjectSearch.GetAreaJumpLocations(area), destination);
        }

        /// <summary>
        /// Returns true when the engine would let the DM land at, or near, a location.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="location">The location to check.</param>
        public static bool CanLandAt(uint dm, Location location)
        {
            return TryGetLanding(dm, location, out _);
        }

        /// <summary>
        /// Where a jump to this location puts the creature, which can be up to the search radius away from it.
        /// Returns false when the engine would cancel the jump.
        /// </summary>
        public static bool TryGetLanding(uint dm, Location location, out Location landingLocation)
        {
            landingLocation = null;
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var creature = server.GetCreatureByGameObjectID(GetControlledCreature(dm));
            var area = server.GetAreaByGameObjectID(GetAreaFromLocation(location));
            if (creature?.m_pcPathfindInformation == null || area == null)
                return false;

            // The same search, set up the same way, as the jump action (CNWSCreature::AIActionJumpToPoint).
            var position = GetPositionFromLocation(location);
            var pathfinding = creature.m_pcPathfindInformation;
            pathfinding.ResetInterTileSearchData();
            pathfinding.ResetGridSearchData();
            pathfinding.m_oidSelf = creature.m_idSelf;
            using var target = new Vector { x = position.X, y = position.Y, z = position.Z };
            using var landing = new Vector();
            var isSafe = area.ComputeSafeLocation(target, JumpSearchRadius, pathfinding, 1, landing) == 1;
            pathfinding.ResetInterAreaSearchData();
            if (isSafe)
            {
                landingLocation = Location(
                    GetAreaFromLocation(location),
                    new System.Numerics.Vector3(landing.x, landing.y, landing.z),
                    GetFacingFromLocation(location));
            }

            return isSafe;
        }

        // The engine cancels a jump to a spot it cannot land on and tells no one, so the spot is checked first.
        private static void JumpToFirstLanding(uint dm, IEnumerable<Location> locations, string destination)
        {
            var landing = locations.FirstOrDefault(location => CanLandAt(dm, location));
            if (landing == null)
            {
                SendMessage(dm, "There is nowhere to land there.");
                Log.Write(LogGroup.DM, $"{DescribeDM(dm)} could not jump to {destination}: nowhere to land.");
                return;
            }

            AssignCommand(GetControlledCreature(dm), () =>
            {
                ClearAllActions();
                JumpToLocation(landing);
            });

            Log.Write(LogGroup.DM, $"{DescribeDM(dm)} jumped to {destination} in {GetResRef(GetAreaFromLocation(landing))}.");
        }

        /// <summary>
        /// Brings a creature or player to the DM, or to the creature they possess. Players piloting a ship in
        /// space cannot be summoned, because moving them would move their ship instead.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="target">The creature or player to bring.</param>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Summon(uint dm, uint target)
        {
            if (!GetIsObjectValid(target))
                return "That target no longer exists.";

            // Moving a possessed creature would drag the DM controlling it along.
            if (GetIsDMPossessed(target))
                return "A DM is possessing that creature.";

            if (GetIsPC(target) && Space.IsPlayerInSpaceMode(target))
                return $"{GetName(target)} is piloting a ship in space and cannot be summoned.";

            var controlled = GetControlledCreature(dm);
            var location = GetLocation(controlled);
            AssignCommand(target, () =>
            {
                ClearAllActions();
                JumpToLocation(location);
            });

            Log.Write(LogGroup.DM, $"{DescribeDM(dm)} summoned {GetName(target)} ({GetObjectUUID(target)}) to {GetResRef(GetArea(controlled))}.");
            return string.Empty;
        }

        /// <summary>
        /// Disconnects a player from the server. Written to the DM log.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="player">The player to disconnect.</param>
        public static void Boot(uint dm, uint player)
        {
            Log.Write(LogGroup.DM, $"{DescribeDM(dm)} booted {GetName(player)} ({GetPCPlayerName(player)}) [{GetPCPublicCDKey(player)}] ({GetObjectUUID(player)}).");
            BootPC(player, "You have been disconnected by a DM.");
        }

        /// <summary>
        /// Describes a DM for audit logs.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        public static string DescribeDM(uint dm)
        {
            dm = GetDM(dm);
            // The account and CD key resolve from what the DM controls, which is the possessed creature while possessing.
            var controlled = GetControlledCreature(dm);
            return $"{GetName(dm)} ({GetPCPlayerName(controlled)}) [{GetPCPublicCDKey(controlled)}]";
        }

        /// <summary>
        /// Returns the DM avatar behind a creature a DM possesses, or the object itself.
        /// DM windows opened while possessing a creature belong to that creature's view.
        /// </summary>
        /// <param name="actor">A DM avatar or the creature they possess.</param>
        public static uint GetDM(uint actor)
        {
            return GetIsDMPossessed(actor) ? GetMaster(actor) : actor;
        }

        /// <summary>
        /// Returns the creature a DM is acting through: the creature they possess, or their avatar. Anything else,
        /// including any player from GetFirstPC/GetNextPC, is returned unchanged, so messages, chat, and shader
        /// updates sent to the result reach a possessing DM.
        /// </summary>
        /// <param name="actor">A DM avatar, the creature they possess, or a player.</param>
        public static uint GetControlledCreature(uint actor)
        {
            // GetIsPC is true for whatever a player controls, and false for a possessing DM's avatar.
            if (GetIsPC(actor))
                return actor;

            // Possession only changes the object a player controls; GetFirstPC keeps returning the avatar.
            var controlled = PlayerPlugin.GetGameObject(actor);
            return GetIsDMPossessed(controlled) ? controlled : actor;
        }

        /// <summary>
        /// Returns true when an object from GetFirstPC/GetNextPC belongs to a DM. GetFirstPC keeps returning a DM's
        /// avatar while they possess a creature, and GetIsDM, GetIsDMPossessed, and GetIsPC are all false for the
        /// avatar then, so the creature the player controls is checked too.
        /// </summary>
        /// <param name="player">An object returned by GetFirstPC or GetNextPC.</param>
        public static bool IsControlledByDM(uint player)
        {
            if (GetIsDM(player) || GetIsDMPossessed(player))
                return true;

            var controlled = PlayerPlugin.GetGameObject(player);
            return GetIsDM(controlled) || GetIsDMPossessed(controlled);
        }

        /// <summary>
        /// Returns true when a DM's avatar, or a creature a DM possesses, is in the area.
        /// </summary>
        /// <param name="area">The area to check.</param>
        public static bool IsDMPresentInArea(uint area)
        {
            for (var pc = GetFirstPC(); GetIsObjectValid(pc); pc = GetNextPC())
            {
                if (IsControlledByDM(pc) &&
                    (GetArea(pc) == area || GetArea(GetControlledCreature(pc)) == area))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Opens or closes a DM window on the creature the DM controls, keeping the DM avatar as the window's
        /// owner, the way the /plctools and /music commands do for possessed creatures.
        /// </summary>
        /// <param name="actor">A DM avatar or the creature they possess.</param>
        /// <param name="type">The window to toggle.</param>
        /// <param name="payload">An optional payload for the window.</param>
        /// <param name="tetherObject">An optional object the window closes away from, as in <see cref="Gui.TogglePlayerWindow"/>.</param>
        public static void ToggleWindow(uint actor, GuiWindowType type, GuiPayloadBase payload = null, uint tetherObject = OBJECT_INVALID)
        {
            var dm = GetDM(actor);
            var controlled = GetControlledCreature(dm);

            // After possession starts or ends, the window can still be open on the object the DM no longer
            // controls. Move it to the controlled creature instead of opening a second copy over the same view model.
            var moved = false;
            foreach (var target in GetWindowTargets(dm, type))
            {
                if (target == controlled || !GetIsObjectValid(target) || !Gui.IsWindowOpen(target, type))
                    continue;

                Gui.ClosePlayerWindow(dm, type, target);
                moved = true;
            }

            if (!moved || !Gui.IsWindowOpen(controlled, type))
                Gui.TogglePlayerWindow(dm, type, payload, tetherObject, controlled);

            _windowTargets[(GetObjectUUID(dm), type)] = controlled;
        }

        /// <summary>
        /// Shows a DM window on the creature the DM controls, moving it from any object it was left on.
        /// Unlike <see cref="ToggleWindow"/>, a window already shown in the right place stays open.
        /// </summary>
        /// <param name="actor">A DM avatar or the creature they possess.</param>
        /// <param name="type">The window to show.</param>
        public static void ShowWindow(uint actor, GuiWindowType type)
        {
            var dm = GetDM(actor);
            var controlled = GetControlledCreature(dm);
            foreach (var target in GetWindowTargets(dm, type))
            {
                if (target != controlled && GetIsObjectValid(target) && Gui.IsWindowOpen(target, type))
                    Gui.ClosePlayerWindow(dm, type, target);
            }

            if (!Gui.IsWindowOpen(controlled, type))
                Gui.TogglePlayerWindow(dm, type, uiTarget: controlled);

            _windowTargets[(GetObjectUUID(dm), type)] = controlled;
        }

        /// <summary>
        /// Returns every valid object a window can be shown on for whoever is acting: the actor itself and, for a DM,
        /// the DM avatar and the creature the window was last opened on through <see cref="ToggleWindow"/>.
        /// </summary>
        /// <param name="actor">A player, a DM avatar, or the creature a DM possesses.</param>
        /// <param name="type">The window.</param>
        public static IEnumerable<uint> GetShownOn(uint actor, GuiWindowType type)
        {
            var dm = GetDM(actor);
            var targets = GetIsDM(dm)
                ? GetWindowTargets(dm, type).Append(actor)
                : new[] { actor };
            return targets.Distinct().Where(target => GetIsObjectValid(target));
        }

        // The DM avatar, and the object a window was last opened on through ToggleWindow.
        private static IEnumerable<uint> GetWindowTargets(uint dm, GuiWindowType type)
        {
            yield return dm;
            if (_windowTargets.TryGetValue((GetObjectUUID(dm), type), out var previous) && previous != dm)
                yield return previous;
        }

        /// <summary>
        /// Sends feedback to the DM on the creature they control, so it reaches them while they possess one.
        /// </summary>
        /// <param name="actor">A DM avatar or the creature they possess.</param>
        /// <param name="message">The message.</param>
        public static void SendMessage(uint actor, string message)
        {
            SendMessageToPC(GetControlledCreature(actor), message);
        }

        /// <summary>
        /// Closes a DM window shown on the creature the DM controls.
        /// </summary>
        /// <param name="actor">A DM avatar or the creature they possess.</param>
        /// <param name="type">The window to close.</param>
        public static void CloseWindow(uint actor, GuiWindowType type)
        {
            var dm = GetDM(actor);
            Gui.ClosePlayerWindow(dm, type, GetControlledCreature(dm));
            foreach (var target in GetWindowTargets(dm, type))
            {
                if (GetIsObjectValid(target))
                    Gui.ClosePlayerWindow(dm, type, target);
            }
        }
    }
}
