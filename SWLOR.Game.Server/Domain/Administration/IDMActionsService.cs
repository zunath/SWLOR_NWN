namespace SWLOR.Game.Server.Domain.Administration
{
    /// <summary>
    /// What the module does to the objects a DM spawns and to the DM commands it replaces. Static callers reach the
    /// container's instance of this interface through <c>GameServices.DMActions</c>; the event handlers are on
    /// <see cref="DMActionsService"/>.
    /// </summary>
    public interface IDMActionsService
    {
        /// <summary>
        /// Replaces the vanilla DM Give XP command: gives a player roleplay XP, refuses to take any and tells both sides.
        /// </summary>
        void GrantRPXPViaDMCommand();
    }
}
