namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// A two-way connection between a spot in a regular area and a spot inside a custom area.
    /// Walking onto either end sends the character to the other.
    /// </summary>
    public class AreaEditorLink
    {
        public string Id { get; set; }

        // The end in the regular (module) area.
        public string OutsideAreaResref { get; set; }
        public float OutsideX { get; set; }
        public float OutsideY { get; set; }
        public float OutsideZ { get; set; }
        public float OutsideFacing { get; set; }

        // The end inside the custom area.
        public float InsideX { get; set; }
        public float InsideY { get; set; }
        public float InsideZ { get; set; }
        public float InsideFacing { get; set; }

        public AreaEditorLink()
        {
            Id = string.Empty;
            OutsideAreaResref = string.Empty;
        }
    }
}
