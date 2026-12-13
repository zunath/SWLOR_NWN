using System.Collections.Generic;
using Newtonsoft.Json;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.AstromechService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.CurrencyService;
using SWLOR.Game.Server.Service.FactionAgentService;
using SWLOR.Game.Server.Service.FactionService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.PlayerMarketService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.KeyItemService;
using SWLOR.Game.Server.Service.NPCService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.PlayerListService;
using SWLOR.Game.Server.Service.PvpCombatService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.TaxiService;
using SWLOR.Game.Server.Service.TradeService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Entity
{
    [JsonCachedAcrossFrames]
    public class Player: EntityBase
    {
        public const int DefaultOutfitSlotLimit = 25;
        public const int DefaultDisguiseSlotLimit = 1;
        public const int DefaultMarketListingLimit = 25;

        public Player()
        {
            Init();
        }

        public Player(string id)
        {
            Init();
            Id = id;
        }

        private void Init()
        {
            Settings = new PlayerSettings();
            RacialStat = AbilityType.Invalid;
            BaseStats = new Dictionary<AbilityType, int>
            {
                {AbilityType.Vitality, 0},
                {AbilityType.Might, 0},
                {AbilityType.Social, 0},
                {AbilityType.Perception, 0},
                {AbilityType.Agility, 0},
                {AbilityType.Willpower, 0}
            };
            UpgradedStats = new Dictionary<AbilityType, int>
            {
                {AbilityType.Vitality, 0},
                {AbilityType.Might, 0},
                {AbilityType.Social, 0},
                {AbilityType.Perception, 0},
                {AbilityType.Agility, 0},
                {AbilityType.Willpower, 0}
            };

            Defenses = Combat.CreateDefaultDefenseValues();

            Resistances = Resistance.CreateDefaultResistanceValues();

            ActiveShipId = Guid.Empty.ToString();
            UnknownDisplayName = string.Empty;
            CDKey = string.Empty;
            AccountName = string.Empty;
            IsUsingDualPistolMode = false;
            EmoteStyle = EmoteStyle.Regular;
            MovementRate = 1.0f;
            MapPins = new Dictionary<string, List<MapPin>>();
            MapProgressions = new Dictionary<string, string>();
            RoleplayProgress = new RoleplayProgress();
            Skills = new Dictionary<SkillType, PlayerSkill>();
            Perks = new Dictionary<PerkType, int>();
            RecastTimes = new Dictionary<RecastGroup, DateTime>();
            EncounterCooldowns = new Dictionary<string, DateTime>();
            Quests = new Dictionary<string, PlayerQuest>();
            UnlockedPerks = new Dictionary<PerkType, DateTime>();
            UnlockedRecipes = new Dictionary<RecipeType, DateTime>();
            CraftedRecipes = new Dictionary<RecipeType, DateTime>();
            CraftMinigameHelpSeen = new Dictionary<CraftMinigameType, DateTime>();
            SelectedCraftingStyles = new Dictionary<SkillType, PerkType>();
            HeldCraftItems = new List<string>();
            PendingCraftReturns = new List<PendingCraftReturn>();
            PendingCraftXp = new Dictionary<SkillType, int>();
            PaidExperimentJobs = new HashSet<string>();
            PendingScavengeFinds = new Dictionary<string, int>();
            ScavengeFindsAwaitingRoom = new Dictionary<string, int>();
            PendingHarvestReturns = new List<PendingHarvestReturn>();
            HarvestAwaitingRoom = new Dictionary<string, int>();
            LearnedTechniques = new Dictionary<FeatType, DateTime>();
            StarportDeparturePasses = new Dictionary<string, DateTime>();
            CityDepartures = new Dictionary<string, DateTime>();
            EquippedTechniques = new List<FeatType>();
            MimicryLoadouts = new List<MimicryLoadout>();
            CharacterType = CharacterType.Invalid;
            KeyItems = new Dictionary<KeyItemType, DateTime>();
            Guilds = new Dictionary<GuildType, PlayerGuild>();
            Factions = new Dictionary<FactionType, PlayerFactionStanding>();
            TaxiDestinations = new Dictionary<int, List<TaxiDestinationType>>();
            ObjectVisibilities = new Dictionary<string, VisibilityType>();
            WindowGeometries = new Dictionary<GuiWindowType, GuiRectangle>();
            AppearanceScale = 1.0f;
            HeadAppearanceScale = 1.0f;
            Control = new Dictionary<SkillType, int>();
            Craftsmanship = new Dictionary<SkillType, int>();
            CPBonus = new Dictionary<SkillType, int>();
            Currencies = new Dictionary<CurrencyType, int>();
            OutfitSlotLimit = DefaultOutfitSlotLimit;
            DisguiseSlotLimit = DefaultDisguiseSlotLimit;
            MarketListingLimit = DefaultMarketListingLimit;
            ActiveDisguiseId = string.Empty;
            UndisguisedPortraitId = -1;
            UndisguisedPortraitResref = string.Empty;
            UndisguisedSoundSetId = -1;
            UndisguisedDescription = string.Empty;
            HasUndisguisedDescriptionSnapshot = false;
            PlayerListFlags = new List<PlayerListFlagType>();
            PvpCombatRequests = new PvpCombatRequests();
            PaidShipSaleIds = new List<string>();
            LastAgentPurchaseId = string.Empty;
        }


        [Indexed]
        public int Version { get; set; }
        /// <summary>
        /// The newest character-file migration whose changes to this record are saved. A character file still
        /// behind it is upgraded again without changing the record a second time.
        /// </summary>
        public int CharacterFileVersion { get; set; }
        /// <summary>Messages from a character upgrade, shown to the player at their next login.</summary>
        public List<string> UpgradeNotices { get; set; } = new();
        /// <summary>
        /// The journal entries whose change to this record (an XP price paid at the Civic Exchange) it holds, saved in the same write as
        /// the change (<see cref="Service.TransferService.TransferReceipts"/>). Older records load without any.
        /// </summary>
        public List<string> TransferReceipts { get; set; } = new();
        public bool CharacterInitializationPending { get; set; }
        [Indexed]
        public string Name { get; set; }
        public int MaxHP { get; set; }
        public int MaxFP { get; set; }
        public int MaxStamina { get; set; }
        public int HP { get; set; }
        public int FP { get; set; }
        public int Stamina { get; set; }
        public int TemporaryFoodHP { get; set; }
        public int BAB { get; set; }

        [Indexed]
        public string LocationAreaResref { get; set; }
        public float LocationX { get; set; }
        public float LocationY { get; set; }
        public float LocationZ { get; set; }
        public float LocationOrientation { get; set; }
        public float RespawnLocationX { get; set; }
        public float RespawnLocationY { get; set; }
        public float RespawnLocationZ { get; set; }
        public float RespawnLocationOrientation { get; set; }
        [Indexed]
        public string RespawnAreaResref { get; set; }

        /// <summary>
        /// A player city's Medical Center the player registered at. Its instance takes priority over
        /// <see cref="RespawnAreaResref"/>, which stays as the fallback when the building is gone or not loaded.
        /// </summary>
        public string RespawnPropertyId { get; set; }

        // Set while the player is at a DM-hosted event they joined through /events.
        public HostedEventReturnPoint EventReturnPoint { get; set; }
        public int UnallocatedXP { get; set; }
        public int UnallocatedSP { get; set; }
        public int UnallocatedAP { get; set; }
        public int TotalSPAcquired { get; set; }
        public int TotalAPAcquired { get; set; }
        public int RegenerationTick { get; set; }
        public int HPRegen { get; set; }
        public int FPRegen { get; set; }
        public int STMRegen { get; set; }
        public int XPDebt { get; set; }
        public int DMXPBonus { get; set; }
        [Indexed]
        public bool IsDeleted { get; set; }
        public bool IsUsingDualPistolMode { get; set; }
        public DateTime? DatePerkRefundAvailable { get; set; }
        [Indexed]
        public CharacterType CharacterType { get; set; }
        public EmoteStyle EmoteStyle { get; set; }
        public string SerializedHotBar { get; set; }
        // Kept until a login confirms the character file contains the restored hot bar.
        public string PerformanceSavedHotBar { get; set; }
        public int PerformanceHotBarRestoreSequence { get; set; }
        public string ActiveShipId { get; set; }

        /// <summary>
        /// Why a ship this player flew was lost while they were logged out (a failed Rift Run, or leaving a Wild Space
        /// fight), or empty: the XP debt a pilot destroyed online takes is applied, with this message, at the next login.
        /// </summary>
        public string PendingShipLossMessage { get; set; } = string.Empty;

        /// <summary>
        /// The ship whose crew station or viewport the character is at, or empty. Saved so a character who
        /// disconnects at a station is put back on their feet at the next login. Older records read as empty.
        /// </summary>
        public string ActiveCrewShipId { get; set; } = string.Empty;
        [Indexed]
        public string UnknownDisplayName { get; set; }
        // Account details recorded at each login so staff tools can show them for offline characters.
        [Indexed]
        public string CDKey { get; set; }
        [Indexed]
        public string AccountName { get; set; }
        public DateTime? LastLoginDate { get; set; }
        public AppearanceType OriginalAppearanceType { get; set; }
        public float MovementRate { get; set; }
        public int CombatReadiness { get; set; }
        public int MarketTill { get; set; }

        /// <summary>
        /// Ship sales whose proceeds are already in <see cref="MarketTill"/>, saved with the till so a sale that a
        /// restart left owed is paid once. An entry goes once the ship record no longer owes it. Older records load
        /// with none.
        /// </summary>
        public List<string> PaidShipSaleIds { get; set; }

        /// <summary>
        /// The last faction agent store purchase whose tokens were taken, saved with the tokens, so a purchase whose item
        /// the character file holds is charged once, at the next login if a restart came first. Older records load empty.
        /// </summary>
        public string LastAgentPurchaseId { get; set; }

        /// <summary>
        /// The last exchange sale whose Piloting XP was given (<see cref="Service.TradeService.PendingTrade.Xp"/>), so a sale's
        /// XP is given once, at the next login if a restart came first. Older records load empty.
        /// </summary>
        public string LastTradeXpId { get; set; }

        /// <summary>
        /// The space lockbox grants whose agent intel was kept last, saved with the intel, so a grant kept again after a
        /// restart adds none. Older records load empty.
        /// </summary>
        public List<string> KeptLockboxGrantIds { get; set; } = new();
        public int OutfitSlotLimit { get; set; }
        public int DisguiseSlotLimit { get; set; }
        public int MarketListingLimit { get; set; }
        [Indexed]
        public string CitizenPropertyId { get; set; }

        /// <summary>
        /// When the character became a citizen of <see cref="CitizenPropertyId"/>, reset each time it joins a city. A
        /// character may vote in an election only if this is at or before the time registration opened. Null when the
        /// character is not a citizen.
        /// </summary>
        public DateTime? CitizenSinceUtc { get; set; }

        /// <summary>
        /// The 7-day departure passes (Player City Revamp, "Who may use the Bank and Starport") by city id: when the character last had a
        /// ship docked at that city's Starport while allowed to use it. Until 7 days after that time the character may still use the
        /// Starport's flights terminal to leave, whatever happened to their access since.
        /// </summary>
        public Dictionary<string, DateTime> StarportDeparturePasses { get; set; }

        /// <summary>
        /// When the character stopped being a citizen of a city, by city id (Player City Revamp, "Livestock"): the 7 days after which the
        /// mayor can send the animals they left in that city's corrals away start here. An entry ends when the character rejoins the
        /// city. Older records load empty.
        /// </summary>
        public Dictionary<string, DateTime> CityDepartures { get; set; }

        /// <summary>The id of the latest city election result this character has read at login.</summary>
        public string SeenElectionResultId { get; set; }

        /// <summary>The id of the latest planetary council summons this character has read. Older records load empty.</summary>
        public string SeenCouncilSummonsId { get; set; }
        public int PropertyOwedTaxes { get; set; }

        /// <summary>
        /// The city and week ("cityId|upkeep date") of the last citizenship fee added to <see cref="PropertyOwedTaxes"/>, so a
        /// weekly check interrupted by a restart charges no citizen twice. Older records load empty.
        /// </summary>
        public string CitizenshipFeeChargedFor { get; set; }
        public int Attack { get; set; }
        public int Accuracy { get; set; }
        public int ForceAttack { get; set; }
        public int Evasion { get; set; }
        public int Stealth { get; set; }
        public int Detection { get; set; }
        public int TrapBonus { get; set; }
        public int TrapDisarm { get; set; }
        public int PoisonBonus { get; set; }
        public int Lockpicking { get; set; }
        public bool RebuildComplete { get; set; }
        public string ActiveBeastId { get; set; }
        public string ActiveDisguiseId { get; set; }
        public int UndisguisedPortraitId { get; set; }
        public string UndisguisedPortraitResref { get; set; }
        public int UndisguisedSoundSetId { get; set; }
        public string UndisguisedDescription { get; set; }
        public bool HasUndisguisedDescriptionSnapshot { get; set; }
        // Player list flags for the undisguised identity; each disguise keeps its own.
        public List<PlayerListFlagType> PlayerListFlags { get; set; }

        /// <summary>
        /// When the character accepted the one-time notice that cities can post bounties on the character's own identity
        /// (Player City Revamp, "Conflict and PvP"); each disguise keeps its own. Unset for everyone at launch, so nobody can
        /// be targeted before accepting.
        /// </summary>
        public DateTime? BountyNoticeAcceptedUtc { get; set; }

        /// <summary>When a city bounty on the character's own identity was last claimed. Each disguise keeps its own.</summary>
        public DateTime? LastBountyClaimedUtc { get; set; }

        /// <summary>
        /// Flag and identity changes the player asked for while their PvP combat window was open, applied when it ends.
        /// Older records load empty.
        /// </summary>
        public PvpCombatRequests PvpCombatRequests { get; set; }

        /// <summary>The freight contracts the player holds (plan section 13). Older records load with none.</summary>
        public List<FreightContract> FreightContracts { get; set; } = new();

        /// <summary>The freight offers the player took this hour and the last, so one offer cannot be taken twice.</summary>
        public List<string> FreightOffersTaken { get; set; } = new();

        /// <summary>The faction agent missions the player holds (plan section 29), with their terms. Older records load with none.</summary>
        public List<AgentMission> AgentMissions { get; set; } = new();

        /// <summary>The agent offers the player took today and yesterday, so one offer cannot be taken twice.</summary>
        public List<string> AgentOffersTaken { get; set; } = new();

        /// <summary>Agent intel from sliced data cans: each opens one intel lead on a faction agent's board.</summary>
        public int AgentIntel { get; set; }


        public PlayerSettings Settings { get; set; }
        public Dictionary<SkillType, int> Control { get; set; }
        public Dictionary<SkillType, int> Craftsmanship { get; set; }
        public Dictionary<SkillType, int> CPBonus { get; set; }
        public AbilityType RacialStat { get; set; }
        public Dictionary<AbilityType, int> BaseStats { get; set; }
        public Dictionary<AbilityType, int> UpgradedStats { get; set; }
        public RoleplayProgress RoleplayProgress { get; set; }
        public Dictionary<string, List<MapPin>> MapPins { get; set; }
        public Dictionary<string, string> MapProgressions { get; set; }
        public Dictionary<SkillType, PlayerSkill> Skills { get; set; }
        public Dictionary<PerkType, int> Perks { get; set; }
        public Dictionary<RecastGroup, DateTime> RecastTimes { get; set; }
        public Dictionary<string, DateTime> EncounterCooldowns { get; set; }
        public Dictionary<string, PlayerQuest> Quests { get; set; }
        public Dictionary<PerkType, DateTime> UnlockedPerks { get; set; }
        public Dictionary<RecipeType, DateTime> UnlockedRecipes { get; set; }
        public Dictionary<RecipeType, DateTime> CraftedRecipes { get; set; }

        /// <summary>
        /// The Hull Designs this character unlocked with Design Schematics (plan section 7), keyed
        /// "ship deed tag:appearance" (<c>HullDesignRules.Key</c>). Older records load empty.
        /// </summary>
        public Dictionary<string, DateTime> UnlockedHullDesigns { get; set; } = new();

        /// <summary>
        /// Keys of the retired space item records already refunded to this character's market till by server migration
        /// #30 (<c>LegacySpaceItemSweep.Pay</c>). A refund is written here with the credits in one save, before the
        /// record it came from is converted, so a migration that stops partway never pays a record twice or loses it.
        /// </summary>
        public List<string> RetiredSpaceRefunds { get; set; } = new();
        // The craft in progress, with the materials it took. Null when the player is not crafting.
        public CraftSessionRecord ActiveCraftSession { get; set; }
        // Serialized items a settled craft could not return because the inventory was full.
        public List<string> HeldCraftItems { get; set; }
        // Items a craft put in the inventory that the character file may not hold yet, each with the file sequence it needs.
        // See CraftSessionLifecycle for how a login settles them.
        public List<PendingCraftReturn> PendingCraftReturns { get; set; }
        // Station fees (a Shipyard's, space revamp) the player paid whose station treasury is not credited yet. See CraftSessionLifecycle.
        public List<PendingStationFee> PendingStationFees { get; set; }
        // Credits deposited toward a Capital hull's construction escrow whose job has not taken them yet, each with the file sequence of
        // its payment. See CapitalConstruction for how they are credited once a character file holds them.
        public List<PendingConstructionDeposit> PendingConstructionDeposits { get; set; }
        // Skill XP a settled craft earned while its player was dead, by skill. It is given once the player is alive again, at a
        // respawn, a login or the next crafting window.
        public Dictionary<SkillType, int> PendingCraftXp { get; set; }
        // The ids of research jobs whose experiment XP has been added to PendingCraftXp, saved in the same write as the XP. This is the
        // record that the XP is paid; the job's own XpGranted flag only follows it. An id leaves the set when its job is deleted.
        // See ResearchExperimentPayout.
        public HashSet<string> PaidExperimentJobs { get; set; }
        // What a Search board found, by item resref and quantity, while its visit has not ended. A server restart loses the board and its
        // site, so the next login gives these to the player. Empty when no board is in progress.
        public Dictionary<string, int> PendingScavengeFinds { get; set; }
        // The craft file sequence of the return that gave PendingScavengeFinds to the player, kept until a character file holds it; 0 when
        // the finds have not been given yet.
        public int PendingScavengeReturnSequence { get; set; }
        // Search finds that could not be given to the player because their inventory had no room, by item resref and quantity. They are
        // kept apart from PendingScavengeFinds (which a board in progress overwrites and which carries the return stamp) and are tried
        // again at a respawn, a login and the start of the next visit. Records saved before this existed hold null, which means none.
        public Dictionary<string, int> ScavengeFindsAwaitingRoom { get; set; }
        // Prospecting harvest units paid out that the character file may not hold yet, each with the file sequence it needs.
        // See HarvestReturnJournal for how a login settles them.
        public List<PendingHarvestReturn> PendingHarvestReturns { get; set; }
        // Prospecting harvest units that had no room in the inventory, by resref. They wait here, never on the ground, and are given
        // at the next harvest or login that has room.
        public Dictionary<string, int> HarvestAwaitingRoom { get; set; }
        // When the player first opened each crafting minigame, which is when its help page opened by itself.
        public Dictionary<CraftMinigameType, DateTime> CraftMinigameHelpSeen { get; set; }
        // The crafting style the crafter selected for each crafting skill, named by the style's perk. The style's status effect is
        // applied again from this after a death or a login, and a refunded or rebuilt perk clears its entry. Records saved before
        // styles were remembered have no entry.
        public Dictionary<SkillType, PerkType> SelectedCraftingStyles { get; set; }
        public Dictionary<FeatType, DateTime> LearnedTechniques { get; set; }
        public List<FeatType> EquippedTechniques { get; set; }
        public List<MimicryLoadout> MimicryLoadouts { get; set; }
        public string ActiveMimicryLoadoutId { get; set; } = string.Empty;
        // The class names of the stances and toggles to apply again at the next login, saved when a server restart boots everyone.
        // Records saved before this existed hold null, which means none.
        public List<string> TogglesToRestore { get; set; }
        public Dictionary<KeyItemType, DateTime> KeyItems{ get; set; }
        public Dictionary<GuildType, PlayerGuild> Guilds { get; set; }
        public Dictionary<FactionType, PlayerFactionStanding> Factions { get; set; }
        public Dictionary<int, List<TaxiDestinationType>> TaxiDestinations { get; set; }
        public Dictionary<string, VisibilityType> ObjectVisibilities { get; set; }
        public Dictionary<CombatDamageType, int> Defenses { get; set; }
        public Dictionary<ResistanceType, int> Resistances { get; set; }
        public Dictionary<GuiWindowType, GuiRectangle> WindowGeometries { get; set; }
        public List<ExtraHotbar> ExtraHotbars { get; set; } = new();
        public Dictionary<CurrencyType, int> Currencies { get; set; }
        public float AppearanceScale { get; set; }
        public float HeadAppearanceScale { get; set; }
        // Null means no tint snapshot exists yet; an empty snapshot records cleared RGB overrides.
        public Dictionary<string, int> CreatureTintOverrides { get; set; }

        /// <summary>
        /// The kind of body the character has, set from its species at creation and checked on each login.
        /// </summary>
        public BodyFrame BodyFrame { get; set; }
    }

    public class MapPin
    {
        public int Id { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public string Note { get; set; }
    }

    public class RoleplayProgress
    {
        public int RPPoints { get; set; }
        public ulong TotalRPExpGained { get; set; }
        public ulong SpamMessageCount { get; set; }
        public ulong OOCMessageCount { get; set; }
        public ulong OOCMessagesSinceLastDistribution { get; set; }
        public DateTime? OOCAllowanceDay { get; set; }
        public int DailyOOCMessageCount { get; set; }
        public int DailyDMPresentOOCMessageCount { get; set; }
        public int DailyEventAreaOOCMessageCount { get; set; }
        public int PendingOOCPenaltySteps { get; set; }
    }

    public class PlayerSkill
    {
        public int Rank { get; set; }
        public int XP { get; set; }
        public bool IsLocked { get; set; }

        /// <summary>
        /// The rank this skill stops gaining at, and never decays below. Null means no limit.
        /// </summary>
        public int? RankLimit { get; set; }
    }

    public class PlayerQuest
    {
        public int CurrentState { get; set; }
        public int TimesCompleted { get; set; }
        public DateTime? DateLastCompleted { get; set; }

        public Dictionary<NPCGroupType, int> KillProgresses { get; set; } = new Dictionary<NPCGroupType, int>();
        public Dictionary<string, int> ItemProgresses { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> CombatProgresses { get; set; } = new();
    }

    public class PlayerSettings
    {
        public int? BattleThemeId { get; set; }
        public int? PersonalMusicTrackId { get; set; }
        public bool DisplayAchievementNotification { get; set; }
        public bool ShowHelmet { get; set; }
        public bool ShowCloak { get; set; }
        public bool IsSubdualModeEnabled { get; set; }
        public bool DisplayServerResetReminders { get; set; }
        public bool? ShowDescriptorsForNamedPlayers { get; set; }
        public bool? ShowOwnDescriptor { get; set; }
        public bool? ScrambleAccountName { get; set; }
        public bool? DisplayCommsOutOfRangeWarnings { get; set; }
        public bool DisplayCooldownFloatingText { get; set; }
        public bool SelfQuickCastEnabled { get; set; }
        public bool EnemyQuickCastEnabled { get; set; }
        public bool? DisplayEventAnnouncements { get; set; }
        // IANA zone id from PlayerTimeZones. Null (records saved before this existed) means UTC.
        public string TimeZoneId { get; set; }

        // The market categories switched off in the market search, kept as exclusions so a category added later still shows.
        // Empty means no filter. Records saved before this existed hold null, which means the same.
        public HashSet<MarketCategoryType> MarketExcludedCategories { get; set; }

        // When enabled, Stamina and FP are shown as thin bars overlaid on the character portrait
        // instead of the standalone HP/STM/FP window docked in the lower-right corner.
        public bool? PortraitVitals { get; set; }
        public Dictionary<SkillType, PlayerColor> LanguageChatColors { get; set; }
        public PlayerColor OOCChatColor { get; set; }
        public PlayerColor EmoteChatColor { get; set; }

        public PlayerSettings()
        {
            DisplayAchievementNotification = true;
            ShowHelmet = true;
            ShowCloak = true;
            IsSubdualModeEnabled = false;
            DisplayServerResetReminders = true;
            ShowDescriptorsForNamedPlayers = true;
            ShowOwnDescriptor = true;
            ScrambleAccountName = true;
            DisplayCommsOutOfRangeWarnings = true;
            DisplayEventAnnouncements = true;
            PortraitVitals = true;

            LanguageChatColors = new Dictionary<SkillType, PlayerColor>();
        }
    }

    public class PlayerColor
    {
        public byte Red { get; set; }
        public byte Green { get; set; }
        public byte Blue { get; set; }

        public PlayerColor(byte red, byte green, byte blue)
        {
            Red = red;
            Green = green;
            Blue = blue;
        }
    }

    public class PlayerGuild
    {
        public int Rank { get; set; }
        public int Points { get; set; }
    }

    public class PlayerFactionStanding
    {
        public int Standing { get; set; }
        public int Points { get; set; }
    }
}
