using SWLOR.Game.Server.Service.GuiService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.Payload
{
    public class CapitalConstructionPayload : GuiPayloadBase
    {
        /// <summary>The Shipyard building whose console opened the window.</summary>
        public string BuildingId { get; set; }

        public CapitalConstructionPayload(string buildingId)
        {
            BuildingId = buildingId;
        }
    }
}
