using SWLOR.Game.Server.Service.ConversationService;

namespace SWLOR.Game.Server.Feature.DialogDefinition
{
    public class TeleportWarningDialog : ConversationMenuDefinition
    {
        public override ConversationMenuSpec Build()
        {
            return new ConversationMenuBuilder()
                .AddPage("WARNING", WarningPageInit)
                .Build();
        }

        private void WarningPageInit(ConversationMenuPage page)
        {
            page.Header = GetLocalString(Owner, PlaceableScripts.TeleportWarningVariable);
            page.AddResponse("Proceed.", () =>
            {
                Close();
                PlaceableScripts.ConfirmTeleportWarning(Player, Owner);
            });
            page.AddResponse("Step back.", Close);
        }
    }
}
