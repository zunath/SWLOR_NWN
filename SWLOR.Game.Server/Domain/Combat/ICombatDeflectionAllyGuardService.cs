using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The deflection record part of combat: a deflection is noted in the defense memory and can guard the nearest ally.
    /// </summary>
    public interface ICombatDeflectionAllyGuardService
    {
        void TrackDeflection(uint creature, DeflectionSource source);
    }
}
