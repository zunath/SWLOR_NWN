namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The melee damage taken effects of combat: the poison that hits the attacker back, the stamina restore and the evasion a
    /// landed melee hit sets off on the defender.
    /// </summary>
    public interface ICombatMeleeDamageTakenEffectsService
    {
        void ApplyMeleeDamageTakenEffects(uint defender, uint attacker);
    }
}
