using System.Collections.Generic;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Feature.QuestDefinition
{
    public class VerdantCrownQuestDefinition : IQuestListDefinition
    {
        private readonly QuestBuilder _builder = new();

        public Dictionary<string, QuestDetail> BuildQuests()
        {
            WarmthUnderStone();
            LastShuttleLedger();
            FirstPress();

            return _builder.Build();
        }

        private void WarmthUnderStone()
        {
            _builder.Create("eshan_warmth_under_stone", "Warmth Under Stone")
                .AddState()
                .SetStateJournalText("Lethra Sorn gave you a normal heat reading for the orchard in Verdant Crown. Compare it with the Frosted Bed Plate on the public path just east of the orchard fence.")
                .AddState()
                .SetStateJournalText("The plate shows no heat reaching the orchard branch. Take the shuttle from the gardens to the Shuttle Yard and check the Heat Service Readout beside the shuttle approach.")
                .AddState()
                .SetStateJournalText("The main supply is steady, so the fault is in the orchard branch. Report your findings to Lethra Sorn in the gardens at Verdant Crown. The orchard fund will pay for the inspection.")
                .AddXPReward(700)
                .AddGoldReward(350);
        }

        private void LastShuttleLedger()
        {
            _builder.Create("eshan_last_shuttle_ledger", "Last Shuttle Ledger")
                .AddState()
                .SetStateJournalText("Seris Kaal wants to know whether the shuttle notices agree. Read the Shuttle Departure Ledger just east of the approach in Verdant Crown's Shuttle Yard.")
                .AddState()
                .SetStateJournalText("The yard ledger has a road advisory. Take the shuttle to the gardens and check whether it appears on the Garden Arrival Board near the landing.")
                .AddState()
                .SetStateJournalText("The Garden Arrival Board still shows the old clearance. Return to Seris Kaal at the Shuttle Yard and suggest what the new notice should tell passengers.")
                .AddXPReward(700)
                .AddGoldReward(350);
        }

        private void FirstPress()
        {
            _builder.Create("eshan_first_press", "First Press")
                .AddState()
                .SetStateJournalText("Lethra Sorn gave you a basket of bruised crown apples still good for cooking. Take them to Nali Rehn at the noodle counter north of the fenced orchard in Verdant Crown's gardens.")
                .AddState()
                .SetStateJournalText("Nali Rehn has enough apples for one batch. Tell her whether to serve it to the shuttle queue or save it for the orchard volunteers, then collect your delivery pay.")
                .AddXPReward(600)
                .AddGoldReward(400);
        }
    }
}
