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

        // Links on their way out of a listing, as "<area Id>:<link Id>": removals that have begun, and
        // links being made whose write the database has not confirmed. Either is written to the record
        // of removals before the listing changes, so a write the database does not confirm is undone
        // later, also after a restart. To DMs these links do not exist: they are not listed, not built
        // when the area loads, and taken out of the listing as soon as the database answers.
        private static readonly HashSet<string> _pendingLinkRemovals = new();

        private static bool IsLinkLeaving(string areaId, string linkId)
        {
            return _pendingLinkRemovals.Contains(LinkKey(areaId, linkId));
        }

        /// <summary>
        /// The links of a saved area.
        /// </summary>
        public static IReadOnlyList<AreaEditorLink> GetLinks(string id)
        {
            return (GetSaved(id)?.Links ?? new List<AreaEditorLink>())
                .Where(link => !IsLinkLeaving(id, link.Id))
                .ToList();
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
            // The link made from this mark carries this Id, however often making it is tried.
            state.PendingLinkId = NewLinkId();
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
        /// <returns>
        /// An error message, a note when the link is made but the database has not confirmed it yet,
        /// or an empty string on success.
        /// </returns>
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

            var saved = GetSaved(session.Id);
            if (saved == null) return "That area no longer exists.";

            // A link on its way out never lends its Id, and that includes one an earlier try wrote
            // without the database confirming it: finishing its removal would take the new link.
            if (string.IsNullOrEmpty(state.PendingLinkId) || _pendingLinkRemovals.Contains(LinkKey(session.Id, state.PendingLinkId)))
                state.PendingLinkId = NewLinkId();
            // Links on their way out of the listing leave it with this write, and do not count.
            saved.Links.RemoveAll(candidate => candidate.Id == state.PendingLinkId ||
                                               IsLinkLeaving(session.Id, candidate.Id));
            if (saved.Links.Count >= AreaEditorLimits.MaxLinksPerArea)
                return $"An area can have at most {AreaEditorLimits.MaxLinksPerArea} links.";

            var position = GetPosition(controlled);
            var link = new AreaEditorLink
            {
                Id = state.PendingLinkId,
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

            // The link is recorded as on its way out before the listing is written, and taken off the
            // record once the listing holds it. A write the database does not confirm therefore always
            // leaves a recorded link, which is taken out of the listing again, at the next start too.
            var key = LinkKey(session.Id, link.Id);
            saved.Links.Add(link);
            var addition = AreaEditorStorage.AddRecorded(
                () =>
                {
                    _pendingLinkRemovals.Add(key);
                    WritePendingRemovals();
                },
                () => DB.Set(saved),
                () =>
                {
                    _pendingLinkRemovals.Remove(key);
                    WritePendingRemovals();
                },
                problem => ReportStorageProblem(session.Id, $"Linking to '{link.OutsideAreaResref}': {problem}"));

            if (addition == AreaEditorAddition.NotRecorded || addition == AreaEditorAddition.NotAdded)
            {
                // A link nobody stored must not stay in the world: it would be gone at the next load,
                // and a second try would build another beside it. The mark is kept for that second try.
                DestroyLinkObjects(session, link.Id);
                saved.Links.Remove(link);
                if (addition == AreaEditorAddition.NotAdded)
                {
                    TakeBackLink(session.Id, link.Id, saved, 1);
                }
                else
                {
                    // Nothing was written to the listing. The record may list the link all the same,
                    // which changes nothing, and it is written again without it.
                    _pendingLinkRemovals.Remove(key);
                    SyncPendingRemovals(1);
                }

                return "The database could not store the link. Try again.";
            }

            // The listing holds the link. A record that still lists it is written again until the
            // database takes it; should the server stop first, the link is taken back at the next start.
            var unconfirmed = addition == AreaEditorAddition.Unconfirmed;
            if (unconfirmed) SyncPendingRemovals(1);

            // The DM stands on the new inside end: it must not carry them off.
            HoldAtLink(controlled, LinkTagPrefix + link.Id + InsideTriggerSuffix);
            state.HasPendingLink = false;
            NoteChange(dm, session);

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} linked custom area '{session.Name}' ({session.Id}) to {link.OutsideAreaResref}{(unconfirmed ? "; the database has not confirmed it yet" : string.Empty)}.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, AreaListChanged = true });
            return unconfirmed ? "Link created. The database has not confirmed it yet." : string.Empty;
        }

        // Makes sure the database does not keep a link that is on its way out: one that was removed,
        // or one that was not made because the write reported failure. The first try writes the listing
        // it is given, which is the one the failed write was made from; later tries read the listing
        // again, every half minute until the database takes it. The link is then taken off the record
        // of removals.
        private static void TakeBackLink(string areaId, string linkId, AreaEditorSavedArea listing, int attempt)
        {
            var key = LinkKey(areaId, linkId);
            if (!_pendingLinkRemovals.Contains(key)) return;

            try
            {
                var saved = listing ?? GetSaved(areaId);
                if (saved != null && (saved.Links.RemoveAll(candidate => candidate.Id == linkId) > 0 || listing != null))
                    DB.Set(saved);
                ClearPendingLinkRemoval(key);
                return;
            }
            catch (Exception ex)
            {
                if (attempt % StorageRetriesPerReport == 0)
                    ReportStorageProblem(areaId, $"Link {linkId} may still be stored after {attempt} tries; still trying. {ex}");
            }

            RunLater(StorageRetrySeconds, () => TakeBackLink(areaId, linkId, null, attempt + 1));
        }

        private static void ClearPendingLinkRemoval(string key)
        {
            _pendingLinkRemovals.Remove(key);
            SyncPendingRemovals(1);
        }

        // Finishes a link removal the stored record lists: one an earlier run began and the database
        // did not confirm before the server stopped.
        private static void ResumeLinkRemoval(string key)
        {
            var split = key.LastIndexOf(':');
            if (split <= 0) return;

            var areaId = key.Substring(0, split);
            var linkId = key.Substring(split + 1);
            var session = GetSessionById(areaId);
            if (session != null) DestroyLinkObjects(session, linkId);
            TakeBackLink(areaId, linkId, null, 1);
        }

        private static string NewLinkId()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
        }

        private static string LinkKey(string areaId, string linkId)
        {
            return areaId + ":" + linkId;
        }

        /// <summary>
        /// Removes one link of a saved area, and its objects when the area is loaded. When the database
        /// does not confirm the removal the link goes all the same, and the listing is written again
        /// until the database takes it.
        /// </summary>
        /// <returns>
        /// An error message, a note when the link is removed but the database has not confirmed it yet,
        /// or an empty string on success.
        /// </returns>
        public static string RemoveLink(uint dm, string id, string linkId)
        {
            if (!IsAuthorized(dm)) return "Only DMs can unlink areas.";

            var saved = GetSaved(id);
            var session = GetSessionById(id);
            var link = saved?.Links.FirstOrDefault(candidate => candidate.Id == linkId);
            // A removal the database stored without saying so leaves the link's objects in the world.
            var isLive = session != null && HasLinkObjects(session, linkId);
            if (link == null && !isLive) return "That link no longer exists.";

            if (session != null)
            {
                var busy = CheckCanEdit(dm, session);
                if (!string.IsNullOrEmpty(busy)) return busy;
            }

            var key = LinkKey(id, linkId);
            var confirmed = true;
            if (link != null)
            {
                saved.Links.Remove(link);
                confirmed = AreaEditorStorage.RemoveRecorded(
                    () =>
                    {
                        _pendingLinkRemovals.Add(key);
                        WritePendingRemovals();
                    },
                    () => DB.Set(saved),
                    () => ClearPendingLinkRemoval(key),
                    problem => ReportStorageProblem(id, $"Removing the link to '{link.OutsideAreaResref}': {problem}"));
                if (!confirmed)
                {
                    // The database may have taken the removal all the same, so the link goes either way:
                    // out of the world now, and out of the listing as soon as the database answers,
                    // after a restart too once the record of removals holds it.
                    SyncPendingRemovals(1);
                    TakeBackLink(id, linkId, saved, 1);
                }
            }

            if (session != null)
            {
                NoteChange(dm, session);
                DestroyLinkObjects(session, linkId);
            }

            var unconfirmed = !confirmed && _pendingLinkRemovals.Contains(key);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} removed link {linkId} from custom area '{saved?.Name ?? session.Name}' ({id}){(unconfirmed ? "; the database has not confirmed it yet" : string.Empty)}.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
            return unconfirmed ? "Link removed. The database has not confirmed it yet." : string.Empty;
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
        /// Why a hosted event cannot arrive in an area, or an empty string. Every custom area an event
        /// arrives in is loaded when the server starts, so it must fit among the areas loaded then.
        /// An area that is being removed, or whose removal status is not known yet, takes no arrival point:
        /// finishing the removal would leave the event with nowhere to arrive.
        /// </summary>
        public static string CheckEventArrival(uint area, string eventId)
        {
            var session = GetSession(area);
            if (session == null) return string.Empty;

            var removal = CheckNotBeingRemoved(session.Id);
            if (!string.IsNullOrEmpty(removal)) return removal;

            return AreaEditorLimits.FitsAtStartup(session.Id, GetStartupAreaIds(eventId))
                ? string.Empty
                : $"An event's area loads at startup, and {AreaEditorLimits.MaxLoadedAreas} areas already do.";
        }

        // The saved areas loaded when the server starts: those hosted events arrive in, one event
        // left out when its arrival point is about to move, and those marked to load at start.
        private static HashSet<string> GetStartupAreaIds(string exceptEventId)
        {
            var ids = HostedEvents.GetPossibleArrivals()
                .Where(arrival => arrival.Event.Id != exceptEventId)
                .Select(arrival => arrival.AreaKey)
                .Where(key => key.StartsWith(ArrivalKeyPrefix, StringComparison.Ordinal))
                .Select(key => key.Substring(ArrivalKeyPrefix.Length))
                .ToHashSet();
            ids.UnionWith(GetSavedAreas().Where(saved => saved.LoadAtBoot).Select(saved => saved.Id));
            return ids;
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
            return GetSaved(key.Substring(ArrivalKeyPrefix.Length))?.Name ?? string.Empty;
        }

        private static void CreateLinkObjects(AreaEditorSession session, AreaEditorSavedArea saved)
        {
            // A link on its way out of the listing is not built: it would be left in the world unlisted.
            foreach (var link in saved.Links.Where(link => !IsLinkLeaving(saved.Id, link.Id)))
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

        private static bool HasLinkObjects(AreaEditorSession session, string linkId)
        {
            return GetLinkObjects(session, linkId).Count > 0;
        }

        // The two waypoints and two triggers of one link. Every tag of a link starts with its Id and an underscore.
        private static List<uint> GetLinkObjects(AreaEditorSession session, string linkId)
        {
            var prefix = LinkTagPrefix + linkId + "_";
            return session.LinkObjects
                .Where(linkObject => GetIsObjectValid(linkObject) && GetTag(linkObject).StartsWith(prefix, StringComparison.Ordinal))
                .ToList();
        }

        private static void DestroyLinkObjects(AreaEditorSession session, string linkId)
        {
            foreach (var linkObject in GetLinkObjects(session, linkId))
            {
                DestroyObject(linkObject);
                session.LinkObjects.Remove(linkObject);
            }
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
                if (IsLinkLeaving(saved.Id, link.Id)) continue;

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
