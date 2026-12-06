namespace SWLOR.Game.Server.Service.BeastMasteryService
{
    /// <summary>
    /// One stat after a stage's enzymes are added, in tenths of a percent: the new value, how much it rose,
    /// and how much of the enzymes' combined value the stage and purity caps discarded.
    /// </summary>
    public readonly record struct IncubationStageGain(int Total, int Gain, int OverCap);
}
