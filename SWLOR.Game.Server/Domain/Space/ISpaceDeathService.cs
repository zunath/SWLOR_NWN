namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// A ship's destruction: the dropped and lost modules, the tow back to the last dock, the pilot leaving space mode and the
    /// crew aboard killed. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceDeathService
    {
        void ApplyDeath();

        /// <summary>Applies the existing ship destruction and pilot cleanup to the specified creature.</summary>
        void ApplyDeath(uint creature);
    }
}
