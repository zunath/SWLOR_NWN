using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Whether a creature is concealed (in stealth or invisible) and whether invisibility hides it from an observer, read
    /// straight from the engine. A part of stealth with no service and no state.
    /// </summary>
    public class StealthConcealmentService : IStealthConcealmentService
    {
        /// <summary>
        /// Returns whether the creature is hidden from other players: in stealth or invisible. Signals
        /// that would tell nearby players such a creature is there go only to the creature itself.
        /// </summary>
        public bool IsConcealed(uint creature)
        {
            return GetIsObjectValid(creature) &&
                   (GetActionMode(creature, ActionMode.Stealth) || IsInvisible(creature));
        }

        /// <summary>
        /// Returns whether a creature has an invisibility effect.
        /// </summary>
        public bool IsInvisible(uint creature)
        {
            return GetIsObjectValid(creature) &&
                   HasEffect(creature, EffectTypeScript.Invisibility, EffectTypeScript.ImprovedInvisibility);
        }

        /// <summary>
        /// Returns whether invisibility hides the target from the observer. See Invisibility and
        /// True Seeing let the observer see through it. Listen detection is suppressed, so a hidden
        /// target cannot be located by sound either.
        /// </summary>
        public bool IsHiddenByInvisibility(uint observer, uint target)
        {
            return IsInvisible(target) &&
                   !HasEffect(observer, EffectTypeScript.SeeInvisible, EffectTypeScript.TrueSeeing);
        }

        private bool HasEffect(uint creature, EffectTypeScript effectType, EffectTypeScript otherEffectType)
        {
            return MayHaveScriptType(creature, effectType, otherEffectType) &&
                   ConcealmentRules.HasEffect(creature, effectType, otherEffectType);
        }

        protected virtual bool MayHaveScriptType(uint creature, EffectTypeScript effectType, EffectTypeScript otherEffectType) =>
            AppliedEffects.MayHaveScriptType(creature, effectType, otherEffectType);
    }
}
