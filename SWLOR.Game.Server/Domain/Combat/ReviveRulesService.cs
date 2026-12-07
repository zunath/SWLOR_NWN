using System;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Combat rules shared by Resuscitation and Revive Beast. Revives fail during PvP fights, and in PvE
    /// each player can be revived mid-fight at most once every 5 minutes. Validation runs before any cost
    /// is paid, so a failed attempt spends nothing. The logic that used to be static in <c>ReviveRules</c> is moved here unchanged; static
    /// callers reach the container's instance through <c>GameServices.ReviveRules</c>. The constants, the messages and the two window
    /// tests read no service and stay static. The service is also the listener that records a player's death
    /// (<see cref="IPlayerDeathListener"/>), so the death service raises it without naming this service.
    /// </summary>
    public class ReviveRulesService : IReviveRulesService, IPlayerDeathListener
    {
        public const float HostilePlayerRangeMeters = 20f;
        public const float PartyDamageRangeMeters = 20f;
        public const float PartyDamageWindowSeconds = 15f;
        public const float MidFightRangeMeters = 20f;
        public static readonly TimeSpan MidFightReviveLockout = TimeSpan.FromMinutes(5);

        public const string HostilePlayerNearbyMessage = "You can't revive while a hostile player is within 20m.";
        public const string PartyRecentlyDamagedMessage = "After a player kill, you can't revive until your party near the target has gone 15 seconds without taking damage.";
        public const string MidFightLockoutMessage = "That player was revived mid-fight less than 5 minutes ago.";

        private const string KilledByPlayerVariable = "REVIVE_KILLED_BY_PLAYER";
        private const string BeastKilledByPlayerVariable = "REVIVE_BEAST_KILLED_BY_PLAYER_";

        private readonly ICombatActivityService _combatActivity;
        private readonly IPartyRoster _partyRoster;
        private readonly IPvpCombatService _pvpCombat;
        private readonly IReviveHistoryService _reviveHistory;

        public ReviveRulesService(
            ICombatActivityService combatActivity,
            IPartyRoster partyRoster,
            IPvpCombatService pvpCombat,
            IReviveHistoryService reviveHistory)
        {
            _combatActivity = combatActivity;
            _partyRoster = partyRoster;
            _pvpCombat = pvpCombat;
            _reviveHistory = reviveHistory;
        }

        /// <summary>Records when a player died and whether a player, or a player's pet or droid, dealt the killing blow.</summary>
        public void RecordPlayerDeath(uint deceased, uint killer)
        {
            SetLocalBool(deceased, KilledByPlayerVariable, _pvpCombat.IsPlayerControlled(killer));
            _reviveHistory.RecordDeath(GetObjectUUID(deceased), DateTime.UtcNow);
        }

        void IPlayerDeathListener.OnPlayerDied(uint deceased, uint killer) => RecordPlayerDeath(deceased, killer);

        /// <summary>Records on the master whether this beast was killed by a player or a player's pet.</summary>
        public void RecordBeastDeath(uint master, string beastId, uint killer)
        {
            if (!GetIsObjectValid(master) || string.IsNullOrWhiteSpace(beastId))
                return;

            SetLocalBool(master, BeastKilledByPlayerVariable + beastId, _pvpCombat.IsPlayerControlled(killer));
            _reviveHistory.RecordDeath(BeastDeathKey(master, beastId), DateTime.UtcNow);
        }

        public string ValidateResuscitation(uint caster, uint body)
        {
            var pvpDenial = ValidatePvp(caster, body, GetLocalBool(body, KilledByPlayerVariable), GetObjectUUID(body));
            if (!string.IsNullOrEmpty(pvpDenial))
                return pvpDenial;

            if (_pvpCombat.IsPlayer(body) &&
                IsMidFight(caster, body) &&
                IsWithinMidFightLockout(GetLastMidFightRevive(body), DateTime.UtcNow))
            {
                return MidFightLockoutMessage;
            }

            return string.Empty;
        }

        /// <summary>The dead beast has no body, so every check measures from the caster.</summary>
        public string ValidateReviveBeast(uint caster, string beastId)
        {
            return ValidatePvp(caster, caster, GetLocalBool(caster, BeastKilledByPlayerVariable + beastId), BeastDeathKey(caster, beastId));
        }

        /// <summary>Starts the 5-minute mid-fight lockout when a player is revived while a fight is still going.</summary>
        public void RecordResuscitation(uint caster, uint body)
        {
            if (_pvpCombat.IsPlayer(body) && IsMidFight(caster, body))
                _reviveHistory.RecordMidFightRevive(GetObjectUUID(body), DateTime.UtcNow);
        }

        public static bool IsWithinMidFightLockout(DateTime? lastMidFightReviveAt, DateTime now)
        {
            return lastMidFightReviveAt.HasValue && now - lastMidFightReviveAt.Value < MidFightReviveLockout;
        }

        /// <summary>A killing blow counts as party damage, so a recent death alone holds revives for 15 seconds.</summary>
        public static bool IsWithinPartyDamageWindow(DateTime? diedAt, DateTime now)
        {
            return diedAt.HasValue && (now - diedAt.Value).TotalSeconds < PartyDamageWindowSeconds;
        }

        private static string BeastDeathKey(uint master, string beastId) => GetObjectUUID(master) + ":" + beastId;

        private DateTime? GetLastMidFightRevive(uint body)
        {
            return _reviveHistory.GetLastMidFightRevive(GetObjectUUID(body));
        }

        private string ValidatePvp(uint caster, uint body, bool killedByPlayer, string deathKey)
        {
            if (IsHostilePlayerNear(caster, caster) || body != caster && IsHostilePlayerNear(caster, body))
                return HostilePlayerNearbyMessage;

            if (killedByPlayer &&
                (IsWithinPartyDamageWindow(GetDeathTime(deathKey), DateTime.UtcNow) || HasPartyTakenRecentDamageNear(caster, body)))
                return PartyRecentlyDamagedMessage;

            return string.Empty;
        }

        private static bool IsHostilePlayerNear(uint caster, uint center)
        {
            // Players come back nearest first, so the walk ends at the first one outside the range.
            for (var nth = 1; ; nth++)
            {
                var player = GetNearestCreature(CreatureType.PlayerCharacter, 1, center, nth);
                if (!GetIsObjectValid(player) || GetDistanceBetween(center, player) > HostilePlayerRangeMeters)
                    return false;

                if (player == caster || GetIsDM(player) || GetIsDMPossessed(player) || GetIsDead(player))
                    continue;

                if (GetIsReactionTypeHostile(player, caster) || GetIsReactionTypeHostile(caster, player))
                    return true;
            }
        }

        private DateTime? GetDeathTime(string key)
        {
            return _reviveHistory.GetDeathTime(key);
        }

        private bool HasPartyTakenRecentDamageNear(uint caster, uint body)
        {
            foreach (var member in _partyRoster.GetAllPartyMembers(caster))
            {
                if (!GetIsObjectValid(member) ||
                    GetArea(member) != GetArea(body) ||
                    member != body && GetDistanceBetween(member, body) > PartyDamageRangeMeters)
                {
                    continue;
                }

                // The dead never record their killing blow as recent damage, so the time they died stands in for it.
                var recentlyHit = GetIsDead(member)
                    ? IsWithinPartyDamageWindow(GetDeathTime(GetObjectUUID(member)), DateTime.UtcNow)
                    : _combatActivity.HasRecentDamageTaken(member, PartyDamageWindowSeconds);
                if (recentlyHit)
                    return true;
            }

            return false;
        }

        /// <summary>A fight is on when the caster or a nearby party member is in combat, or a living enemy is within 20m.</summary>
        private bool IsMidFight(uint caster, uint body)
        {
            if (GetIsInCombat(caster) || IsLivingEnemyNear(caster) || IsLivingEnemyNear(body))
                return true;

            foreach (var member in _partyRoster.GetAllPartyMembersWithinRange(caster, MidFightRangeMeters))
            {
                if (GetIsInCombat(member))
                    return true;
            }

            return false;
        }

        private static bool IsLivingEnemyNear(uint center)
        {
            var enemy = GetNearestCreature(
                CreatureType.Reputation,
                (int)ReputationType.Enemy,
                center,
                1,
                (int)CreatureType.IsAlive,
                1);
            return GetIsObjectValid(enemy) && GetDistanceBetween(center, enemy) <= MidFightRangeMeters;
        }
    }
}
