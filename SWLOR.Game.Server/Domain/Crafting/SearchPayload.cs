using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Domain.Crafting
{
    /// <summary>Opens the Search window on the visit a scavenge site started.</summary>
    public class SearchPayload : GuiPayloadBase
    {
        public ScavengeSession Session { get; }

        public SearchPayload(ScavengeSession session)
        {
            Session = session;
        }
    }
}
