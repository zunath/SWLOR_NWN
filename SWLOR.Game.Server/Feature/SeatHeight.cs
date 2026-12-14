using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature
{
    /// <summary>
    /// The engine seats every sitter at floor level with a pose made for chair-height seats, so sitters sink into taller
    /// seats such as bar stools. A seat with a SIT_HEIGHT local float (metres) lifts its sitter by that much while seated.
    /// Scaled creatures also sit at the height of their scale, so they are lowered to the seat while seated. Standing up
    /// takes the whole offset away again.
    /// Nothing tells the server when a creature sits, and players, NPCs and the sit emote all sit in different ways, so
    /// each area with such seats is watched while a player is in it and every sitter is lifted, however they sat down.
    /// </summary>
    public static class SeatHeight
    {
        public const string SeatVariable = "SIT_HEIGHT";
        private const string LiftVariable = "SEAT_HEIGHT_LIFT";
        private const string LiftSeatVariable = "SEAT_HEIGHT_SEAT";
        private const string SeatSitterVariable = "SEAT_HEIGHT_SITTER";
        private const string WatchingVariable = "SEAT_HEIGHT_WATCHING";
        private const float PollSeconds = 0.2f;
        private const int PollsBetweenPlayerChecks = 25;

        private static readonly Dictionary<uint, uint[]> _seatsByArea = new();

        /// <summary>
        /// The TranslateZ to add while seated: the seat's height plus half the creature's scale difference, inverted. A
        /// creature at 1.6 scale (0.6 above standard) is lowered by 0.3.
        /// </summary>
        public static float SeatedOffset(float seatHeight, float scale) => seatHeight - (scale - 1f) / 2f;

        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void WatchOnAreaEnter()
        {
            if (GetIsPC(GetEnteringObject()))
                Watch(OBJECT_SELF);
        }

        /// <summary>Starts lifting the sitters of the area's raised seats, if it has any and is not watched already.</summary>
        public static void Watch(uint area)
        {
            if (!GetIsObjectValid(area) || GetLocalInt(area, WatchingVariable) == 1)
                return;

            var seats = GetSeats(area);
            if (seats.Length == 0)
                return;

            SetLocalInt(area, WatchingVariable, 1);
            AssignCommand(area, () => Poll(area, seats, PollsBetweenPlayerChecks));
        }

        private static uint[] GetSeats(uint area)
        {
            if (_seatsByArea.TryGetValue(area, out var cached))
                return cached;

            var seats = new List<uint>();
            for (var placeable = GetFirstObjectInArea(area, ObjectType.Placeable);
                 GetIsObjectValid(placeable);
                 placeable = GetNextObjectInArea(area, ObjectType.Placeable))
            {
                if (GetLocalFloat(placeable, SeatVariable) != 0f)
                    seats.Add(placeable);
            }

            return _seatsByArea[area] = seats.ToArray();
        }

        private static void Poll(uint area, uint[] seats, int pollsUntilPlayerCheck)
        {
            if (!GetIsObjectValid(area))
                return;

            var anySeated = false;
            foreach (var seat in seats)
            {
                if (GetIsObjectValid(seat) && UpdateSeat(seat))
                    anySeated = true;
            }

            pollsUntilPlayerCheck--;
            if (pollsUntilPlayerCheck <= 0)
            {
                // Keep watching until the last sitter has stood, so nobody is left lifted.
                if (!anySeated && Area.GetPlayersInArea(area).Count == 0)
                {
                    DeleteLocalInt(area, WatchingVariable);
                    return;
                }

                pollsUntilPlayerCheck = PollsBetweenPlayerChecks;
            }

            DelayCommand(PollSeconds, () => Poll(area, seats, pollsUntilPlayerCheck));
        }

        /// <summary>Lifts a new sitter and lowers one who left. Returns whether someone sits on the seat.</summary>
        private static bool UpdateSeat(uint seat)
        {
            var sitter = GetSittingCreature(seat);
            var lifted = GetLocalObject(seat, SeatSitterVariable);
            if (lifted == sitter)
                return GetIsObjectValid(sitter);

            if (GetIsObjectValid(lifted))
                Lower(lifted, seat);
            DeleteLocalObject(seat, SeatSitterVariable);

            if (!GetIsObjectValid(sitter))
                return false;

            Lift(sitter, seat);
            return true;
        }

        private static void Lift(uint sitter, uint seat)
        {
            // A sitter who moved straight from another seat still carries that seat's offset.
            var previousSeat = GetLocalObject(sitter, LiftSeatVariable);
            if (GetIsObjectValid(previousSeat))
                Lower(sitter, previousSeat);

            SetLocalObject(seat, SeatSitterVariable, sitter);
            var offset = SeatedOffset(GetLocalFloat(seat, SeatVariable), GetObjectVisualTransform(sitter, ObjectVisualTransform.Scale));
            if (offset == 0f)
                return;

            SetObjectVisualTransform(sitter, ObjectVisualTransform.TranslateZ, GetObjectVisualTransform(sitter, ObjectVisualTransform.TranslateZ) + offset);
            SetLocalFloat(sitter, LiftVariable, offset);
            SetLocalObject(sitter, LiftSeatVariable, seat);
        }

        private static void Lower(uint sitter, uint seat)
        {
            if (GetLocalObject(sitter, LiftSeatVariable) != seat)
                return;

            var offset = GetLocalFloat(sitter, LiftVariable);
            SetObjectVisualTransform(sitter, ObjectVisualTransform.TranslateZ, GetObjectVisualTransform(sitter, ObjectVisualTransform.TranslateZ) - offset);
            DeleteLocalFloat(sitter, LiftVariable);
            DeleteLocalObject(sitter, LiftSeatVariable);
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
