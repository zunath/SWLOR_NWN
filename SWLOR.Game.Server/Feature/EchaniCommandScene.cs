using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;
using Room = SWLOR.Game.Server.Feature.EchaniCommandRoom;

namespace SWLOR.Game.Server.Feature
{
    internal sealed class EchaniCommandScene
    {
        private const float Earshot = 7.5f;
        private const string PostBusy = "ES_CMD_POST_BUSY";
        private const string WestGuard = "es_cmd_guard_000";
        private const string EastGuard = "es_cmd_guard_001";
        private const string Dispatch = "ES_CMD_COURT_REPORT";
        private const string Guest = "ES_CMD_GUEST";
        private const string Visit = "ES_CMD_VISIT";
        private const string Expected = "ES_CMD_BRIEFING";
        private const string Seat = "Night_InvisbileSit";
        private const string Fera = "es_cmd_warri_005";
        private static readonly string[] Visitors = { "es_cmd_envoy", "es_cmd_farmer", "es_cmd_courier" };

        private readonly uint _area;
        private readonly uint _observer;
        private readonly Dictionary<uint, float> _facing = new();
        private readonly Dictionary<uint, EchaniCommandWalk> _walks = new();
        private IEnumerator<float> _steps;
        private uint _sentry = OBJECT_INVALID;
        private uint _guest = OBJECT_INVALID;
        private uint _chair = OBJECT_INVALID;
        private uint _sitter = OBJECT_INVALID;
        private bool _changingPosts;

        public EchaniCommandScene(uint area, uint observer)
        {
            _area = area;
            _observer = observer;
        }

        public float Delay => _steps.Current;

        internal static Room RoomAt(float x, float y)
        {
            if (y < 10) return x < 15 ? Room.Muster : x > 35 ? Room.Dispatch : Room.Entry;
            if (y < 30) return x < 15 ? Room.Forms : x > 35 ? Room.Signals : Room.Map;
            if (x < 15) return y < 40 ? Room.Reading : Room.Vault;
            if (x > 35) return y < 40 ? Room.Reports : Room.Briefing;
            return y < 38 ? Room.Aisle : Room.Council;
        }

        public bool Begin()
        {
            var position = GetPosition(_observer);
            var room = RoomAt(position.X, position.Y);
            var key = "ES_CMD_TURN_" + room;
            var turn = GetLocalInt(_area, key);
            var report = room == Room.Council && GetLocalInt(_area, Dispatch) == 1;
            _steps = (report ? Hearing() :
                turn % 2 == 1 ? Conversation(room) : ActivityFor(room, turn)).GetEnumerator();
            if (!report)
                SetLocalInt(_area, key, (turn + 1) % 8);
            return Next();
        }

        public bool Next() => _steps.MoveNext();

        public void Finish(bool empty)
        {
            _steps.Dispose();
            ReleasePost();
            Stand();
            var reset = empty || _walks.Values.Any(walk => walk.Blocked);
            foreach (var (actor, walk) in _walks)
            {
                if (actor == _guest) continue;
                walk.Restore(reset, _changingPosts);
            }

            foreach (var (actor, facing) in _facing)
                if (!_walks.ContainsKey(actor) && Available(actor))
                    SetFacing(facing, actor);

            ReleaseGuest();
        }

        public void ReleaseGuest()
        {
            var guest = GetLocalObject(_area, Guest);
            if (Available(guest))
            {
                DestroyObject(guest);
                DeleteLocalObject(_area, Guest);
            }
        }

        private uint Find(string tag) => GetNearestObjectByTag(tag, _observer);

        private bool Available(uint actor) =>
            GetIsObjectValid(actor) && GetArea(actor) == _area && GetObjectType(actor) == ObjectType.Creature &&
            !GetIsPC(actor) && !GetIsDM(actor) && EshanCitadelResident.CanAct(actor);

        private bool Visible(params uint[] actors) =>
            GetIsObjectValid(_observer) && GetArea(_observer) == _area && !GetIsDead(_observer) &&
            !GetIsInCombat(_observer) && actors.All(actor => Available(actor) &&
                GetDistanceBetween(actor, _observer) <= Earshot && LineOfSightObject(actor, _observer));

        private void Face(uint actor, Vector3 point)
        {
            if (!_facing.ContainsKey(actor)) _facing.Add(actor, GetFacing(actor));
            SetFacingPoint(point, actor);
        }

        private static void Gesture(uint actor, Animation animation, float seconds = 2f)
        {
            if (GetCurrentAction(actor) == ActionType.Invalid)
                AssignCommand(actor, () => ActionPlayAnimation(animation, 1f, seconds));
        }

        private void Line(uint actor, uint listener, string text, Animation gesture)
        {
            if (!Visible(actor, listener)) return;
            if (actor != _sitter) Face(actor, GetPosition(listener));
            if (listener != _sitter) Face(listener, GetPosition(actor));
            AssignCommand(actor, () => SpeakString(text));
            if (actor != _sitter) Gesture(actor, gesture);
        }

        private IEnumerable<float> Conversation(Room room)
        {
            var choices = EchaniCommand.Exchanges[room];
            var key = "ES_CMD_TOPIC_" + room;
            var start = GetLocalInt(_area, key);
            for (var n = 0; n < choices.Length; n++)
            {
                var index = (start + n) % choices.Length;
                var lines = choices[index];
                var speakers = lines.Select(item => Find(item.Tag)).ToArray();
                if (!Visible(speakers)) continue;
                if (room == Room.Entry)
                {
                    var post = System.Array.FindIndex(lines, line => IsSentry(line.Tag));
                    if (post >= 0 && !HoldPost(speakers[post])) continue;
                }
                SetLocalInt(_area, key, (index + 1) % choices.Length);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (i > 0 && !Visible(speakers)) yield break;
                    var listener = i == 0 ? speakers[1] : speakers[i - 1];
                    Line(speakers[i], listener, lines[i].Text, lines[i].Gesture);
                    yield return 4.5f;
                }
                yield break;
            }
        }

        private IEnumerable<float> ActivityFor(Room room, int turn)
        {
            var alternate = turn % 4 == 2;
            return room switch
            {
                Room.Forms => Practice(alternate),
                Room.Entry when !alternate => ReceiveVisitor(false),
                Room.Entry => Bow(WestGuard, "es_cmd_guard_002"),
                Room.Muster when !alternate => Rest(Fera, new Vector3(10.31f, 4.505f, 0),
                    new Vector3(11.8f, 3.38f, 0), new Vector3(10.31f, 3.38f, 0)),
                Room.Muster => RestAfterWatch(),
                Room.Map => Briefing(alternate),
                Room.Aisle when !alternate => ChangeWatch(),
                Room.Aisle => Bow("es_cmd_guard_029", "es_cmd_guard_030"),
                Room.Council when alternate => Rest("es_cmd_counc_026", new Vector3(22.77f, 41.515f, 0),
                    new Vector3(20.5f, 45.1f, 0), new Vector3(20.5f, 40.6f, 0), new Vector3(22.77f, 40.6f, 0)),
                Room.Council => Council(),
                Room.Signals when turn == 0 && GetLocalInt(_area, Dispatch) == 0 => Deliver(),
                Room.Signals => Read("es_cmd_signa_022", "es_cmd_signa_024"),
                Room.Dispatch => Read("es_cmd_offic_006", "es_cmd_aide_007"),
                Room.Vault => Read("es_cmd_archi_031", "es_cmd_aide_032"),
                Room.Reading => Read("es_cmd_archi_035", "es_cmd_aide_036"),
                Room.Briefing when !alternate => ReceiveVisitor(true),
                Room.Briefing => Read("es_cmd_tacti_033", "es_cmd_offic_034"),
                _ => Read("es_cmd_offic_037", "es_cmd_tacti_038")
            };
        }

        internal static bool IsSentry(string tag) => tag == WestGuard || tag == EastGuard;

        internal static bool HasSentry(uint pc) =>
            GetIsObjectValid(GetNearestObjectByTag(WestGuard, pc)) ||
            GetIsObjectValid(GetNearestObjectByTag(EastGuard, pc));

        // The sentries also receive messengers and talk to the watch. Reserve only the one in use.
        private bool HoldPost(uint guard)
        {
            if (GetLocalInt(guard, PostBusy) != 0) return false;
            SetLocalInt(guard, PostBusy, 1);
            _sentry = guard;
            return true;
        }

        private void ReleasePost()
        {
            if (GetIsObjectValid(_sentry)) DeleteLocalInt(_sentry, PostBusy);
        }

        public void Welcome()
        {
            if (!GetIsObjectValid(_observer) || GetArea(_observer) != _area) return;
            var position = GetPosition(_observer);
            if (RoomAt(position.X, position.Y) != Room.Entry) return;

            var west = position.X <= 25;
            if (!TryBow(west ? WestGuard : EastGuard))
                TryBow(west ? EastGuard : WestGuard);
        }

        private bool TryBow(string tag)
        {
            var guard = Find(tag);
            if (!Visible(guard) || GetCurrentAction(guard) != ActionType.Invalid || !HoldPost(guard)) return false;

            var facing = GetFacing(guard);
            SetFacingPoint(GetPosition(_observer), guard);
            Gesture(guard, Animation.FireForgetBow);
            DelayCommand(2.5f, () =>
            {
                ReleasePost();
                if (Available(guard) && GetCurrentAction(guard) == ActionType.Invalid)
                    SetFacing(facing, guard);
            });
            return true;
        }

        private IEnumerable<float> Bow(string first, string second)
        {
            var a = Find(first);
            var b = Find(second);
            if (!Visible(a, b)) yield break;
            if (first == WestGuard && !HoldPost(a)) yield break;
            Face(a, GetPosition(b));
            Face(b, GetPosition(a));
            Gesture(a, Animation.FireForgetBow);
            yield return 1.4f;
            if (Visible(a, b)) Gesture(b, Animation.FireForgetBow);
            yield return 2.4f;
        }

        private IEnumerable<float> Read(string first, string second)
        {
            var a = Find(first);
            var b = Find(second);
            if (!Visible(a, b)) yield break;
            Gesture(a, Animation.LoopingGetMid);
            yield return 2f;
            if (!Visible(a, b)) yield break;
            Face(a, GetPosition(b));
            Face(b, GetPosition(a));
            Gesture(a, Animation.FireForgetRead);
            Gesture(b, Animation.LoopingListen, 3f);
            yield return 3.5f;
            if (Visible(a, b)) Gesture(b, Animation.ThinkingMan, 3f);
            yield return 3f;
        }

        private IEnumerable<float> Practice(bool alternate)
        {
            var north = GetPosition(_observer).Y > 20;
            var a = Find(north ? "es_cmd_adept_018" : "es_cmd_adept_016");
            var b = Find(north ? "es_cmd_warri_019" : "es_cmd_warri_017");
            var teacher = Find("es_cmd_mento_020");
            if (!Visible(a, b)) yield break;
            Face(a, GetPosition(b));
            Face(b, GetPosition(a));
            if (Visible(teacher)) Face(teacher, GetPosition(a));
            Gesture(a, Animation.FireForgetBow);
            Gesture(b, Animation.FireForgetBow);
            yield return 2.25f;
            if (!Visible(a, b)) yield break;
            if (alternate)
            {
                Gesture(a, Animation.LoopingMeditate, 6f);
                Gesture(b, Animation.LoopingMeditate, 6f);
                yield return 7f;
                yield break;
            }

            for (var i = 0; i < 3; i++)
            {
                if (!Visible(a, b)) yield break;
                NamedAnimation.Play(i == 1 ? b : a, AuthoredAnimation.Jab);
                Gesture(i == 1 ? a : b, i == 0 ? Animation.FireForgetDodgeSide : Animation.FireForgetDodgeDuck);
                yield return 2.5f;
                if (i == 0 && Visible(teacher, a, b))
                {
                    Line(teacher, b, north ? "Yara, let her finish the thought." : "Talvi, give Runi a chance to lead.",
                        north ? Animation.CrossArms : Animation.PointForward);
                    yield return 2.5f;
                    if (!Visible(a, b)) yield break;
                    Face(b, GetPosition(a));
                }
            }
            if (Visible(a, b)) Gesture(b, Animation.FireForgetBow);
            yield return 2.5f;
        }

        private IEnumerable<float> Briefing(bool alternate)
        {
            var lead = Find("es_cmd_comma_008");
            var listener = Find(alternate ? "es_cmd_tacti_010" : "es_cmd_tacti_009");
            var third = Find("es_cmd_offic_011");
            if (!Visible(lead, listener)) yield break;
            var chart = new Vector3(25, 20.2f, 1);
            Face(lead, chart);
            Face(listener, chart);
            if (Visible(third)) Face(third, chart);
            Gesture(lead, Animation.PointForward, 3f);
            Gesture(listener, Animation.LoopingListen, 3f);
            yield return 3.1f;
            if (!Visible(lead, listener)) yield break;
            Line(listener, lead, alternate ? "The envoy's shuttle is early. Her son's already asking about the snow."
                : "The orchard road is clear. We could bring the coaches round that way.",
                alternate ? Animation.LoopingTalkLaughing : Animation.LoopingTalkNormal);
            yield return 4.1f;
            if (!Visible(lead, listener)) yield break;
            Line(lead, listener, alternate ? "Then we'll take the long way through the garden."
                : "Ask the growers first. They're bringing in the late fruit.",
                alternate ? Animation.LoopingTalkNormal : Animation.JediHandsBehindBack);
            yield return 4f;
        }

        private IEnumerable<float> Council()
        {
            var chair = Find("es_cmd_counc_026");
            var clerk = Find("es_cmd_counc_027");
            var speaker = Find("es_cmd_counc_028");
            if (!Visible(chair, clerk, speaker)) yield break;
            Gesture(clerk, Animation.LoopingGetMid);
            Face(chair, GetPosition(clerk));
            Face(speaker, GetPosition(clerk));
            yield return 2.2f;
            if (!Visible(chair, clerk, speaker)) yield break;
            Line(clerk, chair, "The miller's asked to go first. Her daughter's minding the shop.", Animation.FireForgetRead);
            yield return 4.3f;
            if (!Visible(chair, clerk, speaker)) yield break;
            Face(clerk, GetPosition(speaker));
            Line(speaker, chair, "Give her my time. I can stay until the lamps come on.", Animation.FireForgetBow);
            yield return 4.3f;
            if (Visible(chair, speaker)) Gesture(chair, Animation.FireForgetBow);
            yield return 2f;
        }

        private IEnumerable<float> Hearing()
        {
            var riona = Find("es_cmd_counc_026");
            var tirsa = Find("es_cmd_counc_027");
            var zevi = Find("es_cmd_counc_028");
            if (!Visible(riona, tirsa, zevi)) yield break;
            Face(zevi, GetPosition(tirsa));
            Line(tirsa, riona, "Silver Gate sent the second time. That's when the cart went out.", Animation.FireForgetRead);
            yield return 4.5f;
            if (!Visible(riona, tirsa, zevi)) yield break;
            Line(zevi, tirsa, "So one load, counted twice. Has anyone told the kitchen?", Animation.ThinkingMan);
            yield return 4.5f;
            if (!Visible(riona, tirsa, zevi)) yield break;
            Line(riona, zevi, "I'll go down myself. I've a feeling I'm going to miss supper.", Animation.Shrug);
            DeleteLocalInt(_area, Dispatch);
            yield return 4.5f;
        }

        private EchaniCommandWalk Walk(uint actor)
        {
            if (!_walks.TryGetValue(actor, out var walk))
            {
                walk = new EchaniCommandWalk(_area, actor, resident: actor != _guest);
                _walks.Add(actor, walk);
            }
            return walk;
        }

        private IEnumerable<float> Travel(uint actor, IEnumerable<Vector3> route)
        {
            var walk = Walk(actor);
            foreach (var point in route)
            {
                while (!walk.Arrived(point))
                {
                    if (walk.Blocked) yield break;
                    yield return 1f;
                }
            }
        }

        private IEnumerable<float> ChangeWatch()
        {
            var a = Find("es_cmd_guard_029");
            var b = Find("es_cmd_guard_030");
            if (!Visible(a, b)) yield break;
            var first = GetPosition(a);
            var second = GetPosition(b);
            Face(a, second);
            Face(b, first);
            Gesture(a, Animation.FireForgetBow);
            Gesture(b, Animation.FireForgetBow);
            yield return 2.4f;
            if (!Visible(a, b)) yield break;
            var left = Walk(a);
            var right = Walk(b);
            foreach (var (one, two) in new[]
            {
                (new Vector3(25, 33.75f, 0), new Vector3(25, 31.25f, 0)),
                (second, first)
            })
            {
                bool doneA = false, doneB = false;
                while (!doneA || !doneB)
                {
                    if (!doneA) doneA = left.Arrived(one);
                    if (!doneB) doneB = right.Arrived(two);
                    if (left.Blocked || right.Blocked) yield break;
                    if (!doneA || !doneB) yield return 1f;
                }
            }

            _changingPosts = true;
            SetFacing(270, a);
            SetFacing(270, b);
            yield return 2f;
        }

        private uint FindSeat(uint actor, Vector3 position)
        {
            for (var i = 1; i <= 12; i++)
            {
                var seat = GetNearestObjectByTag(Seat, actor, i);
                if (!GetIsObjectValid(seat) || GetDistanceBetween(actor, seat) > 6f) break;
                var point = GetPosition(seat);
                if (Math.Abs(point.X - position.X) < 0.15f && Math.Abs(point.Y - position.Y) < 0.15f &&
                    !GetIsObjectValid(GetSittingCreature(seat)))
                    return seat;
            }
            return OBJECT_INVALID;
        }

        private void Stand()
        {
            if (GetIsObjectValid(_chair) && Available(_sitter) && GetSittingCreature(_chair) == _sitter)
                ClearAllActions(false, _sitter);
            _sitter = OBJECT_INVALID;
        }

        private IEnumerable<float> Rest(string tag, Vector3 seat, params Vector3[] path)
        {
            var actor = Find(tag);
            if (!Visible(actor)) yield break;
            _chair = FindSeat(actor, seat);
            if (!GetIsObjectValid(_chair)) yield break;
            var origin = GetPosition(actor);
            foreach (var wait in Travel(actor, path)) yield return wait;
            if (Walk(actor).Blocked) yield break;
            if (Visible(actor) && GetIsObjectValid(_chair) && !GetIsObjectValid(GetSittingCreature(_chair)))
            {
                _sitter = actor;
                AssignCommand(actor, () => ActionSit(_chair));
                yield return 2f;
                if (GetSittingCreature(_chair) == actor)
                {
                    yield return 5f;
                    for (var i = 0; i < 6 && GetIsObjectValid(actor) && GetSittingCreature(_chair) == actor && !Available(actor); i++)
                        yield return 2f;
                    Stand();
                    yield return 1f;
                }
            }
            foreach (var wait in Travel(actor, path.Reverse().Append(origin))) yield return wait;
        }

        private IEnumerable<float> RestAfterWatch()
        {
            var fera = Find(Fera);
            var ensa = Find("es_cmd_watch_004");
            if (!Visible(fera, ensa)) yield break;
            Gesture(fera, Animation.Flex, 3f);
            Gesture(ensa, Animation.FireForgetDrink);
            yield return 3.5f;
            Line(ensa, fera, "I can see the salt from here, Fera.", Animation.CrossArms);
            yield return 3.5f;
            Line(fera, ensa, "I was hoping you'd sit on the other side.", Animation.Shrug);
            yield return 4f;
        }

        internal static (int Visitor, int Next, int Pending) PlanVisit(bool briefing, int next, int pending)
        {
            if (briefing && pending > 0 && pending <= Visitors.Length)
                return (pending - 1, next, 0);

            var index = next % Visitors.Length;
            return (index, (index + 1) % Visitors.Length, briefing ? 0 : index + 1);
        }

        private IEnumerable<float> ReceiveVisitor(bool briefing)
        {
            var host = Find(briefing ? "es_cmd_tacti_033" : EastGuard);
            if (!Visible(host) || GetIsObjectValid(GetLocalObject(_area, Guest))) yield break;
            if (!briefing && !HoldPost(host)) yield break;
            var (index, next, pending) = PlanVisit(briefing, GetLocalInt(_area, Visit), GetLocalInt(_area, Expected));
            var entrance = briefing ? new Vector3(35.26f, 45, 0) : new Vector3(25.75f, 3.4f, 0);
            _guest = CreateObject(ObjectType.Creature, Visitors[index], Location(_area, entrance, 90));
            if (!GetIsObjectValid(_guest))
            {
                ReleasePost();
                yield break;
            }
            SetLocalObject(_area, Guest, _guest);
            SetLocalInt(_area, Visit, next);
            SetLocalInt(_area, Expected, pending);
            yield return 1f;
            var path = briefing ? new[] { new Vector3(37.5f, 44.28f, 0) }
                : new[] { new Vector3(25.75f, 5.4f, 0), new Vector3(28.6f, 5.8f, 0) };
            foreach (var wait in Travel(_guest, path)) yield return wait;
            if (Visible(_guest, host))
            {
                Face(host, GetPosition(_guest));
                Face(_guest, GetPosition(host));
                Gesture(host, Animation.FireForgetBow);
                yield return 2.3f;
                (string Text, Animation Gesture) request = (briefing, index) switch
                {
                    (true, 0) => ("Leave the garden walk off the programme. I'd like an hour with my son.", Animation.LoopingTalkPleading),
                    (true, 1) => ("This weight includes the cart. Here's what it weighed empty.", Animation.FireForgetRead),
                    (true, _) => ("See that red wheel? Same cart, coming and going.", Animation.LoopingTalkNormal),
                    (false, 0) => ("Where do I leave my coat? I promised my son an hour in Moon Garden.", Animation.ThinkingMan),
                    (false, 1) => ("I've brought the empty weights for the carts. Do I still have time?", Animation.LoopingTalkPleading),
                    _ => ("Silver Gate sent a correction. Could you get this to the council?", Animation.FireForgetRead)
                };
                Line(_guest, host, request.Text, request.Gesture);
                yield return 4.5f;
                (string Text, Animation Gesture) reply = (briefing, index) switch
                {
                    (true, 0) => ("Of course. I'll tell the escort to meet you at the pavilion at dusk.", Animation.FireForgetSalute),
                    (true, 1) => ("That accounts for the difference. May I keep your copy?", Animation.ThinkingMan),
                    (true, _) => ("I see it. I'll strike the second entry.", Animation.FireForgetRead),
                    (false, 0) => ("I'll keep it here. He'll want your gloves, though.", Animation.LoopingTalkLaughing),
                    (false, 1) => ("Plenty. They just sent for the miller.", Animation.LoopingTalkNormal),
                    _ => ("Let me see the seal. Good. Come through.", Animation.FollowMe)
                };
                Line(host, _guest, reply.Text, reply.Gesture);
                yield return 6f;
            }
            var exit = briefing ? entrance : new Vector3(25.6f, 9.35f, 0);
            foreach (var wait in Travel(_guest, new[] { exit })) yield return wait;
        }

        // The route follows the east edge of the map table and stays out of the player entrance.
        private static readonly Vector3[] FromDispatch =
        {
            new(37.2f, 3.6f, 0), new(36.5f, 5, 0), new(25.7f, 5.5f, 0),
            new(25, 11.7f, 0), new(29.8f, 15, 0)
        };

        private static readonly Vector3[] ToCouncil =
        {
            new(29.97f, 20.6f, 0), new(28.6f, 23.4f, 0), new(25, 25.8f, 0),
            new(25, 31.2f, 0), new(25, 33.65f, 0)
        };

        private IEnumerable<float> Deliver()
        {
            var officer = Find("es_cmd_signa_021");
            var watch = Find("es_cmd_offic_023");
            var aide = Find("es_cmd_aide_007");
            if (!Visible(officer, watch) || !Available(aide)) yield break;
            var origin = GetPosition(aide);
            Line(officer, watch, "Silver Gate, at last. One cart number, two entries.", Animation.ThinkingMan);
            yield return 4.5f;
            if (!Visible(officer, watch) || !Available(aide)) yield break;
            Line(watch, officer, "Let me see. That's an exit time. I'll call Hali.", Animation.FireForgetRead);
            var desk = new Vector3(38.55f, 15.1f, 0);
            foreach (var wait in Travel(aide, FromDispatch.Append(desk))) yield return wait;
            if (Walk(aide).Blocked) yield break;
            if (Visible(officer, aide))
            {
                Line(officer, aide, "Hali, take this up before they count that load twice.", Animation.FireForgetRead);
                yield return 4.5f;
                Line(aide, officer, "I'll put it straight into Tirsa's hands.", Animation.FireForgetSalute);
                yield return 3.5f;
            }
            foreach (var wait in Travel(aide, ToCouncil.Prepend(FromDispatch[^1]))) yield return wait;
            if (Walk(aide).Blocked) yield break;
            var guard = Find("es_cmd_guard_029");
            if (Visible(aide, guard))
            {
                Line(aide, guard, "Corrected times for Councillor Anel.", Animation.FireForgetRead);
                yield return 4f;
                Line(guard, aide, "She's been waiting for you. Go ahead.", Animation.FollowMe);
                yield return 3f;
            }
            foreach (var wait in Travel(aide, new[] { new Vector3(25, 39.65f, 0) })) yield return wait;
            if (Walk(aide).Blocked) yield break;
            var tirsa = Find("es_cmd_counc_027");
            if (Available(tirsa))
            {
                SetLocalInt(_area, Dispatch, 1);
                Line(aide, tirsa, "From Silver Gate, Councillor.", Animation.FireForgetBow);
                yield return 3f;
                Line(tirsa, aide, "Thank you, Hali. Just in time.", Animation.FireForgetRead);
                yield return 3.5f;
            }
            foreach (var wait in Travel(aide, ToCouncil.Reverse().Concat(FromDispatch.Reverse()).Append(origin)))
                yield return wait;
        }
    }
}
