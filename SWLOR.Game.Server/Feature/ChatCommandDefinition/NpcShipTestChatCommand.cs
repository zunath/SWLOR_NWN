using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    /// <summary>
    /// Test-server /spawnnpc: spawns any NPC ship in front of the caller's ship so testers can fight a ship without
    /// finding it in the world. It exists only on a server whose SWLOR_ENVIRONMENT is explicitly test (every player) or
    /// dev (Admin); production never registers it, and neither does an unset or mistyped environment.
    /// </summary>
    public class NpcShipTestChatCommand : IChatCommandListDefinition
    {
        /// <summary>How far ahead of the caller's ship the spawned ships appear, in meters.</summary>
        public const float SpawnDistance = 25f;

        /// <summary>The ring several spawned ships stand on, in meters.</summary>
        public const float SpawnSpread = 6f;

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
                .Description($"Test server: spawns an NPC ship in front of you, by name or tag, such as /spawnnpc Derriphan Destroyer or /spawnnpc t1fighter 3 (up to {NpcShipSpawnRules.MaxCount}).")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) => NpcShipSpawnRules.TryParse(args, out _, out _, out var error) ? string.Empty : error)
                .Action((user, target, location, args) =>
                {
                    NpcShipSpawnRules.TryParse(args, out var query, out var count, out _);
                    if (!Space.IsPlayerInSpaceMode(user))
                    {
                        SendMessageToPC(user, ColorToken.Red("Fly a ship in space to spawn NPC ships."));
                        return;
                    }

                    var matches = NpcShipSpawnRules.Find(RevampNpcShipCatalog.Ships, query);
                    if (matches.Count == 0)
                    {
                        SendMessageToPC(user, ColorToken.Red($"No NPC ship matches '{query}'. Try part of its name, such as /spawnnpc destroyer."));
                        return;
                    }

                    if (matches.Count > 1)
                    {
                        var lines = matches.Take(NpcShipSpawnRules.MaxListed).Select(NpcShipSpawnRules.Describe).ToList();
                        if (matches.Count > NpcShipSpawnRules.MaxListed)
                            lines.Add($"...and {matches.Count - NpcShipSpawnRules.MaxListed} more. Add words to narrow it down.");
                        SendMessageToPC(user, $"{matches.Count} NPC ships match '{query}'. Spawn one by its tag, such as /spawnnpc {matches[0].CreatureTag}:\n" +
                                              string.Join("\n", lines));
                        return;
                    }

                    var ship = matches[0];
                    var spawned = Spawn(user, ship.CreatureTag, count);
                    if (spawned == 0)
                    {
                        SendMessageToPC(user, ColorToken.Red($"{ship.Name} ({ship.CreatureTag}) could not be created."));
                        return;
                    }

                    Log.Write(LogGroup.DM, $"Player '{GetName(user)}' ({GetObjectUUID(user)}) used spawnnpc to spawn {spawned}x {ship.CreatureTag} in {GetResRef(GetArea(user))}.");
                    SendMessageToPC(user, $"Spawned {spawned}x {NpcShipSpawnRules.Describe(ship)}, {SpawnDistance:0} m ahead.");
                });
        }

        /// <summary>Creates <paramref name="count"/> ships of <paramref name="tag"/> ahead of the caller, facing them. Returns how many were made.</summary>
        private static int Spawn(uint user, string tag, int count)
        {
            var area = GetArea(user);
            var position = GetPosition(user);
            var facing = GetFacing(user);
            var radians = facing * Math.PI / 180.0;
            var centerX = position.X + (float)(Math.Cos(radians) * SpawnDistance);
            var centerY = position.Y + (float)(Math.Sin(radians) * SpawnDistance);

            var spawned = 0;
            for (var index = 0; index < count; index++)
            {
                var (x, y) = SignatureSiteRules.RingOffset(index, count, SpawnSpread);
                var ship = CreateObject(ObjectType.Creature, tag, Location(area, Vector3(centerX + x, centerY + y, position.Z), (facing + 180f) % 360f));
                if (GetIsObjectValid(ship))
                    spawned++;
            }

            return spawned;
        }
    }
}
