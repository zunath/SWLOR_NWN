using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    /// <summary>
    /// The engine seats every sitter at floor level with a pose made for chair-height seats, so sitters sink into taller
    /// seats such as bar stools. A seat with a SIT_HEIGHT local float (metres) lifts its sitter by that much while seated.
    /// Scaled creatures also sit at the height of their scale, so they are lowered to the seat while seated. Standing up
    /// takes the whole offset away again.
    /// </summary>
    public static class SeatHeight
    {
        public const string SeatVariable = "SIT_HEIGHT";
        private const string LiftVariable = "SEAT_HEIGHT_LIFT";
        private const string LiftSeatVariable = "SEAT_HEIGHT_SEAT";
        private const string RequestVariable = "SEAT_HEIGHT_REQUEST";
        private const float PollSeconds = 0.2f;
        private const int SeatWaitPolls = 100;

        /// <summary>
        /// The TranslateZ to add while seated: the seat's height plus half the creature's scale difference, inverted. A
        /// creature at 1.6 scale (0.6 above standard) is lowered by 0.3.
        /// </summary>
        public static float SeatedOffset(float seatHeight, float scale) => seatHeight - (scale - 1f) / 2f;

        /// <summary>Moves the user to the seat's height once they sit on it, and back again when they leave it.</summary>
        public static void LiftWhenSeated(uint user, uint seat)
        {
            var lift = SeatedOffset(GetLocalFloat(seat, SeatVariable), GetObjectVisualTransform(user, ObjectVisualTransform.Scale));
            if (lift == 0f)
                return;

            var request = GetLocalInt(user, RequestVariable) + 1;
            SetLocalInt(user, RequestVariable, request);
            WaitForSitter(user, seat, lift, request, SeatWaitPolls);
        }

        private static void WaitForSitter(uint user, uint seat, float lift, int request, int pollsLeft)
        {
            if (!GetIsObjectValid(user) || GetLocalInt(user, RequestVariable) != request)
                return;

            if (GetSittingCreature(seat) != user)
            {
                if (pollsLeft > 0)
                    DelayCommand(PollSeconds, () => WaitForSitter(user, seat, lift, request, pollsLeft - 1));
                return;
            }

            Lower(user);
            SetObjectVisualTransform(user, ObjectVisualTransform.TranslateZ, GetObjectVisualTransform(user, ObjectVisualTransform.TranslateZ) + lift);
            SetLocalFloat(user, LiftVariable, lift);
            SetLocalObject(user, LiftSeatVariable, seat);
            WatchForStanding(user, seat);
        }

        private static void WatchForStanding(uint user, uint seat)
        {
            if (!GetIsObjectValid(user) || GetLocalObject(user, LiftSeatVariable) != seat)
                return;

            if (GetSittingCreature(seat) == user)
            {
                DelayCommand(PollSeconds, () => WatchForStanding(user, seat));
                return;
            }

            Lower(user);
        }

        private static void Lower(uint user)
        {
            var lift = GetLocalFloat(user, LiftVariable);
            if (lift == 0f)
                return;

            SetObjectVisualTransform(user, ObjectVisualTransform.TranslateZ, GetObjectVisualTransform(user, ObjectVisualTransform.TranslateZ) - lift);
            DeleteLocalFloat(user, LiftVariable);
            DeleteLocalObject(user, LiftSeatVariable);
        }

        /// <summary>
        /// Nobody enters the module seated, so drop an offset kept from logging out on a seat.
        /// Only sitting sets a player's TranslateZ.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void ClearLiftOnEnter()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            DeleteLocalFloat(player, LiftVariable);
            DeleteLocalObject(player, LiftSeatVariable);
            if (GetObjectVisualTransform(player, ObjectVisualTransform.TranslateZ) != 0f)
                SetObjectVisualTransform(player, ObjectVisualTransform.TranslateZ, 0f);
        }
    }
}
