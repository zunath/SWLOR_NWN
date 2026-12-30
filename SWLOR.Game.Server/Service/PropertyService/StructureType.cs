namespace SWLOR.Game.Server.Service.PropertyService
{
    public enum StructureType
    {
        [Structure("Invalid",
            "",
            "Invalid",
            false,
            0)]
        Invalid = 0,
        [Structure("Obelisk, Large",
            "x0_obelisk",
            "",
            true,
            1)]
        ObeliskLarge = 4,
        [Structure("Jukebox",
            "jukebox",
            "",
            true,
            1)]
        Jukebox = 5,
        [Structure("Obelisk, Small",
            "nw_plc_seaobelsk",
            "",
            true,
            1)]
        ObeliskSmall = 6,
        [Structure("Ladder, Light",
            "x0_weatheredladd",
            "",
            true,
            1)]
        LadderLight = 7,
        [Structure("Ladder, Dark",
            "x0_ladder",
            "",
            true,
            1)]
        LadderDark = 8,
        [Structure("Statue, Huge",
            "x2_plc_statue_h",
            "",
            true,
            1)]
        StatueHuge = 9,
        [Structure("Mining Well",
            "x2_plc_minewell",
            "",
            true,
            1)]
        MiningWell = 10,
        [Structure("Campfire",
            "plc_campfr",
            "",
            true,
            1)]
        Campfire = 11,
        [Structure("Statue, Wizard",
            "x3_plc_gg001",
            "",
            true,
            1)]
        StatueWizard = 12,
        [Structure("Gong",
            "plc_gong",
            "",
            true,
            1)]
        Gong = 13,
        [Structure("Statue, Monster",
            "plc_statue3",
            "",
            true,
            1)]
        StatueMonster = 14,
        [Structure("Table, Darkwood",
            "zep_table001",
            "",
            true,
            1)]
        TableDarkwood = 15,
        [Structure("Table, Coffee, Shelf",
            "_mdrn_pl_table20",
            "",
            true,
            1)]
        TTableCoffeeShelf = 16,
        [Structure("Brazier, Stone",
            "plc_brazier",
            "",
            true,
            1)]
        BrazierStone = 17,
        [Structure("Statue, Guardian",
            "plc_statue1",
            "",
            true,
            1)]
        StatueGuardian = 18,
        [Structure("Doorway, Metal",
            "x0_doormetal",
            "",
            true,
            1)]
        DoorwayMetal = 19,
        [Structure("Flaming Statue",
            "x2_plc_statue_fl",
            "",
            true,
            1)]
        FlamingStatue = 20,
        [Structure("Brazier, Round",
            "x3_plc_brazier",
            "",
            true,
            1)]
        BrazierRound = 21,
        [Structure("Pedestal",
            "plc_pedestal",
            "",
            true,
            1)]
        Pedestal = 22,
        [Structure("Rope Coil",
            "nw_plc_ropecoil1",
            "",
            true,
            1)]
        RopeCoil = 23,
        [Structure("Statue, Wyvern ",
            "x3_plc_statuew",
            "",
            true,
            1)]
        StatueWyvern = 24,
        [Structure("Pedestal, Evil",
            "x3_plc_pedestal",
            "",
            true,
            1)]
        PedestalEvil = 25,
        [Structure("Birdbath",
            "plc_birdbath",
            "",
            true,
            1)]
        Birdbath = 26,
        [Structure("Sphinx Statue",
            "x0_sphinxstatue",
            "",
            true,
            1)]
        SphinxStatue = 27,
        [Structure("Mining Well Platform",
            "x2_plc_minewellb",
            "",
            true,
            1)]
        MiningWellPlatform = 28,
        [Structure("Pedestal, Sword",
            "x3_plc_pedsword",
            "",
            true,
            1)]
        PedestalSword = 29,
        [Structure("Doorway, Stone",
            "x0_stonewalldoor",
            "",
            true,
            1)]
        DoorwayStone = 30,
        [Structure("Female Statue",
            "x2_plc_statue_f",
            "",
            true,
            1)]
        FemaleStatue = 31,
        [Structure("Gnomish Contraption",
            "plc_gnomcntrptn",
            "",
            true,
            1)]
        GnomishContraption = 32,
        [Structure("Pillar, Stone",
            "plc_pillar3",
            "",
            true,
            1)]
        PillarStone = 33,
        [Structure("Lamp, Bars",
            "_mdrn_pl_lghtpl4",
            "",
            true,
            1)]
        LampBars = 34,
        [Structure("Statue of Lathander",
            "x2_plc_statue_la",
            "",
            true,
            1)]
        StatueOfLathander = 35,
        [Structure("Pillar, Flame",
            "plc_pillar1",
            "",
            true,
            1)]
        PillarFlame = 36,
        [Structure("Cage",
            "plc_animalcage",
            "",
            true,
            1)]
        Cage = 37,
        [Structure("Lamp Post",
            "plc_lamppost",
            "",
            true,
            1)]
        LampPost = 38,
        [Structure("Torch Bracket",
            "plc_freetorch",
            "",
            true,
            1)]
        TorchBracket = 39,
        [Structure("Pillar, Wood",
            "plc_pillar2",
            "",
            true,
            1)]
        PillarWood = 40,
        [Structure("Statue, Cyric",
            "x3_plc_statuec",
            "",
            true,
            1)]
        StatueCyric = 41,
        [Structure("Sea Idol",
            "nw_plc_seaidol",
            "",
            true,
            1)]
        SeaIdol = 42,
        [Structure("Fountain",
            "plc_fountain",
            "",
            true,
            1)]
        Fountain = 43,
        [Structure("Monster Statue",
            "x2_plc_statue_mo",
            "",
            true,
            1)]
        MonsterStatue = 44,
        [Structure("Easel",
            "plc_pntingeasel",
            "",
            true,
            1)]
        Easel = 45,
        [Structure("Mat, Small Tatami",
            "zep_tatami001",
            "",
            true,
            1)]
        MatSmallTatami = 46,
        [Structure("Keg",
            "plc_keg",
            "",
            true,
            1)]
        Keg = 47,
        [Structure("Dran Statue ",
            "x2_plc_statu_dra",
            "",
            true,
            1)]
        DranStatue = 48,
        [Structure("Umbrella, Blue",
            "_mdrn_pl_umbllab",
            "",
            true,
            1)]
        UmbrellaBlue = 49,
        [Structure("Umbrella, Red",
            "_mdrn_pl_umbllar",
            "",
            true,
            1)]
        UmbrellaRed = 50,
        [Structure("Net",
            "nw_plc_net",
            "",
            true,
            1)]
        Net = 51,
        [Structure("Bed, Extra Large",
            "x0_largebed",
            "",
            true,
            1)]
        BedExtraLarge = 52,
        [Structure("Chair, Wooden Padded",
            "zep_chking_004",
            "",
            true,
            1)]
        ChairWoodenPadded = 53,
        [Structure("Carpet, Round, Blue",
            "x0_roundrugorien",
            "",
            true,
            1)]
        CarpetRoundBlue = 54,
        [Structure("Altar, Evil",
            "plc_altrevil",
            "",
            true, 1)]
        AltarEvil = 55,
        [Structure("Table, Wood, Large",
            "x3_plc_table002",
            "",
            true,
            1)]
        TableWoodLarge = 56,
        [Structure("Table, Wood, With Fish",
            "x3_plc_table001",
            "",
            true,
            1)]
        TableWoodWithFish = 57,
        [Structure("Table, Stone, Small",
            "nw_plc_seatable",
            "",
            true,
            1)]
        TableStoneSmall = 58,
        [Structure("Hand Chair",
            "zep_chair004",
            "",
            true,
            1)]
        HandChair = 59,
        [Structure("Window",
            "x0_window",
            "",
            true,
            1)]
        Window = 60,
        [Structure("Cushions",
            "x0_cushions",
            "",
            true,
            1)]
        Cushions = 61,
        [Structure("Candle",
            "nw_plc_candle1",
            "",
            true,
            1)]
        Candle = 62,
        [Structure("Chair, Curved Form",
            "_mdrn_pl_chairdo",
            "",
            true,
            1)]
        ChairCurvedForm = 63,
        [Structure("Bear Skin Rug",
            "x0_bearskinrug1",
            "",
            true,
            1)]
        BearSkinRug = 64,
        [Structure("Chandelier",
            "x0_chandelier",
            "",
            true,
            1)]
        Chandelier = 65,
        [Structure("Chair, Wooden Striped",
            "_mdrn_pl_chairws",
            "",
            true,
            1)]
        ChairWoodenStriped = 66,
        [Structure("Urn",
            "plc_urn",
            "",
            true,
            1)]
        Urn = 67,
        [Structure("Altar, Stone",
            "plc_altrneutral",
            "",
            true,
            1)]
        AltarStone = 68,
        [Structure("Cot",
            "plc_cot",
            "",
            true,
            1)]
        Cot = 69,
        [Structure("Table, Wood",
            "plc_table",
            "",
            true,
            1)]
        TableWood = 70,
        [Structure("Footlocker, Black",
            "_mdrn_pl_canten1",
            "",
            true,
            1)]
        FootlockerBlack = 71,
        [Structure("Throw Rug",
            "plc_throwrug",
            "",
            true,
            1)]
        ThrowRug = 72,
        [Structure("Table, Stone, Large",
            "nw_plc_dwarftabl",
            "",
            true,
            1)]
        TableStoneLarge = 73,
        [Structure("Bed, Stone, Yellow",
            "nw_plc_dwarfbed",
            "",
            true,
            1)]
        BedStoneYellow = 74,
        [Structure("Bed, Large",
            "x0_beddouble",
            "",
            true,
            1)]
        BedLarge = 75,
        [Structure("Vase, Rounded",
            "x0_vaseflower",
            "",
            true,
            1)]
        VaseRounded = 76,
        [Structure("Carpet",
            "x0_ruglarge",
            "",
            true,
            1)]
        Carpet = 77,
        [Structure("Bed, Wood, Yellow",
            "plc_bed",
            "",
            true,
            1)]
        BedWoodYellow = 78,
        [Structure("Overgrown Pillar",
            "x0_overgrownrui",
            "",
            true,
            1)]
        OvergrownPillar = 79,
        [Structure("Tome",
            "x0_tome",
            "",
            true,
            1)]
        Tome = 80,
        [Structure("Bird Cage",
            "plc_birdcage",
            "",
            true,
            1)]
        BirdCage = 81,
        [Structure("Pillar, Wood, Dark",
            "x3_plc_pillar1",
            "",
            true,
            1)]
        PillarWoodDark = 82,
        [Structure("Bunk Bed",
            "x2_plc_bunkbed",
            "",
            true,
            1)]
        BunkBed = 83,
        [Structure("Vase, Tall",
            "x0_bigvase",
            "",
            true,
            1)]
        VaseTall = 84,
        [Structure("Bed Roll",
            "plc_bedrolls",
            "",
            true,
            1)]
        BedRoll = 85,
        [Structure("Ottoman",
            "x0_ottoman",
            "",
            true,
            1)]
        Ottoman = 86,
        [Structure("Table, Steel, Stained",
            "swd_table04",
            "",
            true,
            1)]
        TableSteelStained = 87,
        [Structure("Pillar, Rounded",
            "x0_ruinedpillar",
            "",
            true,
            1)]
        PillarRounded = 88,
        [Structure("Painting 2",
            "x0_painting2",
            "",
            true,
            1)]
        Painting2 = 89,
        [Structure("Candelabra",
            "plc_candelabra",
            "",
            true,
            1)]
        Candelabra = 90,
        [Structure("Potted Plant",
            "plc_pottedplant",
            "",
            true,
            1)]
        PottedPlant = 91,
        [Structure("Painting 1",
            "x0_painting",
            "",
            true,
            1)]
        Painting1 = 92,
        [Structure("Carpet, Fancy",
            "x0_rugoriental",
            "",
            true,
            1)]
        CarpetFancy = 93,
        [Structure("Monitor, Overhead",
            "_mdrn_pl_monitr5",
            "",
            true,
            1)]
        MonitorOverhead = 94,
        [Structure("Illithid Table",
            "x2_plc_tablemind",
            "",
            true,
            1)]
        IllithidTable = 95,
        [Structure("Carpet, Fancy, Smaller",
            "x0_rugoriental2",
            "",
            true,
            1)]
        CarpetFancySmaller = 96,
        [Structure("Drow Altar",
            "x2_plc_drowaltar",
            "",
            true,
            1)]
        DrowAltar = 97,
        [Structure("Dartboard",
            "x3_plc_dartbrd",
            "",
            true,
            1)]
        Dartboard = 98,
        [Structure("Map",
            "x0_maps",
            "",
            true,
            1)]
        Map = 99,
        [Structure("Floor-anchored shackles",
            "plc_flrshackles",
            "",
            true,
            1)]
        FloorAnchoredShackles = 100,
        [Structure("Round Wooden Table",
            "x2_plc_tablernd",
            "",
            true,
            1)]
        RoundWoodenTable = 101,
        [Structure("Drow Bar",
            "x2_plc_drowbar",
            "",
            true,
            1)]
        DrowBar = 102,
        [Structure("Shrine of Umberlee",
            "nw_plc_shrnumbr1",
            "",
            true,
            1)]
        ShrineOfUmberlee = 103,
        [Structure("Rune Pillar",
            "x0_runepillar",
            "",
            true,
            1)]
        RunePillar = 104,
        [Structure("Chair, Dining, Gothic",
            "zep_ci_chr_001",
            "",
            true,
            1)]
        ChairDiningGothic = 105,
        [Structure("Mirror",
            "x2_plc_mirror",
            "",
            true,
            1)]
        Mirror = 106,
        [Structure("Footstool",
            "plc_footstool",
            "",
            true,
            1)]
        Footstool = 107,
        [Structure("Drow Table",
            "x2_plc_tabledrow",
            "",
            true,
            1)]
        DrowTable = 108,
        [Structure("Bed, Low (Blue)",
            "zep_lowbed002",
            "",
            true,
            1)]
        BedLowBlue = 109,
        [Structure("Bed, Low (Red)",
            "zep_lowbed004",
            "",
            true,
            1)]
        BedLowRed = 110,
        [Structure("Bench, Stone, Dwarven",
            "bench_stonedwarf",
            "",
            true,
            1)]
        BenchStoneDwarven = 111,
        [Structure("Illithid Chair",
            "illithid_chair",
            "",
            true,
            1)]
        IllithidChair = 112,
        [Structure("Bench, Wood",
            "bench_wood",
            "",
            true,
            1)]
        BenchWood = 113,
        [Structure("Chair, Wood, Medium",
            "chair_med_wood",
            "",
            true,
            1)]
        ChairWoodMedium = 114,
        [Structure("Bench, Large",
            "bench_large",
            "",
            true,
            1)]
        BenchLarge = 115,
        [Structure("Drow Chair",
            "drow_chair",
            "",
            true,
            1)]
        DrowChair = 116,
        [Structure("Bench, Wood, Large",
            "bench_largewood",
            "",
            true,
            1)]
        BenchWoodLarge = 117,
        [Structure("Bench, Wood, Small",
            "bench_woodsmall",
            "",
            true,
            1)]
        BenchWoodSmall = 118,
        [Structure("Chair, Wood",
            "chair_wood",
            "",
            true,
            1)]
        ChairWood = 119,
        [Structure("Chair, Wood, Small",
            "chair_wood_small",
            "",
            true,
            1)]
        ChairWoodSmall = 120,
        [Structure("Throne, Wood",
            "thronewood001",
            "",
            true,
            1)]
        ThroneWood = 121,
        [Structure("Chair, Stone",
            "chair_stone",
            "",
            true,
            1)]
        ChairStone = 122,
        [Structure("Bench, Wood, Small 2",
            "bench_wood2",
            "",
            true,
            1)]
        BenchWoodSmall2 = 123,
        [Structure("Chair, Shell",
            "chair_shell",
            "",
            true,
            1)]
        ChairShell = 124,
        [Structure("Couch, Wood, Yellow",
            "couch_wood",
            "",
            true,
            1)]
        CouchWoodYellow = 125,
        [Structure("Weapon Rack, Wall Mounted",
            "swlorweaponrack",
            "",
            true,
            1)]
        WeaponRackWallMounted = 126,
        [Structure("Statue, Twi'lek",
            "statue_twilek",
            "",
            true,
            1)]
        StatueTwilek = 127,
        [Structure("Chair, Chancellor",
            "statue_twilek001",
            "",
            true,
            1)]
        ChairChancellor = 128,
        [Structure("Statue, Robed Woman",
            "statue_woman",
            "",
            true,
            1)]
        StatueRobedWoman = 129,
        [Structure("Armchair, High Back (Orange)",
            "_mdrn_pl_chair09",
            "",
            true,
            1)]
        ArmchairHighBackOrange = 130,
        [Structure("Armchair, High Back (Blue)",
            "_mdrn_pl_chair10",
            "",
            true,
            1)]
        ArmchairHighBackBlue = 131,
        [Structure("Bench",
            "_mdrn_pl_df_chb",
            "",
            true,
            1)]
        Bench = 132,
        [Structure("Banner, Wall, Lizard",
            "_mdrn_pl_bannr03",
            "",
            true,
            1)]
        BannerWallLizard = 133,
        [Structure("Bathtub ",
            "_mdrn_pl_bathtb1 ",
            "",
            true,
            1)]
        Bathtub = 134,
        [Structure("Bed, High Back (Black/Grey)",
            "_mdrn_pl_beddbgr",
            "",
            true,
            1)]
        BedHighBackBlackGrey = 135,
        [Structure("Bed, High Back (Blue)",
            "_mdrn_pl_bedsgbl",
            "",
            true,
            1)]
        BedHighBackBlue = 136,
        [Structure("Bed, Medical/Exam",
            "_mdrn_pl_bmdcl",
            "",
            true,
            1)]
        BedMedicalExam = 137,
        [Structure("Bookshelf, Pedestal (White)",
            "_mdrn_pl_bookcs5",
            "",
            true,
            1)]
        BookshelfPedestalWhite = 138,
        [Structure("Cabinet, Curved (Grey/White)",
            "_mdrn_pl_cabint3",
            "",
            true,
            1)]
        CabinetCurvedGreyWhite = 139,
        [Structure("Bed, Side Table",
            "_mdrn_pl_bedmode",
            "",
            true,
            1)]
        BedSideTable = 140,
        [Structure("Bed, Low",
            "_mdrn_pl_beddbsc",
            "",
            true,
            1)]
        BedLow = 141,
        [Structure("Banner, Standing",
            "_mdrn_pl_bannr04",
            "",
            true,
            1)]
        BannerStanding = 142,
        [Structure("Chair, Crew (Grey)",
            "_mdrn_pl_chrgren",
            "",
            true,
            1)]
        ChairCrewGrey = 143,
        [Structure("Chair, Open Frame (Brown)",
            "_mdrn_pl_chair32",
            "",
            true,
            1)]
        ChairOpenFrameBrown = 144,
        [Structure("Chair, Pedestal /w Arms",
            "_mdrn_pl_chairbl",
            "",
            true,
            1)]
        ChairPedestalWithArms = 145,
        [Structure("Chair, Pedestal, Padded (Red)",
            "_mdrn_pl_chairpr",
            "",
            true,
            1)]
        ChairPedestalPaddedRed = 146,
        [Structure("Chair, Pedestal, Panel",
            "_mdrn_pl_chair31",
            "",
            true,
            1)]
        ChairPedestalPanel = 147,
        [Structure("Console, Floor Mounted (Blue Screens)",
            "_mdrn_pl_cons001",
            "",
            true,
            1)]
        ConsoleFloorMountedBlueScreens = 148,
        [Structure("Console, Floor Mounted (Green Screens)",
            "_mdrn_pl_conso04",
            "",
            true,
            1)]
        ConsoleFloorMountedGreenScreens = 149,
        [Structure("Cot /w Table",
            "_mdrn_pl_cotsf",
            "",
            true,
            1)]
        CotWithTable = 150,
        [Structure("Desk, Control Board Inlay",
            "_mdrn_pl_df_dscb",
            "",
            true,
            1)]
        DeskControlBoardInlay = 151,
        [Structure("Desk, Control Center",
            "_mdrn_pl_conso03",
            "",
            true,
            1)]
        DeskControlCenter = 152,
        [Structure("Desk, Control Center, Large Screen",
            "_mdrn_pl_conso27",
            "",
            true,
            1)]
        DeskControlCenterLargeScreen = 153,
        [Structure("Desk, Control Center, Wide",
            "_mdrn_pl_conso19",
            "",
            true,
            1)]
        DeskControlCenterWide = 154,
        [Structure("Desk, Corner /w Terminal",
            "_mdrn_pl_deskcn1",
            "",
            true,
            1)]
        DeskCornerWithTerminal = 155,
        [Structure("Desk, Information/Control Center",
            "_mdrn_pl_df_dicc",
            "",
            true,
            1)]
        DeskInformationControlCenter = 156,
        [Structure("Desk, Wall /w Terminal",
            "_mdrn_pl_deskter",
            "",
            true,
            1)]
        DeskWallwTerminal = 157,
        [Structure("Desk, Wall /w Terminal, Wide",
            "_mdrn_pl_desktew",
            "",
            true,
            1)]
        DeskWallwTerminalWide = 158,
        [Structure("Work Station, Droid Repair",
            "_mdrn_pl_conso08",
            "",
            true,
            1)]
        WorkStationDroidRepair = 159,
        [Structure("Footlocker, Modern (Keyed Entry)",
            "_mdrn_pl_df_fmke",
            "",
            true,
            1)]
        FootlockerModernKeyedEntry = 160,
        [Structure("Fountain, Oval",
            "_mdrn_pl_fountn2",
            "",
            true,
            1)]
        FountainOval = 161,
        [Structure("Holo Display",
            "_mdrn_pl_holod01",
            "",
            true,
            1)]
        HoloDisplay = 162,
        [Structure("Holo Display 2",
            "_mdrn_pl_holod03",
            "",
            true,
            1)]
        HoloDisplay2 = 163,
        [Structure("Holo Display 4",
            "_mdrn_pl_holod05",
            "",
            true,
            1)]
        HoloDisplay4 = 164,
        [Structure("Holo Display 5",
            "_mdrn_pl_holod06",
            "",
            true,
            1)]
        HoloDisplay5 = 165,
        [Structure("Holo Projector 1",
            "_mdrn_pl_holoco2",
            "",
            true,
            1)]
        HoloProjector1 = 166,
        [Structure("Holo Projector 2",
            "_mdrn_pl_holobas",
            "",
            true,
            1)]
        HoloProjector2 = 167,
        [Structure("Instrument Panel, Large Monitor (Technical Data)",
            "_mdrn_pl_instptd",
            "",
            true,
            1)]
        InstrumentPanelLargeMonitorTechnicalData = 168,
        [Structure("Kolto Tank (Empty)",
            "_mdrn_pl_clntnke",
            "",
            true,
            1)]
        KoltoTankEmpty = 169,
        [Structure("Lamp, Eggs (Pink)",
            "_mdrn_pl_lampd09",
            "",
            true,
            1)]
        LampEggsPink = 170,
        [Structure("Lamp, On Poles",
            "_mdrn_pl_lampd04",
            "",
            true,
            1)]
        LampOnPoles = 171,
        [Structure("Lantern, Post, Marble",
            "_mdrn_pl_lamp4",
            "",
            true,
            1)]
        LanternPostMarble = 172,
        [Structure("Locker, Metal Trapezoid",
            "_mdrn_pl_rustedl",
            "",
            true,
            1)]
        LockerMetalTrapezoid = 173,
        [Structure("Mirror (Small)",
            "_mdrn_pl_mirror1",
            "",
            true,
            1)]
        MirrorSmall = 174,
        [Structure("Monitor, Wall, Logo Display (Blue)",
            "_mdrn_pl_screend",
            "",
            true,
            1)]
        MonitorWallLogoDisplayBlue = 175,
        [Structure("Ornament, Solar System",
            "_mdrn_pl_ornamnt",
            "",
            true,
            1)]
        OrnamentSolarSystem = 176,
        [Structure("Ottoman, Decorated (Black)",
            "_mdrn_pl_ottomn2",
            "",
            true,
            1)]
        OttomanDecoratedBlack = 177,
        [Structure("Pipes, Conduit (with Power Controls)",
            "_mdrn_pl_df_pcpc",
            "",
            true,
            1)]
        PipesConduitWithPowerControls = 178,
        [Structure("Cylinder, Cross Top",
            "_mdrn_pl_conta38",
            "",
            true,
            1)]
        CylinderCrossTop = 179,
        [Structure("Pot, Bush, Clipped",
            "_mdrn_pl_flowrp2",
            "",
            true,
            1)]
        PotBushClipped = 180,
        [Structure("Pot, Bush, Flowers",
            "_mdrn_pl_flowrby",
            "",
            true,
            1)]
        PotBushFlowers = 181,
        [Structure("Pot, Bush, Tall",
            "_mdrn_pl_flowrpi",
            "",
            true,
            1)]
        PotBushTall = 182,
        [Structure("Pot, Clay Urn",
            "_mdrn_pl_pottery",
            "",
            true,
            1)]
        PotClayUrn = 183,
        [Structure("Pot, Flower, Daisy",
            "_mdrn_pl_flowpt1",
            "",
            true,
            1)]
        PotFlowerDaisy = 184,
        [Structure("Pot, Flower, Yellow",
            "_mdrn_pl_flowpt2",
            "",
            true,
            1)]
        PotFlowerYellow = 185,
        [Structure("Pot, Long Leaf 1",
            "_mdrn_pl_plant09",
            "",
            true,
            1)]
        PotLongLeaf1 = 186,
        [Structure("Pot, Plant, Aloa",
            "_mdrn_pl_flowspk",
            "",
            true,
            1)]
        PotPlantAloa = 187,
        [Structure("Pot, Plant, Tropical",
            "_mdrn_pl_potplnt",
            "",
            true,
            1)]
        PotPlantTropical = 188,
        [Structure("Pot, Urn, Grecian",
            "_mdrn_pl_flowr02",
            "",
            true,
            1)]
        PotUrnGrecian = 189,
        [Structure("Skeleton, Medical Display",
            "_mdrn_pl_skeleto",
            "",
            true,
            1)]
        SkeletonMedicalDisplay = 190,
        [Structure("Chest, Trapezoid (White)",
            "_mdrn_pl_conta14",
            "",
            true,
            1)]
        ChestTrapezoidWhite = 191,
        [Structure("Space Suit (Tan)",
            "_mdrn_pl_spcest1",
            "",
            true,
            1)]
        SpaceSuitTan = 192,
        [Structure("Specimen Tube (Alien)",
            "_mdrn_pl_alntbea",
            "",
            true,
            1)]
        SpecimenTubeAlien = 193,
        [Structure("Specimen Tube, Empty",
            "_mdrn_pl_tubeemp",
            "",
            true,
            1)]
        SpecimenTubeEmpty = 194,
        [Structure("Specimen Tube, Tall",
            "_mdrn_pl_tube",
            "",
            true,
            1)]
        SpecimenTubeTall = 195,
        [Structure("Statue, Bust on Column",
            "_mdrn_pl_bust",
            "",
            true,
            1)]
        StatueBustonColumn = 196,
        [Structure("Statue, Kneeling Man",
            "_mdrn_pl_statue1",
            "",
            true,
            1)]
        StatueKneelingMan = 197,
        [Structure("Statue, Robed Figure /w Staff",
            "_mdrn_pl_statu11",
            "",
            true,
            1)]
        StatueRobedFigurewStaff = 198,
        [Structure("Statue, Senator",
            "_mdrn_pl_statue2",
            "",
            true,
            1)]
        StatueSenator = 199,
        [Structure("Storage Tank, Hemisphere /w Monitor",
            "_mdrn_pl_machin1",
            "",
            true,
            1)]
        StorageTankHemispherewMonitor = 200,
        [Structure("Stuffed Toy, Bantha",
            "_mdrn_pl_stuffed",
            "",
            true,
            1)]
        StuffedToyBantha = 201,
        [Structure("Table, Coffee, Elegant (White)",
            "_mdrn_pl_table10",
            "",
            true,
            1)]
        TableCoffeeElegantWhite = 202,
        [Structure("Table, Conference, Centre Cloth",
            "_mdrn_pl_cnfrtbl",
            "",
            true,
            1)]
        TableConferenceCentreCloth = 203,
        [Structure("Table, Oval, Centre Leg (Dark)",
            "_mdrn_pl_table15",
            "",
            true,
            1)]
        TableOvalCentreLegDark = 204,
        [Structure("Table, Oval, Low (Blue)",
            "_mdrn_pl_tabl001",
            "",
            true,
            1)]
        TableOvalLowBlue = 205,
        [Structure("Table, Round, Low (Blue)",
            "_mdrn_pl_table19",
            "",
            true,
            1)]
        TableRoundLowBlue = 206,
        [Structure("Table, Stone (Blue)",
            "_mdrn_pl_table24",
            "",
            true,
            1)]
        TableStoneBlue = 207,
        [Structure("Table, Stone (Brown)",
            "_mdrn_pl_table23",
            "",
            true,
            1)]
        TableStoneBrown = 208,
        [Structure("Table, Wall, Oval",
            "_mdrn_pl_table32",
            "",
            true,
            1)]
        TableWallOval = 209,
        [Structure("Toilet, White /w Cistern",
            "_mdrn_pl_toilet",
            "",
            true,
            1)]
        ToiletWhitewCistern = 210,
        [Structure("Wall Light, Curved",
            "_mdrn_pl_lights4",
            "",
            true,
            1)]
        WallLightCurved = 211,
        [Structure("Wall Light, Octagon",
            "_mdrn_pl_lights6",
            "",
            true,
            1)]
        WallLightOctagon = 212,
        [Structure("Wardrobe, Curved (White)",
            "_mdrn_pl_armoir3",
            "",
            true,
            1)]
        WardrobeCurvedWhite = 213,
        [Structure("Washbasin",
            "_mdrn_pl_washbdl",
            "",
            true,
            1)]
        WashbasinLeverFaucet = 214,
        [Structure("Weapon Rack",
            "_mdrn_pl_weaprck",
            "",
            true,
            1)]
        WeaponRack = 215,
        [Structure("Fridge, Worn",
            "_mdrn_pl_fridge3",
            "",
            true,
            1)]
        FridgeWorn = 216,
        [Structure("Fridge, Dark",
            "_mdrn_pl_fridge2",
            "",
            true,
            1)]
        FridgeDark = 217,
        [Structure("Fridge, Stainless",
            "_mdrn_pl_fridge1",
            "",
            true,
            1)]
        FridgeStainless = 218,
        [Structure("Cookpot",
            "cookpot",
            "",
            true,
            0)]
        Cookpot = 219,
        [Structure("Engineering Terminal",
            "engineering_term",
            "",
            true,
            0)]
        EngineeringTerminal = 220,
        [Structure("Fabrication Terminal",
            "fabrication_term",
            "",
            true,
            0)]
        FabricationTerminal = 221,
        [Structure("Refinery",
            "cft_forge",
            "",
            true,
            0)]
        Refinery = 222,
        [Structure("Smithery Bench",
            "smithery_bench",
            "",
            true,
            0)]
        SmitheryBench = 223,
        [Structure("Rug, (Classic Light Brown)",
            "_mdrn_pl_carpt01",
            "",
            true,
            1)]
        RugClassicLightBrown = 224,
        [Structure("Pile of Cushions (White)",
            "zep_cushion002",
            "",
            true,
            1)]
        PileofCushionsWhite = 225,
        [Structure("Oven",
            "_mdrn_pl_oven",
            "",
            true,
            1)]
        Oven = 226,
        [Structure("Coffee Maker",
            "_mdrn_pl_coffful",
            "",
            true,
            1)]
        CoffeeMaker = 227,
        [Structure("Microwave (Black)",
            "_mdrn_pl_microwb",
            "",
            true,
            1)]
        MicrowaveBlack = 228,
        [Structure("Bar - White",
            "_mdrn_pl_bar",
            "",
            true,
            1)]
        BarWooden = 229,
        [Structure("Couch Leather - Blue",
            "frn_couch_swlr05",
            "",
            true,
            1)]
        CouchLeatherBlue = 230,
        [Structure("Pillar, Power Control",
            "_mdrn_pl_powerps",
            "",
            true,
            1)]
        PillarPowerControl = 231,
        [Structure("Carpet, Medallion",
            "zep_throwrug013",
            "",
            true,
            1)]
        CarpetMedallion = 232,
        [Structure("Table, Plastic (Large)",
            "_mdrn_pl_tabplal",
            "",
            true,
            1)]
        TablePlasticLarge = 233,
        [Structure("Table, Round, Oak",
            "_mdrn_pl_table1o",
            "",
            true,
            1)]
        TableRoundOak = 234,
        [Structure("Metal Wall, Wide, Light",
            "_mdrn_pl_hwall24",
            "",
            true,
            1)]
        MetalWallWideLight = 235,
        [Structure("Store Counter (Stained)",
            "_mdrn_pl_store02",
            "",
            true,
            1)]
        StoreCounterStained = 236,
        [Structure("Chair, Large (Grey/Red)",
            "_mdrn_pl_chair30",
            "",
            true,
            1)]
        ChairLargeGreyRed = 237,
        [Structure("Bunkbed (Metal), Grey",
            "_mdrn_pl_shipbnk",
            "",
            true,
            1)]
        BunkbedMetalGrey = 238,
        [Structure("Shower, White",
            "_mdrn_pl_shower",
            "",
            true,
            1)]
        ShowerWhite = 239,
        [Structure("Shower, Floor Basin",
            "_mdrn_pl_showerf",
            "",
            true,
            1)]
        ShowerFloorBasin = 240,
        [Structure("Couch, Leather - Grey",
            "frn_couch_swlr06",
            "",
            true,
            1)]
        CouchLeatherPanelsGrey = 241,
        [Structure("Shelves, Warehouse, Full",
            "_mdrn_pl_shelf14",
            "",
            true,
            1)]
        ShelvesWarehouseFull = 242,
        [Structure("Bookshelf, Jedi",
            "swlor_0486",
            "",
            true,
            1)]
        BookshelfJedi = 243,
        [Structure("Wooden Wall, Planks (Small)",
            "_mdrn_pl_wwall6t",
            "",
            true,
            1)]
        MetalWallSinglePipes = 244,
        [Structure("Television, Big Screen",
            "_mdrn_pl_tvbgscr",
            "",
            true,
            1)]
        TelevisionBigScreen = 245,
        [Structure("Fountain, Stone, 4 Spouts",
            "zep_fountain004",
            "",
            true,
            1)]
        FountainStone4Spouts = 246,
        [Structure("Foyer Chandelier",
            "zep_ci_lgt_003",
            "",
            true,
            1)]
        FoyerChandelier = 247,
        [Structure("Metal Wall, Door, Light",
            "_mdrn_pl_dwall09",
            "",
            true,
            1)]
        MetalWallDoorLight = 248,
        [Structure("Metal Wall, Wide, Panels",
            "_mdrn_pl_hwall19",
            "",
            true,
            1)]
        MetalWallWidePanels = 249,
        [Structure("Metal Wall, Door, Panels",
            "_mdrn_pl_dwall02",
            "",
            true,
            1)]
        MetalWallDoorPanels = 250,
        [Structure("Metal Wall, Single, Light",
            "_mdrn_pl_qwall09",
            "",
            true,
            1)]
        MetalWallSingleLight = 251,
        [Structure("Metal Wall, Single, Ribbed",
            "_mdrn_pl_qwall08",
            "",
            true,
            1)]
        MetalWallSingleRibbed = 252,
        [Structure("Metal Wall, Wide, Ribbed",
            "_mdrn_pl_hwall23",
            "",
            true,
            1)]
        MetalWallWideRibbed = 253,
        [Structure("Metal Wall, Door, Ribbed",
            "_mdrn_pl_dwall08",
            "",
            true,
            1)]
        MetalWallDoorRibbed = 254,
        [Structure("Metal Wall, Wide, Pipes",
            "_mdrn_pl_hwall31",
            "",
            true,
            1)]
        MetalWallWidePipes = 255,
        [Structure("Metal Wall, Door, Pipes",
            "_mdrn_pl_dwall16",
            "",
            true,
            1)]
        MetalWallDoorPipes = 256,
        [Structure("Couch, Cushion - Red",
            "frn_couch_swlr04",
            "",
            true,
            1)]
        CouchCushionGreyRed = 257,
        [Structure("Bench, Elegant, Grey",
            "frn_bench_swlr02",
            "",
            true,
            1)]
        BenchElegantGrey = 258,
        [Structure("Chaise Lounge - Orange",
            "frn_couch_swlr01",
            "",
            true,
            1)]
        ChaiseLoungeOrange = 259,
        [Structure("Couch, Blanket Cover - Red",
            "frn_couch_swlr03",
            "",
            true,
            1)]
        CouchBlanketCoverRed = 260,
        [Structure("Chair, Plinth",
            "_mdrn_pl_chairel",
            "",
            true,
            1)]
        ChairPlinth = 261,
        [Structure("Chair, Dining - Grey",
            "frn_chair_swlr02",
            "",
            true,
            1)]
        ChairDiningGrey = 262,
        [Structure("Chaise Lounge - Red",
            "frn_couch_swlr02",
            "",
            true,
            1)]
        ChaiseLoungeRed = 263,
        [Structure("Chair, Dining - Orange",
            "_mdrn_pl_chairdi",
            "",
            true,
            1)]
        ChairDiningOrange = 264,
        [Structure("Table, Polygon Design",
            "_mdrn_pl_table26",
            "",
            true,
            1)]
        TablePolygonDesign = 265,
        [Structure("Table, Round, Glass",
            "_mdrn_pl_table16",
            "",
            true,
            1)]
        TableRoundGlass = 266,
        [Structure("Table, Dark, Glass",
            "zep_tableglass",
            "",
            true,
            1)]
        TableDarkGlass = 267,
        [Structure("Television Old Model",
            "_mdrn_pl_tvold",
            "",
            true,
            1)]
        TelevisionOldModel = 268,

        [Structure("Droid Assembly Terminal",
            "droid_ass_term",
            "",
            true,
            0)]
        DroidAssemblyTerminal = 269,

        [Structure("Beast Stable Terminal",
            "bst_stables_term",
            "",
            true,
            0)]
        BeastStableTerminal = 270,

        [Structure("Incubator",
            "incubator",
            "",
            true,
            0,
            PropertyType.Lab,
            PropertyLayoutType.Invalid,
            true,
            StructureCategoryType.ResearchDevice)]
        Incubator = 271,

        [Structure("Research Terminal",
            "research_term",
            "",
            true,
            0,
            PropertyType.Lab,
            PropertyLayoutType.Invalid,
            true,
            StructureCategoryType.ResearchDevice)]
        ResearchTerminal = 272,

        [Structure("Locker, Open Shelves",
            "_mdrn_pl_lockerm",
            "",
            true,
            1)]
        LockerOpenShelves = 273,
        [Structure("Cabinet, Liquor (Mixed)",
            "nwed_mixbarshlf",
            "",
            true,
            1)]
        CabinetLiquorMixed = 274,
        [Structure("Counter, Lab (Straight)",
            "_mdrn_pl_cntlabs",
            "",
            true,
            1)]
        CounterLabStraight = 275,
        [Structure("Counter, Lab (Sink)",
            "_mdrn_pl_cntlbws",
            "",
            true,
            1)]
        CounterLabSink = 276,
        [Structure("Chair, Brown Wingback",
            "zep_ci_chr_003",
            "",
            true,
            1)]
        ChairBrownWingback = 277,
        [Structure("Pillar, Dish Tower",
            "_mdrn_pl_comtwr1",
            "",
            true,
            1)]
        PillarDishTower = 278,
        [Structure("Console, Tall w/ Screen (Blue Spiral)",
            "_mdrn_pl_conso16",
            "",
            true,
            1)]
        ConsoleTwScreenSpiral = 279,
        [Structure("Storage Tank, Cylinder",
            "_mdrn_pl_tanker",
            "",
            true,
            1)]
        StorageTankCylinder = 280,
        [Structure("Work Station, Monitors",
            "_mdrn_pl_df_wseg",
            "",
            true,
            1)]
        WorkStationMonitors = 281,
        [Structure("Chest, Lengthwise",
            "_mdrn_pl_conta27",
            "",
            true,
            1)]
        ChestLengthwise = 282,
        [Structure("Console, Central Control",
            "swlor_0054",
            "",
            true,
            1)]
        ConsoleCentralControl = 283,
        [Structure("Console, Circular Command",
            "swlor_0049",
            "",
            true,
            1)]
        ConsoleCircularCommand = 284,
        [Structure("Storage, Cargo Container",
            "_mdrn_pl_conta39",
            "",
            true,
            1)]
        StorageCargoContainer = 285,
        [Structure("Console, Corner, Large",
            "swlor_0106",
            "",
            true,
            1)]
        ConsoleCornerLarge = 286,
        [Structure("Pile Of Cushions, Square",
            "nwplc_cushpilwh",
            "",
            true,
            1)]
        PileOfCushionsSquare = 287,
        [Structure("Trash Can",
            "_mdrn_pl_trshcn2",
            "",
            true,
            1)]
        TrashCan = 288,
        [Structure("Screen, Closed",
            "zep_screen016",
            "",
            true,
            1)]
        ScreenClosed = 289,
        [Structure("Screen, Open",
            "zep_screen015",
            "",
            true,
            1)]
        ScreenOpen = 290,
        [Structure("Chair, Desk (Black/Dark Grey)",
            "_mdrn_pl_chrmdsk",
            "",
            true,
            1)]
        ChairDeskBlackDarkGrey = 291,
        [Structure("Lamp, Bars (Dark)",
            "_mdrn_pl_lghtpl5",
            "",
            true,
            1)]
        LampBarsDark = 292,
        [Structure("Mat, Medium Tatami",
            "zep_tatami002",
            "",
            true,
            1)]
        MatMediumTatami = 293,
        [Structure("Lantern, Floor Small",
            "nwed_flrlntrn002",
            "",
            true,
            1)]
        LanternFloorSmall = 294,
        [Structure("Table, Coffee, Wood /w Glass",
            "_mdrn_pl_table04",
            "",
            true,
            1)]
        TableCoffeeWoodwGlass = 295,
        [Structure("Bed, Art Deco",
            "_mdrn_pl_beddbsf",
            "",
            true,
            1)]
        BedArtDeco = 296,
        [Structure("Wardrobe, Grey, Low",
            "_mdrn_pl_armoir2",
            "",
            true,
            1)]
        WardrobeGreyLow = 297,
        [Structure("Fountain, Dark Grey",
            "_mdrn_pl_fountol",
            "",
            true,
            1)]
        FountainDarkGrey = 298,
        [Structure("Canopy, Leather",
            "swd_canopy04",
            "",
            true,
            1)]
        CanopyLeather = 299,
        [Structure("Console, Floor Mounted, Dark",
            "_mdrn_pl_conso34",
            "",
            true,
            1)]
        ConsoleFloorMountedDark = 300,
        [Structure("Chair, Pilot",
            "_mdrn_pl_chrplt",
            "",
            true,
            1)]
        ChairPilot = 301,
        [Structure("Carpet, Twisted Pattern",
            "swp_rug003",
            "",
            true,
            1)]
        CarpetTwistedPattern = 302,
        [Structure("Console, Tall w/ Screen (Orange)",
            "_mdrn_pl_conso14",
            "",
            true,
            1)]
        ConsoleTallwScreenOrange = 303,
        [Structure("Holo Projector, Standing",
            "swd_rholo01",
            "",
            true,
            1)]
        HoloProjectorStanding = 304,
        [Structure("Metal Wall, Single, Indent",
            "_mdrn_pl_qwall10",
            "",
            true,
            1)]
        MetalWallSingleIndent = 305,
        [Structure("Metal Wall, Wide, Indent",
            "_mdrn_pl_hwall25",
            "",
            true,
            1)]
        MetalWallWideIndent = 306,
        [Structure("Metal Wall, Door, Indent",
            "_mdrn_pl_dwall10",
            "",
            true,
            1)]
        MetalWallDoorIndent = 307,
        [Structure("Holo Display 1",
            "_mdrn_pl_holod02",
            "",
            true,
            1)]
        HoloDisplay1 = 308,
        [Structure("Metal Wall, Single, Grating",
            "_mdrn_pl_qwall07",
            "",
            true,
            1)]
        MetalWallSingleGrating = 309,
        [Structure("Metal Wall, Wide, Grating",
            "_mdrn_pl_hwall22",
            "",
            true,
            1)]
        MetalWallWideGrating = 310,
        [Structure("Metal Wall, Door, Grating",
            "_mdrn_pl_dwall07",
            "",
            true,
            1)]
        MetalWallDoorGrating = 311,
        [Structure("Holo Projector, Small Tree",
            "swd_holot03",
            "",
            true,
            1)]
        HoloProjectorSmallTree = 312,
        [Structure("Medical, Monitoring Unit",
            "_mdrn_pl_measure",
            "",
            true,
            1)]
        MedicalMonitoringUnit = 313,
        [Structure("Dance Floor",
            "swd_dncflo01",
            "",
            true,
            1)]
        DanceFloor = 314,
        [Structure("Holo Projector, Hover",
            "swd3_hovrh01",
            "",
            true,
            1)]
        HoloProjectorHover = 315,
        [Structure("Storage, Warehouse, Industry",
            "swd2_scaf003",
            "",
            true,
            1)]
        StorageWarehouseIndustry = 316,
        [Structure("Banner, Jedi Order",
            "swlor_0119",
            "",
            true,
            1)]
        BannerJediOrder = 317,
        [Structure("Banner, Empire",
            "swlor_0111",
            "",
            true,
            1)]
        BannerEmpire = 318,
        [Structure("Banner, Mandalorian",
            "swlor_0115",
            "",
            true,
            1)]
        BannerMandalorian = 319,
        [Structure("Banner, Republic",
            "swlor_0112",
            "",
            true,
            1)]
        BannerRepublic = 320,
        [Structure("Banner, Cartel",
            "swlor_0113",
            "",
            true,
            1)]
        BannerCartel = 321,
        [Structure("Metal Wall, Single, Hazard",
            "_mdrn_pl_qwall01",
            "",
            true,
            1)]
        MetalWallSingleHazard = 322,
        [Structure("Metal Wall, Wide, Hazard",
            "_mdrn_pl_hwall16",
            "",
            true,
            1)]
        MetalWallWideHazard = 323,
        [Structure("Metal Wall, Door, Hazard",
            "_mdrn_pl_dwall01",
            "",
            true,
            1)]
        MetalWallDoorHazard = 324,
        [Structure("Metal Wall, Single, Panels",
            "_mdrn_pl_qwall04",
            "",
            true,
            1)]
        MetalWallSinglePanels = 325,
        [Structure("Swoop Bike, Black",
            "_mdrn_pl_hbike4",
            "",
            true,
            1)]
        SwoopBikeBlack = 326,
        [Structure("Swoop Bike, Grey",
            "_mdrn_pl_hbike1",
            "",
            true,
            1)]
        SwoopBikeGrey = 327,
        [Structure("Swoop Bike, Red",
            "_mdrn_pl_hbike3",
            "",
            true,
            1)]
        SwoopBikeRed = 328,
        [Structure("Swoop Bike, Yellow",
            "_mdrn_pl_hbike2",
            "",
            true,
            1)]
        SwoopBikeYellow = 329,
        [Structure("Speaker, Standing",
            "swlor_0011",
            "",
            true,
            1)]
        SpeakerStanding = 330,

        [Structure("Ashmark Field Cot",
            "swc_cot_ash",
            "",
            true,
            1)]
        AshmarkFieldCot = 331,

        [Structure("Ashmark Signal Lamp",
            "zep_firebowl001",
            "",
            true,
            1)]
        AshmarkSignalLamp = 332,

        [Structure("Ashmark Trophy Stand",
            "swc_tro_ash",
            "",
            true,
            1)]
        AshmarkTrophyStand = 333,

        [Structure("Ashmark Low Table",
            "_mdrn_pl_tableir",
            "",
            true,
            1)]
        AshmarkLowTable = 334,

        [Structure("Ashmark Wall Banner",
            "swp_banner0001",
            "",
            true,
            1)]
        AshmarkWallBanner = 335,

        [Structure("Ashmark Supply Locker",
            "_mdrn_pl_mtllkrs",
            "",
            true,
            1)]
        AshmarkSupplyLocker = 336,

        [Structure("Ashmark Floor Mat",
            "zep_skin001",
            "",
            true,
            1)]
        AshmarkFloorMat = 337,

        [Structure("Ashmark Data Console",
            "_mdrn_pl_conso05",
            "",
            true,
            1)]
        AshmarkDataConsole = 338,

        [Structure("Ashmark Altar",
            "_mdrn_pl_altarsi",
            "",
            true,
            1)]
        AshmarkAltar = 339,

        [Structure("Ashmark Work Stool",
            "swc_stl_ash",
            "",
            true,
            1)]
        AshmarkWorkStool = 340,

        [Structure("Guttermark Field Cot",
            "swc_cot_gutter",
            "",
            true,
            1)]
        GuttermarkFieldCot = 341,

        [Structure("Guttermark Signal Lamp",
            "_mdrn_pl_lampd05",
            "",
            true,
            1)]
        GuttermarkSignalLamp = 342,

        [Structure("Guttermark Trophy Stand",
            "swc_tro_gutter",
            "",
            true,
            1)]
        GuttermarkTrophyStand = 343,

        [Structure("Guttermark Low Table",
            "_mdrn_pl_rustedt",
            "",
            true,
            1)]
        GuttermarkLowTable = 344,

        [Structure("Guttermark Wall Banner",
            "swc_ban_gutter",
            "",
            true,
            1)]
        GuttermarkWallBanner = 345,

        [Structure("Guttermark Supply Locker",
            "_mdrn_pl_mtllkgg",
            "",
            true,
            1)]
        GuttermarkSupplyLocker = 346,

        [Structure("Guttermark Floor Mat",
            "zep_throwrug050",
            "",
            true,
            1)]
        GuttermarkFloorMat = 347,

        [Structure("Guttermark Data Console",
            "swlor_1119",
            "",
            true,
            1)]
        GuttermarkDataConsole = 348,

        [Structure("Guttermark Easel",
            "x3_plc_stand001",
            "",
            true,
            1)]
        GuttermarkEasel = 349,

        [Structure("Guttermark Work Stool",
            "_mdrn_pl_stool05",
            "",
            true,
            1)]
        GuttermarkWorkStool = 350,

        [Structure("Trailmark Field Cot",
            "_mdrn_pl_cotsimp",
            "",
            true,
            1)]
        TrailmarkFieldCot = 351,

        [Structure("Trailmark Signal Lamp",
            "_mdrn_pl_lamp5",
            "",
            true,
            1)]
        TrailmarkSignalLamp = 352,

        [Structure("Trailmark Trophy Stand",
            "swc_tro_trail",
            "",
            true,
            1)]
        TrailmarkTrophyStand = 353,

        [Structure("Trailmark Low Table",
            "zep_table012",
            "",
            true,
            1)]
        TrailmarkLowTable = 354,

        [Structure("Trailmark Wall Banner",
            "swc_ban_trail",
            "",
            true,
            1)]
        TrailmarkWallBanner = 355,

        [Structure("Trailmark Supply Locker",
            "_mdrn_pl_canten2",
            "",
            true,
            1)]
        TrailmarkSupplyLocker = 356,

        [Structure("Trailmark Floor Mat",
            "zep_throwrug020",
            "",
            true,
            1)]
        TrailmarkFloorMat = 357,

        [Structure("Trailmark Data Console",
            "swlor_1080",
            "",
            true,
            1)]
        TrailmarkDataConsole = 358,

        [Structure("Trailmark Waystone",
            "x0_runestone1",
            "",
            true,
            1)]
        TrailmarkWaystone = 359,

        [Structure("Trailmark Work Stool",
            "_mdrn_pl_stool04",
            "",
            true,
            1)]
        TrailmarkWorkStool = 360,

        [Structure("Stonewake Field Cot",
            "swc_cot_stone",
            "",
            true,
            1)]
        StonewakeFieldCot = 361,

        [Structure("Stonewake Signal Lamp",
            "zep_ostnlntrn002",
            "",
            true,
            1)]
        StonewakeSignalLamp = 362,

        [Structure("Stonewake Trophy Stand",
            "swc_tro_stone",
            "",
            true,
            1)]
        StonewakeTrophyStand = 363,

        [Structure("Stonewake Low Table",
            "swp_table03",
            "",
            true,
            1)]
        StonewakeLowTable = 364,

        [Structure("Stonewake Wall Banner",
            "_mdrn_pl_bannr02",
            "",
            true,
            1)]
        StonewakeWallBanner = 365,

        [Structure("Stonewake Supply Locker",
            "_mdrn_pl_chest04",
            "",
            true,
            1)]
        StonewakeSupplyLocker = 366,

        [Structure("Stonewake Floor Mat",
            "zep_throwrug058",
            "",
            true,
            1)]
        StonewakeFloorMat = 367,

        [Structure("Stonewake Data Console",
            "_mdrn_pl_conso32",
            "",
            true,
            1)]
        StonewakeDataConsole = 368,

        [Structure("Stonewake Stone Altar",
            "zep_stones018",
            "",
            true,
            1)]
        StonewakeStoneAltar = 369,

        [Structure("Stonewake Work Stool",
            "_mdrn_pl_stool",
            "",
            true,
            1)]
        StonewakeWorkStool = 370,

        [Structure("Aegisline Field Cot",
            "_mdrn_pl_bedsgrd",
            "",
            true,
            1)]
        AegislineFieldCot = 371,

        [Structure("Aegisline Signal Lamp",
            "aswtor_130",
            "",
            true,
            1)]
        AegislineSignalLamp = 372,

        [Structure("Aegisline Trophy Stand",
            "swc_tro_aegis",
            "",
            true,
            1)]
        AegislineTrophyStand = 373,

        [Structure("Aegisline Low Table",
            "swp_table04",
            "",
            true,
            1)]
        AegislineLowTable = 374,

        [Structure("Aegisline Wall Banner",
            "swd3_ban005",
            "",
            true,
            1)]
        AegislineWallBanner = 375,

        [Structure("Aegisline Supply Locker",
            "_mdrn_pl_conta48",
            "",
            true,
            1)]
        AegislineSupplyLocker = 376,

        [Structure("Aegisline Floor Mat",
            "_mdrn_pl_matpurp",
            "",
            true,
            1)]
        AegislineFloorMat = 377,

        [Structure("Aegisline Data Console",
            "swd2_comp005",
            "",
            true,
            1)]
        AegislineDataConsole = 378,

        [Structure("Aegisline Sword Pedestal",
            "swc_ped_aegis",
            "",
            true,
            1)]
        AegislineSwordPedestal = 379,

        [Structure("Aegisline Work Stool",
            "swc_seat_steel",
            "",
            true,
            1)]
        AegislineWorkStool = 380,

        [Structure("Veilcarved Field Cot",
            "swc_cot_veil",
            "",
            true,
            1)]
        VeilcarvedFieldCot = 381,

        [Structure("Veilcarved Signal Lamp",
            "_mdrn_pl_brazier",
            "",
            true,
            1)]
        VeilcarvedSignalLamp = 382,

        [Structure("Veilcarved Trophy Stand",
            "swc_tro_veil",
            "",
            true,
            1)]
        VeilcarvedTrophyStand = 383,

        [Structure("Veilcarved Low Table",
            "_mdrn_pl_table07",
            "",
            true,
            1)]
        VeilcarvedLowTable = 384,

        [Structure("Veilcarved Wall Banner",
            "_mdrn_pl_bannr05",
            "",
            true,
            1)]
        VeilcarvedWallBanner = 385,

        [Structure("Veilcarved Supply Locker",
            "daf_sw309",
            "",
            true,
            1)]
        VeilcarvedSupplyLocker = 386,

        [Structure("Veilcarved Floor Mat",
            "zep_throwrug052",
            "",
            true,
            1)]
        VeilcarvedFloorMat = 387,

        [Structure("Veilcarved Data Console",
            "daf_sw315",
            "",
            true,
            1)]
        VeilcarvedDataConsole = 388,

        [Structure("Veilcarved Rune Pillar",
            "_mdrn_pl_pillr13",
            "",
            true,
            1)]
        VeilcarvedRunePillar = 389,

        [Structure("Veilcarved Work Stool",
            "swc_stl_veil",
            "",
            true,
            1)]
        VeilcarvedWorkStool = 390,

        [Structure("Surgewake Field Cot",
            "_mdrn_pl_bedmtl2",
            "",
            true,
            1)]
        SurgewakeFieldCot = 391,

        [Structure("Surgewake Signal Lamp",
            "_mdrn_pl_lamp3",
            "",
            true,
            1)]
        SurgewakeSignalLamp = 392,

        [Structure("Surgewake Trophy Stand",
            "swc_tro_surge",
            "",
            true,
            1)]
        SurgewakeTrophyStand = 393,

        [Structure("Surgewake Low Table",
            "swp_table01",
            "",
            true,
            1)]
        SurgewakeLowTable = 394,

        [Structure("Surgewake Wall Banner",
            "swc_ban_surge",
            "",
            true,
            1)]
        SurgewakeWallBanner = 395,

        [Structure("Surgewake Supply Locker",
            "aswtor_134",
            "",
            true,
            1)]
        SurgewakeSupplyLocker = 396,

        [Structure("Surgewake Floor Mat",
            "_mdrn_pl_carpt03",
            "",
            true,
            1)]
        SurgewakeFloorMat = 397,

        [Structure("Surgewake Data Console",
            "swd3_upter01",
            "",
            true,
            1)]
        SurgewakeDataConsole = 398,

        [Structure("Surgewake Holo Projector",
            "_mdrn_pl_holocon",
            "",
            true,
            1)]
        SurgewakeHoloProjector = 399,

        [Structure("Surgewake Work Stool",
            "swc_stl_surge",
            "",
            true,
            1)]
        SurgewakeWorkStool = 400,

        [Structure("Resonant Field Cot",
            "swc_cot_reson",
            "",
            true,
            1)]
        ResonantFieldCot = 401,

        [Structure("Resonant Signal Lamp",
            "zep_ostnlntrn004",
            "",
            true,
            1)]
        ResonantSignalLamp = 402,

        [Structure("Resonant Trophy Stand",
            "swc_tro_reson",
            "",
            true,
            1)]
        ResonantTrophyStand = 403,

        [Structure("Resonant Low Table",
            "_mdrn_pl_df_tblr",
            "",
            true,
            1)]
        ResonantLowTable = 404,

        [Structure("Resonant Wall Banner",
            "swc_ban_reson",
            "",
            true,
            1)]
        ResonantWallBanner = 405,

        [Structure("Resonant Supply Locker",
            "_mdrn_pl_rustdcr",
            "",
            true,
            1)]
        ResonantSupplyLocker = 406,

        [Structure("Resonant Floor Mat",
            "zep_throwrug054",
            "",
            true,
            1)]
        ResonantFloorMat = 407,

        [Structure("Resonant Data Console",
            "_mdrn_pl_conso33",
            "",
            true,
            1)]
        ResonantDataConsole = 408,

        [Structure("Resonant Crystal",
            "x2_plc_crystal",
            "",
            true,
            1)]
        ResonantCrystal = 409,

        [Structure("Resonant Work Stool",
            "zep_logsit001",
            "",
            true,
            1)]
        ResonantWorkStool = 410,

        [Structure("Fieldline Field Cot",
            "_mdrn_pl_bedenli",
            "",
            true,
            1)]
        FieldlineFieldCot = 411,

        [Structure("Fieldline Signal Lamp",
            "_mdrn_pl_lghtpl1",
            "",
            true,
            1)]
        FieldlineSignalLamp = 412,

        [Structure("Fieldline Trophy Stand",
            "swc_tro_field",
            "",
            true,
            1)]
        FieldlineTrophyStand = 413,

        [Structure("Fieldline Low Table",
            "_mdrn_pl_table08",
            "",
            true,
            1)]
        FieldlineLowTable = 414,

        [Structure("Fieldline Wall Banner",
            "swd3_ban006",
            "",
            true,
            1)]
        FieldlineWallBanner = 415,

        [Structure("Fieldline Supply Locker",
            "_mdrn_pl_mtllkcr",
            "",
            true,
            1)]
        FieldlineSupplyLocker = 416,

        [Structure("Fieldline Floor Mat",
            "_mdrn_pl_carpt04",
            "",
            true,
            1)]
        FieldlineFloorMat = 417,

        [Structure("Fieldline Data Console",
            "_mdrn_pl_conso07",
            "",
            true,
            1)]
        FieldlineDataConsole = 418,

        [Structure("Fieldline Display Case",
            "zep_displaycase1",
            "",
            true,
            1)]
        FieldlineDisplayCase = 419,

        [Structure("Fieldline Work Stool",
            "swc_stl_field",
            "",
            true,
            1)]
        FieldlineWorkStool = 420,

        [Structure("Commandline Field Cot",
            "swlor_0622",
            "",
            true,
            1)]
        CommandlineFieldCot = 421,

        [Structure("Commandline Signal Lamp",
            "_mdrn_pl_lampd08",
            "",
            true,
            1)]
        CommandlineSignalLamp = 422,

        [Structure("Commandline Trophy Stand",
            "swc_tro_cmd",
            "",
            true,
            1)]
        CommandlineTrophyStand = 423,

        [Structure("Commandline Low Table",
            "_mdrn_pl_table05",
            "",
            true,
            1)]
        CommandlineLowTable = 424,

        [Structure("Commandline Wall Banner",
            "swlor_1846",
            "",
            true,
            1)]
        CommandlineWallBanner = 425,

        [Structure("Commandline Supply Locker",
            "swd_ward01",
            "",
            true,
            1)]
        CommandlineSupplyLocker = 426,

        [Structure("Commandline Floor Mat",
            "_mdrn_pl_carpt02",
            "",
            true,
            1)]
        CommandlineFloorMat = 427,

        [Structure("Commandline Data Console",
            "swd3_comp009",
            "",
            true,
            1)]
        CommandlineDataConsole = 428,

        [Structure("Commandline Bust",
            "swc_bust_cmd",
            "",
            true,
            1)]
        CommandlineBust = 429,

        [Structure("Commandline Work Stool",
            "swc_stl_cmd",
            "",
            true,
            1)]
        CommandlineWorkStool = 430,

        [Structure("Rustline Data Terminal",
            "slc_rustterm",
            "A weathered analysis terminal recovered from a sealed slicing schematic.",
            true,
            1)]
        RustlineDataTerminal = 431,

        [Structure("Cipherfile Cabinet",
            "slc_ciphcab",
            "A secure cabinet with integrated cipher controls.",
            true,
            1)]
        CipherfileCabinet = 432,

        [Structure("Listening Post Monitor",
            "slc_listmon",
            "A compact signals monitor built from a recovered clandestine design.",
            true,
            1)]
        ListeningPostMonitor = 433,

        [Structure("Ghost-Channel Console",
            "slc_ghostcon",
            "A cold-channel communications console with shielded storage.",
            true,
            1)]
        GhostChannelConsole = 434,

        [Structure("Blacksite Analysis Station",
            "slc_blackstat",
            "A rare analysis station intended for compartmentalized field work.",
            true,
            1)]
        BlacksiteAnalysisStation = 435,

        [Structure("Espionage Workbench",
            "espionage_bench",
            "",
            true,
            0)]
        EspionageWorkbench = 436,

        [Structure("Bed, Bunk (Cream)", "daf_sw378", "", true, 1)]
        SwtorBedBunkCream = 437,

        [Structure("Bed, Bunk, Open Frame", "daf_sw367", "", true, 1)]
        SwtorBedBunkOpenFrame = 438,

        [Structure("Bed, Ship Bunk (Dark)", "daf_sw374", "", true, 1)]
        SwtorBedShipBunkDark = 439,

        [Structure("Bed, Ship Bunk (Light)", "daf_sw375", "", true, 1)]
        SwtorBedShipBunkLight = 440,

        [Structure("Bed, Single (Cream)", "daf_sw379", "", true, 1)]
        SwtorBedSingleCream = 441,

        [Structure("Bed, Double (Navy)", "daf_sw371", "", true, 1)]
        SwtorBedDoubleNavy = 442,

        [Structure("Bed, Double, Bronze Frame", "daf_sw370", "", true, 1)]
        SwtorBedDoubleBronzeFrame = 443,

        [Structure("Bed, Double (Orange)", "daf_sw372", "", true, 1)]
        SwtorBedDoubleOrange = 444,

        [Structure("Bed, Double (Purple)", "daf_sw369", "", true, 1)]
        SwtorBedDoublePurple = 445,

        [Structure("Bed, Double (Grey Stripe)", "daf_sw377", "", true, 1)]
        SwtorBedDoubleGreyStripe = 446,

        [Structure("Bed, Jedi Stone", "daf_sw366", "", true, 1)]
        SwtorBedJediStone = 447,

        [Structure("Bed, Mandalorian (Olive)", "daf_sw368", "", true, 1)]
        SwtorBedMandalorianOlive = 448,

        [Structure("Bed, Four-Poster (Blue Metal)", "daf_sw380", "", true, 1)]
        SwtorBedFourPosterBlueMetal = 449,

        [Structure("Bed, Wooden Frame (Teal)", "daf_sw373", "", true, 1)]
        SwtorBedWoodenFrameTeal = 450,

        [Structure("Bench, Angled (Tan)", "swd_bench01", "", true, 1)]
        SwtorBenchAngledTan = 483,

        [Structure("Bench, Segmented (Dark Grey)", "swd3_bench02", "", true, 1)]
        SwtorBenchSegmentedDarkGrey = 484,

        [Structure("Bench, Segmented (Blue Grey)", "swd3_bench003", "", true, 1)]
        SwtorBenchSegmentedBlueGrey = 485,

        [Structure("Chair, Leather, Rounded Back", "aswtor_139", "", true, 1)]
        SwtorChairLeatherRoundedBack = 506,

        [Structure("Chair, Leather, Straight Back", "aswtor_140", "", true, 1)]
        SwtorChairLeatherStraightBack = 507,

        [Structure("Chair, Plasteel (Republic)", "aswtor_137", "", true, 1)]
        SwtorChairPlasteelRepublic = 508,

        [Structure("Chair, Plasteel Cantilever (Tan)", "aswtor_138", "", true, 1)]
        SwtorChairPlasteelCantileverTan = 509,

        [Structure("Chair, Ring Back (Olive)", "swd_chair001", "", true, 1)]
        SwtorChairRingBackOlive = 510,

        [Structure("Chair, Shell (Rose)", "swd_chair002", "", true, 1)]
        SwtorChairShellRose = 511,

        [Structure("Couch, Steel Frame (Black)", "aswtor_125", "", true, 1)]
        SwtorCouchSteelFrameBlack = 544,

        [Structure("Crate, Reinforced (Yellow Trim)", "daf_sw320", "", true, 1)]
        SwtorCrateReinforcedYellowTrim = 546,

        [Structure("Bookshelf, Jedi Archive (Red)", "swd2_jedl001", "", true, 1)]
        SwtorBookshelfJediArchiveRed = 653,

        [Structure("Bookshelf, Jedi Archive (Green)", "swd2_jedl002", "", true, 1)]
        SwtorBookshelfJediArchiveGreen = 654,

        [Structure("Jukebox, Twin Horn (Red)", "swd3_jukeb01", "", true, 1)]
        SwtorJukeboxTwinHornRed = 659,

        [Structure("Jukebox, Twin Horn (Blue)", "swd3_jukeb002", "", true, 1)]
        SwtorJukeboxTwinHornBlue = 660,

        [Structure("Jukebox, Arched (Silver)", "swd3_jukeb003", "", true, 1)]
        SwtorJukeboxArchedSilver = 661,

        [Structure("Jukebox, Arched (Blue and Gold)", "swd3_jukeb004", "", true, 1)]
        SwtorJukeboxArchedBlueGold = 662,

        [Structure("Jukebox, Arched (Silver and Green)", "swd3_jukeb005", "", true, 1)]
        SwtorJukeboxArchedSilverGreen = 663,

        [Structure("Lamp, Angled Desk", "swd_lamp01", "", true, 1)]
        SwtorLampAngledDesk = 673,

        [Structure("Locker, Metal (Green)", "aswtor_126", "", true, 1)]
        SwtorLockerMetalGreen = 675,

        [Structure("Locker, Metal (Grey)", "aswtor_128", "", true, 1)]
        SwtorLockerMetalGrey = 676,

        [Structure("Locker, Metal (Orange)", "aswtor_127", "", true, 1)]
        SwtorLockerMetalOrange = 677,

        [Structure("Poster, Sandwich Ad (Brown)", "swd_postr01", "", true, 1)]
        SwtorPosterSandwichAdBrown = 761,

        [Structure("Poster, Sandwich Ad (Purple)", "swd_postr02", "", true, 1)]
        SwtorPosterSandwichAdPurple = 762,

        [Structure("Rug, Octagonal (Blue)", "aswtor_161", "", true, 1)]
        SwtorRugOctagonalBlue = 781,

        [Structure("Rug, Ornate Border (Red)", "swd_rug01", "", true, 1)]
        SwtorRugOrnateBorderRed = 789,

        [Structure("Rug, Floral Border (Teal)", "swd_rug02", "", true, 1)]
        SwtorRugFloralBorderTeal = 790,

        [Structure("Rug, Angular Stripe (Red)", "swd_rug03", "", true, 1)]
        SwtorRugAngularStripeRed = 791,

        [Structure("Rug, Angular Stripe (Blue)", "swd_rug04", "", true, 1)]
        SwtorRugAngularStripeBlue = 792,

        [Structure("Rug, Gold Filigree", "swd_rug05", "", true, 1)]
        SwtorRugGoldFiligree = 793,

        [Structure("Safe, Compact Metal", "swd_sbox01", "", true, 1)]
        SwtorSafeCompactMetal = 795,

        [Structure("Couch, Curved (Red)", "swd_sofa01", "", true, 1)]
        SwtorCouchCurvedRed = 816,

        [Structure("Couch, Sectional (Blue)", "swd2_sofa002", "", true, 1)]
        SwtorCouchSectionalBlue = 817,

        [Structure("Couch, Long (Red and Cream)", "swd2_sofa003", "", true, 1)]
        SwtorCouchLongRedCream = 818,

        [Structure("Table, Cantina (Large)", "aswtor_148", "", true, 1)]
        SwtorTableCantinaLarge = 826,

        [Structure("Table, Cantina Set (Four Seats)", "aswtor_147", "", true, 1)]
        SwtorTableCantinaSetFourSeats = 827,

        [Structure("Table, Cantina (Small)", "aswtor_151", "", true, 1)]
        SwtorTableCantinaSmall = 828,

        [Structure("Table, Cantina Set (Two Seats)", "aswtor_150", "", true, 1)]
        SwtorTableCantinaSetTwoSeats = 829,

        [Structure("Table, Illuminated, Round", "swd_table01", "", true, 1)]
        SwtorTableIlluminatedRound = 837,

        [Structure("Table, Illuminated, Stools (With Drinks)", "swd_table02", "", true, 1)]
        SwtorTableIlluminatedStoolsWithDrinks = 838,

        [Structure("Table, Illuminated, Stools", "swd_table03", "", true, 1)]
        SwtorTableIlluminatedStools = 839,

        [Structure("Table, Rectangular (With Drinks)", "swd_table05", "", true, 1)]
        SwtorTableRectangularWithDrinks = 840,

        [Structure("Trash Can, Round (Teal Lights)", "swd_trash01", "", true, 1)]
        SwtorTrashCanRoundTealLights = 862,

        [Structure("Trash Can, Metal (Chute)", "aswtor_049", "", true, 1)]
        SwtorTrashCanMetalChute = 863,

        [Structure("Cabinet, Display (Narrow)", "swd_ward02", "", true, 1)]
        SwtorCabinetDisplayNarrow = 934,

        [Structure("Cabinet, Display (Wide)", "swd_ward03", "", true, 1)]
        SwtorCabinetDisplayWide = 935,

        [Structure("Cabinet, Display (Stocked)", "swd_ward04", "", true, 1)]
        SwtorCabinetDisplayStocked = 936,

        [Structure("Statue of Darth Fomóíre", "pl_fomoire", "", true, 1)]
        StatueDarthFomoire = 937,

        // BEGIN space trophies (generated by tools/SpaceRevampBalance/catalog.py)
        [Structure("Mounted Thruster Bell",
            "_mdrn_pl_shipp10",
            "A scorched thruster bell cut from a wrecked interceptor and set on a display stand.",
            true,
            0)]
        MountedThrusterBell = 457,

        [Structure("Salvaged Engine Coil",
            "_mdrn_pl_shipp04",
            "A heavy engine coil pulled from a bounty hunter's fighter, still marked with Hutt cartel sigils.",
            true,
            0)]
        SalvagedEngineCoil = 458,

        [Structure("Scorched Thruster Nozzle",
            "_mdrn_pl_shipp11",
            "A blackened thruster nozzle from a torpedo bomber, mounted as a wall piece.",
            true,
            0)]
        ScorchedThrusterNozzle = 459,

        [Structure("Wrecked Avionics Rack",
            "_mdrn_pl_debri05",
            "A rack of burned-out avionics salvaged from a sniper's cockpit, kept as a curiosity.",
            true,
            0)]
        WreckedAvionicsRack = 460,

        [Structure("Turbine Housing Trophy",
            "_mdrn_pl_shipp12",
            "A frost-scarred turbine housing from a Chiss-built interceptor, polished for display.",
            true,
            0)]
        TurbineHousingTrophy = 461,

        [Structure("Captured Hyperdrive Core",
            "_mdrn_pl_engineh",
            "An opened hyperdrive core from a Mandalorian war droid, its casing dented by cannon fire.",
            true,
            0)]
        CapturedHyperdriveCore = 462,

        [Structure("Wrecked Sensor Array",
            "_mdrn_pl_debri06",
            "The twisted remains of a jamming array, salvaged from a ship that hid in a nebula's gas.",
            true,
            0)]
        WreckedSensorArray = 463,

        [Structure("Wrecked Weapon Mount",
            "_mdrn_pl_debri07",
            "A laser cannon mount torn from a Sith fighter's wing, its emitter cracked and cold.",
            true,
            0)]
        WreckedWeaponMount = 464,

        [Structure("Burned-Out Power Generator",
            "_mdrn_pl_genert2",
            "A ship's power generator, burned out from the inside, kept as a reminder of a hard fight.",
            true,
            0)]
        BurnedOutPowerGenerator = 465,

        [Structure("Shattered Engine Turbine",
            "_mdrn_pl_engine1",
            "A shattered engine turbine from a stripped-down interceptor, mounted on a stand.",
            true,
            0)]
        ShatteredEngineTurbine = 466,

        [Structure("Mounted Engine Control Block",
            "_mdrn_pl_engctr1",
            "An engine control block salvaged from a droid gunship, wired to blink on command.",
            true,
            0)]
        MountedEngineControlBlock = 467,

        [Structure("Captured Flight Recorder",
            "_mdrn_pl_baserds",
            "An Imperial flight recorder that still projects the last seconds of its fighter's final sortie.",
            true,
            0)]
        CapturedFlightRecorder = 468,

        [Structure("Holo Star Chart",
            "_mdrn_pl_holod04",
            "A holographic chart of the Sith worlds, taken from an Imperial bomber's navigation computer.",
            true,
            0)]
        HoloStarChart = 469,

        [Structure("Pulsar-Scorched Hatch",
            "_mdrn_pl_shipp05",
            "A hexagonal hatch cut from a raider interceptor, its paint burned away by a pulsar's sweep.",
            true,
            0)]
        PulsarScorchedHatch = 470,

        [Structure("Gravity-Torn Turbine",
            "_mdrn_pl_engine2",
            "A turbine bent out of true by the pull of a black hole, salvaged from a raider bomber.",
            true,
            0)]
        GravityTornTurbine = 471,

        [Structure("Ion-Fused Control Block",
            "_mdrn_pl_engine3",
            "A control block whose tubes were fused solid by an ion storm, pulled from a jamming ship.",
            true,
            0)]
        IonFusedControlBlock = 472,

        [Structure("Magnetized Hull Panel",
            "_mdrn_pl_debri09",
            "A blue hull panel still faintly magnetized, cut from a sniper's ship near a magnetar.",
            true,
            0)]
        MagnetizedHullPanel = 473,

        [Structure("Ember-Scarred Engine Control",
            "_mdrn_pl_engctr2",
            "An engine control console scarred by a red giant's heat, taken from a raider fighter.",
            true,
            0)]
        EmberScarredEngineControl = 474,

        [Structure("Graveyard Flagship Generator",
            "_mdrn_pl_genert3",
            "A wrecked generator from a Rift Raider flagship, pulled from the ship graveyard as proof of the kill.",
            true,
            0)]
        GraveyardFlagshipGenerator = 475,

        [Structure("Frost-Rimed Hull Section",
            "_mdrn_pl_shipp06",
            "A section of a mining hauler's hull, still rimed with frost from the Eshan approach, mounted as a wall piece.",
            true,
            0)]
        FrostRimedHullSection = 476,
        // END space trophies

        // Buildings start here (5000+)
        [Structure("City Hall - Style 1",
            "city_hall",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.CityHallStyle1,
            false)]
        CityHall = 5000,

        [Structure("Bank - Style 1",
            "bank",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.BankStyle1)]
        Bank = 5001,

        [Structure("Medical Center - Style 1",
            "medical_center",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.MedicalCenterStyle1)]
        MedicalCenter = 5002,

        [Structure("Starport - Style 1",
            "starport",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.StarportStyle1)]
        Starport = 5003,

        [Structure("Cantina - Style 1",
            "cantina",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.CantinaStyle1)]
        Cantina = 5004,

        [Structure("Small House - Style 1",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.SmallHouseStyle1)]
        SmallHouseStyle1 = 5005,

        [Structure("Small House - Style 2",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.SmallHouseStyle2)]
        SmallHouseStyle2 = 5006,

        [Structure("Small House - Style 3",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.SmallHouseStyle3)]
        SmallHouseStyle3 = 5007,

        [Structure("Small House - Style 4",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.SmallHouseStyle4)]
        SmallHouseStyle4 = 5008,

        [Structure("Medium House - Style 1",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.MediumHouseStyle1)]
        MediumHouseStyle1 = 5009,

        [Structure("Medium House - Style 2",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.MediumHouseStyle2)]
        MediumHouseStyle2 = 5010,

        [Structure("Medium House - Style 3",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.MediumHouseStyle3)]
        MediumHouseStyle3 = 5011,

        [Structure("Medium House - Style 4",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.MediumHouseStyle4)]
        MediumHouseStyle4 = 5012,

        [Structure("Large House - Style 1",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.LargeHouseStyle1)]
        LargeHouseStyle1 = 5013,

        [Structure("Large House - Style 2",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.LargeHouseStyle2)]
        LargeHouseStyle2 = 5014,

        [Structure("Large House - Style 3",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.LargeHouseStyle3)]
        LargeHouseStyle3 = 5015,

        [Structure("Large House - Style 4",
            "house1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.LargeHouseStyle4)]
        LargeHouseStyle4 = 5016,

        [Structure("Lab - Style 1",
            "lab1",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.LabStyle1)]
        LabStyle1 = 5017,

        [Structure("Station Core",
            "city_hall",
            "",
            true,
            0,
            PropertyType.City,
            PropertyLayoutType.CityHallStyle1,
            false)]
        StationCore = 5018,

        // Station-only buildings (plan section 25): consoles on a station's deck, without an interior.
        [Structure("Shipyard",
            "engineering_term",
            "",
            true,
            0,
            PropertyType.City)]
        Shipyard = 5019,

        [Structure("Asteroid Drill",
            "swlor_0034",
            "",
            true,
            0,
            PropertyType.City)]
        AsteroidDrill = 5020,

        [Structure("Jump Beacon",
            "swlor_0024",
            "",
            true,
            0,
            PropertyType.City)]
        JumpBeacon = 5021,

        // BEGIN space decor (generated by tools/SpaceRevampBalance/catalog.py)
        [Structure("Captain's Holotable",
            "_mdrn_pl_table17",
            "A command holotable that projects star charts and fleet positions above the captain's console.",
            true,
            1)]
        CaptainsHolotable = 5022,

        [Structure("Star Map Pedestal",
            "_mdrn_pl_basestm",
            "A navigator's pedestal that holds the hyperspace routes a ship has charted.",
            true,
            1)]
        StarMapPedestal = 5023,

        [Structure("Holo Star Globe",
            "_mdrn_pl_holgl7l",
            "A large holographic star, a favorite centerpiece of spacers' quarters.",
            true,
            1)]
        HoloStarGlobe = 5024,
        // END space decor

        // Player City Revamp: farming. The City Revamp reserves 5100-5129.
        [Structure("Garden Plot",
            "growing_plant",
            "A plot of tilled earth where a seed grows into a crop. Place it outdoors in a city or inside a house.",
            true,
            0,
            PropertyType.City | PropertyType.House)]
        GardenPlot = 5100,

        // City structures for duels
        [Structure("Dueling Ring",
            "swlor_0049",
            "A referee's console beside a marked ring. One player challenges another inside the ring, and while the duel lasts, a blow that would kill a duelist subdues them instead.",
            true,
            0,
            PropertyType.City)]
        DuelingRing = 5101,

        // City structures for stores
        [Structure("Market Stall",
            "swd_mstnd01",
            "A stall for a city market, tended by a vendor who sells the stock the mayor picks: general goods, crafting supplies or decor. A city may place one for each city level.",
            true,
            0,
            PropertyType.City)]
        MarketStall = 5102,

        // Player City Revamp: travelers. A city-only structure on open ground that counts against the city's structure limit.
        [Structure("Traveler's Lodge",
            "swlor_1259",
            "A large tent where the traveling merchants who visit the city set up. A city may place one. Each week the travelers move to a different city with a lodge, and the city collects its sales tax on what they sell.",
            true,
            0,
            PropertyType.City)]
        TravelersLodge = 5103,

        // Player City Revamp: livestock. A city-only structure on open ground that counts against the city's structure limit.
        [Structure("Corral",
            "swlor_0094",
            "An open pen for a city's animals. It holds 3 animals, and a city can have 2 corrals for each city level. Young animals are raised here: talk to an animal to feed it, collect from it, butcher it or crate it.",
            true,
            0,
            PropertyType.City)]
        Corral = 5104,

        // Player City Revamp: enzyme cultures. Inside a house, since a vat is farm equipment for a farmer's own home.
        [Structure("Fermentation Vat",
            "fermentation_vat",
            "A vat that cultures enzymes for breeders. Place it inside a house in a city. Give it 2 crops, 1 manure and Distilled Water, and 2 days later it makes one enzyme of the type and color you pick. It copies a color only after you have shown it one hunted enzyme of that color.",
            true,
            0,
            PropertyType.House)]
        FermentationVat = 5105,

        // BEGIN planet identity decor (generated by tools/PlanetIdentity/generate.py)
        // Player City Revamp: planet and station decor (slice 5g). One block of 8 ids for each set, in the order
        // Viscara, Mon Cala, Korriban, Hutlar, Tatooine, Dantooine, Dathomir, station, inside the reserved 5130-5189;
        // Smuggler's Moon and Eshan take the unused halves of Viscara's and Mon Cala's blocks (5134-5137, 5142-5145).
        [Structure("Veles Fountain Statue",
            "aswtor_021",
            "A marble figure like the one in the fountain of Veles' main square, cut down to stand in a hall or garden.",
            true,
            1)]
        ViscaraFountainStatue = 5130,

        [Structure("Veles Street Lamp",
            "_mdrn_pl_strtlmp",
            "A cast street lamp of the kind that lights the old Veles boulevards.",
            true,
            1)]
        ViscaraStreetLamp = 5131,

        [Structure("Orchard Planter",
            "swlor_0762",
            "A long planter for the herbs and dwarf fruit trees Viscaran farmers keep by their doors.",
            true,
            1)]
        ViscaraOrchardPlanter = 5132,

        [Structure("Viscaran Fern Cluster",
            "aswtor_185",
            "A lush clump of the broad ferns that crowd the Viscaran wildlands.",
            true,
            1)]
        ViscaraFernCluster = 5133,

        [Structure("Tide Fountain",
            "swlor_0808",
            "A sleek fountain whose water rises and curls like a Mon Calamari wave-song.",
            true,
            1)]
        MonCalaTideFountain = 5138,

        [Structure("Giant Reef Shell",
            "zep_pn_shl_007",
            "An enormous angel's wing shell, hauled up from the reefs of Mon Cala.",
            true,
            1)]
        MonCalaGiantShell = 5139,

        [Structure("Reef Kolto Tank",
            "swlor_0724",
            "A kolto tank in the style of the reef clinics, humming with a pale glow.",
            true,
            1)]
        MonCalaKoltoTank = 5140,

        [Structure("Kelp Garden Planter",
            "swlor_1002",
            "A strange planter of the kind Mon Calamari gardeners use to keep kelp and sea-grass.",
            true,
            1)]
        MonCalaKelpPlanter = 5141,

        [Structure("Sith Obelisk",
            "_mdrn_pl_obelisk",
            "A black obelisk carved with Sith glyphs, copied from the monuments of the Valley of the Dark Lords.",
            true,
            1)]
        KorribanSithObelisk = 5146,

        [Structure("Sith Standard",
            "_mdrn_pl_bannr06",
            "A standing banner in Sith colors, hung from a dark iron frame.",
            true,
            1)]
        KorribanSithStandard = 5147,

        [Structure("Sith Pedestal",
            "swlor_0838",
            "A carved pedestal for relics and trophies of the dark side.",
            true,
            1)]
        KorribanSithPedestal = 5148,

        [Structure("Tomb Brazier",
            "zep_firebowl003",
            "A heavy brazier that burns with a low red flame, like those that light the tombs.",
            true,
            1)]
        KorribanTombBrazier = 5149,

        [Structure("Mandalorian Armor Stand",
            "nwn2armorsta001",
            "A stand for a full set of Mandalorian armor, kept polished between wars.",
            true,
            1)]
        HutlarArmorStand = 5154,

        [Structure("Clan Rifle Rack",
            "_mdrn_pl_wpnrck3",
            "A rack that holds a clan's rifles in a neat row.",
            true,
            1)]
        HutlarRifleRack = 5155,

        [Structure("Clan Weapons Crate",
            "swd3_wepcr01",
            "A battered crate stamped with a clan's mark, sized for a squad's spare weapons.",
            true,
            1)]
        HutlarWeaponsCrate = 5156,

        [Structure("Clan Hearth Brazier",
            "zep_brazier001",
            "A standing brazier where a clan gathers to eat, argue and sing.",
            true,
            1)]
        HutlarHearthBrazier = 5157,

        [Structure("Moisture Vaporator",
            "swlor_0539",
            "A moisture vaporator, the machine every Tatooine farm lives on.",
            true,
            1)]
        TatooineMoistureVaporator = 5162,

        [Structure("Water Barrels",
            "swlor_1379",
            "A pair of barrels of reclaimed water, the most valuable thing on a farm.",
            true,
            1)]
        TatooineWaterBarrels = 5163,

        [Structure("Tusken Rifle Mount",
            "swlor_0503",
            "A Tusken raider's rifle, mounted on a bracket as a trophy.",
            true,
            1)]
        TatooineTuskenRifle = 5164,

        [Structure("Desert Food Stall",
            "swlor_0811",
            "A canvas-roofed stall for selling roasted meat and fruit in the shade.",
            true,
            1)]
        TatooineDesertStall = 5165,

        [Structure("Enclave Ruin Block",
            "swlor_1066",
            "A weathered block of stone, salvaged from the ruined Jedi Enclave.",
            true,
            1)]
        DantooineEnclaveRuin = 5170,

        [Structure("Khoonda Dairy Vat",
            "zep_basket002",
            "A wooden vat for curdling the milk of the plains herds.",
            true,
            1)]
        DantooineDairyVat = 5171,

        [Structure("Plains Crop Rows",
            "daf_sw339",
            "A bed of grain stalks, standing as they do in the fields around Khoonda.",
            true,
            1)]
        DantooineCropRows = 5172,

        [Structure("Grain Sacks",
            "swd_bursac01",
            "A stack of burlap sacks full of threshed grain.",
            true,
            1)]
        DantooineGrainSacks = 5173,

        [Structure("Nightsister Cauldron",
            "zep_cauldron001",
            "A black cauldron of the kind Nightsister covens brew in.",
            true,
            1)]
        DathomirNightsisterCauldron = 5178,

        [Structure("Rancor Skull",
            "_mdrn_pl_alnskll",
            "The skull of a rancor, big enough to sit in.",
            true,
            1)]
        DathomirRancorSkull = 5179,

        [Structure("Bone Tree",
            "_mdrn_pl_bonetr2",
            "A tree of pale bone, lashed together as a clan totem.",
            true,
            1)]
        DathomirBoneTree = 5180,

        [Structure("Coven Brazier",
            "zep_firebowl002",
            "A squat iron brazier where a coven burns herbs and bones.",
            true,
            1)]
        DathomirCovenBrazier = 5181,

        [Structure("Cryo Tank",
            "_mdrn_pl_cryotk1",
            "A cryogenic tank, empty and humming, a spacer's reminder of the long haul.",
            true,
            1)]
        SpacerCryoTank = 5186,

        [Structure("Hydroponic Trough",
            "_mdrn_pl_hydrop1",
            "A trough of nutrient gel where station crews grow their greens.",
            true,
            1)]
        SpacerHydroponicTrough = 5187,

        [Structure("Cargo Crate Stack",
            "aswtor_102",
            "A stack of cargo crates strapped down for transit.",
            true,
            1)]
        SpacerCargoStack = 5188,

        [Structure("Crew Locker",
            "swlor_0733",
            "A steel locker, standard issue for a station crew.",
            true,
            1)]
        SpacerCrewLocker = 5189,

        [Structure("Hutt Throne",
            "swd_huttr01",
            "A broad, cushioned dais of the kind a Hutt lord holds court from, built for a Hutt's bulk.",
            true,
            1)]
        SmugglersMoonHuttThrone = 5134,

        [Structure("Hutt Clan Statue",
            "swd_hutst01",
            "A statue of a Hutt lord, raised to remind every tenant whose moon this is.",
            true,
            1)]
        SmugglersMoonHuttStatue = 5135,

        [Structure("Promenade Slot Machine",
            "swd_smach05",
            "A slot machine from the Promenade casinos, rigged like all of them in the house's favor.",
            true,
            1)]
        SmugglersMoonSlotMachine = 5136,

        [Structure("Bounty Board",
            "swd3_bhbrd01",
            "A holo board of open bounties and wanted notices, like the ones in every cantina on the Promenade.",
            true,
            1)]
        SmugglersMoonBountyBoard = 5137,

        [Structure("Hearth Ward Blossom Tree",
            "zep_blssmtree002",
            "A flowering tree of the kind planted along the lanes of the Hearth Ward, said to bloom even in an Eshan winter.",
            true,
            1)]
        EshanBlossomTree = 5142,

        [Structure("Keshan Pagoda Shrine",
            "zep_shrine01",
            "A tiered stone shrine like the ones pilgrims leave along the path to the Keshan Peaks.",
            true,
            1)]
        EshanPagodaShrine = 5143,

        [Structure("Highcrest Folding Screen",
            "zep_screen001",
            "A painted folding screen of the kind that divides the halls of the Highcrest Quarter.",
            true,
            1)]
        EshanFoldingScreen = 5144,

        [Structure("Temple Gong",
            "swlor_0809",
            "A bronze gong like the one that calls the hours at the Eshan Temple.",
            true,
            1)]
        EshanTempleGong = 5145,
        // END planet identity decor

        // BEGIN city exclusives (generated by tools/CityExclusives/generate.py)
        // Player City Revamp: city-exclusive store decor (slice 4e), inside the reserved 5190-5199. City stores sell these with a
        // weekly allowance (CityStoreCatalog); no recipe makes them.
        [Structure("City Banner, Blue",
            "swlor_0117",
            "A blue civic banner to hang in a hall or a front room. Sold only at a city's City Hall.",
            true,
            1)]
        CityBannerBlue = 5190,

        [Structure("City Banner, Gold",
            "swlor_0118",
            "A gold civic banner to hang in a hall or a front room. Sold only at a city's City Hall.",
            true,
            1)]
        CityBannerGold = 5191,

        [Structure("Civic Wall Crest",
            "swd3_ban003",
            "A decorative wall hanging that bears a city's crest, for a hall or a study. Sold only at a city's City Hall.",
            true,
            1)]
        CivicWallCrest = 5192,

        [Structure("Archive Crest",
            "swlor_0121",
            "A banner that bears the crest of a city archive, for a study or a library. Sold only at a city's City Hall.",
            true,
            1)]
        ArchiveCrest = 5193,

        [Structure("Clinic Display Panel",
            "swlor_0643",
            "A medical display panel of the kind a clinic keeps beside its beds. It is decoration only. Sold only at a city's Medical Center.",
            true,
            1)]
        ClinicDisplayPanel = 5194,

        [Structure("Clinic Bacta Tank",
            "swlor_1417",
            "A bacta tank for a clinic or a lab. It is decoration only and heals nobody. Sold only at a city's Medical Center.",
            true,
            1)]
        ClinicBactaTank = 5195,

        [Structure("Spaceport Signpost",
            "_mdrn_pl_signp14",
            "A signpost that points the way to the spaceport. Sold only at a city's Starport.",
            true,
            1)]
        SpaceportSignpost = 5196,

        [Structure("Spaceport Wall Sign",
            "swlor_1336",
            "A wall sign that marks the spaceport. Sold only at a city's Starport.",
            true,
            1)]
        SpaceportWallSign = 5197,

        [Structure("Pavilion Banner",
            "swlor_0124",
            "A banner of the kind that hangs over a festival pavilion. Sold only at a city's decor stalls.",
            true,
            1)]
        PavilionBanner = 5198,

        [Structure("Artisans' Guild Banner",
            "swlor_0120",
            "A guild banner for a workshop wall. Sold only at a city's crafting supplies stalls.",
            true,
            1)]
        GuildBanner = 5199,
        // END city exclusives
    }

    public class StructureAttribute : Attribute
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsActive { get; set; }
        public string Resref { get; set; }
        public int ItemStorage { get; set; }
        public PropertyType RestrictedPropertyTypes { get; set; }
        public PropertyLayoutType LayoutType { get; set; }
        public bool CanBeRetrieved { get; set; }
        public StructureCategoryType Category { get; set; }

        public StructureAttribute(
            string name,
            string resref,
            string description,
            bool isActive,
            int itemStorage,
            PropertyType restrictedPropertyTypes =
                PropertyType.Apartment |
                PropertyType.CityHall |
                PropertyType.Starship |
                PropertyType.City |
                PropertyType.Bank |
                PropertyType.MedicalCenter |
                PropertyType.Starport |
                PropertyType.Cantina |
                PropertyType.House |
                PropertyType.Lab,
            PropertyLayoutType layoutType = PropertyLayoutType.Invalid,
            bool canBeRetrieved = true,
            StructureCategoryType category = StructureCategoryType.Structure)
        {
            Name = name;
            Resref = resref;
            Description = description;
            IsActive = isActive;
            ItemStorage = itemStorage;
            RestrictedPropertyTypes = restrictedPropertyTypes;
            LayoutType = layoutType;
            CanBeRetrieved = canBeRetrieved;
            Category = category;
        }
    }
}
