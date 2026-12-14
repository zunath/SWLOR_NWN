using System.Numerics;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    internal sealed class EchaniCommandWalk
    {
        private readonly uint _area;
        private readonly uint _actor;
        private readonly Vector3 _home;
        private readonly float _facing;
        private Vector3 _previous;
        private bool _walking;
        private int _stalled;
        private int _attempts;
        private const string Recovery = "ES_CMD_RECOVERY";
        private const string Home = "ES_CMD_HOME";
        private const int ResidentWalkers = 5;

        public EchaniCommandWalk(uint area, uint actor)
        {
            _area = area;
            _actor = actor;
            _home = GetPosition(actor);
            _facing = GetFacing(actor);
        }

        public bool Blocked => _stalled >= 8 || _attempts >= 20;

        public bool Arrived(Vector3 destination)
        {
            if (!GetIsObjectValid(_actor) || GetArea(_actor) != _area)
            {
                _stalled = 8;
                return false;
            }

            if (++_attempts >= 20 || !EshanCitadelResident.CanAct(_actor))
            {
                Stop();
                return false;
            }

            var position = GetPosition(_actor);
            if (Vector2.DistanceSquared(new Vector2(position.X, position.Y),
                    new Vector2(destination.X, destination.Y)) <= 0.55f * 0.55f)
            {
                Stop();
                _stalled = 0;
                _attempts = 0;
                return true;
            }

            if (_walking && System.Numerics.Vector3.DistanceSquared(position, _previous) < 0.04f)
            {
                if (++_stalled == 4 || Blocked)
                    Stop();
                if (Blocked) return false;
            }
            else if (_walking)
            {
                _stalled = 0;
            }

            _previous = position;
            if (GetCurrentAction(_actor) == ActionType.Invalid)
            {
                _walking = true;
                AssignCommand(_actor, () => ActionMoveToLocation(Location(_area, destination, _facing)));
            }
            return false;
        }

        public void Stop()
        {
            if (!_walking) return;
            if (GetIsObjectValid(_actor) && GetArea(_actor) == _area && !GetIsDead(_actor) &&
                !GetIsDMPossessed(_actor) && !GetIsInCombat(_actor) && GetCommandable(_actor) &&
                !GetIsObjectValid(Enmity.GetHighestEnmityTarget(_actor)) &&
                GetCurrentAction(_actor) == ActionType.MoveToPoint)
                ClearAllActions(false, _actor);
            _walking = false;
        }

        public void Restore(bool reset)
        {
            Stop();
            if (!GetIsObjectValid(_actor) || GetArea(_actor) != _area) return;
            if (!EshanCitadelResident.CanAct(_actor))
            {
                if (!reset || GetLocalInt(_actor, Recovery) != 0) return;
                var count = GetLocalInt(_area, Recovery);
                if (count >= ResidentWalkers) return;
                SetLocalLocation(_actor, Home, Location(_area, _home, _facing));
                SetLocalInt(_actor, Recovery, 1);
                SetLocalObject(_area, Recovery + count, _actor);
                SetLocalInt(_area, Recovery, count + 1);
                return;
            }
            if (reset)
                AssignCommand(_actor, () => JumpToLocation(Location(_area, _home, _facing)));
            else
                SetFacing(_facing, _actor);
        }

        // A player can keep a dialogue open longer than the shared scene. Only reclaim the post once it closes.
        public static void Recover(uint area)
        {
            var count = GetLocalInt(area, Recovery);
            if (count == 0) return;
            var pending = 0;
            for (var i = 0; i < count; i++)
            {
                var actor = GetLocalObject(area, Recovery + i);
                DeleteLocalObject(area, Recovery + i);
                if (!GetIsObjectValid(actor)) continue;
                if (GetArea(actor) == area)
                {
                    if (!EshanCitadelResident.CanAct(actor))
                    {
                        SetLocalObject(area, Recovery + pending++, actor);
                        continue;
                    }
                    var home = GetLocalLocation(actor, Home);
                    AssignCommand(actor, () => JumpToLocation(home));
                }
                DeleteLocalLocation(actor, Home);
                DeleteLocalInt(actor, Recovery);
            }
            SetLocalInt(area, Recovery, pending);
        }
    }
}
