using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// How an ability's visuals reach a recipient (a part of the ability split, Readmes/MaintainabilityRefactorAbilitySplit.md):
    /// the success visual plays once per recipient, and a concealed recipient sees it alone. <see cref="IAbilityService"/> and the
    /// hostile impact both play it, so it is a part below them.
    /// </summary>
    public interface IAbilityImpactVisualService
    {
        /// <summary>
        /// Shows an instant visual effect on <paramref name="target"/> to one player only, so feedback
        /// for a hidden creature never marks its position for anyone else.
        /// </summary>
        void ShowVisualEffectToPlayer(uint player, uint target, VisualEffect visualEffect);

        /// <summary>
        /// Plays an impact's success visual on <paramref name="recipient"/> the first time it reaches it: to the recipient alone
        /// while it is concealed, otherwise on it. Nothing when <paramref name="visuals"/> is null (no impact is tracked).
        /// </summary>
        void PlaySuccessfulImpactVisualEffect(AbilityImpactVisualEffects visuals, uint recipient);

        /// <summary>
        /// Fires a blaster bolt from the shooter at each target this impact rolled against, on each shot beat of its
        /// authored pistol clip, whatever weapon is held. A missed target gets the miss variant of the bolt.
        /// </summary>
        void FireAuthoredShotBolts(uint activator, AbilityImpactTracker impact);

        /// <summary>
        /// A player's pistol shot used without a pistol: a rifle fires its own native shot, and a melee weapon or bare
        /// hands play the mismatched-grip cast gesture, instead of the native Point Pistol pose.
        /// </summary>
        bool TryPlayPistolShotFallback(uint activator, AbilityDetail ability);

        /// <summary>
        /// Plays an impact's native animation while preserving explicit throw carriers, after the authored clip and the pistol shot
        /// fallback declined: immediately for an ability with an immediate native impact duration, with the ability's temporary
        /// replacement when <paramref name="impactAnimation"/> is <see cref="Animation.Invalid"/> and it names one, otherwise on
        /// the action queue. Releases a preceding named clip's replacements first.
        /// </summary>
        void PlayNativeImpactAnimation(uint activator, AbilityDetail trackedAbility, Animation impactAnimation, Animation animation);
    }
}
