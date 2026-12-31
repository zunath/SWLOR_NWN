using System.Collections.Generic;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SnippetService;
using SWLOR.Game.Server.Service.ShuttleService;

namespace SWLOR.Game.Server.Feature.SnippetDefinition
{
    public class TransportationSnippetDefinition: ISnippetListDefinition
    {
        private readonly SnippetBuilder _builder = new SnippetBuilder();
        public Dictionary<string, SnippetDetail> BuildSnippets()
        {
            // Conditions
            _builder.Create("condition-has-shuttle-ticket")
                .Description("Checks whether the player already has a shuttle booking.")
                .Phrase("the player has a shuttle ticket")
                .NegatedPhrase("the player has no shuttle ticket")
                .AppearsWhenAction((player, args) => ShuttlePayment.HasBooking(Shuttle.GetRide(GetObjectUUID(player))));

            // Actions
            _builder.Create("action-check-shuttle-ticket")
                .Description("Checks the player's saved shuttle payment before offering a ticket.")
                .Phrase("checks the player's shuttle payment")
                .ActionsTakenAction((player, args) => Shuttle.TryGetPassengerRide(player, out _));

            _builder.Create("action-buy-nar-ticket")
                .Description("Books Roy Moss's one-way shuttle ticket from Viscara to Nar Shaddaa.")
                .Phrase("books a one-way ticket to Nar Shaddaa through Roy Moss")
                .ActionsTakenAction((player, args) => Shuttle.TryPurchaseTicket(player,
                    PlanetType.Viscara, PlanetType.SmugglersMoon, string.Empty, 0f, throughRoyMoss: true));

            ActionTeleport("action-teleport", false);
            ActionTeleport("action-teleport-out-of-combat", true);

            return _builder.Build();
        }

        private void ActionTeleport(string snippetId, bool requireOutOfCombat)
        {
            _builder.Create(snippetId)
                .Description("Teleports a player to the waypoint with the specified tag.")
                .Phrase("sends the player to {waypointTag}")
                .Argument("waypointTag", SnippetArgumentType.WaypointTag)
                .ActionsTakenAction((player, args) =>
                {
                    if (requireOutOfCombat && (GetIsInCombat(player) || Enmity.HasEnmity(player)))
                    {
                        SendMessageToPC(player, "You are in combat.");
                        return false;
                    }

                    if (args.Length <= 0)
                    {
                        var Error = $"'{snippetId}' requires a waypoint tag argument.";
                        SendMessageToPC(player, Error);
                        Log.Write(LogGroup.Error, Error);
                        return false;
                    }

                    var waypointTag = args[0];
                    var waypoint = GetWaypointByTag(waypointTag);

                    if (!GetIsObjectValid(waypoint))
                    {
                        var error = $"Could not locate waypoint with tag '{waypointTag}' for snippet '{snippetId}'";
                        SendMessageToPC(player, error);
                        Log.Write(LogGroup.Error, error);
                        return false;
                    }

                    var location = GetLocation(waypoint);
                    AssignCommand(player, () => ActionJumpToLocation(location));
                    return true;
                });
        }
    }
}
