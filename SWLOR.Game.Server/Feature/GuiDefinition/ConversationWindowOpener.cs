using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// Answers the conversation service's window port with the conversation window: its payload and view model, through the
    /// GUI service.
    /// </summary>
    public class ConversationWindowOpener : IConversationWindow
    {
        private IGuiService Gui { get; }

        public ConversationWindowOpener(IGuiService gui)
        {
            Gui = gui;
        }

        public IConversationSession FindOpenSession(uint player)
        {
            if (!Gui.IsWindowOpen(player, GuiWindowType.Conversation))
                return null;

            return (Gui.GetPlayerWindow(player, GuiWindowType.Conversation)?.ViewModel as ConversationViewModel)?.GetActiveSession();
        }

        public void Open(uint player, IConversationSession session, uint tetherObject, uint uiTarget)
        {
            var payload = new ConversationPayload(player, session);
            Gui.TogglePlayerWindow(player, GuiWindowType.Conversation, payload, tetherObject, uiTarget);
        }

        public void Close(uint player, uint uiTarget)
        {
            Gui.ClosePlayerWindow(player, GuiWindowType.Conversation, uiTarget);
        }

        public void DetachForReload(uint player)
        {
            Gui.DetachWindowForReload(player, GuiWindowType.Conversation, player);
        }
    }
}
