using System;
using System.Linq;
using System.Numerics;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    internal sealed class EshanCitadelResident
    {
        private const float ArrivalDistance = 0.8f;
        private const int RetryAfterSeconds = 6;

        private uint[] _route = Array.Empty<uint>();
        private int _next;
        private uint _walkTarget = OBJECT_INVALID;
        private Vector3 _lastPosition;
        private int _stillTicks;

        public EshanCitadelResident(uint creature, uint initialStop)
        {
            Creature = creature;
            LastStop = initialStop;
        }

        public uint Creature { get; }
        public uint LastStop { get; private set; }
        public bool HasRoute => _next < _route.Length;
        public uint RouteDestination => HasRoute ? _route[^1] : LastStop;

        public void SetRoute(uint[] route)
        {
            // A shift change supersedes the walk we issued for the old route.
            // Never clear an action owned by combat, dialogue, or possession.
            if (CanAct(Creature))
                StopWalking();

            _route = route;
            _next = 0;
        }

        public static bool CanAct(uint creature) => CanDrive(creature) && !HasInteraction(creature);

        private static bool CanDrive(uint creature) =>
            GetIsObjectValid(creature) && !GetIsDMPossessed(creature) && !GetIsDead(creature) &&
            !GetIsInCombat(creature) && GetCommandable(creature) &&
            !GetIsObjectValid(Enmity.GetHighestEnmityTarget(creature));

        private static bool HasInteraction(uint creature) =>
            IsInConversation(creature) || GetCurrentAction(creature) == ActionType.DialogObject ||
            Activity.IsBusy(creature) ||
            Area.GetPlayersInArea(GetArea(creature)).Any(player => Gui.HasOpenWindowTetheredTo(player, creature));

        public bool IsAvailable() => CanAct(Creature);

        public bool IsAt(uint waypoint) =>
            GetIsObjectValid(Creature) && GetArea(Creature) == GetArea(waypoint) &&
            GetDistanceBetween(Creature, waypoint) <= ArrivalDistance;

        public void Track(ref bool crossed)
        {
            var canDrive = CanDrive(Creature);
            if (!canDrive || HasInteraction(Creature))
            {
                // Pause the owned walk without changing the schedule's route cursor.
                StopWalking(canDrive);
                return;
            }

            if (!HasRoute)
            {
                if (!IsAt(LastStop))
                    Walk(LastStop);

                return;
            }

            var target = _route[_next];
            if (GetArea(Creature) != GetArea(target))
            {
                // Cross only from the explicit off-center waypoint on our side of the authored gate.
                if (_next == 0)
                    return;
                var departure = _route[_next - 1];
                if (GetArea(departure) != GetArea(Creature))
                    return;
                if (!IsAt(departure))
                    Walk(departure);
                else if (!crossed && GetCurrentAction(Creature) == ActionType.Invalid)
                {
                    crossed = true;
                    AssignCommand(Creature, () => JumpToLocation(GetLocation(target)));
                }
                return;
            }

            if (!IsAt(target))
            {
                Walk(target);
                return;
            }

            StopWalking();
            LastStop = target;
            if (++_next == _route.Length)
                SetFacing(GetFacing(target), Creature);
        }

        private void Walk(uint target)
        {
            var action = GetCurrentAction(Creature);
            var position = GetPosition(Creature);
            if (action == ActionType.MoveToPoint && _walkTarget == target)
            {
                if (System.Numerics.Vector3.DistanceSquared(position, _lastPosition) >= 0.2f * 0.2f)
                {
                    _lastPosition = position;
                    _stillTicks = 0;
                }

                if (++_stillTicks < RetryAfterSeconds)
                    return;
                StopWalking();
            }
            else if (action != ActionType.Invalid)
            {
                return;
            }

            _walkTarget = target;
            _lastPosition = position;
            _stillTicks = 0;
            AssignCommand(Creature, () => ActionMoveToLocation(GetLocation(target)));
        }

        internal static bool CanStopWalk(bool canDrive, bool ownsWalk, ActionType action) =>
            canDrive && ownsWalk && action == ActionType.MoveToPoint;

        private void StopWalking(bool canDrive = true)
        {
            if (canDrive && CanStopWalk(canDrive, GetIsObjectValid(_walkTarget), GetCurrentAction(Creature)))
                ClearAllActions(false, Creature);

            _walkTarget = OBJECT_INVALID;
        }
    }
}
