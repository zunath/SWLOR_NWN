using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    // Ways into and out of a custom area: walk-through links to regular areas, and event arrival points.
    public static partial class AreaEditor
    {
        // Hosted events store an arrival area as a resref; a custom area is stored as this prefix and its Id,
        // because the resref the engine gives it changes with every load.
        private const string ArrivalKeyPrefix = "areaeditor:";

        private const string WaypointResref = "nw_waypoint001";
        // A link end is a square centred on its spot. NWNX takes the distance from the centre to an edge,
        // so the square is twice this wide: 3 m.
        private const float LinkTriggerHalfWidth = 1.5f;
        private const float LinkHoldReach = LinkTriggerHalfWidth + 0.5f;

        // A link end only carries off someone who walks onto it or clicks it, never someone who appears on it:
        // arriving through the other end, a jump from another area, or standing there when the link is made.
        // The engine never raises walk-on events for a DM avatar, so a DM travels by clicking.
        // When a character enters an area, walk-on travel is off for these few seconds.
        private const string AreaArrivalTimeVariable = "AREA_EDITOR_AREA_ARRIVAL_TIME";
        private const int AreaArrivalGraceSeconds = 3;

        // The tag of the link end a character appeared on: the end they stood on when it was made, or the end
        // a link sent them to. Cleared when they step off that end, or the first time it sees them.
        private const string LinkHoldVariable = "AREA_EDITOR_LINK_HOLD";

        private const string InsideTriggerSuffix = "_IN_T";
        private const string OutsideTriggerSuffix = "_OUT_T";

        /// <summary>
        /// The links of a saved area.
        /// </summary>
        public static IReadOnlyList<AreaEditorLink> GetLinks(string id)
        {
            return DB.Get<AreaEditorSavedArea>(id)?.Links ?? new List<AreaEditorLink>();
        }

        /// <summary>
        /// Remembers where the DM stands in a regular area as the outside end of the next link.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string MarkLinkOutside(uint dm)
        {
            if (!IsAuthorized(dm)) return "Only DMs can link areas.";

            var controlled = DMPresence.GetControlledCreature(DMPresence.GetDM(dm));
            var area = GetArea(controlled);
            if (!IsRegularArea(area))
                return "Stand in a regular area for the outside end, not a custom area, an instance or space.";

            var position = GetPosition(controlled);
            var state = GetToolState(dm);
            state.HasPendingLink = true;
            state.PendingLinkAreaResref = GetResRef(area);
            state.PendingLinkX = position.X;
            state.PendingLinkY = position.Y;
            state.PendingLinkZ = position.Z;
            state.PendingLinkFacing = GetFacing(controlled);
            return string.Empty;
        }

        /// <summary>
        /// Links the marked outside spot to where the DM stands inside a custom area.
        /// Characters walking onto either end are sent to the other.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string CreateLink(uint dm, AreaEditorSession session)
        {
            if (session == null || !_sessionsById.ContainsKey(session.Id)) return "That area is not loaded.";
            if (!IsAuthorized(dm)) return "Only DMs can link areas.";

            var busy = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(busy)) return busy;

            var state = GetToolState(dm);
            if (!state.HasPendingLink) return "Mark the outside end first, standing in a regular area.";

            var controlled = DMPresence.GetControlledCreature(DMPresence.GetDM(dm));
            if (GetArea(controlled) != session.Area) return "Stand inside the custom area for the inside end.";

            var saved = DB.Get<AreaEditorSavedArea>(session.Id);
            if (saved == null) return "That area no longer exists.";
            if (saved.Links.Count >= AreaEditorLimits.MaxLinksPerArea)
                return $"An area can have at most {AreaEditorLimits.MaxLinksPerArea} links.";

            var position = GetPosition(controlled);
            var link = new AreaEditorLink
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
                OutsideAreaResref = state.PendingLinkAreaResref,
                OutsideX = state.PendingLinkX,
                OutsideY = state.PendingLinkY,
                OutsideZ = state.PendingLinkZ,
                OutsideFacing = state.PendingLinkFacing,
                InsideX = position.X,
                InsideY = position.Y,
                InsideZ = position.Z,
                InsideFacing = GetFacing(controlled)
            };

            var linkError = CreateLinkObjects(session, link);
            if (!string.IsNullOrEmpty(linkError)) return linkError;

            // The DM stands on the new inside end: it must not carry them off.
            HoldAtLink(controlled, LinkTagPrefix + link.Id + InsideTriggerSuffix);

            saved.Links.Add(link);
            DB.Set(saved);
            state.HasPendingLink = false;
            NoteChange(dm, session);

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} linked custom area '{session.Name}' ({session.Id}) to {link.OutsideAreaResref}.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Removes one link of a saved area, and its objects when the area is loaded.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string RemoveLink(uint dm, string id, string linkId)
        {
            if (!IsAuthorized(dm)) return "Only DMs can unlink areas.";

            var saved = DB.Get<AreaEditorSavedArea>(id);
            var link = saved?.Links.FirstOrDefault(candidate => candidate.Id == linkId);
            if (link == null) return "That link no longer exists.";

            var session = GetSessionById(id);
            if (session != null)
            {
                var busy = CheckCanEdit(dm, session);
                if (!string.IsNullOrEmpty(busy)) return busy;
            }

            saved.Links.Remove(link);
            DB.Set(saved);

            if (session != null)
            {
                NoteChange(dm, session);
                var prefix = LinkTagPrefix + link.Id;
                foreach (var linkObject in session.LinkObjects.Where(o => GetTag(o).StartsWith(prefix, StringComparison.Ordinal)).ToList())
                {
                    DestroyObject(linkObject);
                    session.LinkObjects.Remove(linkObject);
                }
            }

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} removed the link from custom area '{saved.Name}' ({id}) to {link.OutsideAreaResref}.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// What a hosted event stores as its arrival area when the DM stands in a custom area,
        /// or an empty string when the area is not a custom area.
        /// </summary>
        public static string GetArrivalKey(uint area)
        {
            var session = GetSession(area);
            return session == null ? string.Empty : ArrivalKeyPrefix + session.Id;
        }

        /// <summary>
        /// Resolves a stored arrival area that points at a custom area. False when the value is an ordinary resref.
        /// The area is invalid while the custom area is not loaded.
        /// </summary>
        public static bool TryResolveArrivalKey(string key, out uint area)
        {
            area = OBJECT_INVALID;
            if (string.IsNullOrEmpty(key) || !key.StartsWith(ArrivalKeyPrefix, StringComparison.Ordinal)) return false;

            var session = GetSessionById(key.Substring(ArrivalKeyPrefix.Length));
            if (session != null) area = session.Area;
            return true;
        }

        /// <summary>
        /// The name of the custom area a stored arrival area points at, loaded or not. Empty when it is an ordinary resref
        /// or the area was deleted.
        /// </summary>
        public static string GetArrivalKeyName(string key)
        {
            if (string.IsNullOrEmpty(key) || !key.StartsWith(ArrivalKeyPrefix, StringComparison.Ordinal)) return string.Empty;
            return DB.Get<AreaEditorSavedArea>(key.Substring(ArrivalKeyPrefix.Length))?.Name ?? string.Empty;
        }

        private static void CreateLinkObjects(AreaEditorSession session, AreaEditorSavedArea saved)
        {
            foreach (var link in saved.Links)
            {
                var error = CreateLinkObjects(session, link);
                if (!string.IsNullOrEmpty(error))
                    Log.Write(LogGroup.Error, $"Custom area '{saved.Name}' ({saved.Id}): the link to '{link.OutsideAreaResref}' was skipped. {error}");
            }
        }

        // Each end is a waypoint to arrive at and a walk-on transition that leads to the other end's waypoint.
        // A link is built whole or not at all: returns an error message, or an empty string on success.
        private static string CreateLinkObjects(AreaEditorSession session, AreaEditorLink link)
        {
            var outsideArea = Area.GetAreaByResref(link.OutsideAreaResref);
            if (!GetIsObjectValid(outsideArea)) return "The outside area of that link no longer exists.";

            var tag = LinkTagPrefix + link.Id;
            var outside = Location(outsideArea, Vector3(link.OutsideX, link.OutsideY, link.OutsideZ), link.OutsideFacing);
            var inside = Location(session.Area, Vector3(link.InsideX, link.InsideY, link.InsideZ), link.InsideFacing);

            var outsideWaypoint = CreateObject(ObjectType.Waypoint, WaypointResref, outside, false, tag + "_OUT");
            var insideWaypoint = CreateObject(ObjectType.Waypoint, WaypointResref, inside, false, tag + "_IN");
            var outsideTrigger = OBJECT_INVALID;
            var insideTrigger = OBJECT_INVALID;
            if (GetIsObjectValid(outsideWaypoint) && GetIsObjectValid(insideWaypoint))
            {
                outsideTrigger = AreaPlugin.CreateTransition(outsideArea, insideWaypoint, link.OutsideX, link.OutsideY,
                    link.OutsideZ, LinkTriggerHalfWidth, tag + OutsideTriggerSuffix);
                insideTrigger = AreaPlugin.CreateTransition(session.Area, outsideWaypoint, link.InsideX, link.InsideY,
                    link.InsideZ, LinkTriggerHalfWidth, tag + InsideTriggerSuffix);
            }

            var parts = new[] { outsideWaypoint, insideWaypoint, outsideTrigger, insideTrigger };
            if (parts.Any(part => !GetIsObjectValid(part)))
            {
                // One end alone would be a one-way trip.
                foreach (var part in parts.Where(part => GetIsObjectValid(part)))
                    DestroyObject(part);
                return "The link could not be built at those spots. Try other spots.";
            }

            session.LinkObjects.Add(outsideWaypoint);
            session.LinkObjects.Add(insideWaypoint);
            PrepareLinkTrigger(session, outsideTrigger, outsideArea, link.OutsideX, link.OutsideY);
            PrepareLinkTrigger(session, insideTrigger, session.Area, link.InsideX, link.InsideY);
            return string.Empty;
        }

        // A link end sends on whoever walks onto it or clicks it. Players already standing there stay put.
        private static void PrepareLinkTrigger(AreaEditorSession session, uint trigger, uint area, float x, float y)
        {
            if (!GetIsObjectValid(trigger)) return;

            SetEventScript(trigger, EventScript.Trigger_OnObjectEnter, ScriptName.OnAreaEditorLinkEnter);
            SetEventScript(trigger, EventScript.Trigger_OnObjectExit, ScriptName.OnAreaEditorLinkExit);
            SetEventScript(trigger, EventScript.Trigger_OnClicked, ScriptName.OnAreaEditorLinkClick);
            session.LinkObjects.Add(trigger);

            var tag = GetTag(trigger);
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (GetArea(player) != area) continue;

                var position = GetPosition(player);
                if (Math.Abs(position.X - x) <= LinkHoldReach && Math.Abs(position.Y - y) <= LinkHoldReach)
                    HoldAtLink(player, tag);
            }
        }

        [NWNEventHandler(ScriptName.OnAreaEditorLinkEnter)]
        public static void EnterLink()
        {
            var traveller = GetEnteringObject();
            if (IsLinkTraveller(traveller)) UseLink(traveller, OBJECT_SELF, true);
        }

        [NWNEventHandler(ScriptName.OnAreaEditorLinkClick)]
        public static void ClickLink()
        {
            var traveller = GetClickingObject();
            if (IsLinkTraveller(traveller)) UseLink(traveller, OBJECT_SELF, false);
        }

        [NWNEventHandler(ScriptName.OnAreaEditorLinkExit)]
        public static void ExitLink()
        {
            ReleaseLinkHold(GetExitingObject(), OBJECT_SELF);
        }

        /// <summary>
        /// True while a link end is keeping a character who appeared on it from being carried off.
        /// </summary>
        public static bool IsHeldAtLink(uint creature, uint trigger)
        {
            return GetIsObjectValid(creature) && GetIsObjectValid(trigger) &&
                   GetLocalString(creature, LinkHoldVariable) == GetTag(trigger);
        }

        /// <summary>
        /// Frees a character a link end was keeping: they have stepped off it, so walking back on travels.
        /// </summary>
        public static void ReleaseLinkHold(uint creature, uint trigger)
        {
            if (IsHeldAtLink(creature, trigger)) DeleteLocalString(creature, LinkHoldVariable);
        }

        /// <summary>
        /// Notes that a character has just entered an area, which keeps a link end they appear on from carrying them off.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void NoteAreaArrival()
        {
            var entering = GetEnteringObject();
            if (IsLinkTraveller(entering)) MarkArrived(entering);
        }

        /// <summary>
        /// Records that a character entered an area just now.
        /// </summary>
        public static void MarkArrived(uint creature)
        {
            SetLocalInt(creature, AreaArrivalTimeVariable, (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        /// <summary>
        /// Sends a traveller from one end of a link to the other.
        /// Walking on does nothing for a traveller who appeared on this end instead of walking onto it,
        /// so the two ends never pass anyone back and forth. A click always travels.
        /// </summary>
        /// <returns>True when the traveller was sent on.</returns>
        public static bool UseLink(uint traveller, uint trigger, bool walkedOn)
        {
            if (!GetIsObjectValid(traveller) || !GetIsObjectValid(trigger)) return false;

            var held = IsHeldAtLink(traveller, trigger);
            if (held) DeleteLocalString(traveller, LinkHoldVariable);

            if (walkedOn)
            {
                if (held) return false;

                var now = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (now - GetLocalInt(traveller, AreaArrivalTimeVariable) <= AreaArrivalGraceSeconds) return false;
            }

            var destination = GetTransitionTarget(trigger);
            if (!GetIsObjectValid(destination)) return false;

            // The traveller appears on the other end, which must not send them straight back.
            HoldAtLink(traveller, GetOtherEndTag(GetTag(trigger)));
            AssignCommand(traveller, () =>
            {
                ClearAllActions();
                JumpToObject(destination);
            });
            return true;
        }

        // Players, DMs and creatures a DM controls travel through links. Other creatures do not.
        private static bool IsLinkTraveller(uint creature)
        {
            return GetIsObjectValid(creature) && (GetIsPC(creature) || GetIsDM(creature) || GetIsDMPossessed(creature));
        }

        // Keeps the link end a character appears on from carrying them off.
        private static void HoldAtLink(uint creature, string triggerTag)
        {
            SetLocalString(creature, LinkHoldVariable, triggerTag);
        }

        // The tag of the other end of the link a trigger belongs to.
        private static string GetOtherEndTag(string triggerTag)
        {
            if (triggerTag.EndsWith(InsideTriggerSuffix, StringComparison.Ordinal))
                return triggerTag.Substring(0, triggerTag.Length - InsideTriggerSuffix.Length) + OutsideTriggerSuffix;
            if (triggerTag.EndsWith(OutsideTriggerSuffix, StringComparison.Ordinal))
                return triggerTag.Substring(0, triggerTag.Length - OutsideTriggerSuffix.Length) + InsideTriggerSuffix;
            return string.Empty;
        }

        private static void DestroyLinkObjects(AreaEditorSession session)
        {
            foreach (var linkObject in session.LinkObjects)
            {
                if (GetIsObjectValid(linkObject)) DestroyObject(linkObject);
            }

            session.LinkObjects.Clear();
        }

        // The outside end of an area's first usable link, or an invalid location when it has none.
        private static Location GetFirstLinkExit(AreaEditorSavedArea saved)
        {
            foreach (var link in saved?.Links ?? new List<AreaEditorLink>())
            {
                var area = Area.GetAreaByResref(link.OutsideAreaResref);
                if (GetIsObjectValid(area))
                    return Location(area, Vector3(link.OutsideX, link.OutsideY, link.OutsideZ), link.OutsideFacing);
            }

            return Location(OBJECT_INVALID, Vector3(0f, 0f, 0f), 0f);
        }

        // A module area found again by resref after a restart: not a custom area, an instance or space.
        private static bool IsRegularArea(uint area)
        {
            if (!GetIsObjectValid(area) || IsCustomArea(area)) return false;

            var isSpace = GetLocalBool(area, "SPACE") || GetName(area).StartsWith("Space -", StringComparison.Ordinal);
            return !isSpace && Area.GetAreaByResref(GetResRef(area)) == area;
        }
    }
}
