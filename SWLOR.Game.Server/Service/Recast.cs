using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service.AbilityService;

namespace SWLOR.Game.Server.Service
{
    public static class Recast
    {
        // Recast Group Descriptions
        private static readonly Dictionary<RecastGroup, string> _recastDescriptions = new Dictionary<RecastGroup, string>();
        private static readonly Dictionary<RecastGroup, string> _recastNames = new Dictionary<RecastGroup, string>();
        private static readonly HashSet<RecastGroup> _visibleRecastGroups = new HashSet<RecastGroup>();

        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public static void CacheRecastGroups()
        {
            CacheRecastGroupNames();
        }

        /// <summary>
        /// Reads all of the enum values on the RecastGroup enumeration and stores their short name into the cache.
        /// </summary>
        private static void CacheRecastGroupNames()
        {
            _recastDescriptions.Clear();
            _recastNames.Clear();
            _visibleRecastGroups.Clear();

            foreach (var recast in Enum.GetValues(typeof(RecastGroup)).Cast<RecastGroup>())
            {
                var attr = recast.GetAttribute<RecastGroup, RecastGroupAttribute>();
                _recastDescriptions[recast] = attr.ShortName;
                _recastNames[recast] = attr.Name;

                if (attr.IsVisible)
                {
                    _visibleRecastGroups.Add(recast);
                }
            }
        }

        /// <summary>
        /// Retrieves the human-readable name of a recast group.
        /// </summary>
        /// <param name="recastGroup">The recast group to retrieve.</param>
        /// <returns>The name of a recast group.</returns>
        public static string GetRecastGroupName(RecastGroup recastGroup)
        {
            if (!_recastDescriptions.ContainsKey(recastGroup))
                throw new KeyNotFoundException($"Recast group {recastGroup} has not been registered. Did you forget the Description attribute?");

            return _recastDescriptions[recastGroup];
        }

        /// <summary>
        /// Retrieves the full human-readable name of a recast group.
        /// </summary>
        /// <param name="recastGroup">The recast group to retrieve.</param>
        /// <returns>The full name of a recast group.</returns>
        public static string GetRecastGroupDisplayName(RecastGroup recastGroup)
        {
            if (!_recastNames.ContainsKey(recastGroup))
                throw new KeyNotFoundException($"Recast group {recastGroup} has not been registered. Did you forget the Description attribute?");

            return _recastNames[recastGroup];
        }

        /// <summary>
        /// Returns true if a recast group should be shown on player-facing UI.
        /// </summary>
        /// <param name="recastGroup">The recast group to check.</param>
        /// <returns>true if the recast group is visible, false otherwise.</returns>
        public static bool IsRecastGroupVisible(RecastGroup recastGroup)
        {
            return _visibleRecastGroups.Contains(recastGroup);
        }

        /// <summary>
        /// Returns true if a recast delay has not expired yet.
        /// Returns false if there is no recast delay or the time has already passed.
        /// </summary>
        /// <param name="creature">The creature to check</param>
        /// <param name="recastGroup">The recast group to check</param>
        /// <returns>true if recast delay hasn't passed. false otherwise. If true, also returns a string containing a user-readable amount of time they need to wait. Otherwise it will be an empty string.</returns>
        public static (bool, string) IsOnRecastDelay(uint creature, RecastGroup recastGroup)
        {
            if (GetIsDM(creature)) return (false, string.Empty);
            var now = DateTime.UtcNow;

            // Players
            if (GetIsPC(creature) && !GetIsDMPossessed(creature))
            {
                var playerId = GetObjectUUID(creature);
                var dbPlayer = DB.Get<Player>(playerId);
                if (dbPlayer.RecastTimes == null)
                {
                    dbPlayer.RecastTimes = new Dictionary<RecastGroup, DateTime>();
                    DB.Set(dbPlayer);
                    return (false, string.Empty);
                }

                if (!dbPlayer.RecastTimes.ContainsKey(recastGroup)) return (false, string.Empty);

                var timeToWait = Time.GetTimeToWaitLongIntervals(now, dbPlayer.RecastTimes[recastGroup], false);
                return (now < dbPlayer.RecastTimes[recastGroup], timeToWait);
            }
            // NPCs and DM-possessed NPCs
            else
            {
                if (!TryGetNpcRecastTime(creature, recastGroup, out var dateTime))
                {
                    return (false, string.Empty);
                }
                else
                {
                    var timeToWait = Time.GetTimeToWaitLongIntervals(now, dateTime, false);
                    return (now < dateTime, timeToWait);
                }
            }
        }

        /// <summary>
        /// Applies a recast delay on a specific recast group.
        /// If group is invalid or delay amount is less than or equal to zero, nothing will happen.
        /// </summary>
        /// <param name="activator">The activator of the ability.</param>
        /// <param name="group">The recast group to put this delay under.</param>
        /// <param name="delaySeconds">The number of seconds to delay.</param>
        public static void ApplyRecastDelay(uint activator, RecastGroup group, float delaySeconds)
        {
            if (!GetIsObjectValid(activator) || group == RecastGroup.Invalid || delaySeconds <= 0f) return;
            var now = DateTime.UtcNow;
            ApplyRecastDelay(activator, group, now, now.AddSeconds(delaySeconds));
        }

        /// <summary>Publishes an existing cooldown deadline through the regular persistence and icon process.</summary>
        public static void ApplyRecastDelay(uint activator, RecastGroup group, DateTime startedAt, DateTime endsAt,
            string sourceTexture = null, string iconTexture = null)
        {
            if (!GetIsObjectValid(activator) || group == RecastGroup.Invalid || endsAt <= DateTime.UtcNow || endsAt <= startedAt) return;
            if (!GetIsPC(activator) || GetIsDMPossessed(activator))
            {
                SetLocalString(activator, $"ABILITY_RECAST_ID_{(int)group}", RecastTimestamp.Format(endsAt));
            }
            else if (!GetIsDM(activator))
            {
                var dbPlayer = DB.Get<Player>(GetObjectUUID(activator));
                dbPlayer.RecastTimes ??= new Dictionary<RecastGroup, DateTime>();
                dbPlayer.RecastTimes[group] = endsAt;
                DB.Set(dbPlayer);
                AbilityCooldownVisual.ApplyRecastDelay(activator, group, startedAt, endsAt, sourceTexture, iconTexture);
            }
        }

        public static void ReduceRecastDelay(uint activator, RecastGroup group, float reduceSeconds)
        {
            if (!GetIsObjectValid(activator) || group == RecastGroup.Invalid || reduceSeconds <= 0f)
                return;

            if (group == RecastGroup.Capstone)
                return;

            var now = DateTime.UtcNow;

            if (!GetIsPC(activator) || GetIsDMPossessed(activator))
            {
                var localName = $"ABILITY_RECAST_ID_{(int)group}";
                if (!TryGetNpcRecastTime(activator, group, out var dateTime))
                    return;

                if (dateTime <= now)
                {
                    DeleteLocalString(activator, localName);
                    return;
                }

                var reducedDate = dateTime.AddSeconds(-reduceSeconds);
                if (reducedDate <= now)
                {
                    DeleteLocalString(activator, localName);
                }
                else
                {
                    SetLocalString(activator, localName, RecastTimestamp.Format(reducedDate));
                }
            }
            else if (GetIsPC(activator) && !GetIsDM(activator))
            {
                var playerId = GetObjectUUID(activator);
                var dbPlayer = DB.Get<Player>(playerId);
                if (dbPlayer.RecastTimes == null)
                {
                    dbPlayer.RecastTimes = new Dictionary<RecastGroup, DateTime>();
                    DB.Set(dbPlayer);
                    return;
                }

                if (!dbPlayer.RecastTimes.TryGetValue(group, out var unlockDate))
                    return;

                if (unlockDate <= now)
                {
                    dbPlayer.RecastTimes.Remove(group);
                    DB.Set(dbPlayer);
                    AbilityCooldownVisual.ClearRecastDelay(activator, group);
                    return;
                }

                var reducedDate = unlockDate.AddSeconds(-reduceSeconds);
                if (reducedDate <= now)
                {
                    dbPlayer.RecastTimes.Remove(group);
                    AbilityCooldownVisual.ClearRecastDelay(activator, group);
                }
                else
                {
                    dbPlayer.RecastTimes[group] = reducedDate;
                    AbilityCooldownVisual.RefreshRecastDelay(activator, group, reducedDate);
                }

                DB.Set(dbPlayer);
            }
        }

        /// <summary>
        /// Shortens a running cooldown so no more than <paramref name="maxRemainingSeconds"/> remain.
        /// A shorter or finished cooldown is left alone, so this never lengthens one.
        /// </summary>
        public static void LimitRecastDelay(uint activator, RecastGroup group, float maxRemainingSeconds)
        {
            if (!GetIsObjectValid(activator) || group == RecastGroup.Invalid || GetIsDM(activator) ||
                !TryGetRecastEndsAt(activator, group, out var endsAt))
                return;

            var excessSeconds = (endsAt - DateTime.UtcNow).TotalSeconds - Math.Max(0f, maxRemainingSeconds);
            if (excessSeconds > 0)
                ReduceRecastDelay(activator, group, (float)excessSeconds);
        }

        private static bool TryGetRecastEndsAt(uint creature, RecastGroup group, out DateTime endsAt)
        {
            if (GetIsPC(creature) && !GetIsDMPossessed(creature))
            {
                endsAt = default;
                var dbPlayer = DB.Get<Player>(GetObjectUUID(creature));
                return dbPlayer?.RecastTimes != null && dbPlayer.RecastTimes.TryGetValue(group, out endsAt);
            }

            return TryGetNpcRecastTime(creature, group, out endsAt);
        }

        private static bool TryGetNpcRecastTime(uint creature, RecastGroup group, out DateTime endsAt)
        {
            var localName = $"ABILITY_RECAST_ID_{(int)group}";
            var value = GetLocalString(creature, localName);
            if (RecastTimestamp.TryParse(value, out endsAt))
                return true;

            // A malformed local must not interrupt the creature's ability processing.
            if (!string.IsNullOrEmpty(value))
                DeleteLocalString(creature, localName);

            return false;
        }
    }
}
