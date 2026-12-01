namespace SWLOR.Game.Server.Domain.UI
{
    /// <summary>
    /// What the GUI service asks of the character sheet's view model when a refresh names a target.
    /// </summary>
    public interface ICharacterSheetTarget
    {
        /// <summary>
        /// True when the sheet is showing <paramref name="target"/>.
        /// </summary>
        bool IsViewingTarget(uint target);
    }
}
