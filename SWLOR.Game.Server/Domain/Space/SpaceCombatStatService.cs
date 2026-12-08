using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The combat stats of a ship (a part of <c>Space</c>): its accuracy, evasion, attack, defense and attack stat, and the chance
    /// to hit they give. A player's level is their Piloting rank, read from the database; an NPC's comes from its NPC stats. The
    /// ship status comes from the stay part (<c>ISpaceService.GetShipStatus</c>).
    /// </summary>
    public class SpaceCombatStatService : ISpaceCombatStatService
    {
        private readonly IDBService _db;
        private readonly IStatService _stat;
        private readonly ISpaceService _space;

        public SpaceCombatStatService(IDBService db, IStatService stat, ISpaceService space)
        {
            _db = db;
            _stat = stat;
            _space = space;
        }

        /// <summary>
        /// Calculates attacker's chance to hit target.
        /// </summary>
        /// <param name="attacker">The creature attacking.</param>
        /// <param name="defender">The creature being targeted.</param>
        public int CalculateChanceToHit(uint attacker, uint defender)
        {
            var attackerShipStatus = _space.GetShipStatus(attacker);
            var defenderShipStatus = _space.GetShipStatus(defender);

            if (attackerShipStatus == null || defenderShipStatus == null)
                return 0;

            var attackerAccuracy = GetShipAccuracy(attacker);
            var defenderEvasion = GetShipEvasion(defender);

            return CombatRules.CalculateHitRate(attackerAccuracy, defenderEvasion, 0);
        }

        /// <summary>
        /// Calculates the accuracy of a ship.
        /// Does not take into account any equipped gear on the player, only modules attached to the ship.
        /// </summary>
        /// <param name="attacker">The attacker to check</param>
        /// <returns>The accuracy of the ship</returns>
        private int GetShipAccuracy(uint attacker)
        {
            var attackerShipStatus = _space.GetShipStatus(attacker);
            var bonus = attackerShipStatus.Accuracy;
            var stat = GetAbilityScore(attacker, AbilityType.Agility);
            int level;

            if (GetIsPC(attacker) && !GetIsDM(attacker))
            {
                var playerId = GetObjectUUID(attacker);
                var dbPlayer = _db.Get<Player>(playerId);
                level = dbPlayer.Skills[SkillType.Piloting].Rank;
            }
            else
            {
                var npcStats = _stat.GetNPCStats(attacker);
                level = npcStats.Level;
            }

            return stat * 3 + level + bonus;
        }

        /// <summary>
        /// Calculates the evasion of a ship.
        /// Does not take into account any equipped gear on the player, only modules attached to the ship.
        /// </summary>
        /// <param name="defender">The defender to check</param>
        /// <returns>The evasion of the ship</returns>
        private int GetShipEvasion(uint defender)
        {
            var defenderShipStatus = _space.GetShipStatus(defender);
            var bonus = defenderShipStatus.Evasion;
            var stat = GetAbilityScore(defender, AbilityType.Agility);
            int level;

            if (GetIsPC(defender) && !GetIsDM(defender))
            {
                var playerId = GetObjectUUID(defender);
                var dbPlayer = _db.Get<Player>(playerId);
                level = dbPlayer.Skills[SkillType.Piloting].Rank;
            }
            else
            {
                var npcStats = _stat.GetNPCStats(defender);
                level = npcStats.Level;
            }

            return stat * 3 + level + bonus;
        }

        /// <summary>
        /// Calculates the attack of a ship.
        /// Does not take into account any equipped gear on the player, only modules attached to the ship.
        /// </summary>
        /// <param name="attacker">The attacker to check</param>
        /// <param name="attackBonus">The attack bonus to apply</param>
        /// <returns>The attack of the ship</returns>
        public int GetShipAttack(uint attacker, int attackBonus)
        {
            var stat = GetAttackStat(attacker);
            int level;

            if (GetIsPC(attacker) && !GetIsDM(attacker))
            {
                var playerId = GetObjectUUID(attacker);
                var dbPlayer = _db.Get<Player>(playerId);

                level = dbPlayer.Skills[SkillType.Piloting].Rank;
            }
            else
            {
                var npcStats = _stat.GetNPCStats(attacker);
                level = npcStats.Level;
            }

            return 8 + (2 * level) + stat + attackBonus;
        }

        /// <summary>
        /// Calculates the defense of a ship.
        /// Does not take into account any equipped gear on the player, only modules attached to the ship.
        /// </summary>
        /// <param name="defender">The defender to check</param>
        /// <param name="defenseBonus">The defense bonus to apply</param>
        /// <returns>The defense of the ship</returns>
        public int GetShipDefense(uint defender, int defenseBonus)
        {
            var stat = GetAbilityScore(defender, AbilityType.Vitality);
            int level;

            if (GetIsPC(defender) && !GetIsDM(defender))
            {
                var playerId = GetObjectUUID(defender);
                var dbPlayer = _db.Get<Player>(playerId);

                level = dbPlayer.Skills[SkillType.Piloting].Rank;
            }
            else
            {
                var npcStats = _stat.GetNPCStats(defender);
                level = npcStats.Level;
            }

            return (int)(8 + (stat * 1.5f) + level + defenseBonus);
        }

        /// <summary>
        /// Gets the ability score stat used by the attacking ship.
        /// If attacker can use Willpower for module effectiveness and WIL > PER, then WIL is returned.
        /// Otherwise returns PER
        /// </summary>
        /// <param name="attacker">The attacker to check</param>
        /// <returns>The raw stat value of the attacker. This will be either WIL or PER depending on available stat adjustments.</returns>
        public int GetAttackStat(uint attacker)
        {
            var wil = GetAbilityScore(attacker, AbilityType.Willpower);
            var per = GetAbilityScore(attacker, AbilityType.Perception);

            if (_stat.GetStatAdjustment(attacker, StatType.UseWillpowerForPilotingModuleEffectiveness) > 0 && wil > per)
            {
                return wil;
            }

            return per;
        }
    }
}
