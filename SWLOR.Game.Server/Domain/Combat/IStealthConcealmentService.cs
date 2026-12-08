using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The concealment reads of stealth: whether a creature is in stealth or invisible, and whether invisibility hides it from an
    /// observer. A part of stealth that takes no service, so the messaging reads it without reaching the detection rules.
    /// </summary>
    public interface IStealthConcealmentService : IConcealmentQuery
    {
        /// <summary>
        /// Returns whether a creature has an invisibility effect.
        /// </summary>
        bool IsInvisible(uint creature);

        /// <summary>
        /// Returns whether invisibility hides the target from the observer. See Invisibility and
        /// True Seeing let the observer see through it. Listen detection is suppressed, so a hidden
        /// target cannot be located by sound either.
        /// </summary>
        bool IsHiddenByInvisibility(uint observer, uint target);
    }
}
