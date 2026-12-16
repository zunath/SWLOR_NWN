using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SlicingService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.TradeService;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// Customs scans (plan section 13). A patrol of the system's lawful authority hails a ship carrying goods it bans:
    /// the pilot pays the fine and surrenders the goods, or runs and the patrol turns hostile. Either way lawful
    /// standing drops. No answer in time counts as running.
    /// </summary>
    public static partial class Trade
    {
        private static readonly Dictionary<uint, CustomsScan> _customsScans = new();

        /// <summary>The customs scan waiting for this pilot's answer, or null.</summary>
        public static CustomsScan GetCustomsScan(uint player)
        {
            return _customsScans.TryGetValue(player, out var scan) ? scan : null;
        }

        private const float CustomsSpoofCheckSeconds = 10f;

        /// <summary>
        /// Whether a slicer aboard can spoof the scan instead (plan section 24, "Slicing in space"): the pilot or the
        /// Sensors crew member with the Slicing rank for the patrol's tier, out of combat. Success returns a clean
        /// scan; failure, or giving up, plays out as being caught.
        /// </summary>
        public static bool CanSliceCustomsScan(uint player) => string.IsNullOrEmpty(GetCustomsSliceError(player, out _, out _, out _));

        /// <summary>Why the scan cannot be spoofed now, or empty, with the slicer, the patrol ship and the slicing tier.</summary>
        public static string GetCustomsSliceError(uint player, out uint slicer, out uint patrolShip, out int tier)
        {
            slicer = OBJECT_INVALID;
            patrolShip = OBJECT_INVALID;
            tier = 0;
            var scan = GetCustomsScan(player);
            if (scan == null)
                return "The customs patrol has no further business with you.";
            if (scan.IsBeingSliced)
                return "The scan is already being sliced.";

            patrolShip = _lawfulGroups.TryGetValue(scan.PatrolGroup, out var patrol)
                ? patrol.FirstOrDefault(x => GetIsObjectValid(x) && !GetIsDead(x))
                : OBJECT_INVALID;
            if (!GetIsObjectValid(patrolShip))
                return "The customs patrol is out of reach.";

            tier = SpaceSlicingRules.TargetTier(scan.Tier, false);
            slicer = Space.PickSlicer(player, tier);
            return SlicingSession.ValidateStart(slicer, patrolShip, SlicingSourceType.CustomsScan, tier);
        }

        /// <summary>The pilot answers by slicing the scan: whoever slices aboard gets the mini-game at the patrol's tier.</summary>
        public static void SliceCustomsScan(uint player)
        {
            var error = GetCustomsSliceError(player, out var slicer, out var patrolShip, out var tier);
            if (!string.IsNullOrEmpty(error))
            {
                SendMessageToPC(player, ColorToken.Red(error));
                return;
            }

            var scan = GetCustomsScan(player);
            if (!Space.StartSlicing(slicer, patrolShip, SlicingSourceType.CustomsScan, tier))
                return;

            scan.Slicer = slicer;
            Gui.ClosePlayerWindow(player, GuiWindowType.CustomsScan);
            if (slicer != player)
                SendMessageToPC(player, ColorToken.Green($"{GetName(slicer)} slices the patrol's scan from the Sensors station."));
            Log.Write(LogGroup.Space, $"CUSTOMS SPOOF - {PlayerName.GetAuditName(slicer)} - slicing {scan.Authority}'s scan of {PlayerName.GetAuditName(player)} at tier {tier}");
            WatchCustomsSpoof(player, scan.Id, slicer);
        }

        /// <summary>A spoof whose slicing ended without an outcome (the patrol left, the session was lost) counts as caught.</summary>
        private static void WatchCustomsSpoof(uint player, string scanId, uint slicer)
        {
            AssignCommand(GetModule(), () => DelayCommand(CustomsSpoofCheckSeconds, () =>
            {
                if (!_customsScans.TryGetValue(player, out var scan) || scan.Id != scanId || scan.Slicer != slicer)
                    return;

                var session = SlicingSession.Get(slicer);
                if (session != null && session.Source == SlicingSourceType.CustomsScan)
                {
                    WatchCustomsSpoof(player, scanId, slicer);
                    return;
                }

                ResolveCustomsSpoof(slicer, false);
            }));
        }

        /// <summary>
        /// The end of a customs spoof, for the slicer who ran it. Success: a clean scan, no fine, no confiscation and no
        /// standing lost. Failure: caught, with the fine (or what the pilot carries), the confiscation and the standing loss.
        /// </summary>
        public static void ResolveCustomsSpoof(uint slicer, bool success)
        {
            var (player, scan) = _customsScans.FirstOrDefault(x => x.Value.Slicer == slicer);
            if (scan == null)
                return;

            _customsScans.Remove(player);
            var outcome = SpaceSlicingRules.SpoofOutcome(success, scan.Fine, GetGold(player));
            if (outcome.Clean)
            {
                SendMessageToPC(player, ColorToken.Green($"The {CustomsRules.GetAuthorityName(scan.Authority)} patrol's scan comes back clean. It lets you go."));
                if (slicer != player)
                    SendMessageToPC(slicer, ColorToken.Green("The patrol's scan comes back clean."));
                Log.Write(LogGroup.Space, $"CUSTOMS SPOOFED - {PlayerName.GetAuditName(slicer)} - {scan.Authority} scan of {PlayerName.GetAuditName(player)} came back clean");
                DismissLawfulGroup(scan.PatrolGroup, 5f);
                return;
            }

            // The fine is taken on the pilot's own queue (TakeGoldFromCreature does nothing from the slicer's handler).
            AssignCommand(player, () =>
            {
                var (fine, taken) = CollectCustomsFine(player, scan.ShipId, scan.Authority, outcome.Fine, outcome.ConfiscatesGoods);
                if (outcome.Standing is { } standing)
                    RecordStanding(player, scan.Authority, standing);
                var message = taken.Count > 0
                    ? $"The spoof is detected. The patrol fines you {fine} credits, confiscates {CustomsRules.Describe(taken)} and lets you go."
                    : $"The spoof is detected. The patrol fines you {fine} credits and lets you go.";
                SendMessageToPC(player, ColorToken.Red(message));
                if (slicer != player)
                    SendMessageToPC(slicer, ColorToken.Red("The spoof is detected."));
                Log.Write(LogGroup.Space, $"CUSTOMS SPOOF FAILED - {PlayerName.GetAuditName(slicer)} - {scan.Authority} fined {PlayerName.GetAuditName(player)} {fine}, confiscated {CustomsRules.Describe(taken)}");
                DismissLawfulGroup(scan.PatrolGroup, 5f);
            });
        }

        /// <summary>
        /// Runs on the pilot's queue: takes the fine (no more than they carry) with a mark naming the scanned ship, then
        /// saves the scanned ship's confiscation with the payment's id and the list of ships docked aboard still to seize,
        /// seizes from those, and retires the mark. A restart before that save returns the fine at the next login and leaves
        /// every bay its goods (<see cref="CreditPayments"/>); a restart after it keeps the fine, and the next module load
        /// finishes the docked seizures (<see cref="FinishPendingCustomsSeizures"/>). The scanned ship is read by id, so a
        /// pilot who docked or took another ship before answering still loses the goods the patrol found.
        /// </summary>
        private static (int Fine, Dictionary<CommodityType, int> Taken) CollectCustomsFine(uint player, string shipId, TradeAuthority authority, int fine, bool confiscate)
        {
            var ship = string.IsNullOrWhiteSpace(shipId) ? GetActiveShip(player) : DB.Get<PlayerShip>(shipId);
            fine = Math.Max(0, Math.Min(fine, GetGold(player)));
            var mark = fine > 0 ? CreditPayments.NewMark(CreditPaymentKind.CustomsFine, ship?.Id, fine) : null;
            if (mark != null && !CreditPayments.TryTakeSaved(player, mark))
            {
                // Nothing is taken when the fine cannot reach the character file: the goods stay with the fine.
                Log.Write(LogGroup.Space, $"CUSTOMS FINE NOT SAVED - {PlayerName.GetAuditName(player)} - {fine} credits; nothing was taken.");
                return (0, new Dictionary<CommodityType, int>());
            }

            var taken = ship == null || !confiscate
                ? new Dictionary<CommodityType, int>()
                : CustomsRules.Confiscate(ship.Cargo, authority);
            var visitors = ship == null || !confiscate
                ? new List<PlayerShip>()
                : Space.GetDockedShips(ship.Id).Where(x => x.Id != ship.Id).ToList();
            if (ship != null)
            {
                // The payment's id keeps the fine, so the docked ships still to seize are saved with it: the scanned ship's
                // save either holds both or neither, and no docked bay is touched before it.
                if (mark != null)
                    CreditPayments.RecordOn(ship, player, mark);
                if (visitors.Count > 0)
                {
                    ship.PendingCustomsSeizureShipIds = visitors.Select(x => x.Id).ToList();
                    ship.PendingCustomsAuthority = authority;
                }
                DB.Set(ship);
            }

            foreach (var visitor in visitors)
            {
                foreach (var (commodity, units) in SeizeDockedContraband(visitor, authority))
                    taken[commodity] = taken.GetValueOrDefault(commodity) + units;
            }

            if (visitors.Count > 0)
            {
                ship.PendingCustomsSeizureShipIds.Clear();
                ship.PendingCustomsAuthority = TradeAuthority.None;
                DB.Set(ship);
            }

            if (mark != null)
                CreditPayments.Retire(player);
            return (fine, taken);
        }

        /// <summary>Seizes a docked ship's goods banned by the authority and saves it when anything was taken.</summary>
        private static Dictionary<CommodityType, int> SeizeDockedContraband(PlayerShip visitor, TradeAuthority authority)
        {
            var seized = CustomsRules.Confiscate(visitor.Cargo, authority);
            if (seized.Count > 0)
                DB.Set(visitor);
            return seized;
        }

        /// <summary>
        /// Finishes the docked seizures of customs fines a restart interrupted after the fine was kept. Seizing banned goods
        /// is safe to repeat: a docked ship already saved has none left under that authority.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void FinishPendingCustomsSeizures()
        {
            var count = (int)DB.SearchCount(new DBQuery<PlayerShip>());
            if (count <= 0)
                return;

            foreach (var ship in DB.Search(new DBQuery<PlayerShip>().AddPaging(count, 0)))
            {
                if (ship.PendingCustomsSeizureShipIds == null || ship.PendingCustomsSeizureShipIds.Count == 0)
                    continue;

                foreach (var visitorId in ship.PendingCustomsSeizureShipIds)
                {
                    var visitor = DB.Get<PlayerShip>(visitorId);
                    if (visitor != null)
                        SeizeDockedContraband(visitor, ship.PendingCustomsAuthority);
                }

                ship.PendingCustomsSeizureShipIds.Clear();
                ship.PendingCustomsAuthority = TradeAuthority.None;
                DB.Set(ship);
                Log.Write(LogGroup.Space, $"CUSTOMS SEIZURE - finished the docked seizures of ship {ship.Id} after a restart");
            }
        }

        private static void RollCustomsScan(uint player, uint area, TradeOrbitDetail orbit)
        {
            if (!IsFlyingIn(player, area) || _customsScans.ContainsKey(player))
                return;

            var ship = GetActiveShip(player);
            var authority = CustomsRules.PickPatrol(orbit, Random.NextFloat());

            // The scan sees the bays of the ships docked aboard too.
            var docked = ship == null ? new List<PlayerShip>() : Space.GetDockedShips(ship.Id);
            var bannedValue = CustomsRules.GetBannedValue(ship, docked, authority);
            if (ship == null || bannedValue <= 0)
                return;

            // A pilot the authority is hostile to has already been met by its patrol (RollHostilePatrols); standing with it
            // otherwise cuts the chance of a scan.
            var tier = GetStandingTier(player, TradeStandingRules.GetFaction(authority));
            if (tier == TradeStandingTier.Hostile)
                return;

            var chance = CustomsRules.GetScanChance(
                bannedValue,
                CustomsRules.GetCompartmentPercent(GetFittedModuleTags(ship)),
                TradeStandingRules.GetScanCutPercent(tier));
            if (Random.NextFloat() >= chance)
                return;

            PruneLawfulGroups();
            var group = Guid.NewGuid().ToString();
            var patrol = SpawnAround(player, CustomsRules.GetPatrolTags(authority, orbit.Tier), PatrolRangeMeters);
            foreach (var patrolShip in patrol)
            {
                MarkLawful(patrolShip, group, authority, LawfulShipKind.CustomsPatrol);
                AssignCommand(patrolShip, () => ActionMoveToObject(player, true, 10f));
                DespawnWhenIdle(patrolShip, TradeTuning.PatrolSeconds);
            }

            _lawfulGroups[group] = patrol;
            var scan = new CustomsScan
            {
                Id = group,
                Area = area,
                Authority = authority,
                PatrolGroup = group,
                ShipId = ship.Id,
                Goods = CustomsRules.GetBannedUnits(ship, docked, authority),
                Fine = CustomsRules.GetFine(bannedValue),
                AnswerBy = DateTime.UtcNow.AddSeconds(TradeTuning.CustomsAnswerSeconds),
                Tier = orbit.Tier,
            };
            _customsScans[player] = scan;

            SendMessageToPC(player, ColorToken.Red(
                $"A {CustomsRules.GetAuthorityName(authority)} customs patrol scans your ship and finds {CustomsRules.Describe(scan.Goods)}. " +
                $"Pay the fine of {scan.Fine} credits and surrender the goods, or run."));
            Log.Write(LogGroup.Space, $"CUSTOMS SCAN - {PlayerName.GetAuditName(player)} - {authority} in {GetResRef(area)} found {CustomsRules.Describe(scan.Goods)} - fine {scan.Fine}");

            if (Gui.IsWindowOpen(player, GuiWindowType.CustomsScan))
                Gui.ClosePlayerWindow(player, GuiWindowType.CustomsScan);
            Gui.TogglePlayerWindow(player, GuiWindowType.CustomsScan, new CustomsScanPayload(scan.Id));

            AssignCommand(GetModule(), () => DelayCommand(TradeTuning.CustomsAnswerSeconds, () =>
            {
                if (_customsScans.TryGetValue(player, out var pending) && pending.Id == scan.Id && !pending.IsBeingSliced)
                    RunFromCustoms(player, true);
            }));
        }

        /// <summary>The pilot pays the fine and the patrol confiscates the goods it bans.</summary>
        public static void PayCustomsFine(uint player)
        {
            var scan = GetCustomsScan(player);
            if (scan == null || scan.IsBeingSliced)
                return;

            if (GetGold(player) < scan.Fine)
            {
                SendMessageToPC(player, ColorToken.Red($"You need {scan.Fine} credits to pay the fine."));
                return;
            }

            _customsScans.Remove(player);
            Gui.ClosePlayerWindow(player, GuiWindowType.CustomsScan);

            // The fine is taken on the pilot's own queue (TakeGoldFromCreature does nothing from a NUI handler).
            AssignCommand(player, () =>
            {
                var (fine, taken) = CollectCustomsFine(player, scan.ShipId, scan.Authority, scan.Fine, true);
                RecordStanding(player, scan.Authority, TradeStandingEvent.CaughtSmuggling);
                SendMessageToPC(player, ColorToken.Green(taken.Count > 0
                    ? $"You pay {fine} credits. The patrol confiscates {CustomsRules.Describe(taken)} and lets you go."
                    : $"You pay {fine} credits and the patrol lets you go."));
                Log.Write(LogGroup.Space, $"CUSTOMS FINE - {PlayerName.GetAuditName(player)} - paid {fine} to {scan.Authority}, confiscated {CustomsRules.Describe(taken)}");
                DismissLawfulGroup(scan.PatrolGroup, 5f);
            });
        }

        /// <summary>
        /// A pilot who leaves the server with a scan unanswered ran from it, while their character can still take the
        /// standing loss: the 30 s timeout would find them gone and change nothing. A spoof in progress ends with them.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public static void RunFromCustomsOnExit()
        {
            var player = GetExitingObject();
            var scan = GetCustomsScan(player);
            if (scan == null)
                return;

            scan.Slicer = OBJECT_INVALID;
            RunFromCustoms(player, true);
        }

        /// <summary>The pilot runs (or did not answer in time): the patrol turns hostile.</summary>
        public static void RunFromCustoms(uint player, bool timedOut)
        {
            var scan = GetCustomsScan(player);
            if (scan == null || scan.IsBeingSliced)
                return;

            _customsScans.Remove(player);
            _lawfulOffenders.Add((scan.PatrolGroup, player));
            TurnLawfulGroupHostile(scan.PatrolGroup, player);
            RecordStanding(player, scan.Authority, TradeStandingEvent.RanFromCustoms);

            SendMessageToPC(player, ColorToken.Red(timedOut
                ? "You did not answer the customs patrol. It moves to stop you!"
                : "You run from the customs patrol. It moves to stop you!"));
            Log.Write(LogGroup.Space, $"CUSTOMS RUN - {PlayerName.GetAuditName(player)} - ran from {scan.Authority}{(timedOut ? " (no answer)" : string.Empty)}");

            Gui.ClosePlayerWindow(player, GuiWindowType.CustomsScan);
        }
    }
}
