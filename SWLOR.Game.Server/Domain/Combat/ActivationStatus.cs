namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The local status marker of a cast: the activation id is stored on the creature as an int of this enum while the cast
    /// runs. The ability activation parts and the activation state read it.
    /// </summary>
    public enum ActivationStatus
    {
        Invalid = 0,
        Started = 1,
        Interrupted = 2,
        Completed = 3
    }
}
