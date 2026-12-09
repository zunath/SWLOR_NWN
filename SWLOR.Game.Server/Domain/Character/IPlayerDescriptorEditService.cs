namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// A player setting their own base descriptor (<c>/name</c> on oneself): validated like a known name, saved, logged, and the
    /// name overrides refreshed. A part of the descriptors that takes the known name and name override services, which the
    /// descriptor reads must not take.
    /// </summary>
    public interface IPlayerDescriptorEditService
    {
        void SetUnknownDisplayName(uint player, string name);
    }
}
