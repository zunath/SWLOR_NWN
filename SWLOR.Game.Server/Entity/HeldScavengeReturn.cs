using System.Collections.Generic;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>An unverifiable Search claim kept for staff review, separate from payable finds.</summary>
    public sealed class HeldScavengeReturn
    {
        public string ReturnId { get; set; }
        public string Receipt { get; set; }
        public int? FileSequence { get; set; }
        public Dictionary<string, int> Finds { get; set; }
    }
}
