using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    /// <summary>
    /// Test-server /spawnnpc: spawns NPCs in front of the caller so testers can fight or inspect them without finding
    /// them in the world. On foot it spawns any creature blueprint, set up as the DM creator sets up its creatures; a
    /// pilot in space spawns NPC ships, and crew aboard a ship in space cannot use it. It exists only on a server whose
    /// SWLOR_ENVIRONMENT is explicitly test or dev, where every player can use it; production never registers it, and
    /// neither does an unset or mistyped environment.
    /// </summary>
    public class NpcSpawnTestChatCommand : IChatCommandListDefinition
    {
        /// <summary>How far ahead of the caller's ship spawned ships appear, in meters.</summary>
        public const float ShipSpawnDistance = 25f;

        /// <summary>The ring several spawned ships stand on, in meters.</summary>
        public const float ShipSpawnSpread = 6f;

        /// <summary>How far ahead of the caller spawned creatures appear on foot, in meters.</summary>
        public const float CreatureSpawnDistance = 5f;

        /// <summary>The ring several spawned creatures stand on, in meters.</summary>
        public const float CreatureSpawnSpread = 2f;

        private readonly ChatCommandBuilder _builder = new();

        public Dictionary<string, ChatCommandDetail> BuildChatCommands()
        {
            var settings = ApplicationSettings.Get();
            return BuildChatCommands(settings.ServerEnvironment, settings.ServerEnvironmentIsExplicit);
        }

        public Dictionary<string, ChatCommandDetail> BuildChatCommands(ServerEnvironmentType environment, bool environmentIsExplicit)
        {
            if (!ShipyardTestChatCommand.IsAvailable(environment, environmentIsExplicit))
                return new Dictionary<string, ChatCommandDetail>();

            SpawnNpc();

            return _builder.Build();
        }

        private void SpawnNpc()
        {
            _builder.Create("spawnnpc")
                .Description($"Test server: spawns an NPC in front of you by name or tag, such as /spawnnpc kath hound or /spawnnpc kath_hound 3 (up to {NpcSpawnRules.MaxCount}). In space it spawns NPC ships, such as /spawnnpc Derriphan Destroyer.")
                // Registration already keeps it off every server but an explicit test or dev one, so every player there can use it.
                .Permissions(AuthorizationLevel.All)
                .Validate((user, args) => NpcSpawnRules.TryParse(args, out _, out _, out var error) ? string.Empty : error)
                .Action((user, target, location, args) =>
                {
                    NpcSpawnRules.TryParse(args, out var query, out var count, out _);
                    if (Space.IsFlyingOwnShip(user))
                        SpawnShips(user, query, count);
                    else if (Space.IsPlayerInSpaceMode(user))
                        // A crew member keeps space mode at a station or viewport aboard the pilot's ship.
                        SendMessageToPC(user, ColorToken.Red("Only the pilot can spawn NPCs while the ship is in space."));
                    else
                        SpawnCreatures(user, query, count);
                });
        }

        private static void SpawnShips(uint user, string query, int count)
        {
            var matches = NpcSpawnRules.Find(NpcSpawnRules.Ships(RevampNpcShipCatalog.Ships), query, x => x.CreatureTag, x => x.Name);
            if (matches.Count == 0)
            {
                var creatures = NpcSpawnRules.Find(GroundCreatures(), query, x => x.Resref, x => x.Name);
                SendMessageToPC(user, ColorToken.Red(creatures.Count > 0
                    ? $"'{query}' is not an NPC ship. Land to spawn creatures."
                    : $"No NPC ship matches '{query}'. Try part of its name, such as /spawnnpc destroyer."));
                return;
            }

            if (matches.Count > 1)
            {
                ListMatches(user, query, matches.Select(x => (x.CreatureTag, NpcSpawnRules.Describe(x))).ToList(), "NPC ships");
                return;
            }

            var ship = matches[0];
            var spawned = SpawnAhead(user, ship.CreatureTag, count, ShipSpawnDistance, ShipSpawnSpread, null);
            Report(user, spawned, ship.CreatureTag, $"{ship.Name} ({ship.CreatureTag})", NpcSpawnRules.Describe(ship), ShipSpawnDistance);
        }

        private static void SpawnCreatures(uint user, string query, int count)
        {
            var matches = NpcSpawnRules.Find(GroundCreatures(), query, x => x.Resref, x => x.Name);
            if (matches.Count == 0)
            {
                var ships = NpcSpawnRules.Find(RevampNpcShipCatalog.Ships, query, x => x.CreatureTag, x => x.Name);
                SendMessageToPC(user, ColorToken.Red(ships.Count > 0
                    ? $"'{query}' is an NPC ship. Fly a ship in space to spawn it."
                    : $"No NPC matches '{query}'. Try part of its name, such as /spawnnpc hound."));
                return;
            }

            if (matches.Count > 1)
            {
                ListMatches(user, query, matches.Select(x => (x.Resref, NpcSpawnRules.Describe(x))).ToList(), "NPCs");
                return;
            }

            var creature = matches[0];
            var spawned = SpawnAhead(user, creature.Resref, count, CreatureSpawnDistance, CreatureSpawnSpread, created =>
            {
                // The same setup as a creature from the DM creator: preparation can add items, such as claws, so it runs first.
                Spawn.PrepareDMSpawnedCreature(created);
                DMActions.MakeInventoryUndroppable(created);
            });
            Report(user, spawned, creature.Resref, $"{creature.Name} ({creature.Resref})", NpcSpawnRules.Describe(creature), CreatureSpawnDistance);
        }

        private static List<DMBlueprint> GroundCreatures() =>
            NpcSpawnRules.GroundCreatures(
                DMBlueprintCatalog.GetPalette(DMBlueprintCategory.Creatures, DMBlueprintSource.Custom).Blueprints,
                RevampNpcShipCatalog.Ships);

        private static void ListMatches(uint user, string query, List<(string Key, string Line)> matches, string noun)
        {
            var lines = matches.Take(NpcSpawnRules.MaxListed).Select(x => x.Line).ToList();
            if (matches.Count > NpcSpawnRules.MaxListed)
                lines.Add($"...and {matches.Count - NpcSpawnRules.MaxListed} more. Add words to narrow it down.");
            SendMessageToPC(user, $"{matches.Count} {noun} match '{query}'. Spawn one by its tag, such as /spawnnpc {matches[0].Key}:\n" +
                                  string.Join("\n", lines));
        }

        private static void Report(uint user, int spawned, string resref, string name, string description, float distance)
        {
            if (spawned == 0)
            {
                SendMessageToPC(user, ColorToken.Red($"{name} could not be created."));
                return;
            }

            Log.Write(LogGroup.DM, $"Player '{GetName(user)}' ({GetObjectUUID(user)}) used spawnnpc to spawn {spawned}x {resref} in {GetResRef(GetArea(user))}.");
            SendMessageToPC(user, $"Spawned {spawned}x {description}, {distance:0} m ahead.");
        }

        /// <summary>
        /// Creates <paramref name="count"/> creatures of <paramref name="resref"/> on a ring <paramref name="distance"/>
        /// ahead of the caller, facing them, and runs <paramref name="prepare"/> on each. Returns how many were made.
        /// </summary>
        private static int SpawnAhead(uint user, string resref, int count, float distance, float spread, Action<uint> prepare)
        {
            var area = GetArea(user);
            var position = GetPosition(user);
            var facing = GetFacing(user);
            var radians = facing * Math.PI / 180.0;
            var centerX = position.X + (float)(Math.Cos(radians) * distance);
            var centerY = position.Y + (float)(Math.Sin(radians) * distance);

            var spawned = 0;
            for (var index = 0; index < count; index++)
            {
                var (x, y) = SignatureSiteRules.RingOffset(index, count, spread);
                var created = CreateObject(ObjectType.Creature, resref, Location(area, Vector3(centerX + x, centerY + y, position.Z), (facing + 180f) % 360f));
                if (!GetIsObjectValid(created))
                    continue;

                prepare?.Invoke(created);
                spawned++;
            }

            return spawned;
        }
    }
}
