namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The cosmetic pistol launches of Twin Pistols: the muzzle anchors a pair keeps in its area, and the bolts launched from
    /// them. Moved from <c>Native/PairedRangedPresentation</c> (the muzzle geometry stays there). The off-hand cycle, the
    /// paired ranged shot and the Twin Pistol ability reach it; static content reaches the instance through
    /// <c>GameServices.CombatPairedRangedPresentation</c>.
    /// </summary>
    public interface ICombatPairedRangedPresentationService
    {
        /// <summary>Warm invisible client-known anchors when a valid pair is equipped.</summary>
        void Prepare(uint actor);

        /// <summary>Bolts presented for the actor since its pool was prepared.</summary>
        int GetLaunchCount(uint actor);

        /// <summary>Destroys the actor's muzzle anchors and forgets its pose and launch count.</summary>
        void Release(uint actor);

        /// <summary>Moves every free source to the muzzle its slot serves, ahead of the shots that use it.</summary>
        void Park(uint actor);

        /// <summary>Presents the companion pistol's bolt.</summary>
        void OnCompanionLaunch(uint actor, uint target, bool hit);

        /// <summary>Active abilities supply both visual hands; ordinary attacks retain their native main projectile.</summary>
        void OnAbilityWeaponLaunch(uint actor, uint target, uint weapon, bool hit);

        /// <summary>The work of the exit handler for one actor: the logout's handler, and a hot reload's quiescence step for a player who stays online.</summary>
        void ReleaseFor(uint actor);
    }
}
