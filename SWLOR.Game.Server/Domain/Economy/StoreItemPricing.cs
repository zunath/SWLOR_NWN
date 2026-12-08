using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The mark and the price of an NPC store's item, which the store service gives the stock at boot and the acquire handler of
    /// <c>StoreManagement</c> gives an item a store takes in. Moved unchanged from <c>StoreManagement</c>, so both reach the same
    /// rule. It reads and writes the item only and reaches no service.
    /// </summary>
    public static class StoreItemPricing
    {
        /// <summary>The local bool that marks an item a store started with, which the hourly clean-up keeps.</summary>
        public const string StoreServiceItem = "STORE_SERVICE_IS_STORE_ITEM";

        /// <summary>Adds the item's increased price item properties to its base value.</summary>
        public static void ApplyIncreasedPriceItemProperty(uint item)
        {
            var increasedPrice = 0;
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.IncreasedPrice)
                {
                    var index = GetItemPropertyCostTableValue(ip);
                    var value = Get2DAString("iprp_incprice", "Cost", index);
                    if (int.TryParse(value, out var price))
                    {
                        increasedPrice += price;
                    }
                }
            }

            if (increasedPrice > 0)
            {
                var price = ItemPlugin.GetBaseGoldPieceValue(item) + increasedPrice;
                ItemPlugin.SetBaseGoldPieceValue(item, price);
            }
        }
    }
}
