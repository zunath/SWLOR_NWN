using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.Feature
{
    public static class EchaniCommand
    {
        private const string AreaTag = "pw_sc_es_cmd";
        private const string Active = "ES_CMD_TALK_ACTIVE";

        internal static readonly Dictionary<EchaniCommandRoom, (string Tag, string Text)[][]> Exchanges = new()
        {
            [EchaniCommandRoom.Entry] = new[]
            {
                new[]
                {
                    ("es_cmd_guard_000", "Was that your old tutor coming up the steps?"),
                    ("es_cmd_guard_002", "Yes. I straightened up three steps before I saw her.")
                },
                new[]
                {
                    ("es_cmd_guard_001", "Do you know the high part?"),
                    ("es_cmd_guard_003", "Only the bit that makes the stallholders laugh.")
                },
                new[]
                {
                    ("es_cmd_guard_002", "Your grandmother asked if you still bow."),
                    ("es_cmd_guard_000", "What did you tell her?"),
                    ("es_cmd_guard_002", "That she ought to come and see.")
                },
                new[]
                {
                    ("es_cmd_guard_003", "My mother's coming by after watch."),
                    ("es_cmd_guard_001", "Shall I save her a seat?"),
                    ("es_cmd_guard_003", "She'll want a walk.")
                },
            },
            [EchaniCommandRoom.Muster] = new[]
            {
                new[]
                {
                    ("es_cmd_watch_004", "Heels, Fera."),
                    ("es_cmd_warri_005", "I was hoping the light was poor back there.")
                },
                new[]
                {
                    ("es_cmd_warri_005", "The sisters want to know which coat you marked."),
                    ("es_cmd_watch_004", "The clean one."),
                    ("es_cmd_warri_005", "That settles it.")
                },
            },
            [EchaniCommandRoom.Dispatch] = new[]
            {
                new[]
                {
                    ("es_cmd_offic_006", "Hali, did you eat?"),
                    ("es_cmd_aide_007", "Half a loaf on the way back."),
                    ("es_cmd_offic_006", "Whose half?")
                },
                new[]
                {
                    ("es_cmd_aide_007", "The family from Silver Gate got in early."),
                    ("es_cmd_offic_006", "Good. Their daughter's just come off watch.")
                },
            },
            [EchaniCommandRoom.Map] = new[]
            {
                new[]
                {
                    ("es_cmd_capta_014", "How many chairs did the delegation ask for?"),
                    ("es_cmd_guard_015", "Three. They've brought four people."),
                    ("es_cmd_capta_014", "I'll stand.")
                },
                new[]
                {
                    ("es_cmd_comma_008", "Kiel, how long have we allowed for the walk back?"),
                    ("es_cmd_tacti_010", "Half an hour. An hour if the boy sees snow."),
                    ("es_cmd_comma_008", "Give him the hour.")
                },
                new[]
                {
                    ("es_cmd_tacti_009", "Leth, who's walking Moon Garden this evening?"),
                    ("es_cmd_offic_011", "Me. And a little later on, me again.")
                },
                new[]
                {
                    ("es_cmd_tacti_009", "Nemi, did you hear rain on that last call?"),
                    ("es_cmd_signa_012", "Someone pouring tea very close to the comm.")
                },
                new[]
                {
                    ("es_cmd_tacti_010", "Oria, how does the envoy like to be addressed?"),
                    ("es_cmd_signa_013", "By her given name. She says her son will answer to almost anything.")
                },
                new[]
                {
                    ("es_cmd_guard_015", "Captain Vaal sent her regards."),
                    ("es_cmd_capta_014", "In those words?"),
                    ("es_cmd_guard_015", "She raised an eyebrow.")
                },
                new[]
                {
                    ("es_cmd_tacti_010", "The envoy would like to sit in on a lesson."),
                    ("es_cmd_comma_008", "Has anyone asked the pupils?"),
                    ("es_cmd_tacti_010", "They've saved her a place on the mat.")
                },
                new[]
                {
                    ("es_cmd_offic_011", "Any word on the roads out by Eastbank?"),
                    ("es_cmd_tacti_009", "My aunt got her eggs across in one piece."),
                    ("es_cmd_offic_011", "Good enough for me.")
                },
                new[]
                {
                    ("es_cmd_signa_012", "Your aunt says the first row is in flower."),
                    ("es_cmd_tacti_009", "She said that last year and it was one bud."),
                    ("es_cmd_signa_012", "Two this time. She counted.")
                },
                new[]
                {
                    ("es_cmd_signa_013", "Kiel, there's a message here for the gardener."),
                    ("es_cmd_tacti_010", "Flowers for the reception?"),
                    ("es_cmd_signa_013", "A request for permission to build something out of snow.")
                },
            },
            [EchaniCommandRoom.Forms] = new[]
            {
                new[]
                {
                    ("es_cmd_adept_016", "How far did I get before you heard me counting?"),
                    ("es_cmd_warri_017", "You started at the door.")
                },
                new[]
                {
                    ("es_cmd_adept_018", "Your boots sound different today."),
                    ("es_cmd_warri_019", "New soles. I was wondering when you'd notice.")
                },
                new[]
                {
                    ("es_cmd_mento_020", "Talvi, whose turn was it to lead?"),
                    ("es_cmd_warri_017", "I was hoping you'd ask Runi."),
                    ("es_cmd_mento_020", "I did. She sent me to you.")
                },
                new[]
                {
                    ("es_cmd_warri_019", "Viri can tell us apart with her eyes closed."),
                    ("es_cmd_mento_020", "Then tomorrow you can borrow my boots.")
                },
                new[]
                {
                    ("es_cmd_warri_017", "Do I owe you a cup or a whole pot?"),
                    ("es_cmd_adept_016", "A pot. We went round three times."),
                    ("es_cmd_warri_017", "Fair enough.")
                },
                new[]
                {
                    ("es_cmd_warri_019", "Did you mean to stop there?"),
                    ("es_cmd_adept_018", "I wanted to see if you'd wait."),
                    ("es_cmd_warri_019", "I can wait a little longer.")
                },
                new[]
                {
                    ("es_cmd_warri_017", "She caught herself halfway round."),
                    ("es_cmd_mento_020", "I saw. Did you give her time to enjoy it?")
                },
                new[]
                {
                    ("es_cmd_mento_020", "Yara, would you take the first demonstration?"),
                    ("es_cmd_warri_019", "Only if Viri gets to tell us what she saw.")
                },
            },
            [EchaniCommandRoom.Signals] = new[]
            {
                new[]
                {
                    ("es_cmd_signa_021", "That'll be your last arrival, Ina."),
                    ("es_cmd_offic_023", "Lovely. I can still catch the hot bread on my way home.")
                },
                new[]
                {
                    ("es_cmd_signa_022", "Ket, tilt that pad toward me a little."),
                    ("es_cmd_signa_024", "Can you read it now?"),
                    ("es_cmd_signa_022", "Yes. They're asking for a bowl of fresh snow.")
                },
                new[]
                {
                    ("es_cmd_signa_024", "Leva, do I translate the bit about the blanket?"),
                    ("es_cmd_tacti_025", "Every word. She's asking where I got it.")
                },
                new[]
                {
                    ("es_cmd_offic_023", "Pella, your father's downstairs."),
                    ("es_cmd_signa_021", "How did you know it was him?"),
                    ("es_cmd_offic_023", "He whistled at the door.")
                },
                new[]
                {
                    ("es_cmd_signa_024", "What's the word for the light along the edge of a lens?"),
                    ("es_cmd_signa_022", "Depends. Am I buying it or selling it?")
                },
                new[]
                {
                    ("es_cmd_tacti_025", "We've got a few minutes before they join us."),
                    ("es_cmd_signa_024", "Enough for tea?"),
                    ("es_cmd_tacti_025", "If we share a cup.")
                },
            },
            [EchaniCommandRoom.Briefing] = new[]
            {
                new[]
                {
                    ("es_cmd_tacti_033", "Oda, can you see the stalls from the back row?"),
                    ("es_cmd_offic_034", "I can see your hand, Miren."),
                    ("es_cmd_tacti_033", "Ah. Better now?")
                },
                new[]
                {
                    ("es_cmd_offic_034", "Someone's drawn a little face on the route map."),
                    ("es_cmd_tacti_033", "That's Cerin. He's agreed to stand outside the shop.")
                },
            },
            [EchaniCommandRoom.Reports] = new[]
            {
                new[]
                {
                    ("es_cmd_offic_037", "Read the driver's last line back to me."),
                    ("es_cmd_tacti_038", "We were still moving when the bell rang.")
                },
                new[]
                {
                    ("es_cmd_tacti_038", "She's drawn the bend in the road on the back."),
                    ("es_cmd_offic_037", "Ah. Turn it round so we can both see.")
                },
            },
            [EchaniCommandRoom.Vault] = new[]
            {
                new[]
                {
                    ("es_cmd_archi_031", "How did they spell the bend on this copy?"),
                    ("es_cmd_aide_032", "They gave it a number again."),
                    ("es_cmd_archi_031", "Grandmother would be furious.")
                },
                new[]
                {
                    ("es_cmd_aide_032", "There's singing at the end of this account."),
                    ("es_cmd_archi_031", "Keep it. She went through four verses to get the rhyme right.")
                },
            },
            [EchaniCommandRoom.Reading] = new[]
            {
                new[]
                {
                    ("es_cmd_archi_035", "Wila, have you found the name of the mason?"),
                    ("es_cmd_aide_036", "Yes. Someone copied the underside of the threshold.")
                },
                new[]
                {
                    ("es_cmd_aide_036", "If I ever meet that porter, I'm asking about the oil."),
                    ("es_cmd_archi_035", "Let the poor man finish his round first.")
                },
            },
            [EchaniCommandRoom.Council] = new[]
            {
                new[]
                {
                    ("es_cmd_counc_026", "I want to hear from the woman who weighed the grain."),
                    ("es_cmd_counc_028", "Then let me go to her. She's already given us a day.")
                },
                new[]
                {
                    ("es_cmd_counc_027", "The kitchens need a figure before supper."),
                    ("es_cmd_counc_026", "Can you give them the count from Silver Gate?"),
                    ("es_cmd_counc_027", "Gladly. Shall I put your name beside mine?")
                },
                new[]
                {
                    ("es_cmd_counc_028", "How long did the driver wait to unload?"),
                    ("es_cmd_counc_027", "Ursa has two different times for that cart."),
                    ("es_cmd_counc_028", "Good. Let's hear what each one means.")
                },
                new[]
                {
                    ("es_cmd_counc_026", "Shall we take the next witness?"),
                    ("es_cmd_counc_027", "Give Sivi a moment. She's practicing the name."),
                    ("es_cmd_counc_028", "Ah. One of the cousins?")
                },
            },
            [EchaniCommandRoom.Aisle] = new[]
            {
                new[]
                {
                    ("es_cmd_guard_029", "That little girl held the pose all the way through."),
                    ("es_cmd_guard_030", "Her father gave up after a minute.")
                },
                new[]
                {
                    ("es_cmd_guard_030", "Can you hear me from there if I speak this softly?"),
                    ("es_cmd_guard_029", "So can the council, Deya.")
                },
            },
        };

        private const string Visitor = "ES_CMD_RETURNING";
        private const string Visited = "ES_CMD_VISITED";
        private const string Observer = "ES_CMD_OBSERVER";

        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void Enter()
        {
            var area = OBJECT_SELF;
            if (GetTag(area) != AreaTag) return;
            var pc = GetEnteringObject();
            if (!GetIsPC(pc) || GetIsDM(pc)) return;

            if (GetLocalInt(pc, Visited) != 0)
                SetLocalObject(area, Visitor, pc);
            SetLocalInt(pc, Visited, 1);
            if (GetLocalInt(area, Active) != 0) return;

            SetLocalInt(area, Active, 1);
            DelayCommand(6f, () => CheckRoom(area));
        }

        private static void CheckRoom(uint area)
        {
            if (!GetIsObjectValid(area)) return;
            var players = Area.GetPlayersInArea(area);
            if (players.Count == 0)
            {
                DeleteLocalObject(area, Visitor);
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
                var returning = GetLocalObject(area, Visitor) == pc;
                if (returning) DeleteLocalObject(area, Visitor);
                if (scene.Begin(returning))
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
                DeleteLocalObject(area, Visitor);
                DeleteLocalInt(area, Active);
                return;
            }

            DelayCommand(15f, () => CheckRoom(area));
        }
    }
}
