using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Domain.World
{
    /// <summary>Opens the Line window on the fight a bite started.</summary>
    public class LinePayload : GuiPayloadBase
    {
        public FishingFight Fight { get; }

        public LinePayload(FishingFight fight)
        {
            Fight = fight;
        }
    }
}
