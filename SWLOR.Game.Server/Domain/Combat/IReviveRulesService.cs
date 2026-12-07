namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Combat rules shared by Resuscitation and Revive Beast: revives fail during PvP fights, and in PvE each player can be revived
    /// mid-fight at most once every 5 minutes. The constants, the messages and the two window tests are static on
    /// <see cref="ReviveRulesService"/>; static callers reach the container's instance of this interface through
    /// <c>GameServices.ReviveRules</c>.
    /// </summary>
    public interface IReviveRulesService : IPlayerDeathListener
    {
        /// <summary>Records when a player died and whether a player, or a player's pet or droid, dealt the killing blow.</summary>
        void RecordPlayerDeath(uint deceased, uint killer);

        /// <summary>Records on the master whether this beast was killed by a player or a player's pet.</summary>
        void RecordBeastDeath(uint master, string beastId, uint killer);

        /// <summary>The reason Resuscitation on this body is refused, or an empty string when it is allowed.</summary>
        string ValidateResuscitation(uint caster, uint body);

        /// <summary>The reason Revive Beast is refused, or an empty string when it is allowed. The dead beast has no body, so every check measures from the caster.</summary>
        string ValidateReviveBeast(uint caster, string beastId);

        /// <summary>Starts the 5-minute mid-fight lockout when a player is revived while a fight is still going.</summary>
        void RecordResuscitation(uint caster, uint body);
    }
}
