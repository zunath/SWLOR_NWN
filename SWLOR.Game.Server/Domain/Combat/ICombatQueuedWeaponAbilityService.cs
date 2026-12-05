using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The queued weapon ability of a creature (part of the UsePerkFeat split): the queries the attack parts read per swing, the
    /// attack roll reservation, the clearing and the feedback it hides. The attack parts, the paired shot part and the weapon
    /// ability code reach it here; static callers reach the container's instance through
    /// <c>GameServices.CombatQueuedWeaponAbility</c>; its handlers are on <see cref="CombatQueuedWeaponAbilityService"/>.
    /// </summary>
    public interface ICombatQueuedWeaponAbilityService : IQueuedWeaponAbilityClearing
    {
        /// <summary>
        /// Returns true if the given weapon-activated ability is currently queued on the
        /// creature, waiting for its next landed hit.
        /// </summary>
        bool IsWeaponAbilityQueued(uint creature, FeatType feat);

        bool HasQueuedWeaponAbility(uint activator);

        bool HasQueuedWeaponAbility(uint activator, SkillType weaponSkillType, int? attackIndex = null);

        bool TryGetQueuedWeaponAbility(uint activator, SkillType weaponSkillType, out AbilityDetail ability, int? attackIndex = null);

        bool TryGetQueuedWeaponAbility(uint activator, out AbilityDetail ability);

        /// <summary>Reserves the first landed roll of a native damage batch for the queued ability.</summary>
        void ReserveQueuedWeaponAbilityAttack(uint activator, int attackIndex, uint weapon);

        /// <summary>Keeps the reserved roll reserved until the next attack actually starts.</summary>
        void BeginWeaponAttackRoll(uint activator);

        /// <summary>The work of the login handler for <paramref name="player"/>, and a hot reload's restore step for a player who stays online.</summary>
        void ClearTemporaryQueuedVariablesFor(uint player);

        void SuppressQueuedAbilityFeedback(uint player);

        void RestoreQueuedAbilityFeedback(uint player);

        /// <summary>Gives the part the listener that resolves a captured hit; the queued hit part registers itself from a boot handler.</summary>
        void RegisterQueuedWeaponAbilityHitListener(IQueuedWeaponAbilityHitListener listener);

        /// <summary>Captures one launched replacement without allowing its arrival to consume a later queue.</summary>
        Action CaptureQueuedWeaponAbilityHit(uint activator, uint target, uint item, Action beforeImpact = null);

        /// <summary>The state teardown at the end of a queued weapon ability's hit, whether or not the impact ran.</summary>
        void CompleteQueuedWeaponAbilityHit(uint activator, AbilityDetail abilityDetail);
    }
}
