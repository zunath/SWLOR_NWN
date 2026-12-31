using System.Collections.Generic;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Feature.QuestDefinition
{
    public class EshanFarmlandsQuestDefinition : IQuestListDefinition
    {
        private readonly QuestBuilder _builder = new();

        public Dictionary<string, QuestDetail> BuildQuests()
        {
            FalseFreightTally();
            OldNorthRoad();
            return _builder.Build();
        }

        private void FalseFreightTally()
        {
            _builder.Create("eshan_false_freight_tally", "A False Freight Tally")
                .AddState()
                .SetStateJournalText("Corven Tal's shipment of flour and farm eggs went missing. Take the door in the Scraplands to Sluice Nine Exchange. Check his lot number against the Sluice Manifest Terminal north of the bonded warehouse. You don't have to fight the sentry.")
                .AddState()
                .SetStateJournalText("Someone changed the manifest to read 'empty packaging.' The original lot number is still legible underneath and matches Corven's flour sacks and padded egg trays. Take what you found back to Corven Tal in the Farmlands.")
                .AddXPReward(600)
                .AddGoldReward(400);
        }

        private void OldNorthRoad()
        {
            _builder.Create("eshan_old_north_road", "The Old North Road")
                .AddState()
                .SetStateJournalText("Mara Ilyan asked you to copy the old waystone before the new trellis covers it. Cross the bridge in the Farmlands, follow the vine rows on the far side, and take a charcoal rubbing from the Old North Road Waystone.")
                .AddState()
                .SetStateJournalText("The rubbing shows a lamp above two waves and the words 'Leave a lamp for whoever's still coming.' Take it to Rellan Voss at Eastbank Stockyard on the same side of the bridge.")
                .AddGoldReward(400);
        }
    }
}
