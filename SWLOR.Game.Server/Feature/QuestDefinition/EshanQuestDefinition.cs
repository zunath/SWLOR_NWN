using System.Collections.Generic;
using SWLOR.Game.Server.Service.AchievementService;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.NPCService;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Feature.QuestDefinition
{
    public class EshanQuestDefinition : IQuestListDefinition
    {
        private readonly QuestBuilder _builder = new();

        public Dictionary<string, QuestDetail> BuildQuests()
        {
            EshanWolfLine();
            EshanFrostLine();
            EshanAlphaHunt();
            EshanIceboundHunt();
            EshanScoutScreen();
            EshanHunterTrap();
            EshanVanguardBreak();
            EshanHeavySilence();
            EshanMedicCutoff();
            EshanCaptainFall();
            EshanThyrsianExiles();
            EshanScrapyardSmugglers();
            BreakTheGarrisonTheLine();
            BreakTheGarrisonFieldHospital();
            BreakTheGarrisonFieldCommand();
            TheExiles();
            MarchesPatrol();
            GarrisonPatrol();
            Dispatches();
            DeepSilverwood();
            FrostFangs();
            ThePackLeaders();
            SilverwoodPatrol();
            WinterStores();
            TheIceboundsHide();
            HideTally();
            CapturedRations();
            TheExilesLarder();
            ScraplandTrade();
            EyesOnTheConvoys();
            TheRaiders();
            ScraplandsSweep();

            return _builder.Build();
        }

        private void EshanWolfLine()
        {
            _builder.Create("eshan_wolf_line", "Thin the Silverwood Packs")

                .AddState()
                .SetStateJournalText("Cull eight Eshan Dire Wolves in the Silverwood Expanse, where the packs have been pressing closer to the city. Report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_DireWolf, 8)

                .AddState()
                .SetStateJournalText("Eight dire wolves are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(4000)
                .AddGoldReward(4800);
        }

        private void EshanFrostLine()
        {
            _builder.Create("eshan_frost_line", "Break the Frost Pack")

                .AddState()
                .SetStateJournalText("Hunt six Eshan Frost Dire Wolves in the Silverwood Expanse. Report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_FrostWolf, 6)

                .AddState()
                .SetStateJournalText("The six Frost Dire Wolves are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(3000)
                .AddGoldReward(3600);
        }

        private void EshanAlphaHunt()
        {
            _builder.Create("eshan_alpha_hunt", "The Alpha's Challenge")

                .AddState()
                .SetStateJournalText("Hunt an Eshan Dire Wolf Alpha in the Silverwood Expanse. Report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_DireWolfAlpha, 1)

                .AddState()
                .SetStateJournalText("The alpha is dead. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(8000)
                .AddGoldReward(4500);
        }

        private void EshanIceboundHunt()
        {
            _builder.Create("eshan_icebound_hunt", "Hunt the Icebound")

                .AddState()
                .SetStateJournalText("Track down Gorak Vesh, the Icebound, in the Silverwood Expanse. Once he's dead, report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_GorakVesh, 1)

                .AddState()
                .SetStateJournalText("Gorak Vesh is dead. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(8000)
                .AddGoldReward(4500);
        }

        private void EshanScoutScreen()
        {
            _builder.Create("eshan_scout_screen", "Eyes in the Snow")

                .AddState()
                .SetStateJournalText("Take out seven Neo-Crusader Scouts in the Winter Marches before they can report on Eshan's defenses. Check in with Security Officer Talia Venn in the Silver Gate District afterward.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderScout, 7)

                .AddState()
                .SetStateJournalText("Seven Neo-Crusader Scouts are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(3500)
                .AddGoldReward(4200);
        }

        private void EshanHunterTrap()
        {
            _builder.Create("eshan_hunter_trap", "Close the Hunter's Trail")

                .AddState()
                .SetStateJournalText("Take out six Neo-Crusader Hunters in the Winter Marches, then report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderHunter, 6)

                .AddState()
                .SetStateJournalText("The six Neo-Crusader Hunters are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(3000)
                .AddGoldReward(3600);
        }

        private void EshanVanguardBreak()
        {
            _builder.Create("eshan_vanguard_break", "Break the Vanguard")

                .AddState()
                .SetStateJournalText("Defeat eight Neo-Crusader Vanguards. Look in the Winter Marches or the Ruined Garrison, then report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderVanguard, 8)

                .AddState()
                .SetStateJournalText("Eight Neo-Crusader Vanguards are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(4000)
                .AddGoldReward(4800);
        }

        private void EshanHeavySilence()
        {
            _builder.Create("eshan_heavy_silence", "Silence the Heavy Guns")

                .AddState()
                .SetStateJournalText("Defeat five Neo-Crusader Heavy Gunners in the Battlegrounds or the Ruined Garrison. Report to Security Officer Talia Venn in the Silver Gate District afterward.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderHeavy, 5)

                .AddState()
                .SetStateJournalText("The five Heavy Gunners are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(2500)
                .AddGoldReward(3000);
        }

        private void EshanMedicCutoff()
        {
            _builder.Create("eshan_medic_cutoff", "Cut the Lifeline")

                .AddState()
                .SetStateJournalText("Defeat five Neo-Crusader Field Medics in the Battlegrounds or the Ruined Garrison. Report to Security Officer Talia Venn in the Silver Gate District afterward.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderMedic, 5)

                .AddState()
                .SetStateJournalText("Five Field Medics are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(2500)
                .AddGoldReward(3000);
        }

        private void EshanCaptainFall()
        {
            _builder.Create("eshan_captain_fall", "Shatter Field Command")

                .AddState()
                .SetStateJournalText("Defeat three Neo-Crusader Captains in the Battlegrounds or the Ruined Garrison. Report to Security Officer Talia Venn in the Silver Gate District afterward.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderCaptain, 3)

                .AddState()
                .SetStateJournalText("Three Neo-Crusader Captains are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(1500)
                .AddGoldReward(1800);
        }

        private void EshanThyrsianExiles()
        {
            _builder.Create("eshan_sunguard_stand", "Thyrsian Incursion")

                .AddState()
                .SetStateJournalText("Defeat four former Revanite Thyrsian warriors in the Battlegrounds. These Thyrsian Exiles are fighting both the Neo-Crusaders and Eshan's defenders. Report to Security Officer Talia Venn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_SunGuard, 4)

                .AddState()
                .SetStateJournalText("Four Thyrsian Exiles are down. Report back to Talia Venn in the Silver Gate District.")

                .AddXPReward(2000)
                .AddGoldReward(2400);
        }

        private void EshanScrapyardSmugglers()
        {
            _builder.Create("eshan_scrapyard_smugglers", "Scrap Without Questions")

                .AddState()
                .SetStateJournalText("Raalo Kes wants a rival crew driven out. Enter the Scraplands Caves and defeat eight Scrapyard Smugglers, then meet Raalo back at the smuggler landing point.")
                .AddKillObjective(NPCGroupType.Eshan_ScrapyardSmuggler, 8)

                .AddState()
                .SetStateJournalText("Eight Scrapyard Smugglers are down. Return to Raalo Kes near the smuggler landing point in the Scraplands.")

                .AddXPReward(4000)
                .AddGoldReward(4800);
        }

    

        private void BreakTheGarrisonTheLine()
        {
            _builder.Create("esh_garrison_1", "Break the Garrison: The Line")

                .AddState()
                .SetStateJournalText("The Neo-Crusaders raid the city from the Ruined Garrison. Kill 10 Neo-Crusader Vanguards there or in the Winter Marches, then report to Captain Teral Voss in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderVanguard, 10)

                .AddState()
                .SetStateJournalText("The Vanguard count is complete: 10 dead. Report to Captain Teral Voss in the Silver Gate District.")

                .AddGoldReward(6000)
                .AddXPReward(5000);
        }

        private void BreakTheGarrisonFieldHospital()
        {
            _builder.Create("esh_garrison_2", "Break the Garrison: Field Hospital")
                .PrerequisiteQuest("esh_garrison_1")

                .AddState()
                .SetStateJournalText("Voss wants the Ruined Garrison's gun crews and field hospital taken out. Kill 6 Neo-Crusader Heavy Gunners and 6 Neo-Crusader Field Medics. Both can be found in the Ruined Garrison and the Battlegrounds. Then report to Captain Teral Voss in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderMedic, 6)
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderHeavy, 6)

                .AddState()
                .SetStateJournalText("Six Heavy Gunners and six Field Medics are down. Report to Captain Teral Voss in the Silver Gate District.")

                .AddGoldReward(6000)
                .AddXPReward(6000);
        }

        private void BreakTheGarrisonFieldCommand()
        {
            _builder.Create("esh_garrison_3", "Break the Garrison: Field Command")
                .PrerequisiteQuest("esh_garrison_2")

                .AddState()
                .SetStateJournalText("Kill 5 Neo-Crusader Captains to break the Ruined Garrison's field command. Look for them in the Ruined Garrison or the Battlegrounds, then report to Captain Teral Voss in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderCaptain, 5)

                .AddState()
                .SetStateJournalText("Five Neo-Crusader Captains are down. Report to Captain Teral Voss in the Silver Gate District.")

                .AddGoldReward(4500)
                .AddXPReward(8000)
                .OnCompleteAction((player, sourceObject) =>
                {
                    Achievement.GiveAchievement(player, AchievementType.BreakTheGarrison);
                });
        }

        private void TheExiles()
        {
            _builder.Create("esh_thyrsian", "The Exiles")

                .AddState()
                .SetStateJournalText("The Thyrsian Exiles are fighting both sides in the Battlegrounds. Kill 8 Thyrsian Exiles there, then report to Captain Teral Voss in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_SunGuard, 8)

                .AddState()
                .SetStateJournalText("Eight Thyrsian Exiles are down. Report to Captain Teral Voss in the Silver Gate District.")

                .AddGoldReward(4800)
                .AddXPReward(4000);
        }

        private void MarchesPatrol()
        {
            _builder.Create("esh_marches_patrol", "Marches Patrol")
                .IsRepeatable()

                .AddState()
                .SetStateJournalText("Eshan City pays for patrols in the Winter Marches. Kill 10 Neo-Crusader Scouts and 10 Neo-Crusader Hunters there, then report to Captain Teral Voss in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderScout, 10)
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderHunter, 10)

                .AddState()
                .SetStateJournalText("Ten Scouts and ten Hunters are down. Report to Captain Teral Voss in the Silver Gate District for your patrol pay.")

                .AddGoldReward(750)
                .AddXPReward(1750);
        }

        private void GarrisonPatrol()
        {
            _builder.Create("esh_garrison_patrol", "Garrison Patrol")
                .PrerequisiteQuest("esh_garrison_3")
                .IsRepeatable()

                .AddState()
                .SetStateJournalText("Keep the Neo-Crusaders from securing the Ruined Garrison. Kill 10 Neo-Crusader Vanguards and 10 Neo-Crusader Heavy Gunners there, then report to Captain Teral Voss in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderVanguard, 10)
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderHeavy, 10)

                .AddState()
                .SetStateJournalText("Ten Vanguards and ten Heavy Gunners are down. Report to Captain Teral Voss in the Silver Gate District for your patrol pay.")

                .AddGoldReward(750)
                .AddXPReward(1750);
        }

        private void Dispatches()
        {
            _builder.Create("esh_dispatches", "Dispatches")

                .AddState()
                .SetStateJournalText("Captain Teral Voss needs a count of the wall's remaining rations. Ask Quartermaster Ysa Morn in the Silver Gate District how many days are left, then take her answer back to Voss.")

                .AddState()
                .SetStateJournalText("Ysa Morn counted exactly 9 days of rations for the wall. Give that answer to Captain Teral Voss in the Silver Gate District.")

                .AddGoldReward(1500)
                .AddXPReward(2000);
        }

        private void DeepSilverwood()
        {
            _builder.Create("esh_deep_silverwood", "Deep Silverwood")

                .AddState()
                .SetStateJournalText("Dire wolves have driven the foresters out of their usual stands. Kill 12 Eshan Dire Wolves in the Silverwood Expanse, then report to Huntmaster Daven Ryl in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_DireWolf, 12)

                .AddState()
                .SetStateJournalText("Twelve Eshan Dire Wolves are down. Report to Huntmaster Daven Ryl in the Silver Gate District.")

                .AddGoldReward(6000)
                .AddXPReward(6000);
        }

        private void FrostFangs()
        {
            _builder.Create("esh_frost_fangs", "Frost Fangs")

                .AddState()
                .SetStateJournalText("The hard winter drove Frost Dire Wolves down from the high country. Kill 10 Eshan Frost Dire Wolves in the Silverwood Expanse, then report to Huntmaster Daven Ryl in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_FrostWolf, 10)

                .AddState()
                .SetStateJournalText("Ten Eshan Frost Dire Wolves are down. Report to Huntmaster Daven Ryl in the Silver Gate District.")

                .AddGoldReward(6000)
                .AddXPReward(5000);
        }

        private void ThePackLeaders()
        {
            _builder.Create("esh_pack_leaders", "The Pack Leaders")
                .PrerequisiteQuest("esh_deep_silverwood")

                .AddState()
                .SetStateJournalText("Daven Ryl is targeting the alphas that hold the larger packs together. Kill 3 Eshan Dire Wolf Alphas in the Silverwood Expanse, then report to him in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_DireWolfAlpha, 3)

                .AddState()
                .SetStateJournalText("Three Eshan Dire Wolf Alphas are down. Report to Huntmaster Daven Ryl in the Silver Gate District.")

                .AddGoldReward(4500)
                .AddXPReward(8000);
        }

        private void SilverwoodPatrol()
        {
            _builder.Create("esh_pack_patrol", "Silverwood Patrol")
                .IsRepeatable()

                .AddState()
                .SetStateJournalText("Daven Ryl pays for regular patrols to keep the packs in check. Kill 10 Eshan Dire Wolves and 10 Eshan Frost Dire Wolves in the Silverwood Expanse, then report to him in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_DireWolf, 10)
                .AddKillObjective(NPCGroupType.Eshan_FrostWolf, 10)

                .AddState()
                .SetStateJournalText("Ten Dire Wolves and ten Frost Dire Wolves are down. Report to Huntmaster Daven Ryl in the Silver Gate District for your patrol pay.")

                .AddGoldReward(750)
                .AddXPReward(1750);
        }

        private void WinterStores()
        {
            _builder.Create("esh_wolf_meat", "Winter Stores")

                .AddState()
                .SetStateJournalText("Help stock the city's winter stores. Collect 8 portions of Eshan Dire Wolf Meat from the Dire Wolves in the Silverwood Expanse, then bring them to Huntmaster Daven Ryl in the Silver Gate District.")
                .AddCollectItemObjective("esh_wolf_meat", 8)

                .AddState()
                .SetStateJournalText("Daven Ryl has all 8 portions of Eshan Dire Wolf Meat. Speak to him in the Silver Gate District to settle up.")

                .AddGoldReward(4800)
                .AddXPReward(4000);
        }

        private void TheIceboundsHide()
        {
            _builder.Create("esh_ridged_hide", "The Icebound's Hide")

                .AddState()
                .SetStateJournalText("Huntmaster Daven Ryl wants the Icebound's hide for the hunting lodge. Take 1 Ridged Chiro Hide from Gorak Vesh, the Icebound, in the Silverwood Expanse and bring it to Daven in the Silver Gate District.")
                .AddCollectItemObjective("esh_gorak_hide", 1)

                .AddState()
                .SetStateJournalText("Daven Ryl has the Ridged Chiro Hide. Speak to him in the Silver Gate District to collect your pay.")

                .AddGoldReward(4500)
                .AddXPReward(8000);
        }

        private void HideTally()
        {
            _builder.Create("esh_hide_tally", "Hide Tally")

                .AddState()
                .SetStateJournalText("Huntmaster Daven Ryl needs this winter's hide order. Ask Quartermaster Ysa Morn in the Silver Gate District how many hides the city needs, then take her answer back to Daven.")

                .AddState()
                .SetStateJournalText("Ysa Morn wants 200 properly cured hides this winter. Give that answer to Huntmaster Daven Ryl in the Silver Gate District.")

                .AddGoldReward(1500)
                .AddXPReward(2000);
        }

        private void CapturedRations()
        {
            _builder.Create("esh_rations", "Captured Rations")

                .AddState()
                .SetStateJournalText("The Neo-Crusaders have been eating food stolen from Eshan's farms. Recover 6 servings of Eshan White Rice and 4 Eshan Farm Eggs from them in the Winter Marches, the Battlegrounds or the Ruined Garrison. Take the supplies to Quartermaster Ysa Morn in the Silver Gate District.")
                .AddCollectItemObjective("esh_rice", 6)
                .AddCollectItemObjective("esh_egg", 4)

                .AddState()
                .SetStateJournalText("Ysa Morn has the 6 servings of Eshan White Rice and 4 Eshan Farm Eggs. Speak to her in the Silver Gate District to collect your pay.")

                .AddGoldReward(4800)
                .AddXPReward(4000);
        }

        private void TheExilesLarder()
        {
            _builder.Create("esh_chili", "The Exiles' Larder")

                .AddState()
                .SetStateJournalText("The district kitchens are after the chili oil and pickled greens made by the Thyrsian Exiles. Collect 4 portions of Eshan Red Chili Oil and 4 portions of Eshan Pickled Greens from the Exiles in the Battlegrounds. Bring them to Quartermaster Ysa Morn in the Silver Gate District.")
                .AddCollectItemObjective("esh_chili_oil", 4)
                .AddCollectItemObjective("esh_pickles", 4)

                .AddState()
                .SetStateJournalText("Ysa Morn has all 4 portions of Eshan Red Chili Oil and all 4 portions of Eshan Pickled Greens. Speak to her in the Silver Gate District to collect your pay.")

                .AddGoldReward(4800)
                .AddXPReward(4000);
        }

        private void ScraplandTrade()
        {
            _builder.Create("esh_fish", "Scrapland Trade")

                .AddState()
                .SetStateJournalText("Scrapyard Smugglers are shipping stolen food off-world. Recover 5 Eshan River-Fish Fillets and 5 portions of Eshan Farm Poultry from the smugglers in the Scraplands' caves. Take the supplies to Quartermaster Ysa Morn in the Silver Gate District.")
                .AddCollectItemObjective("esh_fish", 5)
                .AddCollectItemObjective("esh_poultry", 5)

                .AddState()
                .SetStateJournalText("Ysa Morn has the 5 Eshan River-Fish Fillets and 5 portions of Eshan Farm Poultry. Speak to her in the Silver Gate District to collect your pay.")

                .AddGoldReward(4800)
                .AddXPReward(4000);
        }

        private void EyesOnTheConvoys()
        {
            _builder.Create("esh_scout_cache", "Eyes on the Convoys")

                .AddState()
                .SetStateJournalText("Neo-Crusader Scouts are watching the supply convoys. Kill 10 Neo-Crusader Scouts in the Winter Marches and report to Quartermaster Ysa Morn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderScout, 10)

                .AddState()
                .SetStateJournalText("Ten Neo-Crusader Scouts are down. Report to Quartermaster Ysa Morn in the Silver Gate District.")

                .AddGoldReward(6000)
                .AddXPReward(5000);
        }

        private void TheRaiders()
        {
            _builder.Create("esh_hunter_line", "The Raiders")

                .AddState()
                .SetStateJournalText("Neo-Crusader Hunters have been hitting the supply convoys. Kill 10 Neo-Crusader Hunters in the Winter Marches, then report to Quartermaster Ysa Morn in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_NeoCrusaderHunter, 10)

                .AddState()
                .SetStateJournalText("Ten Neo-Crusader Hunters are down. Report to Quartermaster Ysa Morn in the Silver Gate District.")

                .AddGoldReward(6000)
                .AddXPReward(5000);
        }

        private void ScraplandsSweep()
        {
            _builder.Create("esh_smuggler_sweep", "Scraplands Sweep")
                .IsRepeatable()

                .AddState()
                .SetStateJournalText("Ysa Morn pays a fixed rate to clear the caves of smugglers. Kill 20 Scrapyard Smugglers in the Scraplands' caves, then report to her in the Silver Gate District.")
                .AddKillObjective(NPCGroupType.Eshan_ScrapyardSmuggler, 20)

                .AddState()
                .SetStateJournalText("Twenty Scrapyard Smugglers are down. Report to Quartermaster Ysa Morn in the Silver Gate District for your pay.")

                .AddGoldReward(750)
                .AddXPReward(1750);
        }
    }
}
