using SWLOR.Game.Server.Core;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The loot tables and the loot a creature carries and drops: the logic that used to be static in
    /// <c>Service.Loot</c>, moved here unchanged, so the order and the number of random draws are what they were. The
    /// registered loot tables are this instance's state. The facade keeps the event handlers and forwards every call to
    /// the container's instance.
    /// </summary>
    public class LootService : ILootService
    {
        private readonly Dictionary<string, LootTable> _lootTables = new();
        private readonly LootAudit _audit = new();

        private const float CorpseLifespanSeconds = 360f;
        public const string CorpseBodyVariable = "CORPSE_BODY";
        private const string CorpseCopyItemVariable = "CORPSE_ITEM_COPY";

        private readonly IBeastCorpseInfo _beastCorpse;
        private readonly IItemService _item;
        private readonly IPerkService _perk;
        private readonly IStatService _stat;

        public LootService(IBeastCorpseInfo beastCorpse, IItemService item, IPerkService perk, IStatService stat)
        {
            _beastCorpse = beastCorpse;
            _item = item;
            _perk = perk;
            _stat = stat;
        }

        /// <summary>
        /// Describes an item a player is picking up off the ground while it still lies there (see <see cref="LootAudit"/>).
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemAcquireBefore)]
        public void BeforeAcquire() => _audit.BeforeAcquire();

        /// <summary>Writes the entry described before this acquisition if the item reached the player.</summary>
        [NWNEventHandler(ScriptName.OnItemAcquireAfter)]
        public void AfterAcquire() => _audit.AfterAcquire();

        /// <summary>Records an item a player took out of a container, a corpse, or a creature's inventory.</summary>
        [NWNEventHandler(ScriptName.OnModuleAcquire)]
        public void RecordTake() => _audit.RecordTake();

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterLootTables()
        {
            // Get all implementations of spawn table definitions.
            var types = GetLootTableDefinitionTypes();

            foreach (var type in types)
            {
                var instance = (ILootTableDefinition)Activator.CreateInstance(type);
                var builtTables = instance.BuildLootTables();

                foreach (var table in builtTables)
                {
                    if (string.IsNullOrWhiteSpace(table.Key))
                    {
                        Log.Write(LogGroup.Error, $"Loot table {table.Key} has an invalid key. Values must not be null or white space.");
                        continue;
                    }

                    if (_lootTables.ContainsKey(table.Key))
                    {
                        Log.Write(LogGroup.Error, $"Loot table {table.Key} has already been registered. Please make sure all spawn tables use a unique ID.");
                        continue;
                    }

                    _lootTables[table.Key] = table.Value;
                }
            }
        }

        /// <summary>
        /// The concrete loot table definitions of every loaded assembly. Searching the loaded assemblies needs the whole
        /// server, so a unit test overrides this with the definitions it wants registered. The default is the search
        /// <see cref="RegisterLootTables"/> always made, and it stays lazy: each definition is built when the loop reaches it.
        /// </summary>
        protected virtual IEnumerable<Type> GetLootTableDefinitionTypes()
        {
            return GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(ILootTableDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);
        }

        [NWNEventHandler(ScriptName.OnCreatureSpawnBefore)]
        public void SpawnStealLoot()
        {
            var creature = OBJECT_SELF;
            var lootTables = GetLootTableDetails(creature, "STEAL_LOOT_TABLE_");

            foreach (var lootTable in lootTables)
            {
                var (tableName, chance, attempts) = ParseLootTableArguments(lootTable);

                foreach (var item in SpawnLoot(creature, creature, tableName, chance, attempts))
                {
                    SetItemCursedFlag(item, true);
                    SetDroppableFlag(item, false);

                    SetLocalBool(item, "STEAL_ITEM", true);
                }
            }
        }

        /// <summary>
        /// Retrieves the name of the loot table, the chance to spawn an item, and the number of attempts
        /// by a given comma delimited loot table string.
        /// </summary>
        /// <param name="delimitedString">The comma delimited string </param>
        /// <returns>The table name, the percent chance, and the number of attempts</returns>
        private (string, int, int) ParseLootTableArguments(string delimitedString)
        {
            var data = delimitedString.Split(',');
            var tableName = data[0].Trim();
            var chance = 100;
            var attempts = 1;

            // Second argument: Chance to spawn
            if (data.Length > 1)
            {
                data[1] = data[1].Trim();
                if (!int.TryParse(data[1], out chance))
                {
                    Log.Write(LogGroup.Error, $"Loot Table with arguments '{delimitedString}', 'Chance' variable could not be processed. Must be an integer.");
                }
            }

            // Third argument: Attempts to pull from loot table
            if (data.Length > 2)
            {
                data[2] = data[2].Trim();
                if (!int.TryParse(data[2], out attempts))
                {
                    Log.Write(LogGroup.Error, $"Loot Table with arguments '{delimitedString}', 'Attempts' variable could not be processed. Must be an integer.");
                }
            }

            // Guards against bad data from builder.
            if (chance > 100)
                chance = 100;

            if (attempts <= 0)
                attempts = 1;

            return (tableName, chance, attempts);
        }

        private List<uint> SpawnLoot(uint source, uint receiver, string lootTableName, int chance, int attempts)
        {
            var creditFinderLevel = GetLocalInt(source, "CREDITFINDER_LEVEL");
            var creditPercentIncrease = creditFinderLevel * 0.2f;
            var rareBonusChance = GetLocalInt(source, "RARE_BONUS_CHANCE");

            var lootList = new List<uint>();
            var table = GetLootTableByName(lootTableName);
            if (rareBonusChance > 0 && table.IsRare)
            {
                chance += table.GetRareChanceBonus(rareBonusChance);
            }
            for (int x = 1; x <= attempts; x++)
            {
                if (Random.D100(1) > chance) continue;

                var item = table.GetRandomItemWithRareBonus(rareBonusChance);
                var quantity = Random.Next(item.MaxQuantity) + 1;

                // CreditFinder perk - Increase the quantity of gold found.
                if (item.Resref == "nw_it_gold001")
                {
                    quantity += (int)(quantity * creditPercentIncrease);
                }

                var loot = CreateItemOnObject(item.Resref, receiver, quantity);
                lootList.Add(loot);

                item.OnSpawn?.Invoke(loot);
                _audit.RecordLootTableItem(source, receiver, lootTableName, loot, item.Resref, quantity);
            }

            return lootList;
        }

        public void SpawnLoot(uint source, uint receiver, string lootTablePrefix)
        {
            var lootTableEntries = GetLootTableDetails(source, lootTablePrefix);
            foreach (var entry in lootTableEntries)
            {
                var delimitedString = GetLocalString(source, entry);
                var (tableName, chance, attempts) = ParseLootTableArguments(delimitedString);

                SpawnLoot(source, receiver, tableName, chance, attempts);
            }
        }

        [NWNEventHandler(ScriptName.OnCreatureDeathBefore)]
        public void SpawnLootOnCreatureDeath()
        {
            SpawnLoot(OBJECT_SELF, OBJECT_SELF, "LOOT_TABLE_");
        }

        public LootTable GetLootTableByName(string name)
        {
            if (!_lootTables.ContainsKey(name))
                throw new Exception($"Loot table '{name}' is not registered. Did you enter the right name?");

            return _lootTables[name];
        }

        public bool LootTableExists(string name)
        {
            return _lootTables.ContainsKey(name);
        }

        /// <summary>
        /// Returns all of the loot table details found on a creature's local variables.
        /// </summary>
        /// <param name="creature">The creature to search.</param>
        /// <param name="lootTablePrefix">The prefix of the loot tables to look for.</param>
        /// <returns>A list of loot table details.</returns>
        private IEnumerable<string> GetLootTableDetails(uint creature, string lootTablePrefix)
        {
            var lootTables = new List<string>();

            int index = 1;
            var localVariableName = lootTablePrefix + index;
            var localVariable = GetLocalString(creature, localVariableName);

            while (!string.IsNullOrWhiteSpace(localVariable))
            {
                localVariable = GetLocalString(creature, localVariableName);
                if (string.IsNullOrWhiteSpace(localVariable)) break;

                lootTables.Add(localVariableName);

                index++;
                localVariableName = lootTablePrefix + index;
            }

            return lootTables;
        }

        [NWNEventHandler(ScriptName.OnItemHit)]
        public void MarkCreditfinderAndTreasureHunterOnTarget()
        {
            RecordWeaponHitFindBonuses(OBJECT_SELF, GetSpellTargetObject());
        }

        public void RecordWeaponHitFindBonuses(uint attacker, uint target)
        {
            if (GetIsPC(target) || GetIsDM(target))
                return;

            var currentCreditFinder = GetLocalInt(target, "CREDITFINDER_LEVEL");
            var currentTreasureHunter = GetLocalInt(target, "RARE_BONUS_CHANCE");

            var creditFinderLevel = GetPerkLevel(attacker, PerkType.CreditFinder);
            var treasureHunterLevel = GetPerkLevel(attacker, PerkType.TreasureHunter) * 10;
            var rareBonusChance = Math.Max(
                treasureHunterLevel,
                GetStatAdjustment(attacker, StatType.RareItemFindChance));

            if (creditFinderLevel > currentCreditFinder)
            {
                SetLocalInt(target, "CREDITFINDER_LEVEL", creditFinderLevel);
            }

            if (rareBonusChance > currentTreasureHunter)
            {
                SetLocalInt(target, "RARE_BONUS_CHANCE", rareBonusChance);
            }
        }

        /// <summary>
        /// A creature's perk level. <c>Perk.GetPerkLevel</c> reads the database for a player and the native engine for a
        /// droid or a beast, which a unit test cannot run, so a test overrides this.
        /// </summary>
        protected virtual int GetPerkLevel(uint creature, PerkType perkType)
        {
            return _perk.GetPerkLevel(creature, perkType);
        }

        /// <summary>
        /// A creature's stat adjustment. <c>Stat.GetStatAdjustment</c> adds up perks, status effects and temporary
        /// modifiers from the database and the native engine, which a unit test cannot run, so a test overrides this.
        /// </summary>
        protected virtual int GetStatAdjustment(uint creature, StatType stat)
        {
            return _stat.GetStatAdjustment(creature, stat);
        }

        [NWNEventHandler(ScriptName.OnCreatureDeathBefore)]
        public void ProcessCorpse()
        {
            var self = OBJECT_SELF;
            SetIsDestroyable(false);

            var area = GetArea(self);
            var position = GetPosition(self);
            var facing = GetFacing(self);
            var lootPosition = CorpsePlacement.GetLootPosition(
                position,
                GetAreaSize(Dimension.Width, area) * 10f,
                GetAreaSize(Dimension.Height, area) * 10f,
                ground => GetGroundHeight(Location(area, ground, 0f)));
            var spawnLocation = Location(area, lootPosition, facing);
            var npcStats = _stat.GetNPCStats(self);

            var container = CreateObject(ObjectType.Placeable, "corpse", spawnLocation);
            SetLocalObject(container, CorpseBodyVariable, self);
            SetName(container, $"{GetName(self)}'s Corpse");
            SetLocalInt(container, IBeastCorpseInfo.BeastTypeVariable, GetLocalInt(self, IBeastCorpseInfo.BeastTypeVariable));
            SetLocalInt(container, IBeastCorpseInfo.BeastLevelVariable, npcStats.Level);

            AssignCommand(container, () =>
            {
                var gold = GetGold(self);
                TakeGoldFromCreature(gold, self);
            });

            // Dump equipped items in container
            for (var slot = 0; slot < NumberOfInventorySlots; slot++)
            {
                if (slot == (int)InventorySlot.CreatureArmor ||
                    slot == (int)InventorySlot.CreatureBite ||
                    slot == (int)InventorySlot.CreatureLeft ||
                    slot == (int)InventorySlot.CreatureRight)
                    continue;

                var item = GetItemInSlot((InventorySlot)slot, self);
                if (GetIsObjectValid(item) && !GetItemCursedFlag(item) && GetDroppableFlag(item))
                {
                    var copy = CopyItem(item, container, true);

                    if (slot == (int)InventorySlot.Head ||
                        slot == (int)InventorySlot.Chest)
                    {
                        SetLocalObject(copy, CorpseCopyItemVariable, item);
                    }
                    else
                    {
                        DestroyObject(item);
                    }
                }
            }

            for (var item = GetFirstItemInInventory(self); GetIsObjectValid(item); item = GetNextItemInInventory(self))
            {
                if (GetIsObjectValid(item) && !GetItemCursedFlag(item) && GetDroppableFlag(item))
                {
                    CopyItem(item, container, true);
                    DestroyObject(item);
                }
            }

            ScheduleCorpseCleanup(container);
        }

        private void ScheduleCorpseCleanup(uint placeable)
        {
            DelayCommand(CorpseLifespanSeconds, () =>
            {
                if (!GetIsObjectValid(placeable))
                    return;

                var body = GetLocalObject(placeable, CorpseBodyVariable);
                AssignCommand(body, () => SetIsDestroyable());

                for (var item = GetFirstItemInInventory(body); GetIsObjectValid(item); item = GetNextItemInInventory(body))
                {
                    DestroyObject(item);
                }
                DestroyObject(body);

                for (var item = GetFirstItemInInventory(placeable); GetIsObjectValid(item); item = GetNextItemInInventory(placeable))
                {
                    DestroyObject(item);
                }
                DestroyObject(placeable);
            });
        }

        /// <summary>
        /// When a hot reload has activated a new build: every corpse and DNA extraction corpse the old build left gets its cleanup again.
        /// The cleanup was a closure the reload dropped; without it the corpse, its items and the body it keeps would stay until the
        /// server restarts. Each corpse gets the full lifespan again from the reload.
        /// </summary>
        [ReloadHook(ReloadHookPhase.Resume)]
        public void ResumeCorpseCleanupForReload(IReadOnlyList<uint> players)
        {
            var corpses = new List<uint>();
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                for (var placeable = GetFirstObjectInArea(area, ObjectType.Placeable); GetIsObjectValid(placeable);
                     placeable = GetNextObjectInArea(area, ObjectType.Placeable))
                {
                    if (GetIsObjectValid(GetLocalObject(placeable, CorpseBodyVariable)))
                        corpses.Add(placeable);
                }
            }

            foreach (var corpse in corpses)
            {
                ScheduleCorpseCleanup(corpse);
            }
        }

        [NWNEventHandler(ScriptName.OnCorpseClosed)]
        public void CloseCorpseContainer()
        {
            var container = OBJECT_SELF;
            var firstItem = GetFirstItemInInventory(container);
            var corpseOwner = GetLocalObject(container, CorpseBodyVariable);
            var beastTypeId = GetLocalInt(container, IBeastCorpseInfo.BeastTypeVariable);
            var level = GetLocalInt(container, IBeastCorpseInfo.BeastLevelVariable);

            if (!GetIsObjectValid(firstItem))
            {
                DestroyObject(container);

                if (beastTypeId <= 0)
                {
                    AssignCommand(corpseOwner, () =>
                    {
                        SetIsDestroyable();
                    });
                }
                else
                {
                    var beastType = (BeastType)beastTypeId;
                    var beastName = GetBeastName(beastType);
                    var extractCorpse = CreateObject(ObjectType.Placeable, IBeastCorpseInfo.ExtractCorpseObjectResref, GetLocation(container));
                    SetLocalObject(extractCorpse, CorpseBodyVariable, corpseOwner);
                    SetLocalInt(extractCorpse, IBeastCorpseInfo.BeastTypeVariable, beastTypeId);
                    SetLocalInt(extractCorpse, IBeastCorpseInfo.BeastLevelVariable, level);

                    AssignCommand(extractCorpse, () =>
                    {
                        ScheduleCorpseCleanup(extractCorpse);
                    });
                    SetName(extractCorpse, $"Extract DNA: {beastName}");
                }
            }
        }

        /// <summary>
        /// The name of a beast type. <c>IBeastCorpseInfo.GetBeastName</c> reads the beast cache the module load fills,
        /// which a unit test does not load, so a test overrides this.
        /// </summary>
        protected virtual string GetBeastName(BeastType type)
        {
            return _beastCorpse.GetBeastName(type);
        }

        [NWNEventHandler(ScriptName.OnCorpseDisturbed)]
        public void DisturbCorpseContainer()
        {
            var looter = GetLastDisturbed();
            var item = GetInventoryDisturbItem();
            var type = GetInventoryDisturbType();

            AssignCommand(looter, () =>
            {
                ActionPlayAnimation(Animation.LoopingGetLow, 1.0f, 1.0f);
            });

            if (type == DisturbType.Added)
            {
                _item.ReturnItem(looter, item);
                SendMessageToPC(looter, "You cannot place items inside of corpses.");
            }
            else if (type == DisturbType.Removed)
            {
                var copy = GetLocalObject(item, CorpseCopyItemVariable);

                if (GetIsObjectValid(copy))
                {
                    DestroyObject(copy);
                }

                DeleteLocalObject(item, CorpseCopyItemVariable);
            }
        }
    }
}
