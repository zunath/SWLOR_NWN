using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    public static class EchaniCommand
    {
        private const string AreaTag = "pw_sc_es_cmd";
        private const string Active = "ES_CMD_TALK_ACTIVE";

        internal static readonly Dictionary<EchaniCommandRoom, (string Tag, string Text, Animation Gesture)[][]> Exchanges = new()
        {
            [EchaniCommandRoom.Entry] = new[]
            {
                new[]
                {
                    ("es_cmd_guard_000", "Was that your old tutor coming up the steps?", Animation.LoopingLookFar),
                    ("es_cmd_guard_002", "Yes. I straightened up three steps before I saw her.", Animation.ParadeRest)
                },
                new[]
                {
                    ("es_cmd_guard_001", "Do you know the high part?", Animation.ThinkingMan),
                    ("es_cmd_guard_003", "Only the bit that makes the stallholders laugh.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_guard_002", "Your grandmother asked if you still bow.", Animation.LoopingTalkNormal),
                    ("es_cmd_guard_000", "What did you tell her?", Animation.FireForgetPauseScratchHead),
                    ("es_cmd_guard_002", "That she ought to come and see.", Animation.FireForgetBow)
                },
                new[]
                {
                    ("es_cmd_guard_003", "My mother's coming by after watch.", Animation.LoopingTalkNormal),
                    ("es_cmd_guard_001", "Shall I save her a seat?", Animation.FireForgetGreeting),
                    ("es_cmd_guard_003", "She'll want a walk.", Animation.Disagree)
                },
            },
            [EchaniCommandRoom.Muster] = new[]
            {
                new[]
                {
                    ("es_cmd_watch_004", "Heels, Fera.", Animation.PointForward),
                    ("es_cmd_warri_005", "I was hoping the light was poor back there.", Animation.Shrug)
                },
                new[]
                {
                    ("es_cmd_warri_005", "The sisters want to know which coat you marked.", Animation.LoopingTalkNormal),
                    ("es_cmd_watch_004", "The clean one.", Animation.CrossArms),
                    ("es_cmd_warri_005", "That settles it.", Animation.LoopingTalkLaughing)
                },
            },
            [EchaniCommandRoom.Dispatch] = new[]
            {
                new[]
                {
                    ("es_cmd_offic_006", "Hali, did you eat?", Animation.LoopingTalkNormal),
                    ("es_cmd_aide_007", "Half a loaf on the way back.", Animation.Shrug),
                    ("es_cmd_offic_006", "Whose half?", Animation.CrossArms)
                },
                new[]
                {
                    ("es_cmd_aide_007", "The family from Silver Gate got in early.", Animation.FireForgetRead),
                    ("es_cmd_offic_006", "Good. Their daughter's just come off watch.", Animation.LoopingTalkLaughing)
                },
            },
            [EchaniCommandRoom.Map] = new[]
            {
                new[]
                {
                    ("es_cmd_capta_014", "How many chairs did the delegation ask for?", Animation.ThinkingMan),
                    ("es_cmd_guard_015", "Three. They've brought four people.", Animation.FireForgetPauseScratchHead),
                    ("es_cmd_capta_014", "I'll stand.", Animation.ParadeRest)
                },
                new[]
                {
                    ("es_cmd_comma_008", "Kiel, how long have we allowed for the walk back?", Animation.LoopingTalkNormal),
                    ("es_cmd_tacti_010", "Half an hour. An hour if the boy sees snow.", Animation.ThinkingMan),
                    ("es_cmd_comma_008", "Give him the hour.", Animation.JediHandsBehindBack)
                },
                new[]
                {
                    ("es_cmd_tacti_009", "Leth, who's walking Moon Garden this evening?", Animation.LoopingTalkNormal),
                    ("es_cmd_offic_011", "Me. And a little later on, me again.", Animation.Shrug)
                },
                new[]
                {
                    ("es_cmd_tacti_009", "Nemi, did you hear rain on that last call?", Animation.LoopingListen),
                    ("es_cmd_signa_012", "Someone pouring tea very close to the comm.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_tacti_010", "Oria, how does the envoy like to be addressed?", Animation.FireForgetBow),
                    ("es_cmd_signa_013", "By her given name. She says her son will answer to almost anything.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_guard_015", "Captain Vaal sent her regards.", Animation.FireForgetSalute),
                    ("es_cmd_capta_014", "In those words?", Animation.CrossArms),
                    ("es_cmd_guard_015", "She raised an eyebrow.", Animation.Shrug)
                },
                new[]
                {
                    ("es_cmd_tacti_010", "The envoy would like to sit in on a lesson.", Animation.LoopingTalkNormal),
                    ("es_cmd_comma_008", "Has anyone asked the pupils?", Animation.ThinkingMan),
                    ("es_cmd_tacti_010", "They've saved her a place on the mat.", Animation.FireForgetBow)
                },
                new[]
                {
                    ("es_cmd_offic_011", "Any word on the roads out by Eastbank?", Animation.JediHandsBehindBack),
                    ("es_cmd_tacti_009", "My aunt got her eggs across in one piece.", Animation.LoopingTalkLaughing),
                    ("es_cmd_offic_011", "Good enough for me.", Animation.Shrug)
                },
                new[]
                {
                    ("es_cmd_signa_012", "Your aunt says the first row is in flower.", Animation.LoopingTalkNormal),
                    ("es_cmd_tacti_009", "She said that last year and it was one bud.", Animation.CrossArms),
                    ("es_cmd_signa_012", "Two this time. She counted.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_signa_013", "Kiel, there's a message here for the gardener.", Animation.FireForgetRead),
                    ("es_cmd_tacti_010", "Flowers for the reception?", Animation.FireForgetPauseScratchHead),
                    ("es_cmd_signa_013", "A request for permission to build something out of snow.", Animation.Shrug)
                },
            },
            [EchaniCommandRoom.Forms] = new[]
            {
                new[]
                {
                    ("es_cmd_adept_016", "How far did I get before you heard me counting?", Animation.FireForgetPauseScratchHead),
                    ("es_cmd_warri_017", "You started at the door.", Animation.PointForward)
                },
                new[]
                {
                    ("es_cmd_adept_018", "Your boots sound different today.", Animation.LoopingListen),
                    ("es_cmd_warri_019", "New soles. I was wondering when you'd notice.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_mento_020", "Talvi, whose turn was it to lead?", Animation.CrossArms),
                    ("es_cmd_warri_017", "I was hoping you'd ask Runi.", Animation.FireForgetPauseScratchHead),
                    ("es_cmd_mento_020", "I did. She sent me to you.", Animation.PointForward)
                },
                new[]
                {
                    ("es_cmd_warri_019", "Viri can tell us apart with her eyes closed.", Animation.LoopingTalkNormal),
                    ("es_cmd_mento_020", "Then tomorrow you can borrow my boots.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_warri_017", "Do I owe you a cup or a whole pot?", Animation.ThinkingMan),
                    ("es_cmd_adept_016", "A pot. We went round three times.", Animation.LoopingTalkForceful),
                    ("es_cmd_warri_017", "Fair enough.", Animation.FireForgetBow)
                },
                new[]
                {
                    ("es_cmd_warri_019", "Did you mean to stop there?", Animation.ThinkingMan),
                    ("es_cmd_adept_018", "I wanted to see if you'd wait.", Animation.JediHandsBehindBack),
                    ("es_cmd_warri_019", "I can wait a little longer.", Animation.CrossArms)
                },
                new[]
                {
                    ("es_cmd_warri_017", "She caught herself halfway round.", Animation.LoopingTalkNormal),
                    ("es_cmd_mento_020", "I saw. Did you give her time to enjoy it?", Animation.ThinkingMan)
                },
                new[]
                {
                    ("es_cmd_mento_020", "Yara, would you take the first demonstration?", Animation.LoopingTalkNormal),
                    ("es_cmd_warri_019", "Only if Viri gets to tell us what she saw.", Animation.FireForgetBow)
                },
            },
            [EchaniCommandRoom.Signals] = new[]
            {
                new[]
                {
                    ("es_cmd_signa_021", "That'll be your last arrival, Ina.", Animation.FireForgetSalute),
                    ("es_cmd_offic_023", "Lovely. I can still catch the hot bread on my way home.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_signa_022", "Ket, tilt that pad toward me a little.", Animation.LoopingLookFar),
                    ("es_cmd_signa_024", "Can you read it now?", Animation.LoopingTalkNormal),
                    ("es_cmd_signa_022", "Yes. They're asking for a bowl of fresh snow.", Animation.FireForgetRead)
                },
                new[]
                {
                    ("es_cmd_signa_024", "Leva, do I translate the bit about the blanket?", Animation.ThinkingMan),
                    ("es_cmd_tacti_025", "Every word. She's asking where I got it.", Animation.LoopingTalkForceful)
                },
                new[]
                {
                    ("es_cmd_offic_023", "Pella, your father's downstairs.", Animation.LoopingTalkNormal),
                    ("es_cmd_signa_021", "How did you know it was him?", Animation.FireForgetPauseScratchHead),
                    ("es_cmd_offic_023", "He whistled at the door.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_signa_024", "What's the word for the light along the edge of a lens?", Animation.ThinkingMan),
                    ("es_cmd_signa_022", "Depends. Am I buying it or selling it?", Animation.Shrug)
                },
                new[]
                {
                    ("es_cmd_tacti_025", "We've got a few minutes before they join us.", Animation.JediHandsBehindBack),
                    ("es_cmd_signa_024", "Enough for tea?", Animation.LoopingTalkPleading),
                    ("es_cmd_tacti_025", "If we share a cup.", Animation.LoopingTalkLaughing)
                },
            },
            [EchaniCommandRoom.Briefing] = new[]
            {
                new[]
                {
                    ("es_cmd_tacti_033", "Oda, can you see the stalls from the back row?", Animation.FireForgetGreeting),
                    ("es_cmd_offic_034", "I can see your hand, Miren.", Animation.Disagree),
                    ("es_cmd_tacti_033", "Ah. Better now?", Animation.JediHandsBehindBack)
                },
                new[]
                {
                    ("es_cmd_offic_034", "Someone's drawn a little face on the route map.", Animation.FireForgetRead),
                    ("es_cmd_tacti_033", "That's Cerin. He's agreed to stand outside the shop.", Animation.LoopingTalkLaughing)
                },
            },
            [EchaniCommandRoom.Reports] = new[]
            {
                new[]
                {
                    ("es_cmd_offic_037", "Read the driver's last line back to me.", Animation.LoopingListen),
                    ("es_cmd_tacti_038", "We were still moving when the bell rang.", Animation.FireForgetRead)
                },
                new[]
                {
                    ("es_cmd_tacti_038", "She's drawn the bend in the road on the back.", Animation.FireForgetRead),
                    ("es_cmd_offic_037", "Ah. Turn it round so we can both see.", Animation.LoopingTalkNormal)
                },
            },
            [EchaniCommandRoom.Vault] = new[]
            {
                new[]
                {
                    ("es_cmd_archi_031", "How did they spell the bend on this copy?", Animation.ThinkingMan),
                    ("es_cmd_aide_032", "They gave it a number again.", Animation.Shrug),
                    ("es_cmd_archi_031", "Grandmother would be furious.", Animation.Facepalm)
                },
                new[]
                {
                    ("es_cmd_aide_032", "There's singing at the end of this account.", Animation.LoopingListen),
                    ("es_cmd_archi_031", "Keep it. She went through four verses to get the rhyme right.", Animation.LoopingTalkForceful)
                },
            },
            [EchaniCommandRoom.Reading] = new[]
            {
                new[]
                {
                    ("es_cmd_archi_035", "Wila, have you found the name of the mason?", Animation.ThinkingMan),
                    ("es_cmd_aide_036", "Yes. Someone copied the underside of the threshold.", Animation.FireForgetRead)
                },
                new[]
                {
                    ("es_cmd_aide_036", "If I ever meet that porter, I'm asking about the oil.", Animation.CrossArms),
                    ("es_cmd_archi_035", "Let the poor man finish his round first.", Animation.Disagree)
                },
            },
            [EchaniCommandRoom.Council] = new[]
            {
                new[]
                {
                    ("es_cmd_counc_026", "I want to hear from the woman who weighed the grain.", Animation.JediHandsBehindBack),
                    ("es_cmd_counc_028", "Then let me go to her. She's already given us a day.", Animation.FireForgetBow)
                },
                new[]
                {
                    ("es_cmd_counc_027", "The kitchens need a figure before supper.", Animation.FireForgetRead),
                    ("es_cmd_counc_026", "Can you give them the count from Silver Gate?", Animation.LoopingTalkNormal),
                    ("es_cmd_counc_027", "Gladly. Shall I put your name beside mine?", Animation.ThinkingMan)
                },
                new[]
                {
                    ("es_cmd_counc_028", "How long did the driver wait to unload?", Animation.ThinkingMan),
                    ("es_cmd_counc_027", "Ursa has two different times for that cart.", Animation.FireForgetRead),
                    ("es_cmd_counc_028", "Good. Let's hear what each one means.", Animation.JediHandsBehindBack)
                },
                new[]
                {
                    ("es_cmd_counc_026", "Shall we take the next witness?", Animation.LoopingTalkNormal),
                    ("es_cmd_counc_027", "Give Sivi a moment. She's practicing the name.", Animation.Disagree),
                    ("es_cmd_counc_028", "Ah. One of the cousins?", Animation.ThinkingMan)
                },
            },
            [EchaniCommandRoom.Aisle] = new[]
            {
                new[]
                {
                    ("es_cmd_guard_029", "That little girl held the pose all the way through.", Animation.ParadeRest),
                    ("es_cmd_guard_030", "Her father gave up after a minute.", Animation.LoopingTalkLaughing)
                },
                new[]
                {
                    ("es_cmd_guard_030", "Can you hear me from there if I speak this softly?", Animation.LoopingListen),
                    ("es_cmd_guard_029", "So can the council, Deya.", Animation.CrossArms)
                },
            },
        };

        private const string Arrival = "ES_CMD_ARRIVAL";
        private const int Loading = 1;
        private const int WaitingForGuard = 2;
        private const string Observer = "ES_CMD_OBSERVER";

        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void Enter()
        {
            var area = OBJECT_SELF;
            if (GetTag(area) != AreaTag) return;
            var entrant = GetEnteringObject();
            if (!GetIsPC(entrant))
            {
                // In an empty hall the spawn queue can deliver the guards after the loading screen.
                if (EchaniCommandScene.IsSentry(GetTag(entrant)))
                    foreach (var visitor in Area.GetPlayersInArea(area))
                        if (GetLocalInt(visitor, Arrival) == WaitingForGuard)
                            QueueBow(area, visitor);
                return;
            }

            if (GetIsDM(entrant)) return;
            SetLocalInt(entrant, Arrival, Loading);
            if (GetLocalInt(area, Active) != 0) return;

            SetLocalInt(area, Active, 1);
            DelayCommand(6f, () => CheckRoom(area));
        }

        [NWNEventHandler(ScriptName.OnModuleGuiEvent)]
        public static void WelcomeVisitor()
        {
            if (GetLastGuiEventType() != GuiEventType.AreaLoadScreenFinished) return;
            var pc = GetLastGuiEventPlayer();
            if (GetLocalInt(pc, Arrival) != Loading) return;
            var area = GetArea(pc);
            if (GetTag(area) != AreaTag || !GetIsPC(pc) || GetIsDM(pc))
            {
                DeleteLocalInt(pc, Arrival);
                return;
            }

            if (EchaniCommandScene.HasSentry(pc))
                QueueBow(area, pc);
            else
                SetLocalInt(pc, Arrival, WaitingForGuard);
        }

        private static void QueueBow(uint area, uint pc)
        {
            DeleteLocalInt(pc, Arrival);
            DelayCommand(1.25f, () => new EchaniCommandScene(area, pc).Welcome());
        }

        private static void CheckRoom(uint area)
        {
            if (!GetIsObjectValid(area)) return;
            var players = Area.GetPlayersInArea(area);
            if (players.Count == 0)
            {
                DeleteLocalInt(area, Active);
                return;
            }

            // Rotate the observer, so a group at the entrance cannot monopolise the room.
            var index = GetLocalInt(area, Observer) % players.Count;
            var pc = players[index];
            SetLocalInt(area, Observer, (index + 1) % players.Count);
            if (GetIsObjectValid(pc) && GetArea(pc) == area && !GetIsDead(pc) && !GetIsDM(pc) && !GetIsInCombat(pc))
            {
                var scene = new EchaniCommandScene(area, pc);
                EchaniCommandWalk.Recover(area);
                scene.ReleaseGuest();
                if (scene.Begin())
                {
                    DelayCommand(scene.Delay, () => Advance(area, scene));
                    return;
                }
            }

            DelayCommand(8f, () => CheckRoom(area));
        }

        private static void Advance(uint area, EchaniCommandScene scene)
        {
            if (!GetIsObjectValid(area)) return;
            var empty = Area.GetPlayersInArea(area).Count == 0;
            if (!empty && scene.Next())
            {
                DelayCommand(scene.Delay, () => Advance(area, scene));
                return;
            }

            scene.Finish(empty);
            if (empty)
            {
                DeleteLocalInt(area, Active);
                return;
            }

            DelayCommand(15f, () => CheckRoom(area));
        }
    }
}
