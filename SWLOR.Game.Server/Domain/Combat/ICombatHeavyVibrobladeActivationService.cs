using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The Heavy Vibroblade riders of an ability activation: the next auto-attack damage bonus and Guardian's Resolve.
    /// </summary>
    public interface ICombatHeavyVibrobladeActivationService
    {
        void ApplyHeavyVibrobladeActivatedEffects(uint activator, uint target, AbilityDetail ability);
    }
}
