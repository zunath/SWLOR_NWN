using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWScript.Enum.Associate;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// Tells a player's own fight from a party member's. The engine's combat flag (<c>GetIsInCombat</c>) goes up on every party
    /// member within 30 m each time one of them attacks or deals damage, and stays up for 8 seconds after the last blow, so a beacon
    /// that fires every 3 seconds keeps the whole party "in combat".
    /// </summary>
    public static class PersonalCombat
    {
        /// <summary>How long a blow keeps a player in combat: the same as the engine's flag (CNWSCreature::SetCombatState).</summary>
        private const double CombatSeconds = 8.0;

        private static readonly AssociateType[] _companionTypes =
        {
            AssociateType.Henchman, AssociateType.AnimalCompanion, AssociateType.Familiar, AssociateType.Summoned, AssociateType.Dominated
        };

        // Each player's last blow in the area they were in at the time.
        private static readonly Dictionary<uint, (DateTime Time, uint Area)> _lastBlows = new();

        /// <summary>
        /// Records an attack, hostile ability or damage for the players on both sides. A companion's fight is its master's.
        /// It does not raise the engine's combat flag, which <see cref="IsInCombat"/> also needs.
        /// </summary>
        public static void Record(uint attacker, uint defender)
        {
            // Most blows in a busy area are between creatures no player controls.
            if (!GetIsPC(attacker) && !GetIsPC(defender) &&
                GetMaster(attacker) == OBJECT_INVALID && GetMaster(defender) == OBJECT_INVALID)
                return;

            var attackingPlayer = PvpCombat.GetControllingPlayer(attacker);
            var defendingPlayer = PvpCombat.GetControllingPlayer(defender);
            // Damage without a creature behind it, and damage players do to themselves, is not a fight.
            if (!GetIsObjectValid(attacker) || !GetIsObjectValid(defender) || attacker == defender || attackingPlayer == defendingPlayer)
                return;

            var area = GetArea(defender);
            RecordForPlayer(attackingPlayer, area);
            RecordForPlayer(defendingPlayer, area);
        }

        // A blow in an area the player has left, such as a bleed they caused, must not replace one where they are.
        // A player between areas has no area at all.
        private static void RecordForPlayer(uint player, uint area)
        {
            if (GetIsObjectValid(player) && GetIsObjectValid(area) && GetArea(player) == area)
                _lastBlows[player] = (DateTime.UtcNow, area);
        }

        /// <summary>
        /// True while the engine has the player in combat and the fight is the player's own: they or their companion traded a blow here
        /// in the last 8 seconds, or an enemy here holds more against one of them than standing nearby.
        /// </summary>
        public static bool IsInCombat(uint player) =>
            GetIsObjectValid(player) &&
            GetIsInCombat(player) &&
            (HasRecentBlow(player) || Enmity.HasNonProximityEnmityInSameArea(player) || HasCompanionEnmity(player));

        // Enemies hold a companion's enmity against the companion, not its master. The dead check is a safeguard: an ordinary creature
        // left its master as it died in the engine test, but beasts and droids, which have their own death scripts, were not tried.
        private static bool HasCompanionEnmity(uint player)
        {
            var area = GetArea(player);
            foreach (var type in _companionTypes)
            {
                var index = 1;
                for (var companion = GetAssociate(type, player, index); GetIsObjectValid(companion); companion = GetAssociate(type, player, ++index))
                {
                    if (!GetIsDead(companion) && GetArea(companion) == area && Enmity.HasNonProximityEnmityInSameArea(companion))
                        return true;
                }
            }

            return false;
        }

        private static bool HasRecentBlow(uint player) =>
            _lastBlows.TryGetValue(player, out var blow) &&
            (DateTime.UtcNow - blow.Time).TotalSeconds <= CombatSeconds &&
            blow.Area == GetArea(player);

        [NWNEventHandler(ScriptName.OnModuleExit)]
        public static void ForgetExitingPlayer() => _lastBlows.Remove(GetExitingObject());
    }
}
