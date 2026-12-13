using System.Collections.Generic;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Feature.QuestDefinition
{
    public class EshanSupplyQuestDefinition : IQuestListDefinition
    {
        private readonly QuestBuilder _builder = new();

        public Dictionary<string, QuestDetail> BuildQuests()
        {
            StarwortForStrainedHands();
            AQuietFountain();
            TheServiceTable();
            PracticeSleeves();
            GreensForTheLateShift();
            TomorrowsSilverwood();

            var quests = _builder.Build();
            foreach (var quest in quests.Values)
            {
                if (quest.IsRepeatable)
                    quest.Prerequisites.Add(new EshanDailySupplyPrerequisite(quest.QuestId));
            }

            return quests;
        }

        private void StarwortForStrainedHands()
        {
            _builder.Create("eshan_starwort_hands", "Starwort for Strained Hands")
                .AddState()
                .SetStateJournalText("Kael Senn needs 3 Dantooine Starwort for compresses for trainees and injured workers. Look for Dantooine Herbs in the Crystal Fields on Dantooine (Scavenging rank 5), or get the starwort from another gatherer. Bring it to Kael in Eshan City's Highcrest Quarter. No kills are required.")
                .AddCollectItemObjective("dant_starwort", 3)
                .AddState()
                .SetStateJournalText("Kael Senn has the 3 Dantooine Starwort. Speak to him in Highcrest Quarter to collect your pay.")
                .AddXPReward(2200)
                .AddGoldReward(1500);
        }

        private void AQuietFountain()
        {
            _builder.Create("eshan_fountain_parts", "A Quiet Fountain")
                .AddState()
                .SetStateJournalText("Tellis Vor needs 6 Scrap Metal and 4 Good Quality Electronics to fix a fountain pump. Try the junk piles on CZ-220 for scrap and the Abandoned Station's tier-three supply crates for electronics (Scavenging rank 3). You can also trade for the parts. Bring them to Tellis in Highcrest Quarter. No kills are required.")
                .AddCollectItemObjective("scrap_metal", 6)
                .AddCollectItemObjective("elec_good", 4)
                .AddState()
                .SetStateJournalText("Tellis Vor has the pump parts. Speak to him in Highcrest Quarter to collect your pay.")
                .AddXPReward(2000)
                .AddGoldReward(1400);
        }

        private void TheServiceTable()
        {
            _builder.Create("eshan_service_meds", "The Service Table")
                .AddState()
                .SetStateJournalText("Lady Aelis Varo is setting up a treatment table for her household's service workers. Bring her 4 Kolto Injections and 2 Medi Syringes in Highcrest Quarter. Look in the Medical Piles in Dantooine's Abandoned Warehouse (no Scavenging perk needed), or trade for the supplies. No kills are required.")
                .AddCollectItemObjective("kolto_injection", 4)
                .AddCollectItemObjective("medisyringes", 2)
                .AddState()
                .SetStateJournalText("Lady Aelis Varo has the medical supplies. Speak to her in Highcrest Quarter to collect your pay.")
                .AddXPReward(1800)
                .AddGoldReward(1200);
        }

        private void PracticeSleeves()
        {
            _builder.Create("eshan_practice_sleeves", "Practice Sleeves")
                .IsRepeatable()
                .AddState()
                .SetStateJournalText("Vesa Neral needs 8 units of Good Quality Fiberplast to replace worn practice sleeves. Scavenge fiberplast bushes in the Veylan Groves (Scavenging rank 3), or trade for it. Deliver the material to Vesa in Highcrest Quarter. You can take another order 24 real-world hours after completion. Abandoning a later order resets that wait.")
                .AddCollectItemObjective("fiberp_good", 8)
                .AddState()
                .SetStateJournalText("Vesa Neral has all 8 units of Good Quality Fiberplast. Speak to her in Highcrest Quarter to collect your pay. The next order opens 24 real-world hours after completion.")
                .AddXPReward(650)
                .AddGoldReward(400);
        }

        private void GreensForTheLateShift()
        {
            _builder.Create("eshan_shift_greens", "Greens for the Late Shift")
                .IsRepeatable()
                .AddState()
                .SetStateJournalText("Nema Tal needs 6 portions of Eshan Silverwood Greens and 4 Eshan Scallions for the late shift's meal. Gather them from Veylan Greens Patches in the Veylan Groves (Scavenging rank 1), or trade for them. Bring the ingredients to Nema in Highcrest Quarter. No hunting is required. You can take another order 24 real-world hours after completion. Abandoning a later order resets that wait.")
                .AddCollectItemObjective("esh_greens", 6)
                .AddCollectItemObjective("esh_scallion", 4)
                .AddState()
                .SetStateJournalText("Nema Tal has the greens and scallions. Speak to her in Highcrest Quarter to collect your pay. The next order opens 24 real-world hours after completion.")
                .AddXPReward(600)
                .AddGoldReward(400);
        }

        private void TomorrowsSilverwood()
        {
            _builder.Create("eshan_grove_seedlings", "Tomorrow's Silverwood")
                .IsRepeatable()
                .AddState()
                .SetStateJournalText("Sivra Varo needs 6 Eshan Silverwood Seeds and 4 units of Good Quality Fiberplast for seedling wraps. In the Veylan Groves, gather seeds from Silverwood Seed Bushes (Scavenging rank 1) and fiberplast from fiberplast bushes (Scavenging rank 3). Leave the standing trees alone. You can also trade for the supplies. Bring them to Sivra in Highcrest Quarter. You can take another order 24 real-world hours after completion. Abandoning a later order resets that wait.")
                .AddCollectItemObjective("esh_seeds", 6)
                .AddCollectItemObjective("fiberp_good", 4)
                .AddState()
                .SetStateJournalText("Sivra Varo has the seeds and wrapping material. Speak to her in Highcrest Quarter to collect your pay. The next order opens 24 real-world hours after completion.")
                .AddXPReward(700)
                .AddGoldReward(350);
        }
    }
}
