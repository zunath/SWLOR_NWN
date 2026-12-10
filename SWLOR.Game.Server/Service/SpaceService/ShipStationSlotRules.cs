using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// What Ship Management and the launch tell a player about crew-station slots (plan section 10, "Station slots
    /// need their seat"): a Large or Capital hull's station slots work only while their seat is crewed, so a solo
    /// pilot runs the Helm slots alone. Pure text, built from the ship's slot tags.
    /// </summary>
    public static class ShipStationSlotRules
    {
        private static readonly (ShipModulePowerType Row, string Name)[] Rows =
        {
            (ShipModulePowerType.High, "High"),
            (ShipModulePowerType.Mid, "Mid"),
            (ShipModulePowerType.Low, "Low"),
        };

        /// <summary>The crew seat that works a hotbar slot (1-30), or <see cref="ShipCrewSeat.Pilot"/> for a Helm slot.</summary>
        public static ShipCrewSeat GetSeat(ShipSize size, IReadOnlyDictionary<int, ShipSlotTag> tags, int hotbarSlot) =>
            ShipCrewSeats.GetSeatForSlot(size, tags, hotbarSlot);

        /// <summary>
        /// A slot's tooltip: the module's own tooltip (empty for an empty slot), followed on a station slot by the
        /// seat it belongs to and that it is offline until that seat is crewed.
        /// </summary>
        public static string GetSlotTooltip(string moduleTooltip, ShipSize size, IReadOnlyDictionary<int, ShipSlotTag> tags, int hotbarSlot)
        {
            var seat = GetSeat(size, tags, hotbarSlot);
            if (seat == ShipCrewSeat.Pilot)
                return moduleTooltip ?? string.Empty;

            // One line: NUI tooltips show a newline as "?".
            var station = $"{ShipCrewSeats.GetSeatName(seat)} station, offline until crewed";
            return string.IsNullOrEmpty(moduleTooltip) ? station : $"{moduleTooltip} ({station})";
        }

        /// <summary>
        /// Ship Management's crew-station line, listing each row's station slots by seat:
        /// "Crew stations (offline until crewed): High 3-4 Gunner; Mid 3-4 Engineer; Low 3-4 Engineer." Empty for a
        /// hull with no stations.
        /// </summary>
        public static string GetStationSummary(ShipSize size, IReadOnlyDictionary<int, ShipSlotTag> tags)
        {
            if (tags == null)
                return string.Empty;

            var parts = new List<string>();
            foreach (var (row, name) in Rows)
            {
                var groups = GetRowGroups(size, tags, row);
                if (groups.Count > 0)
                    parts.Add($"{name} {string.Join(", ", groups)}");
            }

            return parts.Count == 0 ? string.Empty : $"Crew stations (offline until crewed): {string.Join("; ", parts)}.";
        }

        /// <summary>The message after a module goes into a station slot, or an empty string for a Helm slot.</summary>
        public static string GetInstallNotice(ShipSize size, IReadOnlyDictionary<int, ShipSlotTag> tags, int hotbarSlot)
        {
            var seat = GetSeat(size, tags, hotbarSlot);
            return seat == ShipCrewSeat.Pilot
                ? string.Empty
                : $"This slot belongs to the {ShipCrewSeats.GetSeatName(seat)} station. The module works only while a crew member or droid takes that station; a solo pilot works the Helm slots.";
        }

        /// <summary>
        /// The launch warning for the seats whose fitted modules stay offline because nobody works them, in seat
        /// order: "Nobody works the Gunner or Engineer station, so their modules stay offline. ...". Empty when
        /// every fitted station module has its crew.
        /// </summary>
        public static string GetUncrewedLaunchNotice(IEnumerable<ShipCrewSeat> uncrewedSeats)
        {
            var names = (uncrewedSeats ?? Enumerable.Empty<ShipCrewSeat>())
                .Where(x => x != ShipCrewSeat.Pilot && x != ShipCrewSeat.Invalid)
                .Distinct()
                .OrderBy(x => x)
                .Select(ShipCrewSeats.GetSeatName)
                .ToList();
            if (names.Count == 0)
                return string.Empty;

            var list = names.Count == 1
                ? names[0]
                : $"{string.Join(", ", names.Take(names.Count - 1))} or {names[^1]}";
            var noun = names.Count == 1 ? "station" : "stations";
            return $"Nobody works the {list} {noun}, so the modules there stay offline. " +
                   "Bring crew aboard or post droid crew from the ship's computer.";
        }

        /// <summary>
        /// The seats whose fitted station modules nobody works: a seat with at least one fitted module where
        /// <paramref name="isSeatWorked"/> says no player or droid is at it.
        /// </summary>
        public static List<ShipCrewSeat> GetUncrewedSeats(ShipStatus status, System.Func<ShipCrewSeat, bool> isSeatWorked)
        {
            var seats = new List<ShipCrewSeat>();
            if (status == null)
                return seats;

            foreach (var (row, _) in Rows)
            {
                foreach (var slot in GetRowModules(status, row).Keys)
                {
                    var seat = GetSeat(status.Size, status.SlotTags, ShipStatCalculator.GetHotbarSlot(row, slot));
                    if (seat != ShipCrewSeat.Pilot && !seats.Contains(seat) && !isSeatWorked(seat))
                        seats.Add(seat);
                }
            }

            return seats;
        }

        private static Dictionary<int, ShipStatus.ShipStatusModule> GetRowModules(ShipStatus status, ShipModulePowerType row) => row switch
        {
            ShipModulePowerType.High => status.HighPowerModules ?? new Dictionary<int, ShipStatus.ShipStatusModule>(),
            ShipModulePowerType.Mid => status.MidPowerModules ?? new Dictionary<int, ShipStatus.ShipStatusModule>(),
            _ => status.LowPowerModules ?? new Dictionary<int, ShipStatus.ShipStatusModule>(),
        };

        /// <summary>A row's station slots as "3-4 Gunner" groups: runs of consecutive slots that share a seat.</summary>
        private static List<string> GetRowGroups(ShipSize size, IReadOnlyDictionary<int, ShipSlotTag> tags, ShipModulePowerType row)
        {
            var groups = new List<string>();
            var start = 0;
            var end = 0;
            var current = ShipCrewSeat.Pilot;

            void Flush()
            {
                if (current == ShipCrewSeat.Pilot)
                    return;

                var range = start == end ? $"{start}" : $"{start}-{end}";
                groups.Add($"{range} {ShipCrewSeats.GetSeatName(current)}");
            }

            for (var slot = 1; slot <= 10; slot++)
            {
                var hotbarSlot = ShipStatCalculator.GetHotbarSlot(row, slot);
                var seat = tags.ContainsKey(hotbarSlot) ? GetSeat(size, tags, hotbarSlot) : ShipCrewSeat.Pilot;
                if (seat == current && seat != ShipCrewSeat.Pilot)
                {
                    end = slot;
                    continue;
                }

                Flush();
                current = seat;
                start = slot;
                end = slot;
            }

            Flush();
            return groups;
        }
    }
}
