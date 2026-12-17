using System.Collections.Generic;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.ItemService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PazaakService;

namespace SWLOR.Game.Server.Feature.ItemDefinition
{
    /// <summary>
    /// Using a Pazaak card item adds one copy of its side card to the player's collection.
    /// </summary>
    public class PazaakCardItemDefinition : IItemListDefinition
    {
        private readonly ItemBuilder _builder = new();

        public Dictionary<string, ItemDetail> BuildItems()
        {
            PazaakCard();

            return _builder.Build();
        }

        private void PazaakCard()
        {
            _builder.Create(PazaakCards.CardItemTag)
                .Delay(1f)
                .ValidationAction((user, item, target, location, itemPropertyIndex) =>
                {
                    if (!GetIsPC(user) || GetIsDM(user) || GetIsDMPossessed(user))
                        return "Only player characters can collect Pazaak cards.";

                    if (!GetIsObjectValid(item) || GetItemPossessor(item) != user)
                        return "You must possess the Pazaak card to collect it.";

                    var type = (PazaakCardType)GetLocalInt(item, PazaakCards.CardTypeVariable);
                    if (!PazaakCards.IsValid(type))
                    {
                        Log.Write(LogGroup.Error, $"{PazaakCards.CardTypeVariable} for item '{GetResRef(item)}' is not a valid Pazaak card.");
                        return "This card is not configured properly. Notify an admin.";
                    }

                    return string.Empty;
                })
                .ApplyAction((user, item, target, location, itemPropertyIndex) => CollectCard(user, item));
        }

        /// <summary>
        /// Removes one card from the stack and then adds one copy to the player's collection.
        /// Cards stack, so only the last card of a stack is destroyed.
        /// </summary>
        private static void CollectCard(uint user, uint item)
        {
            if (!GetIsObjectValid(item) || GetItemPossessor(item) != user)
                return;

            var type = (PazaakCardType)GetLocalInt(item, PazaakCards.CardTypeVariable);
            if (!Pazaak.TryCollectCard(user, item, type, out var owned))
                return;

            var name = PazaakCards.Get(type).Name;
            SendMessageToPC(user, ColorToken.Green($"You add the {name} card to your Pazaak collection. You can now put {owned} in your side deck."));
        }
    }
}
