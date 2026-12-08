namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Who pressures, guards and wards whom: the Embattled attackers of each defender, the Guarded links of each guard, and the
    /// hostile creatures that recently hit a Guarded ally, an Iron Guard Cover ally or a Ward Bond ally. The status effects keep
    /// their messages and visuals and write their links here; the combat parts and the weapon abilities read them.
    /// </summary>
    public interface ICombatGuardTrackingService : IEmbattledPressureListener
    {
        /// <summary>
        /// Current Embattled stack count on the defender, treating Perfect Aegis as the maximum.
        /// </summary>
        int GetEmbattledStackCount(uint defender);

        /// <summary>Remembers that the guard protects the target with a Guarded link, and puts Guarding on the guard.</summary>
        void TrackGuardedTarget(uint source, uint target);

        /// <summary>Forgets the guard's Guarded link to the target, and takes Guarding off a valid guard left with no link.</summary>
        void UntrackGuardedTarget(uint source, uint target);

        /// <summary>True while the guard holds at least one Guarded link.</summary>
        bool HasGuardedTarget(uint source);

        /// <summary>The guard of the target's Guarded link, or <c>OBJECT_INVALID</c>.</summary>
        uint GetGuardingSource(uint guarded);

        /// <summary>True when the target's Guarded effect is the source's and its protection is active.</summary>
        bool IsActiveGuardedBySource(uint target, uint source);

        /// <summary>The first creature the source guards whose protection is active, or <c>OBJECT_INVALID</c>.</summary>
        uint GetActiveGuardedTarget(uint source);

        /// <summary>Shares the source's Guard again with each creature it guards, or takes it back where the protection lapsed.</summary>
        void RefreshGuardBenefitsFromSource(uint source);

        /// <summary>Remembers that the attacker hit an ally the source guards with a Guarded link.</summary>
        void NoteGuardedAllyHit(uint source, uint attacker);

        /// <summary>True when the attacker hit an ally the source guards within the window; an older hit is forgotten.</summary>
        bool HasRecentGuardedAllyHit(uint source, uint attacker, int windowSeconds);

        /// <summary>Remembers that the attacker hit an ally the source covers with Iron Guard Cover.</summary>
        void NoteIronGuardCoverHit(uint source, uint attacker);

        /// <summary>True when the attacker hit an ally the source covers within the window; an older hit is forgotten.</summary>
        bool HasRecentIronGuardCoverHit(uint source, uint attacker, int windowSeconds);

        /// <summary>Remembers that the attacker hit an ally the source wards with Ward Bond.</summary>
        void NoteWardHit(uint source, uint attacker);

        /// <summary>True when the attacker hit an ally the source wards within the window; an older hit is forgotten.</summary>
        bool HasRecentWardHit(uint source, uint attacker, int windowSeconds);
    }
}
