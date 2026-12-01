namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The droid event handlers, the droid assembly terminal and the appearance edit. Static callers reach the container's instance
    /// through <c>GameServices.DroidEvent</c>.
    /// </summary>
    public interface IDroidEventService
    {
        /// <summary>
        /// When a player uses a droid assembly terminal, displays the UI.
        /// </summary>
        void UseDroidAssemblyTerminal();

        /// <summary>
        /// When the appearance of a droid is changed, update the data on the local variable.
        /// </summary>
        void EditDroidAppearance();

        /// <summary>
        /// A droid's blocked-by-door event.
        /// </summary>
        void DroidOnBlocked();

        /// <summary>
        /// A droid's end of combat round event.
        /// </summary>
        void DroidOnEndCombatRound();

        /// <summary>
        /// A droid's dialogue event.
        /// </summary>
        void DroidOnConversation();

        /// <summary>
        /// A droid's damaged event.
        /// </summary>
        void DroidOnDamaged();

        /// <summary>
        /// A droid's inventory disturbed event.
        /// </summary>
        void DroidOnDisturbed();

        /// <summary>
        /// A droid's heartbeat event.
        /// </summary>
        void DroidOnHeartbeat();

        /// <summary>
        /// A droid's melee attacked event.
        /// </summary>
        void DroidOnPhysicalAttacked();

        /// <summary>
        /// A droid's rested event.
        /// </summary>
        void DroidOnRested();

        /// <summary>
        /// A droid's spawn event.
        /// </summary>
        void DroidOnSpawn();

        /// <summary>
        /// A droid's spell cast at event.
        /// </summary>
        void DroidOnSpellCastAt();

        /// <summary>
        /// A droid's user defined event.
        /// </summary>
        void DroidOnUserDefined();
    }
}
