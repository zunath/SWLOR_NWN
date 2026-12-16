using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.FactionService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.TradeService;
using SWLOR.NWN.API.NWNX;
using SWLOR.Game.Server.Service.TransferService;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// Freight contracts (plan section 13): an exchange's NPC contracts to haul a sealed load to another exchange by a
    /// deadline for a fixed fee. The contract is on the player's record and its sealed load in a ship's cargo bay.
    /// </summary>
    public static partial class Trade
    {
        /// <summary>The freight contracts the player holds.</summary>
        public static List<FreightContract> GetFreightContracts(uint player)
        {
            return DB.Get<Player>(GetObjectUUID(player))?.FreightContracts ?? new List<FreightContract>();
        }

        /// <summary>Accepts an offer of this exchange into the player's ship docked here: the deposit is held and the load sealed aboard.</summary>
        public static void AcceptFreight(uint player, string shipId, TradeExchangeType exchange, string dockId, string offerId)
        {
            var now = DateTime.UtcNow;
            var ship = GetOwnShipDockedHere(player, shipId, exchange, dockId);
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (ship == null || dbPlayer == null)
            {
                SendMessageToPC(player, ColorToken.Red(FreightContractRules.GetRefusalMessage(FreightRefusal.ShipNotDocked)));
                return;
            }

            if (IsFreightExchangeClosed(player, exchange, dockId))
                return;

            FreightContractRules.PruneTaken(dbPlayer.FreightOffersTaken, now);
            var offer = FreightContractRules.GetOffers(exchange, now).FirstOrDefault(x => x.Id == offerId);
            var refusal = FreightContractRules.CanAccept(
                offer, dbPlayer.FreightContracts, dbPlayer.FreightOffersTaken, GetCargoCapacity(ship), GetFreeVolume(ship), GetGold(player),
                GetFreightStanding(player, exchange));
            if (refusal != FreightRefusal.None)
            {
                SendMessageToPC(player, ColorToken.Red(FreightContractRules.GetRefusalMessage(refusal)));
                return;
            }

            // The contract is saved before the load, so a restart in between leaves a contract to abandon, never a sealed
            // load no contract can clear. It waits on its deposit, which the player's own queue takes (TakeGoldFromCreature
            // does nothing from a NUI handler) and saves in the character file before the contract is marked paid.
            var contract = FreightContractRules.Accept(offer, ship.Id, now);
            contract.DepositPending = true;
            dbPlayer.FreightContracts.Add(contract);
            dbPlayer.FreightOffersTaken.Add(offer.Id);
            DB.Set(dbPlayer);
            ship.SealedFreight.Add(FreightContractRules.GetSealedLot(contract));
            DB.Set(ship);
            var contractId = contract.Id;
            AssignCommand(player, () => PayFreightDeposit(player, contractId, offer.Deposit));

            var destination = TradeLookup.GetExchange(offer.Destination)?.Name;
            SendMessageToPC(player, ColorToken.Green(
                $"Contract accepted: {offer.Volume} volume of sealed freight to {destination} within {offer.DeadlineMinutes} minutes " +
                $"for {offer.Fee} credits. Your deposit of {offer.Deposit} credits comes back with an on-time delivery."));
            Log.Write(LogGroup.Space, $"FREIGHT ACCEPT - {PlayerName.GetAuditName(player)} - {offer.Id} {offer.Volume} to {offer.Destination} fee {offer.Fee} deposit {offer.Deposit} - ship {ship.Id}");
        }

        /// <summary>
        /// Whether an incursion's blockade has closed the exchange (plan section 30), telling the player so. A closed
        /// exchange neither offers nor takes freight, as it neither buys nor sells; a load waits for the blockade to fall.
        /// </summary>
        private static bool IsFreightExchangeClosed(uint player, TradeExchangeType exchange, string dockId)
        {
            var closed = Space.GetIncursionExchangeRefusal(GetDock(dockId, exchange));
            if (string.IsNullOrEmpty(closed))
                return false;

            SendMessageToPC(player, ColorToken.Red(closed));
            return true;
        }

        /// <summary>
        /// The character-file local holding the last delivery whose proceeds were paid (<see cref="PaidFreight"/>). It is
        /// saved with the proceeds, so the next login finishes a delivery a restart interrupted without paying again.
        /// </summary>
        private const string PaidContractVariable = "FREIGHT_CONTRACT_PAID";

        /// <summary>The character-file local naming the last freight contract whose deposit was taken.</summary>
        private const string DepositPaidVariable = "FREIGHT_DEPOSIT_PAID";

        /// <summary>
        /// Takes a contract's deposit, saves it in the character file with a mark naming the contract, then marks the
        /// contract paid. A player who no longer has the credits (another debit ran first) has the contract cancelled.
        /// </summary>
        private static void PayFreightDeposit(uint player, string contractId, int deposit)
        {
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            var contract = dbPlayer?.FreightContracts.FirstOrDefault(x => x.Id == contractId);
            if (contract == null || !contract.DepositPending)
                return;

            if (GetGold(player) < deposit)
            {
                CancelUnpaidContract(dbPlayer, contract);
                DB.Set(dbPlayer);
                SendMessageToPC(player, ColorToken.Red("You no longer have the credits for the deposit, so the freight contract was cancelled."));
                Log.Write(LogGroup.Space, $"FREIGHT ACCEPT - {PlayerName.GetAuditName(player)} - cancelled contract {contract.Id} whose deposit could not be paid.");
                return;
            }

            var paid = CheckpointedChange.Run(
                () =>
                {
                    TakeGoldFromCreature(deposit, player, true);
                    ObjectPlugin.SetString(player, DepositPaidVariable, contractId, true);
                    return true;
                },
                () => CharacterCheckpoint.Save(player),
                () =>
                {
                    GiveGoldToCreature(player, deposit);
                    ObjectPlugin.DeleteString(player, DepositPaidVariable);
                });
            if (!paid)
            {
                CancelUnpaidContract(dbPlayer, contract);
                DB.Set(dbPlayer);
                SendMessageToPC(player, ColorToken.Red("Your character could not be saved, so the freight contract was cancelled."));
                return;
            }

            contract.DepositPending = false;
            DB.Set(dbPlayer);
        }

        /// <summary>Removes a contract whose deposit was never taken: its sealed load first, then the contract (the caller saves it).</summary>
        private static void CancelUnpaidContract(Player dbPlayer, FreightContract contract)
        {
            var ship = DB.Get<PlayerShip>(contract.ShipId);
            if (ship != null && ship.SealedFreight.RemoveAll(x => x.ContractId == contract.Id) > 0)
                DB.Set(ship);
            dbPlayer.FreightContracts.Remove(contract);
            // The deposit never went through, so the offer was never really taken: the player may accept it again.
            dbPlayer.FreightOffersTaken.Remove(contract.Id);
        }

        /// <summary>
        /// Settles contracts a restart left waiting on their deposit: one whose deposit the character file holds is marked
        /// paid, and one whose deposit was never taken is removed with its load.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void ReconcileFreightDeposits()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            var pending = dbPlayer?.FreightContracts.Where(x => x.DepositPending).ToList();
            if (pending == null || pending.Count == 0)
                return;

            var paidId = ObjectPlugin.GetString(player, DepositPaidVariable);
            foreach (var contract in pending)
            {
                if (contract.Id == paidId)
                {
                    contract.DepositPending = false;
                    continue;
                }

                CancelUnpaidContract(dbPlayer, contract);
                Log.Write(LogGroup.Space, $"FREIGHT ACCEPT - {PlayerName.GetAuditName(player)} - removed contract {contract.Id} whose deposit a restart never took.");
            }

            DB.Set(dbPlayer);
        }

        /// <summary>
        /// A restart or crash sent the player's ships back to their docks while their freight deadlines ran: each contract
        /// still on time when the server went down gets its whole window again from the boot, for every restart since
        /// (<see cref="FreightContractRules.RestartDeadline(FreightContract, IEnumerable{ServerRestartGap})"/>).
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void RestartFreightDeadlines()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            RestartFreightDeadlines(player, ServerUptime.Restarts);
        }

        /// <summary>Restarts the deadlines of the player's contracts that these restarts interrupted.</summary>
        public static void RestartFreightDeadlines(uint player, IEnumerable<ServerRestartGap> restarts)
        {
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (dbPlayer?.FreightContracts == null || dbPlayer.FreightContracts.Count == 0)
                return;

            var gaps = restarts?.ToList() ?? new List<ServerRestartGap>();
            var restarted = dbPlayer.FreightContracts.Where(x => FreightContractRules.RestartDeadline(x, gaps)).ToList();
            if (restarted.Count == 0)
                return;

            DB.Set(dbPlayer);
            foreach (var contract in restarted)
            {
                var minutes = Math.Max(0, (int)Math.Ceiling((contract.Deadline - DateTime.UtcNow).TotalMinutes));
                SendMessageToPC(player, ColorToken.Cyan(
                    $"After the server restart, your freight to {TradeLookup.GetExchange(contract.Destination)?.Name ?? "its exchange"} " +
                    $"has its full time again: {minutes} minutes left."));
                Log.Write(LogGroup.Space, $"FREIGHT DEADLINE RESTARTED - {PlayerName.GetAuditName(player)} - {contract.Id} now due {contract.Deadline:O} (restarted at the boot of {contract.DeadlineRestartedAt:O})");
            }
        }

        /// <summary>Finishes a delivery whose proceeds the character file holds but whose settling a restart interrupted.</summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void ClearPaidContract()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player) ||
                !PaidFreight.TryParse(ObjectPlugin.GetString(player, PaidContractVariable), out var paid))
                return;

            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (dbPlayer == null)
                return;

            var contract = dbPlayer.FreightContracts.FirstOrDefault(x => x.Id == paid.Id);
            SettleDelivery(player, contract == null ? null : DB.Get<PlayerShip>(contract.ShipId), dbPlayer, contract, paid);
            if (contract != null)
                Log.Write(LogGroup.Space, $"FREIGHT DELIVER - {PlayerName.GetAuditName(player)} - cleared paid contract {contract.Id} after a restart.");
        }

        /// <summary>
        /// Settles a delivery whose proceeds the character file holds, each part once, so the login can run it again after a
        /// restart: the sealed load goes first, so a restart never leaves a load without a contract; the contract goes in the
        /// same write as the destination's standing, so a restart leaves both or neither; the trade earnings count once by
        /// the contract's id. The mark is then dropped, and the next character save keeps it dropped.
        /// </summary>
        private static void SettleDelivery(uint player, PlayerShip ship, Player dbPlayer, FreightContract contract, PaidFreight paid)
        {
            if (ship != null && ship.SealedFreight.RemoveAll(x => x.ContractId == paid.Id) > 0)
                DB.Set(ship);

            if (contract != null)
            {
                var cleared = false;
                RecordStanding(player, paid.StandingFaction, TradeStandingEvent.DeliveredFreight, record =>
                {
                    record.FreightContracts.RemoveAll(x => x.Id == paid.Id);
                    cleared = true;
                });
                if (!cleared)
                {
                    dbPlayer.FreightContracts.RemoveAll(x => x.Id == paid.Id);
                    DB.Set(dbPlayer);
                }
            }

            Space.RecordTradeEarnings(player, paid.Fee, paid.Id);
            ObjectPlugin.DeleteString(player, PaidContractVariable);
        }

        /// <summary>Delivers a contract's sealed load from the player's ship docked at its destination.</summary>
        public static void DeliverFreight(uint player, string shipId, TradeExchangeType exchange, string dockId, string contractId)
        {
            var ship = GetOwnShipDockedHere(player, shipId, exchange, dockId);
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (ship == null || dbPlayer == null)
            {
                SendMessageToPC(player, ColorToken.Red(FreightContractRules.GetRefusalMessage(FreightRefusal.ShipNotDocked)));
                return;
            }

            if (IsFreightExchangeClosed(player, exchange, dockId))
                return;

            var contract = dbPlayer.FreightContracts.FirstOrDefault(x => x.Id == contractId);
            var result = FreightContractRules.Deliver(contract, exchange, ship.SealedFreight, DateTime.UtcNow);
            if (result.Refusal != FreightRefusal.None)
            {
                SendMessageToPC(player, ColorToken.Red(FreightContractRules.GetRefusalMessage(result.Refusal)));
                return;
            }

            // A courier mission is credited before its contract and load are cleared, so a restart in between leaves the
            // load to deliver again, and an objective already credited is not credited twice.
            if (contract.IsAgentCourier)
            {
                Log.Write(LogGroup.Space, $"AGENT COURIER DELIVER - {PlayerName.GetAuditName(player)} - {contract.Id}{(result.IsLate ? " (late)" : string.Empty)}");
                FactionAgents.OnCourierDelivered(player, contract.Id, result.IsLate);
                UnloadAgentCourier(GetObjectUUID(player), contract.Id);
                return;
            }

            // The proceeds are saved in the character file with a mark naming the contract, then the contract is cleared:
            // a restart in between leaves a contract that the next login clears without paying again.
            var proceeds = result.Fee + result.DepositReturned;
            var delivery = new PaidFreight
            {
                Id = contract.Id,
                Fee = result.Fee,
                StandingFaction = TradeLookup.GetExchange(exchange)?.StandingFaction ?? FactionType.Invalid
            };
            var paid = CheckpointedChange.Run(
                () =>
                {
                    GiveGoldToCreature(player, proceeds);
                    ObjectPlugin.SetString(player, PaidContractVariable, delivery.Serialize(), true);
                    return true;
                },
                () => CharacterCheckpoint.Save(player),
                () =>
                {
                    AssignCommand(player, () => TakeGoldFromCreature(proceeds, player, true));
                    ObjectPlugin.DeleteString(player, PaidContractVariable);
                });
            if (!paid)
            {
                SendMessageToPC(player, ColorToken.Red("Your character could not be saved, so the freight was not delivered."));
                return;
            }

            SettleDelivery(player, ship, dbPlayer, contract, delivery);

            SendMessageToPC(player, result.IsLate
                ? ColorToken.Red($"Freight delivered late: {result.Fee} credits paid, and the deposit of {contract.Deposit} credits is forfeit.")
                : ColorToken.Green($"Freight delivered on time: {result.Fee} credits paid and your deposit of {result.DepositReturned} credits returned."));
            Log.Write(LogGroup.Space, $"FREIGHT DELIVER - {PlayerName.GetAuditName(player)} - {contract.Id} fee {result.Fee} deposit back {result.DepositReturned}{(result.IsLate ? " (late)" : string.Empty)}");
        }

        /// <summary>Gives up a contract: its sealed load is unloaded and the deposit is forfeit.</summary>
        public static void AbandonFreight(uint player, string contractId)
        {
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            var contract = dbPlayer?.FreightContracts.FirstOrDefault(x => x.Id == contractId);
            if (contract == null)
                return;

            // A courier's mission is abandoned first, and its cleanup unloads the courier; unloading again clears a
            // contract and load a restart left behind after the mission was already gone.
            if (contract.IsAgentCourier)
            {
                FactionAgents.Abandon(player, contract.Id);
                UnloadAgentCourier(GetObjectUUID(player), contract.Id);
                return;
            }

            // The sealed load is unloaded and saved before the contract goes, so a restart in between leaves the
            // contract to abandon again rather than a load no contract can clear.
            var ship = string.IsNullOrWhiteSpace(contract.ShipId) ? null : DB.Get<PlayerShip>(contract.ShipId);
            if (ship != null && ship.SealedFreight.RemoveAll(x => x.ContractId == contract.Id) > 0)
                DB.Set(ship);

            dbPlayer.FreightContracts.Remove(contract);
            DB.Set(dbPlayer);

            SendMessageToPC(player, ColorToken.Red($"Contract abandoned. The deposit of {contract.Deposit} credits is forfeit."));
            Log.Write(LogGroup.Space, $"FREIGHT ABANDON - {PlayerName.GetAuditName(player)} - {contract.Id} deposit {contract.Deposit} forfeit");
        }

        /// <summary>A destroyed ship's sealed loads are lost: their contracts fail and the deposits are forfeit.</summary>
        private static void FailSealedFreight(PlayerShip ship)
        {
            if (ship.SealedFreight == null || ship.SealedFreight.Count == 0)
                return;

            var lost = ship.SealedFreight.Select(x => x.ContractId).ToHashSet();
            ship.SealedFreight.Clear();

            var dbPlayer = DB.Get<Player>(ship.OwnerPlayerId);
            if (dbPlayer == null)
                return;

            // A courier's mission fails before its contract goes, so a restart in between leaves a contract that
            // abandoning clears, never an active mission whose load no contract can clear.
            var failed = dbPlayer.FreightContracts.Where(x => lost.Contains(x.Id)).ToList();
            foreach (var contract in failed.Where(x => x.IsAgentCourier))
                FactionAgents.OnCourierLost(ship.OwnerPlayerId, contract.Id);

            // The emptied loads are saved before the contracts go, so a restart in between never leaves a load no
            // contract can clear.
            DB.Set(ship);

            // Reloaded: failing a courier saves the record.
            dbPlayer = DB.Get<Player>(ship.OwnerPlayerId);
            if (dbPlayer != null && dbPlayer.FreightContracts.RemoveAll(x => lost.Contains(x.Id)) > 0)
                DB.Set(dbPlayer);

            var owner = FindOnlinePlayer(ship.OwnerPlayerId);
            foreach (var contract in failed.Where(x => !x.IsAgentCourier))
            {
                if (GetIsObjectValid(owner))
                    SendMessageToPC(owner, ColorToken.Red(
                        $"Your freight for {TradeLookup.GetExchange(contract.Destination)?.Name} was lost with your ship. The contract failed and the deposit of {contract.Deposit} credits is forfeit."));
                Log.Write(LogGroup.Space, $"FREIGHT LOST - player {ship.OwnerPlayerId} - {contract.Id} lost with ship {ship.Id}");
            }
        }

        /// <summary>
        /// Loads a faction agent's sealed courier load (plan section 29) into one of the player's ships docked at the
        /// agent's dock with room for it, and records the run as a contract. Returns the ship id, or empty when none fits.
        /// </summary>
        public static string LoadAgentCourier(uint player, string dockId, TradeExchangeType origin, string missionId,
            TradeExchangeType destination, int volume, int deadlineMinutes)
        {
            var ship = GetShipsDockedAt(player, dockId).FirstOrDefault(x => GetCargoCapacity(x) > 0 && GetFreeVolume(x) >= volume);
            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (ship == null || dbPlayer == null)
                return string.Empty;

            var contract = FreightContractRules.AgentCourier(missionId, origin, destination, ship.Id, volume, deadlineMinutes, DateTime.UtcNow);
            // The contract is saved before the load, so a restart in between leaves a contract to abandon, never a sealed
            // load no contract can clear.
            dbPlayer.FreightContracts.Add(contract);
            DB.Set(dbPlayer);
            ship.SealedFreight.Add(FreightContractRules.GetSealedLot(contract));
            DB.Set(ship);
            return ship.Id;
        }

        /// <summary>Whether one of the player's ships docked here could take a sealed load of this volume.</summary>
        public static bool HasCourierRoom(uint player, string dockId, int volume, out bool noShip)
        {
            var ships = GetShipsDockedAt(player, dockId).Where(x => GetCargoCapacity(x) > 0).ToList();
            noShip = ships.Count == 0;
            return ships.Any(x => GetFreeVolume(x) >= volume);
        }

        /// <summary>
        /// Takes a faction agent's courier load off its ship and drops its contract, when the mission is delivered or ends
        /// without delivery. The load is saved off the ship first, so a restart in between leaves the contract to clear again.
        /// </summary>
        public static void UnloadAgentCourier(string playerId, string missionId)
        {
            var dbPlayer = DB.Get<Player>(playerId);
            var contract = dbPlayer?.FreightContracts.FirstOrDefault(x => x.Id == missionId && x.IsAgentCourier);
            if (contract == null)
                return;

            var ship = string.IsNullOrWhiteSpace(contract.ShipId) ? null : DB.Get<PlayerShip>(contract.ShipId);
            if (ship != null && ship.SealedFreight.RemoveAll(x => x.ContractId == contract.Id) > 0)
                DB.Set(ship);
            dbPlayer.FreightContracts.Remove(contract);
            DB.Set(dbPlayer);
        }

        private static PlayerShip GetOwnShipDockedHere(uint player, string shipId, TradeExchangeType exchange, string dockId)
        {
            var ship = string.IsNullOrWhiteSpace(shipId) ? null : DB.Get<PlayerShip>(shipId);
            if (ship == null || ship.OwnerPlayerId != GetObjectUUID(player) || !IsDockedAt(ship, dockId))
                return null;

            // A city starport only trades and offers freight once its starport is upgraded enough.
            var dock = GetDock(dockId, exchange);
            return dock.HasExchange && dock.Exchange == exchange ? ship : null;
        }

        private static uint FindOnlinePlayer(string playerId)
        {
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (GetObjectUUID(player) == playerId)
                    return player;
            }

            return OBJECT_INVALID;
        }
    }
}
