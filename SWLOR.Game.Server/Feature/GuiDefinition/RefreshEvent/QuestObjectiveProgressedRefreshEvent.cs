using SWLOR.Game.Server.Service.GuiService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent
{
    /// <summary>
    /// Published when a quest objective's counter changes without the quest moving to a new state,
    /// so an open Quests window can redraw the selected quest's counts.
    /// </summary>
    public class QuestObjectiveProgressedRefreshEvent : IGuiRefreshEvent
    {
        public string QuestId { get; set; }

        public QuestObjectiveProgressedRefreshEvent(string questId)
        {
            QuestId = questId;
        }
    }
}
