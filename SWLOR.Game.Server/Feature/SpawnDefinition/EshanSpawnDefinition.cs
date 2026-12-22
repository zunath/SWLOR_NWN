using System.Collections.Generic;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.SpawnDefinition
{
    public class EshanSpawnDefinition : ISpawnListDefinition
    {
        private readonly SpawnTableBuilder _builder = new();

        public Dictionary<string, SpawnTable> BuildSpawnTables()
        {
            EshanSilverwoodExpanse();
            EshanWinterMarches();
            EshanBattlegrounds();
            EshanNeoCrusaderBase();
            EshanScraplandCaves();
            EshanShattervein();
            EshanShimmerdeep();
            EshanCinderheartNexus();
            EshanUnderways();

            return _builder.Build();
        }

        private void EshanSilverwoodExpanse()
        {
            _builder.Create("ESHAN_SILVERWOOD_EXPANSE", "Eshan - Silverwood Expanse")
                .AddSpawn(ObjectType.Creature, "esh_direwolf")
                .WithFrequency(100)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_frostwolf")
                .WithFrequency(60)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_wolfalpha")
                .WithFrequency(10)
                .RandomlyWalks()
                .ReturnsHome();

            _builder.Create("ESHAN_GORAK_VESH", "Eshan - Gorak Vesh")
                .AddSpawn(ObjectType.Creature, "esh_gorakvesh")
                .WithFrequency(1)
                .ReturnsHome()
                .RespawnDelay(61, 160);
        }

        private void EshanWinterMarches()
        {
            _builder.Create("ESHAN_WINTER_MARCHES", "Eshan - Winter Marches")
                .AddSpawn(ObjectType.Creature, "esh_nc_scout")
                .WithFrequency(100)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_hunter")
                .WithFrequency(70)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_vanguard")
                .WithFrequency(50)
                .RandomlyWalks()
                .ReturnsHome();
        }

        private void EshanBattlegrounds()
        {
            _builder.Create("ESHAN_BATTLEGROUNDS", "Eshan - Battlegrounds")
                .AddSpawn(ObjectType.Creature, "esh_nc_heavy")
                .WithFrequency(100)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_medic")
                .WithFrequency(80)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_captain")
                .WithFrequency(40)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_sunguard")
                .WithFrequency(20)
                .RandomlyWalks()
                .ReturnsHome();
        }

        private void EshanNeoCrusaderBase()
        {
            _builder.Create("ESHAN_NEOCRUSADER_BASE", "Eshan - Ruined Garrison")
                .AddSpawn(ObjectType.Creature, "esh_nc_vanguard")
                .WithFrequency(100)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_heavy")
                .WithFrequency(80)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_medic")
                .WithFrequency(55)
                .RandomlyWalks()
                .ReturnsHome()

                .AddSpawn(ObjectType.Creature, "esh_nc_captain")
                .WithFrequency(25)
                .RandomlyWalks()
                .ReturnsHome();
        }

        private void EshanShimmerdeep()
        {
            _builder.Create("ESHAN_SHIMMERDEEP_ECHAOLM", "Eshan - Shimmerdeep Echa'olm")
                .AddSpawn(ObjectType.Creature, "esh_echaolm")
                .WithFrequency(100)
                .RandomlyWalks()
                .ReturnsHome();
        }

        private void EshanShattervein()
        {
            _builder.Create("ESHAN_SHATTERVEIN_WOLVES", "Eshan - Shattervein Wolves")
                .AddSpawn(ObjectType.Creature, "esh_veinwolf")
                .WithFrequency(100)
                .ReturnsHome();

            _builder.Create("ESHAN_SHATTERVEIN_WARDEN", "Eshan - Crystal Den Warden")
                .AddSpawn(ObjectType.Creature, "esh_veinboss")
                .WithFrequency(100)
                .ReturnsHome()
                .RespawnDelay(61, 160);
        }

        private void EshanCinderheartNexus()
        {
            _builder.Create("eu_nx_boss", "Eshan - Cinderheart Wyrm")
                .AddSpawn(ObjectType.Creature, "esh_nx_wyrm")
                .WithFrequency(100)
                .ReturnsHome()
                .RespawnDelay(61, 160);
        }

        private void EshanUnderways()
        {
            _builder.Create("eu_sn_smuggler", "Eshan - Sluice Nine Smuggler")
                .AddSpawn(ObjectType.Creature, "esh_scrap_smug")
                .ReturnsHome()
                .SpawnAction(spawn => DeleteLocalInt(spawn, "QUEST_NPC_GROUP_ID"));

            _builder.Create("eu_sn_hauler", "Eshan - Sluice Nine Hauler")
                .AddSpawn(ObjectType.Creature, "fdy_hauler")
                .ReturnsHome()
                .SpawnAction(spawn =>
                {
                    // A repurposed hauler is not part of Hutlar's hunts or recipe economy.
                    DeleteLocalInt(spawn, "QUEST_NPC_GROUP_ID");
                    SetLocalString(spawn, "LOOT_TABLE_1", "ESHAN_SLUICE_HAULER,100,1");
                    for (var slot = 2; slot <= 5; slot++)
                        DeleteLocalString(spawn, $"LOOT_TABLE_{slot}");
                    SetDescription(spawn, "A heavy-lift droid reprogrammed to protect freight waiting for inspection.");
                });

            _builder.Create("eu_sn_sentry", "Eshan - Freight Sentry")
                .AddSpawn(ObjectType.Creature, "fdy_sentry")
                .ReturnsHome()
                .SpawnAction(spawn =>
                {
                    SetName(spawn, "Freight Sentry");
                    SetDescription(spawn, "A surplus intake droid posted between bonded freight stacks. Its crate scanner has been wired to the trigger circuit.");
                    DeleteLocalInt(spawn, "QUEST_NPC_GROUP_ID");
                    SetLocalString(spawn, "LOOT_TABLE_1", "ESHAN_SLUICE_SENTRY,100,1");
                    for (var slot = 2; slot <= 5; slot++)
                        DeleteLocalString(spawn, $"LOOT_TABLE_{slot}");
                });

            _builder.Create("eu_vd_wolf", "Eshan - Veiled Descent Wolves")
                .AddSpawn(ObjectType.Creature, "esh_veinwolf")
                .ReturnsHome();

            _builder.Create("eu_dp_echaolm", "Eshan - Drowned Prism Echa'olm")
                .AddSpawn(ObjectType.Creature, "esh_echaolm")
                .ReturnsHome();

            AddUnderwayCache("eu_sn_cache", "eu_sn_rations", "Stolen Farmlands Supplies", "ESHAN_SLUICE_FARMLANDS",
                "A broken seal bears the Eshan Farmlands freight mark. Flour sacks and padded egg trays are hidden beneath a false cargo tally.");
            AddUnderwayCache("eu_vd_cache", "eu_vd_salvage", "Veiled Descent Salvage Cache", "ESHAN_VEILED_SALVAGE");
            AddUnderwayCache("eu_dp_cache", "eu_dp_survey", "Drowned Prism Survey Cache", "ESHAN_PRISM_SURVEY");
        }

        private void AddUnderwayCache(string waypointTag, string tag, string name, string lootTable,
            string description = "An old salvage case. Its contents can be recovered by searching it.")
        {
            _builder.Create(waypointTag, name)
                .ResourceDespawnDelay(120)
                .AddSpawn(ObjectType.Placeable, "cz220_cache")
                .SpawnAction(spawn =>
                {
                    SetName(spawn, name);
                    SetTag(spawn, tag);
                    SetDescription(spawn, description);
                    SetLocalString(spawn, "SCAVENGE_POINT_LOOT_TABLE_NAME", lootTable);
                });
        }

        private void EshanScraplandCaves()
        {
            _builder.Create("ESHAN_SCRAPLAND_CAVES", "Eshan - Scrapland Caves")
                .AddSpawn(ObjectType.Creature, "esh_scrap_smug")
                .WithFrequency(100)
                .RandomlyWalks()
                .ReturnsHome();
        }
    }
}
