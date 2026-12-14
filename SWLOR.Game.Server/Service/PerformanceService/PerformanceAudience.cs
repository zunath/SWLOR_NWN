using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.FrameProfilerService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.Game.Server.Service.StatusEffectService;

namespace SWLOR.Game.Server.Service.PerformanceService
{
    /// <summary>
    /// The audience side of Performance: one module-wide tick a minute turns watching into banked Inspired, cleared XP
    /// debt and Performance XP for the performers. The decisions live in pure classes (follow choice, watch plan,
    /// composition, Flourish payouts); this class reads the engine, applies the results and keeps what the next tick needs.
    /// </summary>
    public static class PerformanceAudience
    {
        private const string SkippedMessage = "Performance audience skipped a participant: PlayerId={PlayerId}";

        private static readonly Dictionary<uint, PerformanceAudienceState> _states = new();
        private static readonly Dictionary<uint, PerformancePerformerState> _performerStates = new();
        private static readonly Dictionary<uint, List<PerformerSnapshot>> _bandsByArea = new();
        private static readonly List<PerformerSnapshot> _scratchPartners = new();
        private static IDisposable _tickSchedule;
        private static int _tickNumber;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void StartAudienceTick()
        {
            _tickSchedule?.Dispose();
            _tickSchedule = Scheduler.ScheduleRepeating(
                OnAudienceTick, TimeSpan.FromSeconds(PerformanceAudienceRules.TickSeconds));
        }

        /// <summary>
        /// Gives a leaving watcher back the Inspired time frozen while they watched. Disconnect-before runs ahead of
        /// module exit, where StatusEffect stores the live countdown that is reconciled when the player returns.
        /// </summary>
        [NWNEventHandler(ScriptName.OnClientDisconnectBefore)]
        public static void RestoreFrozenInspiredOnDisconnect()
        {
            if (_states.TryGetValue(OBJECT_SELF, out var state))
                StopWatching(state);
        }

        [NWNEventHandler(ScriptName.OnModuleExit)]
        public static void ForgetExitingPlayer()
        {
            _states.Remove(GetExitingObject());
        }

        /// <summary>
        /// Picks the performer a watcher follows for that performer's kind (dancer or musician); the Watching window calls this.
        /// The choice holds while the performer stays in range, and the strongest performer is followed otherwise.
        /// </summary>
        public static bool Follow(uint watcher, uint performer)
        {
            if (watcher == performer ||
                !GetIsObjectValid(watcher) ||
                !Performance.TryGetSession(performer, out var session))
                return false;

            var state = GetState(watcher);
            if (session.Kind == PerformanceKind.Dance)
                state.DancerChoice = performer;
            else
                state.MusicianChoice = performer;

            return true;
        }

        /// <summary>Drops the watcher's pick of this performer, so they go back to following the strongest of that kind.</summary>
        public static bool Unfollow(uint watcher, uint performer)
        {
            if (performer == 0 || !_states.TryGetValue(watcher, out var state))
                return false;

            var cleared = false;
            if (state.DancerChoice == performer)
            {
                state.DancerChoice = 0;
                cleared = true;
            }

            if (state.MusicianChoice == performer)
            {
                state.MusicianChoice = 0;
                cleared = true;
            }

            return cleared;
        }

        /// <summary>
        /// A Flourish banks minutes for every watcher past their warm-up who follows the performer, at most once per two
        /// minutes each. Two performers who Flourish within two seconds of each other double it for both audiences.
        /// </summary>
        public static void OnFlourish(PerformanceSession session)
        {
            var now = session.LastFlourishUtc ?? DateTime.UtcNow;
            var performer = session.Performer;
            var range = GetPerformerRange(performer);
            var baseMinutes = GetFlourishBaseMinutes(session);

            var partner = FindSynchronizedFlourish(session, now, range, out var partnerBaseMinutes, out var partnerRange);
            var synchronized = partner != null;

            foreach (var state in _states.Values)
            {
                // The same rules as the tick's watcher pass: a Flourish pays now, not after the next check.
                if (!state.IsWarmedUp || !CanWatchNow(state.Creature))
                    continue;

                var watcherBase = 0;
                if (state.Follows(performer) && IsInRange(state.Creature, performer, range))
                    watcherBase = baseMinutes;
                if (synchronized && state.Follows(partner.Performer) && IsInRange(state.Creature, partner.Performer, partnerRange))
                    watcherBase = Math.Max(watcherBase, partnerBaseMinutes);

                if (watcherBase > 0)
                    BankFlourish(state, watcherBase, synchronized, now);
            }
        }

        /// <summary>
        /// Removes an ended performer from audience choices and updates the songs heard in the area.
        /// </summary>
        public static void OnSessionEnded(PerformanceSession session, PerformanceEndReason reason)
        {
            var performer = session.Performer;
            _performerStates.Remove(performer);

            foreach (var state in _states.Values)
            {
                // The cached view must not offer the ended performer until the next tick rebuilds it.
                if (state.LastEntry is { } entry)
                {
                    entry.Candidates.RemoveAll(candidate => candidate.Performer == performer);
                    if (entry.Dancer?.Performer == performer)
                        entry.Dancer = null;
                    if (entry.Musician?.Performer == performer)
                        entry.Musician = null;
                }

                if (state.DancerChoice == performer)
                    state.DancerChoice = 0;
                if (state.MusicianChoice == performer)
                    state.MusicianChoice = 0;
                if (state.FollowedDancer == performer)
                    state.FollowedDancer = 0;

                if (state.FollowedMusician == performer)
                    state.FollowedMusician = 0;
            }

            if (session.Kind == PerformanceKind.Music)
                RefreshAreaBands(session.Area);
        }

        private static void OnAudienceTick()
        {
            var profilerStart = FrameProfiler.Start();
            try
            {
                RunTick(DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                Log.WriteError(ex, "Performance audience tick failed");
            }
            finally
            {
                FrameProfiler.Stop(FrameMetric.Scheduler, profilerStart, "PerformanceAudienceTick");
            }
        }

        private static void RunTick(DateTime now)
        {
            _tickNumber++;

            var sessions = Performance.GetSessions();
            _bandsByArea.Clear();
            if (sessions.Count == 0)
            {
                ReleaseUnseenStates();
                return;
            }

            var shows = BuildShows(sessions);
            foreach (var show in shows.Values)
            {
                if (show.Performers.Exists(performer => performer.Kind == PerformanceKind.Music))
                    _bandsByArea[show.Area] = show.Performers;
            }
            if (shows.Count > 0)
            {
                CollectWatchers(shows);

                var compositions = new Dictionary<(uint, uint, int), InspiredEffectData>();
                foreach (var show in shows.Values)
                    ServeShow(show, compositions, now);
            }

            ReleaseUnseenStates();
        }

        private static Dictionary<uint, PerformanceAreaShow> BuildShows(IEnumerable<PerformanceSession> sessions)
        {
            var shows = new Dictionary<uint, PerformanceAreaShow>();
            foreach (var session in sessions)
            {
                try
                {
                    AddPerformer(shows, session);
                }
                catch (Exception ex)
                {
                    Log.WriteError(ex, SkippedMessage, session.PlayerId);
                }
            }

            foreach (var show in shows.Values)
                PerformanceShow.Prepare(show.Performers);

            return shows;
        }

        private static void AddPerformer(Dictionary<uint, PerformanceAreaShow> shows, PerformanceSession session)
        {
            var performer = session.Performer;
            if (!GetIsObjectValid(performer))
                return;

            var area = GetArea(performer);
            if (!GetIsObjectValid(area))
                return;

            if (!_performerStates.TryGetValue(performer, out var performerState))
            {
                var song = session.Kind == PerformanceKind.Music
                    ? PerformanceSongs.ChooseSong(session.PlayerId, Performance.GetPreference(performer).SongTrackId)
                    : -1;
                performerState = new PerformancePerformerState(session.StartedUtc, song);
                _performerStates[performer] = performerState;
            }

            var venue = PerformanceVenue.Combine(
                PerformanceVenue.GetAreaRating(area), PerformanceVenue.HasDanceFloorNearby(performer));
            var snapshot = PerformerSnapshotBuilder.Build(session, venue, performerState.SongTrackId);

            if (!shows.TryGetValue(area, out var show))
            {
                show = new PerformanceAreaShow(area);
                shows[area] = show;
            }

            show.Performers.Add(snapshot);
        }

        /// <summary>
        /// One pass over the online players finds every watcher: a player character in a show's area who is not performing,
        /// not in combat, within range of at least one performer, and the first of their public CD key.
        /// </summary>
        private static void CollectWatchers(Dictionary<uint, PerformanceAreaShow> shows)
        {
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (!shows.TryGetValue(GetArea(player), out var show))
                    continue;

                if (!GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player) ||
                    GetIsDead(player) || GetIsInCombat(player) ||
                    Performance.TryGetSession(player, out _))
                    continue;

                var position = GetPosition(player);
                List<PerformerSnapshot> candidates = null;
                foreach (var performer in show.Performers)
                {
                    if (!PerformanceAudienceRules.IsWithinRange(position, performer.Position, performer.RangeMeters))
                        continue;

                    candidates ??= new List<PerformerSnapshot>();
                    candidates.Add(performer);
                }

                if (candidates == null || !show.CdKeys.Add(GetPCPublicCDKey(player)))
                    continue;

                show.Watchers.Add(new PerformanceWatcherEntry(player, position, candidates));
            }
        }

        private static void ServeShow(
            PerformanceAreaShow show,
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            DateTime now)
        {
            foreach (var entry in show.Watchers)
            {
                var state = GetState(entry.Player);
                state.LastSeenTick = _tickNumber;
                entry.State = state;
                PerformanceFollow.Apply(entry, state);

                foreach (var candidate in entry.Candidates)
                    candidate.WatcherCount++;
                if (entry.Dancer != null)
                    entry.Dancer.Crowd++;
                if (entry.Musician != null)
                    entry.Musician.Crowd++;
            }

            foreach (var entry in show.Watchers)
            {
                try
                {
                    ServeWatcher(show, entry, compositions, now);
                }
                catch (Exception ex)
                {
                    Log.WriteError(ex, SkippedMessage, GetObjectUUID(entry.Player));
                }
            }

            foreach (var performer in show.Performers)
            {
                try
                {
                    ServePerformer(show, performer, compositions, now);
                }
                catch (Exception ex)
                {
                    Log.WriteError(ex, SkippedMessage, performer.Session?.PlayerId);
                }
            }
        }

        private static void ServeWatcher(
            PerformanceAreaShow show,
            PerformanceWatcherEntry entry,
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            DateTime now)
        {
            var report = new PerformanceWatcherReport();
            try
            {
                PayWatcher(show, entry, compositions, now, report);
                UpdateWatchingWindow(show, entry, compositions, report);
            }
            finally
            {
                report.DbPlayer = null;
            }
        }

        private static void PayWatcher(
            PerformanceAreaShow show,
            PerformanceWatcherEntry entry,
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            DateTime now,
            PerformanceWatcherReport report)
        {
            var watcher = entry.Player;
            var state = entry.State;
            state.WatchingSinceUtc ??= now;
            state.ContinuousMinutes = PerformanceAudienceRules.WatchedMinutes(state.WatchingSinceUtc.Value, now);

            var plan = PerformanceWatchPlan.Create(
                state.ContinuousMinutes, entry.Dancer, entry.Musician, PerformanceAudienceRules.TroupeCount(entry.Candidates));
            state.CapMinutes = plan.CapMinutes;
            report.Plan = plan;

            var existing = StatusEffect.GetStatusEffect<InspiredStatusEffect>(watcher);
            var hasEffect = existing != null;
            var frozenSeconds = PerformanceAudienceRules.FrozenRemainingSeconds(
                hasEffect ? existing.GetRemainingDurationSeconds(now) : 0.0,
                hasEffect && state.HasFrozenRemaining,
                state.FrozenRemainingSeconds);
            report.RemainingSeconds = frozenSeconds;

            if (!plan.IsPaying)
            {
                // During the warm-up nothing is banked, but Inspired the watcher already holds does not run down while they watch.
                if (hasEffect)
                {
                    PerformanceInspiredApplier.SetRemaining(watcher, PerformanceAudienceRules.HeldSeconds(frozenSeconds));
                    state.HasFrozenRemaining = true;
                    state.FrozenRemainingSeconds = frozenSeconds;
                }

                return;
            }

            var composition = Compose(compositions, entry.Dancer, entry.Musician, plan.Venue);
            var remainingSeconds = PerformanceAudienceRules.BankedRemainingSeconds(
                frozenSeconds, plan.BankedMinutes, plan.CapMinutes);
            report.RemainingSeconds = remainingSeconds;
            PerformanceInspiredApplier.Apply(watcher, composition, remainingSeconds, plan.BankedMinutes > 0);
            state.HasFrozenRemaining = true;
            state.FrozenRemainingSeconds = remainingSeconds;

            if (!hasEffect)
                SendMessageToPC(watcher, $"The performance inspires you. (+{composition.XPBonusPercent}% skill XP while Inspired)");

            ClearDebt(watcher, plan.DebtClearPercent, report);
        }

        // At most one player read and one write per watcher per tick, and only when some debt was cleared.
        private static void ClearDebt(uint watcher, int percent, PerformanceWatcherReport report)
        {
            if (percent <= 0)
                return;

            var dbPlayer = LoadPlayer(watcher, report);
            if (dbPlayer == null)
                return;

            report.XpDebt = dbPlayer.XPDebt;
            var cleared = PerformanceMath.DebtCleared(dbPlayer.XPDebt, percent);
            if (cleared <= 0)
                return;

            dbPlayer.XPDebt -= cleared;
            DB.Set(dbPlayer);
            report.XpDebt = dbPlayer.XPDebt;
            report.DebtCleared = cleared;
            SendMessageToPC(watcher, $"The performance clears {cleared} XP of your debt. (Remaining: {dbPlayer.XPDebt})");
        }

        // The one place the tick reads a watcher's player record, so the debt and the Watching window share a single read.
        private static Player LoadPlayer(uint watcher, PerformanceWatcherReport report)
        {
            return report.DbPlayer ??= DB.Get<Player>(GetObjectUUID(watcher));
        }

        /// <summary>
        /// Opens the Watching window for a watcher after their first counted minute, unless they closed it for this show, and
        /// shows this tick's numbers in it. A window that is closed costs nothing beyond the open check.
        /// </summary>
        private static void UpdateWatchingWindow(
            PerformanceAreaShow show,
            PerformanceWatcherEntry entry,
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            PerformanceWatcherReport report)
        {
            var watcher = entry.Player;
            var state = entry.State;

            // A different show is a fresh start: a window the player closed for the last one may open again.
            if (state.WatchingArea != show.Area)
            {
                state.WatchingArea = show.Area;
                state.WatchingDismissed = false;
            }

            // The window opens itself only after the first counted minute, so walking past a show does not open it.
            var isOpen = PerformanceWindows.IsWatchingOpen(watcher);
            if (!isOpen && !state.WatchingDismissed && state.ContinuousMinutes > 0)
                isOpen = PerformanceWindows.OpenWatching(watcher);

            if (!isOpen)
            {
                state.LastEntry = null;
                state.LastReport = null;
                return;
            }

            if (report.XpDebt < 0)
                report.XpDebt = LoadPlayer(watcher, report)?.XPDebt ?? -1;

            // Kept so a Follow click can redraw the window from this tick's numbers without waiting for the next tick.
            report.DbPlayer = null;
            state.LastEntry = entry;
            state.LastReport = report;

            var composition = Compose(compositions, entry.Dancer, entry.Musician, report.Plan.Venue);
            PerformanceWindows.ShowWatching(watcher, BuildWatchView(state, entry, report, report.Plan, composition));
        }

        private static PerformanceWatchView BuildWatchView(
            PerformanceAudienceState state,
            PerformanceWatcherEntry entry,
            PerformanceWatcherReport report,
            PerformanceWatchPlan plan,
            InspiredEffectData composition)
        {
            var watcher = entry.Player;
            return PerformanceWatchViewBuilder.Build(
                entry.Candidates,
                entry.Dancer,
                entry.Musician,
                plan,
                state.ContinuousMinutes,
                report.RemainingSeconds,
                report.XpDebt,
                report.DebtCleared,
                composition,
                performer => state.GetName(performer, _tickNumber, () => PlayerName.GetDisplayName(watcher, performer)),
                state.DancerChoice,
                state.MusicianChoice);
        }

        /// <summary>
        /// The Watching window's content from the last audience tick, or null when the watcher is not being served.
        /// A window that opens between ticks starts from it.
        /// </summary>
        public static PerformanceWatchView BuildWatchingView(uint watcher)
        {
            if (!_states.TryGetValue(watcher, out var state) || state.LastEntry == null || state.LastReport == null)
                return null;

            var entry = state.LastEntry;
            var report = state.LastReport;
            var composition = PerformanceInspiredComposer.Compose(entry.Dancer, entry.Musician, report.Plan.Venue);
            return BuildWatchView(state, entry, report, report.Plan, composition);
        }

        /// <summary>
        /// Redraws the Watching window after a Follow click. The followed performers and the banking rate change at once;
        /// the Inspired and debt numbers stay as the last tick left them.
        /// </summary>
        public static void RefreshWatching(uint watcher)
        {
            if (!_states.TryGetValue(watcher, out var state) ||
                state.LastEntry == null ||
                state.LastReport == null)
                return;

            // The follow and its cap change now, not at the next tick, so a Flourish before then reaches the performer
            // just picked and banks against that performer's cap.
            var entry = state.LastEntry;
            PerformanceFollow.Apply(entry, state);
            UpdateBandMusic(watcher);
            var plan = PerformanceWatchPlan.Create(
                state.ContinuousMinutes, entry.Dancer, entry.Musician, PerformanceAudienceRules.TroupeCount(entry.Candidates));
            state.CapMinutes = plan.CapMinutes;

            if (!PerformanceWindows.IsWatchingOpen(watcher))
                return;

            var composition = PerformanceInspiredComposer.Compose(entry.Dancer, entry.Musician, plan.Venue);
            PerformanceWindows.ShowWatching(watcher, BuildWatchView(state, entry, state.LastReport, plan, composition));
        }

        /// <summary>
        /// A watcher who closes the Watching window keeps it closed until they start watching a new show. A window closed
        /// because they changed area, or stopped watching, is not their choice and does not count.
        /// </summary>
        public static void OnWatchingWindowClosed(uint watcher)
        {
            if (_states.TryGetValue(watcher, out var state) &&
                state.WatchingArea != 0 &&
                GetArea(watcher) == state.WatchingArea)
            {
                state.WatchingDismissed = true;
            }
        }

        /// <summary>
        /// The Watching window's "Play the performer's song" box. Clearing it hands the watcher their own music back at once;
        /// checking it brings the band they follow back without waiting for the next tick.
        /// </summary>
        public static void SetPlayPerformerSong(uint watcher, bool play)
        {
            Performance.GetPreference(watcher).PlayPerformerSong = play;
            UpdateBandMusic(watcher);
        }

        /// <summary>A change to the leader's song reaches the whole band and its listeners.</summary>
        public static void SetPerformerSong(uint performer, int trackId)
        {
            if (_performerStates.TryGetValue(performer, out var performerState))
                performerState.SongTrackId = trackId;
            RefreshAreaBands(GetArea(performer));
        }

        private static void ServePerformer(
            PerformanceAreaShow show,
            PerformerSnapshot performer,
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            DateTime now)
        {
            var state = GetState(performer.Performer);
            state.LastSeenTick = _tickNumber;

            // Performing interrupts watching, as leaving range does. OnPerformanceStarted already did this; a performer
            // whose start was missed (a reload) is caught here.
            InterruptWatching(state);

            // Practice, with no watcher in range, earns no Inspired.
            if (PerformanceAudienceRules.IsLiveShow(performer.WatcherCount))
                InspirePerformer(show, performer, state, compositions, now);

            PayPerformerXp(performer, now);
            ShowAudienceInCueWindow(show, performer);
        }

        // The performer's cue window learns who is watching once a minute, here, and never from the beat loop.
        private static void ShowAudienceInCueWindow(PerformanceAreaShow show, PerformerSnapshot performer)
        {
            if (performer.Session?.View is { IsOpen: true } view)
                view.ShowAudience(PerformanceWindows.BuildAudienceInfo(show, performer));
        }

        // A performer in a live show is Inspired by their own part and by the other kind of performer they follow.
        // They never count toward anyone's crowd, and they hold Inspired only for a short while rather than banking it.
        private static void InspirePerformer(
            PerformanceAreaShow show,
            PerformerSnapshot performer,
            PerformanceAudienceState state,
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            DateTime now)
        {
            var otherKind = performer.Kind == PerformanceKind.Dance ? PerformanceKind.Music : PerformanceKind.Dance;
            _scratchPartners.Clear();
            foreach (var other in show.Performers)
            {
                if (other.Kind == otherKind &&
                    PerformanceAudienceRules.IsWithinRange(performer.Position, other.Position, other.RangeMeters))
                    _scratchPartners.Add(other);
            }

            var otherIsDancer = otherKind == PerformanceKind.Dance;
            var followed = PerformanceFollow.Choose(
                _scratchPartners,
                otherKind,
                otherIsDancer ? state.DancerChoice : state.MusicianChoice,
                otherIsDancer ? state.FollowedDancer : state.FollowedMusician);
            if (otherIsDancer)
                state.FollowedDancer = followed?.Performer ?? 0;
            else
                state.FollowedMusician = followed?.Performer ?? 0;

            var dancer = performer.Kind == PerformanceKind.Dance ? performer : followed;
            var musician = performer.Kind == PerformanceKind.Music ? performer : followed;
            var venue = Math.Max(performer.Venue, followed?.Venue ?? 0);
            var composition = Compose(compositions, dancer, musician, venue);

            var remainingSeconds = Math.Max(
                PerformanceInspiredApplier.GetRemainingSeconds(performer.Performer, now),
                PerformanceAudienceRules.PerformerInspiredSeconds);
            PerformanceInspiredApplier.Apply(performer.Performer, composition, remainingSeconds, false);
        }

        // One Performance XP award per performer per tick. A first tick shorter than a minute pays only the time performed.
        private static void PayPerformerXp(PerformerSnapshot performer, DateTime now)
        {
            if (!_performerStates.TryGetValue(performer.Performer, out var performerState))
                return;

            var since = performerState.LastPaidUtc > performer.StartedUtc ? performerState.LastPaidUtc : performer.StartedUtc;
            var elapsedSeconds = Math.Clamp((now - since).TotalSeconds, 0.0, PerformanceAudienceRules.TickSeconds);
            performerState.LastPaidUtc = now;

            var xp = PerformanceMath.PerformerXP(
                PerformanceMath.PerformanceXPPerMinute, performer.Quality, performer.Crowd, performer.Tempo);
            xp = (int)Math.Round(xp * elapsedSeconds / PerformanceAudienceRules.TickSeconds, MidpointRounding.AwayFromZero);
            if (xp > 0)
                Skill.GiveSkillXP(performer.Performer, SkillType.Performance, xp);
        }

        private static void RefreshAreaBands(uint area)
        {
            var sessions = Performance.GetSessions().Where(session => session.Area == area && session.Kind == PerformanceKind.Music);
            var shows = BuildShows(sessions);
            if (shows.TryGetValue(area, out var show))
                _bandsByArea[area] = show.Performers;
            else
                _bandsByArea.Remove(area);

            foreach (var player in Area.GetPlayersInArea(area))
                UpdateBandMusic(player);
        }

        private static void UpdateBandMusic(uint player)
        {
            _states.TryGetValue(player, out var state);
            if (_bandsByArea.Count == 0 && state?.BandTrackId == null)
                return;

            if (!GetIsObjectValid(player))
                return;

            var area = GetArea(player);
            if (!GetIsObjectValid(area))
                return;
            int? track = null;
            if (_bandsByArea.TryGetValue(area, out var performers) && GetIsPC(player) &&
                !GetIsDM(player) && !GetIsDMPossessed(player) && !GetIsDead(player) && !GetIsInCombat(player))
            {
                var playing = Performance.TryGetSession(player, out var session) && session.Kind == PerformanceKind.Music;
                track = PerformanceFollow.BandTrackForListener(performers, GetPosition(player), player, playing,
                    Performance.GetPreference(player).PlayPerformerSong, state?.MusicianChoice ?? 0, state?.FollowedMusician ?? 0);
            }

            if (!track.HasValue)
            {
                if (state?.BandTrackId != null)
                    RestoreMusic(state);
                return;
            }

            if (state?.BandTrackId == track && state.BandArea == area)
                return;

            Music.PlayTemporaryTrack(player, track.Value);
            state ??= GetState(player);
            state.BandTrackId = track;
            state.BandArea = area;
        }

        /// <summary>
        /// Changing area interrupts watching even when the next tick finds the player at another show, and it replaces
        /// the client's music, so the heartbeat checks which band is in range again.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void StopWatchingOnAreaEnter()
        {
            var player = GetEnteringObject();
            ForgetBandSong(player);
            if (_states.TryGetValue(player, out var state))
                StopWatching(state);
        }

        /// <summary>
        /// Stepping out of every performer's range, or into combat, interrupts watching. The minute tick would miss a gap
        /// shorter than a minute, so each player's heartbeat checks their music and watch progress.
        /// </summary>
        [NWNEventHandler(ScriptName.OnPlayerHeartbeat)]
        public static void StopWatchingWhenOutOfRange()
        {
            var player = OBJECT_SELF;
            UpdateBandMusic(player);
            if (!_states.TryGetValue(player, out var state) || !state.WatchingSinceUtc.HasValue)
                return;

            if (!GetIsInCombat(player) && IsCoveredByAnyPerformer(player))
                return;

            InterruptWatching(state);
        }

        private static bool CanWatchNow(uint player)
        {
            return GetIsObjectValid(player) &&
                   !GetIsDead(player) &&
                   !GetIsInCombat(player) &&
                   !Performance.TryGetSession(player, out _);
        }

        private static bool IsCoveredByAnyPerformer(uint watcher)
        {
            foreach (var session in Performance.GetSessions())
            {
                var performer = session.Performer;
                if (performer != watcher && IsInRange(watcher, performer, GetPerformerRange(performer)))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Starting a performance interrupts watching at once, so starting and stopping between two ticks cannot keep
        /// the warm-up or the frozen Inspired.
        /// </summary>
        public static void OnPerformanceStarted(uint performer)
        {
            if (_states.TryGetValue(performer, out var state))
                InterruptWatching(state);
            if (Performance.TryGetSession(performer, out var session) && session.Kind == PerformanceKind.Music)
                RefreshAreaBands(session.Area);
        }

        // The warm-up starts over. Picked performers are kept.
        private static void InterruptWatching(PerformanceAudienceState state)
        {
            if (!state.IsWatching)
                return;

            StopWatching(state);
            // After StopWatching, so the window closing is not taken for the watcher choosing to hide it.
            if (GetIsObjectValid(state.Creature))
                PerformanceWindows.CloseWatching(state.Creature);
        }

        /// <summary>
        /// Something else replaced the player's music, such as their own music player, so the band song they follow is
        /// sent again on their heartbeat.
        /// </summary>
        public static void ForgetBandSong(uint player)
        {
            if (_states.TryGetValue(player, out var state))
            {
                state.BandTrackId = null;
                state.BandArea = 0;
            }
        }

        /// <summary>Death clears Inspired, so a watcher revived in range starts the warm-up over instead of resuming it.</summary>
        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public static void StopWatchingOnDeath()
        {
            if (_states.TryGetValue(GetLastPlayerDied(), out var state))
                StopWatching(state);
        }

        /// <summary>
        /// Clears a player's watching state. While they watched, each tick held their Inspired at a stored remainder (with
        /// padding so it outlasts the gap to the next tick); that stored remainder is what they leave with.
        /// </summary>
        private static void StopWatching(PerformanceAudienceState state)
        {
            if (state.HasFrozenRemaining && GetIsObjectValid(state.Creature) &&
                StatusEffect.GetStatusEffect<InspiredStatusEffect>(state.Creature) != null)
            {
                PerformanceInspiredApplier.SetRemaining(state.Creature, state.FrozenRemainingSeconds);
            }

            state.StopWatching();
        }

        private static void RestoreMusic(PerformanceAudienceState state)
        {
            if (state.BandTrackId.HasValue && GetIsObjectValid(state.Creature))
                Music.RestoreBackgroundMusic(state.Creature);

            state.BandTrackId = null;
            state.BandArea = 0;
        }

        private static InspiredEffectData Compose(
            Dictionary<(uint, uint, int), InspiredEffectData> compositions,
            PerformerSnapshot dancer,
            PerformerSnapshot musician,
            int venue)
        {
            var key = (dancer?.Performer ?? 0u, musician?.Performer ?? 0u, venue);
            if (!compositions.TryGetValue(key, out var composition))
            {
                composition = PerformanceInspiredComposer.Compose(dancer, musician, venue);
                compositions[key] = composition;
            }

            return composition;
        }

        // A player who left every show forgets their warm-up. Their music follows their current position.
        private static void ReleaseUnseenStates()
        {
            if (_states.Count == 0)
                return;

            List<uint> forgotten = null;
            foreach (var state in _states.Values)
            {
                if (state.LastSeenTick == _tickNumber)
                    continue;

                InterruptWatching(state);

                if ((!state.HasChoice && !state.BandTrackId.HasValue) || !GetIsObjectValid(state.Creature))
                {
                    forgotten ??= new List<uint>();
                    forgotten.Add(state.Creature);
                }
            }

            if (forgotten == null)
                return;

            foreach (var creature in forgotten)
                _states.Remove(creature);
        }

        private static PerformanceAudienceState GetState(uint creature)
        {
            if (!_states.TryGetValue(creature, out var state))
            {
                state = new PerformanceAudienceState(creature);
                _states[creature] = state;
            }

            return state;
        }

        private static int GetFlourishBaseMinutes(PerformanceSession session)
        {
            var capstone = session.Kind == PerformanceKind.Dance ? PerkType.Showstopper : PerkType.Virtuoso;
            return PerformanceAudienceRules.FlourishBaseMinutes(Perk.GetPerkLevel(session.Performer, capstone) > 0);
        }

        private static float GetPerformerRange(uint performer)
        {
            return PerformanceAudienceRules.GetRange(Stat.GetStatAdjustment(performer, StatType.PerformanceRangeBonusMeters));
        }

        private static bool IsInRange(uint watcher, uint performer, float range)
        {
            if (!GetIsObjectValid(watcher) || !GetIsObjectValid(performer) || GetArea(watcher) != GetArea(performer))
                return false;

            return PerformanceAudienceRules.IsWithinRange(GetPosition(watcher), GetPosition(performer), range);
        }

        // The other performer in this show, in range of both, who Flourished within the two seconds before this one.
        private static PerformanceSession FindSynchronizedFlourish(
            PerformanceSession session,
            DateTime now,
            float range,
            out int partnerBaseMinutes,
            out float partnerRange)
        {
            partnerBaseMinutes = 0;
            partnerRange = 0f;

            var performerPosition = GetPosition(session.Performer);
            foreach (var other in Performance.GetSessions())
            {
                if (other == session ||
                    !other.LastFlourishUtc.HasValue ||
                    other.Area != session.Area ||
                    !PerformanceAudienceRules.AreFlourishesSynchronized(now, other.LastFlourishUtc.Value) ||
                    !GetIsObjectValid(other.Performer))
                    continue;

                var otherRange = GetPerformerRange(other.Performer);
                if (!PerformanceAudienceRules.IsWithinRange(
                        performerPosition, GetPosition(other.Performer), Math.Min(range, otherRange)))
                    continue;

                partnerBaseMinutes = GetFlourishBaseMinutes(other);
                partnerRange = otherRange;
                return other;
            }

            return null;
        }

        private static void BankFlourish(PerformanceAudienceState state, int baseMinutes, bool synchronized, DateTime now)
        {
            var minutes = PerformanceAudienceRules.FlourishMinutesToBank(
                baseMinutes, synchronized, state.LastFlourishBankUtc, state.LastFlourishBankedMinutes, now);
            if (minutes <= 0)
                return;

            // A watcher with no Inspired yet has banked nothing to add to; the next tick pays them.
            var watcher = state.Creature;
            if (!GetIsObjectValid(watcher) || StatusEffect.GetStatusEffect<InspiredStatusEffect>(watcher) == null)
                return;

            var frozenSeconds = PerformanceAudienceRules.FrozenRemainingSeconds(
                PerformanceInspiredApplier.GetRemainingSeconds(watcher, now),
                state.HasFrozenRemaining,
                state.FrozenRemainingSeconds);
            var remainingSeconds = PerformanceAudienceRules.BankedRemainingSeconds(frozenSeconds, minutes, state.CapMinutes);
            PerformanceInspiredApplier.SetRemaining(watcher, remainingSeconds, bankedAgain: remainingSeconds > frozenSeconds);

            state.HasFrozenRemaining = true;
            state.FrozenRemainingSeconds = remainingSeconds;
            state.LastFlourishBankedMinutes = PerformanceAudienceRules.FlourishBankedTotal(
                state.LastFlourishBankUtc, state.LastFlourishBankedMinutes, minutes, now);
            state.LastFlourishBankUtc = now;

            var addedMinutes = (remainingSeconds - frozenSeconds) / 60.0;
            if (addedMinutes > 0.0)
                SendMessageToPC(watcher, $"The flourish thrills you. (+{addedMinutes:0.#} min of Inspired)");
        }
    }
}
