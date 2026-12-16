using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CurrencyService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using Player = SWLOR.Game.Server.Entity.Player;
using Race = SWLOR.Game.Server.Service.Race;

namespace SWLOR.Game.Server.Feature
{
    public class PlayerInitialization
    {
        /// <summary>
        /// Handles
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void InitializePlayer()
        {
            var player = GetEnteringObject();

            if (!GetIsPC(player) || GetIsDM(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId) ?? new Player(playerId);

            if (RequiresExistingPlayerRecord(dbPlayer))
            {
                Log.Write(LogGroup.Migration,
                    $"Refusing character initialization for {GetName(player)} [{playerId}]: no initialized record or validated creation intent exists.", true);
                BootPC(player, "Your character record could not be loaded. Please contact a server administrator.");
                return;
            }

            // Already been initialized. Don't do it again.
            if (!dbPlayer.CharacterInitializationPending && (dbPlayer.Version >= 1 || dbPlayer.Version == -1)) // Note: -1 signifies legacy characters. The Migration service handles upgrading legacy characters.
            {
                var changed = ReconcileBodyFrame(dbPlayer, Race.GetBodyFrame(player));
                // Echani made before the Echani language existed learn it at their next login.
                if (GetRacialType(player) == RacialType.Echani && Language.EnsureMastered(dbPlayer, SkillType.Echani))
                    changed = true;
                if (changed)
                    DB.Set(dbPlayer);

                if (PlayerDescriptor.EnsureUnknownDisplayName(player))
                    PlayerName.RefreshNameOverridesForPlayer(player);

                InitializeNativeCombatStats(player);
                ExecuteScript(ScriptName.OnCharacterInitAfter, OBJECT_SELF);
                Grip.Initialize(player);
                return;
            }

            try
            {
                dbPlayer = Migration.RunPlayerInitialization(dbPlayer, initializing =>
                {
                    InitializeNewCharacter(player, initializing);
                }, updated => DB.Set(updated),
                    () => GetLocalInt(player, Migration.PlayerFileVersionVariable),
                    version => Migration.SavePlayerFileCheckpoint(player, version));
            }
            catch (Exception exception)
            {
                Log.Write(LogGroup.Migration, $"Character initialization failed for {GetName(player)} [{playerId}]: {exception}", true);
                BootPC(player, "Your character setup could not be saved. Please reconnect or contact a server administrator.");
                return;
            }

            if (PlayerDescriptor.EnsureUnknownDisplayName(player))
                PlayerName.RefreshNameOverridesForPlayer(player);

            ExecuteScript(ScriptName.OnCharacterInitAfter, OBJECT_SELF);
            Grip.Initialize(player);
        }

        /// <summary>
        /// Brings the saved body frame in line with the frame of the character's species; true when it changed.
        /// A record restored or imported without the field reads as Humanoid. The socket and rebuild checks read the
        /// species while skill gains and the perk window read the saved frame, so a stale value would give one
        /// character two sets of skills.
        /// </summary>
        public static bool ReconcileBodyFrame(Player dbPlayer, BodyFrame frame)
        {
            if (dbPlayer.BodyFrame == frame)
                return false;

            dbPlayer.BodyFrame = frame;
            return true;
        }

        internal static bool RequiresExistingPlayerRecord(Player player)
        {
            // Saved level-one characters can look identical to newly created ones.
            // Only the engine's accepted creation request may authorize initialization.
            return player.Version == 0 && !player.CharacterInitializationPending;
        }

        internal static void InitializeNewCharacter(uint player, Player initializing)
        {
            var grantStartingTokens = initializing.Version == 0;
            ClearInventory(player);
            AutoLevelPlayer(player);
            InitializeSkills(player);
            RemoveNWNSpells(player);
            ResetFeatsToBaseline(player);
            // Saving-throw setters account for feats. Remove creation feats before
            // calculating the neutral baseline so their bonuses are not subtracted twice.
            InitializeNativeCombatStats(player);
            InitializeHotBar(player);
            AdjustStats(player, initializing);
            AdjustAlignment(player);
            InitializeLanguages(player, initializing);
            AssignRacialAppearance(player, initializing);
            GiveStartingItems(player);
            if (grantStartingTokens)
                GiveStartingTokens(initializing);
            AssignCharacterType(player, initializing);
            RegisterDefaultRespawnPoint(initializing);
            Stat.ApplyCreatureMovementRate(player);
        }

        public static void InitializeNativeCombatStats(uint player)
        {
            // Native PC loading recalculates BAB from class levels instead of
            // retaining the override established during initialization or rebuilding.
            CreaturePlugin.SetBaseAttackBonus(player, 1);
            InitializeSavingThrows(player);
        }

        private static void AutoLevelPlayer(uint player)
        {
            // Unfinished characters can still carry a retired character-creation class.
            var @class = GetClassByPosition(1, player);
            if (@class != ClassType.Standard && @class != ClassType.ForceSensitive)
                CreaturePlugin.SetClassByPosition(player, 0, ClassType.Standard);
            EnsureNativeLevels(player);
        }

        internal static bool EnsureNativeLevels(uint player)
        {
            if (GetHitDice(player) >= 40)
                return false;

            var @class = GetClassByPosition(1, player);
            if (!int.TryParse(Get2DAString("classes", "Package", (int)@class), out var package) ||
                package < 0 || package >= (int)Package.Invalid)
                throw new InvalidOperationException($"No leveling package is available for class {@class}.");

            // Capture original stats before we level up the player.
            var str = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Might);
            var con = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Vitality);
            var dex = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Perception);
            var @int = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Agility);
            var wis = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Willpower);
            var cha = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Social);

            try
            {
                SetXP(player, Math.Max(GetXP(player), 800000));
                while (GetHitDice(player) < 40)
                {
                    var previousLevel = GetHitDice(player);
                    // Saved characters can retain a package for a retired class.
                    LevelUpHenchman(player, @class, false, (Package)package);
                    if (GetHitDice(player) <= previousLevel)
                        throw new InvalidOperationException($"Unable to advance native character level {previousLevel} using class {@class}.");
                }
            }
            finally
            {
                // Native level-up ability increases are not SWLOR progression.
                CreaturePlugin.SetRawAbilityScore(player, AbilityType.Might, str);
                CreaturePlugin.SetRawAbilityScore(player, AbilityType.Vitality, con);
                CreaturePlugin.SetRawAbilityScore(player, AbilityType.Perception, dex);
                CreaturePlugin.SetRawAbilityScore(player, AbilityType.Agility, @int);
                CreaturePlugin.SetRawAbilityScore(player, AbilityType.Willpower, wis);
                CreaturePlugin.SetRawAbilityScore(player, AbilityType.Social, cha);
            }
            return true;
        }

        /// <summary>
        /// Keeps native NWN saving throw values neutral. SWLOR handles status resistance separately.
        /// </summary>
        /// <param name="player">The player to modify.</param>
        public static void InitializeSavingThrows(uint player)
        {
            CreaturePlugin.SetBaseSavingThrow(player, SavingThrow.Fortitude, 0);
            CreaturePlugin.SetBaseSavingThrow(player, SavingThrow.Reflex, 0);
            CreaturePlugin.SetBaseSavingThrow(player, SavingThrow.Will, 0);
        }

        /// <summary>
        /// Wipes a player's equipped items and inventory.
        /// </summary>
        /// <param name="player">The player to wipe an inventory for.</param>
        private static void ClearInventory(uint player)
        {
            using var disposal = new MigrationItemDisposal();
            var items = new HashSet<uint>();
            for (var slot = 0; slot < NumberOfInventorySlots; slot++)
            {
                var item = GetItemInSlot((InventorySlot)slot, player);
                if (!GetIsObjectValid(item)) continue;
                items.Add(item);
            }

            var inventory = GetFirstItemInInventory(player);
            while (GetIsObjectValid(inventory))
            {
                items.Add(inventory);
                inventory = GetNextItemInInventory(player);
            }
            foreach (var item in items)
                disposal.Remove(item);

            TakeGoldFromCreature(GetGold(player), player, true);
        }

        /// <summary>
        /// Initializes all player NWN skills to zero.
        /// </summary>
        /// <param name="player">The player to modify</param>
        public static void InitializeSkills(uint player)
        {
            for (var iCurSkill = 1; iCurSkill <= 27; iCurSkill++)
            {
                var skill = (NWNSkillType) (iCurSkill - 1);
                CreaturePlugin.SetSkillRank(player, skill, 0);
            }
        }

        /// <summary>
        /// Removes all NWN spells from a player.
        /// </summary>
        /// <param name="player">The player to modify.</param>
        private static void RemoveNWNSpells(uint player)
        {
            var @class = GetClassByPosition(1, player);
            for (var index = 0; index <= 255; index++)
            {
                CreaturePlugin.RemoveKnownSpell(player, @class, 0, index);
            }
        }

        public static void ClearFeats(uint player)
        {
            var numberOfFeats = CreaturePlugin.GetFeatCount(player);
            for (var currentFeat = numberOfFeats - 1; currentFeat >= 0; currentFeat--)
            {
                CreaturePlugin.RemoveFeat(player, CreaturePlugin.GetFeatByIndex(player, currentFeat));
            }
        }

        public static void ResetFeatsToBaseline(uint player)
        {
            ClearFeats(player);
            GrantBasicFeats(player);
        }

        public static void GrantBasicFeats(uint player)
        {
            CreaturePlugin.AddFeatByLevel(player, FeatType.ShieldProficiency, 1);
            CreaturePlugin.AddFeatByLevel(player, FeatType.WeaponProficiencyExotic, 1);
            CreaturePlugin.AddFeatByLevel(player, FeatType.WeaponProficiencyMartial, 1);
            CreaturePlugin.AddFeatByLevel(player, FeatType.WeaponProficiencySimple, 1);
            CreaturePlugin.AddFeatByLevel(player, FeatType.UncannyDodge1, 1);
            CreaturePlugin.AddFeatByLevel(player, FeatType.PropertyMenu, 1);
        }

        public static void InitializeHotBar(uint player)
        {
            var structureTool = PlayerQuickBarSlot.UseFeat(FeatType.PropertyMenu);

            PlayerPlugin.SetQuickBarSlot(player, 0, structureTool);
        }

        /// <summary>
        /// Modifies the player's unallocated SP, version, max HP, and other assorted stats.
        /// </summary>
        /// <param name="player">The player object</param>
        /// <param name="dbPlayer">The player entity.</param>
        private static void AdjustStats(uint player, Player dbPlayer)
        {
            dbPlayer.UnallocatedSP = Skill.StartingSkillPoints;
            dbPlayer.Version = Migration.GetLatestPlayerVersion();
            dbPlayer.Name = GetName(player);
            dbPlayer.BAB = 1;
            // A failed first export can retry with an already initialized record.
            Stat.AdjustPlayerMaxHP(dbPlayer, player, Stat.BaseHP - dbPlayer.MaxHP);
            Stat.AdjustPlayerMaxFP(dbPlayer, Stat.BaseFP - dbPlayer.MaxFP, player);
            Stat.AdjustPlayerMaxSTM(dbPlayer, Stat.BaseSTM - dbPlayer.MaxStamina, player);
            CreaturePlugin.SetBaseAttackBonus(player, 1);
            dbPlayer.HP = GetCurrentHitPoints(player);
            dbPlayer.FP = Stat.GetMaxFP(player, dbPlayer);
            dbPlayer.Stamina = Stat.GetMaxStamina(player, dbPlayer);

            dbPlayer.BaseStats[AbilityType.Might] = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Might);
            dbPlayer.BaseStats[AbilityType.Perception] = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Perception);
            dbPlayer.BaseStats[AbilityType.Vitality] = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Vitality);
            dbPlayer.BaseStats[AbilityType.Willpower] = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Willpower);
            dbPlayer.BaseStats[AbilityType.Agility] = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Agility);
            dbPlayer.BaseStats[AbilityType.Social] = CreaturePlugin.GetRawAbilityScore(player, AbilityType.Social);

            dbPlayer.RebuildComplete = true;
        }

        /// <summary>
        /// Modifies the player's alignment to Neutral/Neutral since we don't use alignment at all here.
        /// </summary>
        /// <param name="player">The player to object.</param>
        public static void AdjustAlignment(uint player)
        {
            CreaturePlugin.SetAlignmentLawChaos(player, 50);
            CreaturePlugin.SetAlignmentGoodEvil(player, 50);
        }

        /// <summary>
        /// Initializes all of the languages for a player based on their racial type.
        /// </summary>
        /// <param name="player">The player object.</param>
        /// <param name="dbPlayer">The player entity.</param>
        private static void InitializeLanguages(uint player, Player dbPlayer)
        {
            var race = GetRacialType(player);
            var languages = new List<SkillType>(new[] { SkillType.Basic });

            switch (race)
            {
                case RacialType.Bothan:
                    languages.Add(SkillType.Bothese);
                    break;
                case RacialType.Chiss:
                    languages.Add(SkillType.Cheunh);
                    break;
                case RacialType.Zabrak:
                    languages.Add(SkillType.Zabraki);
                    break;
                case RacialType.Wookiee:
                    languages.Add(SkillType.Shyriiwook);
                    break;
                case RacialType.Twilek:
                    languages.Add(SkillType.Twileki);
                    break;
                case RacialType.Cathar:
                    languages.Add(SkillType.Catharese);
                    break;
                case RacialType.Trandoshan:
                    languages.Add(SkillType.Dosh);
                    break;
                case RacialType.Cyborg:
                    languages.Add(SkillType.Droidspeak);
                    break;
                case RacialType.Mirialan:
                    languages.Add(SkillType.Mirialan);
                    break;
                case RacialType.MonCalamari:
                    languages.Add(SkillType.MonCalamarian);
                    break;
                case RacialType.Ugnaught:
                    languages.Add(SkillType.Ugnaught);
                    break;
                case RacialType.Togruta:
                    languages.Add(SkillType.Togruti);
                    break;
                case RacialType.Rodian:
                    languages.Add(SkillType.Rodese);
                    break;
                case RacialType.KelDor:
                    languages.Add(SkillType.KelDor);
                    break;
                case RacialType.Droid:
                case RacialType.Astromech:
                    languages.Add(SkillType.Droidspeak);
                    break;
                case RacialType.Nautolan:
                    languages.Add(SkillType.Nautila);
                    break;
                case RacialType.Ewok:
                    languages.Add(SkillType.Ewokese);
                    break;
                case RacialType.Echani:
                    languages.Add(SkillType.Echani);
                    break;
            }

            foreach (var language in languages)
            {
                Language.Master(dbPlayer, language);
            }
        }

        /// <summary>
        /// Assigns and stores the player's original racial appearance.
        /// This value is primarily used in the space system for switching between space and character modes.
        /// </summary>
        /// <param name="player">The player object</param>
        /// <param name="dbPlayer">The database entity</param>
        private static void AssignRacialAppearance(uint player, Player dbPlayer)
        {
            var raceAppearance = Race.GetDefaultAppearance(GetRacialType(player), GetGender(player));

            Race.SetDefaultRaceAppearance(player);
            dbPlayer.OriginalAppearanceType = raceAppearance.AppearanceType;
            dbPlayer.BodyFrame = Race.GetBodyFrame(player);

            // A voice offered to both genders has a row per gender; the character keeps the row the pickers list.
            var voice = GetSoundset(player);
            var listedVoice = Cache.GetListedSoundSetId(voice);
            if (listedVoice != voice)
                SetSoundset(player, listedVoice);

            if (dbPlayer.BodyFrame == BodyFrame.Astromech)
            {
                // Character creation offers every voice; an astromech starts with its own. It keeps an astromech
                // portrait picked there and gets the default one in place of any other.
                SetSoundset(player, Astromech.SoundSetId);
                var portrait = GetPortraitResRef(player);
                SetPortraitResRef(player, Astromech.IsAstromechPortrait(portrait) ? portrait : Astromech.DefaultPortrait);
            }
        }

        /// <summary>
        /// Gives the starting items to the player.
        /// </summary>
        /// <param name="player">The player to receive the starting items.</param>
        private static void GiveStartingItems(uint player)
        {
            var race = GetRacialType(player);
            uint CreateStarterItem(string resref)
            {
                var created = CreateItemOnObject(resref, player);
                if (!GetIsObjectValid(created) || GetItemPossessor(created) != player)
                    throw new InvalidOperationException($"The starting item {resref} could not be created.");
                return created;
            }
            // An astromech starts with a basic shock prod, as others start with a knife, basic plating in place of
            // clothes (its paint is the plating's dyes), and the same credits.
            if (Race.GetBodyFrame(race) == BodyFrame.Astromech)
            {
                SetItemCursedFlag(CreateStarterItem("am_w_prod_01"), true);
                var plating = CreateStarterItem(Astromech.StarterPlatingResref);
                CreaturePlugin.RunEquip(player, plating, InventorySlot.Chest);
                if (GetItemInSlot(InventorySlot.Chest, player) != plating)
                    throw new InvalidOperationException("The starting plating could not be equipped.");
                GiveGoldToCreature(player, 200);
                return;
            }

            var item = CreateStarterItem("survival_knife");
            SetName(item, "Survival Knife");
            SetItemCursedFlag(item, true);

            item = CreateStarterItem("fresh_bread");
            SetItemCursedFlag(item, true);

            var clothes = race == RacialType.Droid ? "dlarproto" :
                GetGender(player) == Gender.Female ? "traveler_f" : "traveler_m";
            item = CreateStarterItem(clothes);
            if (race != RacialType.Droid)
                SetName(item, "Traveler's Clothes");
            CreaturePlugin.RunEquip(player, item, InventorySlot.Chest);
            if (GetItemInSlot(InventorySlot.Chest, player) != item)
                throw new InvalidOperationException("The starting outfit could not be equipped.");

            GiveGoldToCreature(player, 200);
        }

        /// <summary>
        /// Grants a new character one free rebuild token to spend on a later respec
        /// and one language token to master a language of their choice.
        /// </summary>
        /// <param name="dbPlayer">The player entity</param>
        private static void GiveStartingTokens(Player dbPlayer)
        {
            dbPlayer.Currencies.TryGetValue(CurrencyType.RebuildToken, out var rebuildTokens);
            dbPlayer.Currencies[CurrencyType.RebuildToken] = rebuildTokens + 1;

            dbPlayer.Currencies.TryGetValue(CurrencyType.LanguageToken, out var languageTokens);
            dbPlayer.Currencies[CurrencyType.LanguageToken] = languageTokens + 1;
        }

        /// <summary>
        /// Sets the character type (either Standard or Force Sensitive) based on their character class.
        /// </summary>
        /// <param name="player">The player</param>
        /// <param name="dbPlayer">The player entity</param>
        private static void AssignCharacterType(uint player, Player dbPlayer)
        {
            var @class = GetClassByPosition(1, player);

            if (@class == ClassType.Standard)
                dbPlayer.CharacterType = CharacterType.Standard;
            else if (@class == ClassType.ForceSensitive)
                dbPlayer.CharacterType = CharacterType.ForceSensitive;
        }

        /// <summary>
        /// Sets the player's default respawn location to that of the waypoint with tag 'DTH_DEFAULT_RESPAWN_POINT'.
        /// If no waypoint by that tag can be found, an error will be logged.
        /// </summary>
        /// <param name="dbPlayer">The player's database entity.</param>
        private static void RegisterDefaultRespawnPoint(Player dbPlayer)
        {
            const string DefaultRespawnWaypointTag = "DTH_DEFAULT_RESPAWN_POINT";
            var waypoint = GetWaypointByTag(DefaultRespawnWaypointTag);

            if (!GetIsObjectValid(waypoint))
            {
                Log.Write(LogGroup.Error, $"Default respawn waypoint could not be located. Did you place a waypoint with the tag 'DTH_DEFAULT_RESPAWN_POINT'?");
                return;
            }

            var location = GetLocation(waypoint);
            var position = GetPositionFromLocation(location);
            var orientation = GetFacingFromLocation(location);
            var area = GetAreaFromLocation(location);
            var areaResref = GetResRef(area);

            dbPlayer.RespawnAreaResref = areaResref;
            dbPlayer.RespawnLocationX = position.X;
            dbPlayer.RespawnLocationY = position.Y;
            dbPlayer.RespawnLocationZ = position.Z;
            dbPlayer.RespawnLocationOrientation = orientation;
        }

    }
}
