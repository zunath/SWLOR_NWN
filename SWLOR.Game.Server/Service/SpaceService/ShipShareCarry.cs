namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The unrounded hull or shield a crew bonus change worked out (<see cref="ShipCrewSeats.KeepShare(int, int, int, ShipShareCarry)"/>),
    /// kept so the next change starts from it instead of the rounded value: rounding down and the at-least-1 floor then
    /// never add up to a heal when a seat is left and retaken.
    /// </summary>
    public class ShipShareCarry
    {
        /// <summary>The whole value the change set. The carry counts only while the current value is still this one.</summary>
        public int Value { get; set; }

        /// <summary>The unrounded value behind <see cref="Value"/>.</summary>
        public double Exact { get; set; }
    }
}
