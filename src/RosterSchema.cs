using System.Buffers.Binary;
using System.Text;

namespace NBA2K23ShotTrainer;

public readonly record struct FieldDef(int Index, string Name, string Group);

public readonly record struct BitFieldDef(string Key, string Label, int ByteOffset, int BitOffset, int BitWidth, int MaxValue, bool Signed = false);

public readonly record struct GroupedBitFieldDef(string Group, BitFieldDef Field);

public static class RosterSchema
{
    public const int PlayerStride      = 0x4F0;
    public const int TeamStride        = 0x1258;
    public const int SeasonStatsStride = 0x30;

    // === PLAYERDATA EXACT OFFSETS (100% CRC32-verified from NBA2K23.exe reflection table) ===
    public const int OffLastName       = 0x000; // char16[20] (40 bytes)
    public const int OffFirstName      = 0x028; // char16[20] (40 bytes)
    public const int OffWeightLbs      = 0x058; // float32
    public const int OffTeamPtr        = 0x060; // TEAMDATA*
    public const int OffGraphicId      = 0x06C; // u16 GraphicId (bits 0..15)
    public const int OffBodyPtr        = 0x088; // APPEARANCEDATA* (Height u16 cm*100 @ +0, Wingspan u16 cm*100 @ +2)
    public const int OffCollegeId      = 0x0B0; // u16 CollegeCollegeId ("From")
    public const int OffDraftedTeamId  = 0x0B2; // u16 DraftedTeamId
    public const int OffPortraitTeamId = 0x0B8; // u16
    public const int OffActionShotId   = 0x0C8; // u16 ActionShotId (chr_rXXXX_a1.iff)
    public const int OffPhotoId        = 0x0CA; // u16 PhotoId (chr_gXXXX.iff)
    public const int OffPlayerUniqueId = 0x0CC; // u16 BoxScore/SeasonStats PlayerId (matches BOXSCORE_STATLINE.PlayerId)
    public const int OffSeasonIdxArray = 0x0D4; // s16[25]: slot 0 = Current Year, slot 1 = Current Year - 1, ...
    public const int SeasonSlotCount   = 25;
    public const int OffContractSal    = 0x180; // Wage..Wage6 (u32[6], bits 0..30 = USD, preserve bit 31!)
    public const int ContractYearCount = 6;
    public const int OffNickname       = 0x1A8; // char16[16] NickName_Low (32 bytes)
    public const int OffJerseyNickname = 0x1C8; // char16[16] JerseyNickName (32 bytes)
    public const int OffOverall        = 0x420; // u8
    public const int OffAttributes     = 0x423; // u8[57], raw = (rating - 25) * 3
    public const int OffEmotionAttr    = 0x456; // u8 EmotionAbilityRaw (Personality)
    public const int OffTendencies     = 0x45C; // u8[99], 0..99
    public const int OffBadgeStart     = 0x4C2; // 64 x 3-bit gameplay badges across 0x4C2..0x4E2

    // Vitals bitfields
    public static readonly BitFieldDef FldBirthYear           = new("BirthYear",            "Birth Year",                    0x06C, 16, 12, 2100);
    public static readonly BitFieldDef FldBirthMonth          = new("BirthMonth",           "Birth Month",                   0x06C, 28,  4, 12);
    public static readonly BitFieldDef FldBirthDay            = new("BirthDay",             "Birth Day",                     0x070,  0,  5, 31);
    public static readonly BitFieldDef FldPlayerType          = new("Type",                 "Type",                          0x070,  5,  3, 7);
    public static readonly BitFieldDef FldIsActive            = new("IsActive",             "Is Active",                     0x070,  8,  1, 1);
    public static readonly BitFieldDef FldIsHidden            = new("IsHidden",             "Is Hidden",                     0x070,  9,  1, 1);
    public static readonly BitFieldDef FldIsGenerated         = new("IsGenerated",          "Is Generated",                  0x070, 10,  1, 1);
    public static readonly BitFieldDef FldIsDraftProspect     = new("IsDraftProspect",      "Is Draft Prospect",             0x070, 11,  1, 1);
    public static readonly BitFieldDef FldWasDrafted          = new("WasDrafted",           "Was Drafted",                   0x070, 12,  1, 1);
    public static readonly BitFieldDef FldJerseyNumber        = new("JerseyNumber",         "Number",                        0x070, 13,  7, 99);
    public static readonly BitFieldDef FldPeakStart           = new("PeakAge",              "Peak Start",                    0x070, 20,  6, 63);
    public static readonly BitFieldDef FldPeakEnd             = new("PeakEnd",              "Peak End",                      0x070, 26,  6, 63);
    public static readonly BitFieldDef FldIsGLeagueSendDown   = new("IsDLeagueSendDown",    "Is G-League Send Down",         0x074,  0,  1, 1);
    public static readonly BitFieldDef FldGLeagueTeam         = new("GLeagueTeam",          "G-League Team Id",              0x074, 21,  5, 31);
    public static readonly BitFieldDef FldPos1                = new("Position",             "Position",                      0x0D0,  8,  3, 4);
    public static readonly BitFieldDef FldPos2                = new("SecondaryPosition",    "2nd Position",                  0x0D0, 11,  3, 5);
    public static readonly BitFieldDef FldPos3                = new("TertiaryPosition",     "3rd Position",                  0x0D0, 14,  3, 5);
    public static readonly BitFieldDef FldDomHand             = new("BestHand",             "Dominant Hand",                 0x0D0, 25,  1, 1);
    public static readonly BitFieldDef FldDomDunkHand         = new("BestDunkHand",         "Dominant Dunk Hand",            0x0D0, 26,  2, 2);
    public static readonly BitFieldDef FldPlayType1           = new("PlayType1",            "Play Type 1",                   0x144,  0,  4, 14);
    public static readonly BitFieldDef FldPlayType2           = new("PlayType2",            "Play Type 2",                   0x144,  4,  4, 14);
    public static readonly BitFieldDef FldPlayType3           = new("PlayType3",            "Play Type 3",                   0x144,  8,  4, 14);
    public static readonly BitFieldDef FldPlayType4           = new("PlayType4",            "Play Type 4",                   0x144, 12,  4, 14);
    public static readonly BitFieldDef FldPlayInitiator       = new("IsPlayInitiator",      "Play Initiator",                0x144, 18,  1, 1);
    public static readonly BitFieldDef FldNameOrder           = new("FlipFirstLast",        "Name Order",                    0x154,  7,  1, 1);
    public static readonly BitFieldDef FldDraftYearRaw        = new("YearDrafted",          "Draft Year (+1900)",            0x154,  8,  8, 255);
    public static readonly BitFieldDef FldCreatedNickname     = new("CreatedNickname",      "Created Player NickName",       0x16C, 24,  7, 94);
    public static readonly BitFieldDef FldIsHistoric          = new("IsHistoric",           "Is Historic",                   0x184, 31,  1, 1);
    public static readonly BitFieldDef FldIsGLeague           = new("IsDLeague",            "Is G-League",                   0x188, 31,  1, 1);
    public static readonly BitFieldDef FldRecentDraftSigning  = new("RecentDraftSigning",   "Recent Draft Signing",          0x18C, 31,  1, 1);
    public static readonly BitFieldDef FldQualifiesWorld      = new("QualifiesWorld",       "Qualifies For World Team",      0x19C, 31,  1, 1);
    public static readonly BitFieldDef FldLoyalty             = new("Loyalty",              "Loyalty",                       0x208,  5,  7, 100);
    public static readonly BitFieldDef FldPlayForWinner       = new("PlayForWinner",        "Play For Winner",               0x208, 12,  7, 100);
    public static readonly BitFieldDef FldFinancialSec        = new("FinancialSecurity",    "Financial Security",            0x208, 19,  7, 100);
    public static readonly BitFieldDef FldForceNonStarter     = new("ForceNonStarter",      "Force Non-Starter",             0x2D8, 26,  2, 2);
    public static readonly BitFieldDef FldDraftPick           = new("DraftedPick",          "Draft Pick",                    0x2EE,  6,  6, 63);
    public static readonly BitFieldDef FldDraftRound          = new("DraftedRound",         "Draft Round",                   0x310, 21,  4, 15);
    public static readonly BitFieldDef FldCachedOverallValid  = new("CachedOverallValid",   "Cached Overall Valid",          0x318,  6,  1, 1);
    public static readonly BitFieldDef FldProtectedInDraft    = new("IsProtectedInDraft",   "Protected In Expansion Draft",  0x318, 31,  1, 1);
    public static readonly BitFieldDef FldBecomeCoach         = new("MakeACoach",           "Become a Coach After Retire",   0x324, 30,  1, 1);
    public static readonly BitFieldDef FldRosterYear          = new("RosterYear",           "Year of Age Calculation [*]",   0x328,  0, 11, 2047);
    public static readonly BitFieldDef FldNameShowcase        = new("JerseyNameType",       "Name Showcase",                 0x34C, 26,  2, 3);
    public static readonly BitFieldDef FldYearsPro            = new("YearsPro",             "Years Pro",                     0x350, 21,  5, 31);
    public static readonly BitFieldDef FldMinPotential        = new("MinPotential",         "Min Potential",                 0x370,  0,  7, 99);
    public static readonly BitFieldDef FldMaxPotential        = new("MaxPotential",         "Max Potential",                 0x370,  7,  7, 99);
    public static readonly BitFieldDef FldBoomPercent         = new("BoomPercent",          "Boom %",                        0x370, 14,  7, 100);
    public static readonly BitFieldDef FldBustPercent         = new("BustPercent",          "Bust %",                        0x370, 21,  7, 100);
    public static readonly BitFieldDef FldMustRetireNextYear  = new("MustRetireNextYear",   "Must Retire Next Year",         0x37C,  3,  1, 1);

    // Contract bitfields
    public static readonly BitFieldDef FldTwoWayDaysLeft   = new("TwoWayNBADaysLeft","Two-way Days Left",          0x138, 26,  6, 63);
    public static readonly BitFieldDef FldContractThought  = new("ResignStatus",     "Contract Thought",           0x214,  0,  3, 4);
    public static readonly BitFieldDef FldContractOption   = new("ContractOption",   "Contract Option",            0x310, 29,  2, 3);
    public static readonly BitFieldDef FldExtNoTrade       = new("ExtNoTradeClause", "Extension No Trade",         0x318,  5,  1, 1);
    public static readonly BitFieldDef FldContractType     = new("FreeAgencyType",   "Contract Type",              0x320, 14,  2, 2);
    public static readonly BitFieldDef FldYearsLeft        = new("YearsLeft",        "Years Left On Contract",     0x328, 18,  5, 7);
    public static readonly BitFieldDef FldOrigContractYrs  = new("ContractLength",   "Original Contract Years",    0x33C, 12,  3, 7);
    public static readonly BitFieldDef FldExtLength        = new("ExtensionLength",  "Extension Length",           0x33C, 15,  3, 7);
    public static readonly BitFieldDef FldExtOption        = new("ExtensionOption",  "Extension Option",           0x33C, 18,  2, 3);
    public static readonly BitFieldDef FldNoTrade          = new("NoTradeClause",    "No Trade",                   0x340, 20,  1, 1);
    public static readonly BitFieldDef FldBirdYears        = new("BirdYears",        "BIRD_YEARS",                 0x350, 26,  5, 31);
    public static readonly BitFieldDef FldEuroStashYears   = new("EuroStashYears",   "Euro-stash Years Left",      0x37C, 27,  3, 7);

    // Career Highs (14 fields, 100% CRC32-verified)
    public static readonly BitFieldDef[] CareerHighFields =
    {
        new("CH_PTS", "Points",                  0x154, 17, 8, 255),
        new("CH_FGM", "Field Goals Made",        0x154, 25, 7, 127),
        new("CH_FGA", "Field Goals Attempted",   0x158,  0, 7, 127),
        new("CH_3PM", "3pt Field Goals Made",    0x15C, 18, 6, 63),
        new("CH_3PA", "3pt Field Goals Attempted",0x15C, 0, 6, 63),
        new("CH_FTM", "Free Throws Made",        0x15C, 12, 6, 63),
        new("CH_FTA", "Free Throws Attempted",   0x15C,  6, 6, 63),
        new("CH_REB", "Total Rebounds",          0x31C, 19, 6, 63),
        new("CH_ORB", "Offensive Rebounds",      0x36C, 14, 6, 63),
        new("CH_DRB", "Defensive Rebounds",      0x36C, 20, 6, 63),
        new("CH_AST", "Assists",                 0x31C, 13, 6, 63),
        new("CH_STL", "Steals",                  0x158,  7, 5, 31),
        new("CH_BLK", "Blocks",                  0x158, 12, 5, 31),
        new("CH_MIN", "Minutes Played",          0x378, 18, 7, 127),
    };

    // Season Highs (14 fields, 100% CRC32-verified)
    public static readonly BitFieldDef[] SeasonHighFields =
    {
        new("SH_PTS", "Points",                  0x160,  8, 8, 255),
        new("SH_FGM", "Field Goals Made",        0x160, 16, 7, 127),
        new("SH_FGA", "Field Goals Attempted",   0x160, 23, 7, 127),
        new("SH_3PM", "3pt Field Goals Made",    0x160,  0, 6, 63),
        new("SH_3PA", "3pt Field Goals Attempted",0x15C,24, 6, 63),
        new("SH_FTM", "Free Throws Made",        0x168, 16, 6, 63),
        new("SH_FTA", "Free Throws Attempted",   0x168, 10, 6, 63),
        new("SH_REB", "Total Rebounds",          0x340, 14, 6, 63),
        new("SH_ORB", "Offensive Rebounds",      0x36C, 26, 6, 63),
        new("SH_DRB", "Defensive Rebounds",      0x074,  1, 6, 63),
        new("SH_AST", "Assists",                 0x168, 22, 6, 63),
        new("SH_STL", "Steals",                  0x164,  5, 5, 31),
        new("SH_BLK", "Blocks",                  0x164,  0, 5, 31),
        new("SH_MIN", "Minutes Played",          0x378, 25, 7, 127),
    };

    // PLAYERSTATDATA (48-byte Season History struct, 100% CRC32-verified)
    public static readonly BitFieldDef StatGP        = new("GP",        "Games Played",      0x08,  0,  7, 127);
    public static readonly BitFieldDef StatGS        = new("GS",        "Games Started",     0x0C,  0,  7, 127);
    public static readonly BitFieldDef StatMIN       = new("MIN",       "Minutes",           0x0C,  7, 13, 8191);
    public static readonly BitFieldDef StatPTS       = new("PTS",       "Points",            0x20,  0, 16, 65535);
    public static readonly BitFieldDef StatPlusMinus = new("PM",        "+/-",               0x20, 16, 16, 32767, Signed: true);
    public static readonly BitFieldDef StatFGM       = new("FGM",       "FGM",               0x0C, 20, 12, 4095);
    public static readonly BitFieldDef StatFGA       = new("FGA",       "FGA",               0x08, 15, 13, 8191);
    public static readonly BitFieldDef Stat3PM       = new("3PM",       "3PM",               0x18, 22, 10, 1023);
    public static readonly BitFieldDef Stat3PA       = new("3PA",       "3PA",               0x18,  0, 11, 2047);
    public static readonly BitFieldDef StatFTM       = new("FTM",       "FTM",               0x14,  0, 11, 2047);
    public static readonly BitFieldDef StatFTA       = new("FTA",       "FTA",               0x14, 11, 11, 2047);
    public static readonly BitFieldDef StatORB       = new("ORB",       "OREB",              0x14, 22, 10, 1023);
    public static readonly BitFieldDef StatDRB       = new("DRB",       "DREB",              0x1C,  0, 15, 32767);
    public static readonly BitFieldDef StatAST       = new("AST",       "Assists",           0x18, 11, 11, 2047);
    public static readonly BitFieldDef StatSTL       = new("STL",       "Steals",            0x10,  0, 11, 2047);
    public static readonly BitFieldDef StatBLK       = new("BLK",       "Blocks",            0x10, 11, 11, 2047);
    public static readonly BitFieldDef StatTOV       = new("TOV",       "Turnovers",         0x1C, 15, 15, 32767);
    public static readonly BitFieldDef StatPF        = new("PF",        "Fouls",             0x10, 22, 10, 1023);

    // PLAYERSTATDATA Awards bitfields (100% CRC32-verified)
    public static readonly BitFieldDef AwardChampion = new("Champion",  "Championship",         0x1C, 30, 1, 1);
    public static readonly BitFieldDef AwardFinalsMvp= new("FinalsMVP", "Finals MVP",           0x1C, 31, 1, 1);
    public static readonly BitFieldDef AwardMvp      = new("MVP",       "MVP",                  0x08,  7, 1, 1);
    public static readonly BitFieldDef AwardAllNba   = new("AllNBA",    "All-NBA Team",         0x08, 28, 2, 3);
    public static readonly BitFieldDef AwardAllDef   = new("AllDef",    "All-Defensive Team",   0x08, 30, 2, 2);
    public static readonly BitFieldDef AwardAllStarS = new("AllStarS",  "West / Starter All-Star", 0x2C, 16, 1, 1);
    public static readonly BitFieldDef AwardAllStarR = new("AllStarR",  "East / Reserve All-Star", 0x2C, 17, 1, 1);
    public static readonly BitFieldDef AwardAllRookie= new("AllRookie", "All-Rookie Team",      0x2C, 14, 2, 2);
    public static readonly BitFieldDef AwardRoy      = new("ROY",       "Rookie Of The Year",   0x2C, 18, 1, 1);
    public static readonly BitFieldDef AwardSixthMan = new("SixthMan",  "Sixth Man",            0x2C, 19, 1, 1);
    public static readonly BitFieldDef AwardDpoy     = new("DPOY",      "DPOY",                 0x2C, 20, 1, 1);
    public static readonly BitFieldDef AwardMip      = new("MIP",       "Most Improved Player", 0x2C, 21, 1, 1);

    // Team struct offsets
    public const int OffTeamName       = 0x2B4;
    public const int OffTeamCity       = 0x2E6;
    public const int OffTeamId         = 0xCA8;
    public const int OffTeamRosterList = 0xE82;

    // Official NBA 2K23 Enum Option Labels (extracted directly from .rdata)
    public static readonly string[] PositionNames = { "PG", "SG", "SF", "PF", "C", "None" };
    public static readonly string[] BadgeLevelNames = { "None", "Bronze", "Silver", "Gold", "HOF" };
    public static readonly string[] HandNames = { "Left", "Right" };
    public static readonly string[] DunkHandNames = { "Left", "Right", "Either" };
    public static readonly string[] NameShowcaseNames = { "Uniform", "Last", "First", "Nickname" };
    public static readonly string[] NameOrderNames = { "First Last (Normal)", "Last First (Flipped)" };
    public static readonly string[] ForceNonStarterNames = { "False", "True (With Reset)", "True (Forever)" };
    public static readonly string[] PersonalityNames = { "Laid Back (25)", "Neutral (50)", "Expressive (75)", "Unpredictable (99)" };
    public static readonly int[]    PersonalityValues = { 25, 50, 75, 99 };

    public static readonly string[] PlayTypeNames =
    {
        "None", "Isolation", "Iso Point", "Iso Wing", "PnR Ballhandler", "PnR Point",
        "PnR Wing", "PnR Screener", "Low Post", "High Post", "Guard Post",
        "Cutter", "Handoff", "Screen Mid", "Screen 3PT"
    };

    public static readonly string[] ContractThoughtNames =
    {
        "None", "Will Re-sign", "Will Retire", "Test Free Agency", "Refuse Re-sign"
    };

    public static readonly string[] ContractOptionNames =
    {
        "No Option", "Team Option", "Player Option", "Team Option (2yr)"
    };

    public static readonly string[] ContractTypeNames =
    {
        "Unrestricted (Standard)", "Restricted", "Rookie Restricted"
    };

    public static readonly string[] AllNbaRankNames = { "None", "1st Team", "2nd Team", "3rd Team" };
    public static readonly string[] AllDefRookieRankNames = { "None", "1st Team", "2nd Team" };

    // Official PLAYERDATA_TYPE enum from NBA2K23.exe .rdata
    public static readonly string[] PlayerTypeNames =
    {
        "Normal", "Created", "Cloned", "Online",
        "Offseason Draft Class", "MyGM Story", "Fake", "Historic Draft Class"
    };

    // Official GLEAGUE_TEAM_ID enum from NBA2K23.exe .rdata (0..27 + 28..31 fallback)
    public static readonly string[] GLeagueTeamNames =
    {
        "0 - None",
        "1 - ONT (Ontario Clippers)",
        "2 - AUS (Austin Spurs)",
        "3 - CAN (Cleveland Charge)",
        "4 - CAP (Capital City Go-Go)",
        "5 - DEL (Delaware Blue Coats)",
        "6 - ERI (Birmingham Squadron)",
        "7 - FOR (Fort Wayne Mad Ants)",
        "8 - GRA (Grand Rapids Gold)",
        "9 - GRE (Greensboro Swarm)",
        "10 - IOW (Iowa Wolves)",
        "11 - LAK (Lakeland Magic)",
        "12 - LON (Long Island Nets)",
        "13 - MAI (Maine Celtics)",
        "14 - MEM (Memphis Hustle)",
        "15 - NOR (Motor City Cruise)",
        "16 - OKC (Oklahoma City Blue)",
        "17 - RAP (Raptors 905)",
        "18 - REN (Stockton Kings)",
        "19 - RIO (Rio Grande Valley Vipers)",
        "20 - SAL (Salt Lake City Stars)",
        "21 - SCZ (Santa Cruz Warriors)",
        "22 - SIO (Sioux Falls Skyforce)",
        "23 - SOU (South Bay Lakers)",
        "24 - TEX (Texas Legends)",
        "25 - WES (Westchester Knicks)",
        "26 - WIN (Windy City Bulls)",
        "27 - WIS (Wisconsin Herd)",
        "28 - G-League Team 28",
        "29 - G-League Team 29",
        "30 - G-League Team 30",
        "31 - G-League Team 31"
    };

    public static readonly string[] CreatedNicknameNames =
    {
        "ABC", "AI", "A-Train", "B", "Baddest One", "Baller", "Big Cat", "Big Daddy", "Big Dog", "Big Red",
        "Big Smooth", "Black Hole", "Boomer", "Boss", "Bottoms", "B-Train", "Buckets", "Captain Clutch", "Champ", "Che",
        "Clutch", "Cool Hands", "Cowboy", "D", "Dimes", "DJ", "Doc", "Dub", "Easy Breezy", "Flash",
        "Freq", "Fresh", "G", "Garbage Man", "Goose", "Houdini", "Insanity", "J", "Junior", "Lights Out",
        "Little General", "Magician", "Maverick", "Miracle Man", "Money", "MP", "Mr. Clutch", "Mr. Fundamentals", "Mr. Incredible", "Mr. Moves",
        "Mr. Perfect", "P", "Pres", "Prime Time", "Q", "Rain Man", "Red Hot", "Shake N Bake", "Shorty", "Silk",
        "Skinny", "Slim", "Smooth", "Speedy", "T", "The Beast", "The Body Guard", "The Bulldozer", "The Captain", "The Chosen One",
        "The Closer", "The Cobra", "The Doctor", "The Dude", "The Eraser", "The Franchise", "The General", "The Great", "The Great One", "The Kid",
        "The Machine", "The Magician", "The Mayor", "The Monster", "The Natural", "The Prodigy", "The Professor", "The Prophet", "The Quick", "The Waiter",
        "The Wizard", "Thunder", "Tiny", "Z"
    };

    // Exact 57 Attributes in NBA 2K23 memory order (+0x423..+0x45B)
    public static readonly FieldDef[] Attributes =
    {
        new(0,  "Driving Layup",           "Inside Scoring"),
        new(1,  "Post Fade",               "Inside Scoring"),
        new(2,  "Post Hook",               "Inside Scoring"),
        new(3,  "Post Control",            "Inside Scoring"),
        new(4,  "Draw Foul",               "Inside Scoring"),
        new(5,  "Close Shot",              "Inside Scoring"),
        new(6,  "Mid-Range Shot",          "Outside Scoring"),
        new(7,  "Three-Point Shot",        "Outside Scoring"),
        new(8,  "Free Throw",              "Outside Scoring"),
        new(9,  "Ball Handle",             "Playmaking"),
        new(10, "Pass IQ",                 "Playmaking"),
        new(11, "Pass Accuracy",           "Playmaking"),
        new(12, "Offensive Rebound",       "Rebounding"),
        new(13, "Defensive Rebound",       "Rebounding"),
        new(14, "Interior Defense",        "Defense"),
        new(15, "Perimeter Defense",       "Defense"),
        new(16, "Lateral Quickness",       "Defense"),
        new(17, "Pass Perception",         "Defense"),
        new(18, "Block",                   "Defense"),
        new(19, "Steal",                   "Defense"),
        new(20, "Defensive Consistency",   "Defense"),
        new(21, "Help Defense IQ",         "Defense"),
        new(22, "Standing Dunk",           "Inside Scoring"),
        new(23, "Driving Dunk",            "Inside Scoring"),
        new(24, "Speed",                   "Athleticism"),
        new(25, "Speed With Ball",         "Playmaking"),
        new(26, "Acceleration",            "Athleticism"),
        new(27, "Vertical",                "Athleticism"),
        new(28, "Strength",                "Athleticism"),
        new(29, "Stamina",                 "Athleticism"),
        new(30, "Hustle",                  "Athleticism"),
        new(31, "Shot IQ",                 "Outside Scoring"),
        new(32, "Offensive Consistency",   "Outside Scoring"),
        new(33, "Intangibles",             "Mental & Potential"),
        new(34, "Potential",               "Mental & Potential"),
        new(35, "Durability - Head",       "Durability"),
        new(36, "Durability - Neck",       "Durability"),
        new(37, "Durability - Back",       "Durability"),
        new(38, "Durability - L.Shoulder", "Durability"),
        new(39, "Durability - R.Shoulder", "Durability"),
        new(40, "Durability - L.Elbow",    "Durability"),
        new(41, "Durability - R.Elbow",    "Durability"),
        new(42, "Durability - L.Hip",      "Durability"),
        new(43, "Durability - R.Hip",      "Durability"),
        new(44, "Durability - L.Knee",     "Durability"),
        new(45, "Durability - R.Knee",     "Durability"),
        new(46, "Durability - L.Ankle",    "Durability"),
        new(47, "Durability - R.Ankle",    "Durability"),
        new(48, "Durability - L.Foot",     "Durability"),
        new(49, "Durability - R.Foot",     "Durability"),
        new(50, "Durability - Overall",    "Durability"),
        new(51, "Emotion",                 "Mental & Potential"),
        new(52, "Pass Vision",             "Playmaking"),
        new(53, "PnR Defense IQ",          "Defense"),
        new(54, "Hands",                   "Inside Scoring"),
        new(55, "Shot Contest",            "Defense"),
        new(56, "Reaction Time",           "Defense"),
    };

    // Exact 99 Tendencies in NBA 2K23 memory order (+0x45C..+0x4BE)
    public static readonly FieldDef[] Tendencies =
    {
        new(0,  "Shot",                    "Shooting"),
        new(1,  "Driving Layup",           "Finishing"),
        new(2,  "Standing Dunk",           "Finishing"),
        new(3,  "Driving Dunk",            "Finishing"),
        new(4,  "Flashy Dunk",             "Finishing"),
        new(5,  "Alley-Oop",               "Finishing"),
        new(6,  "Putback",                 "Finishing"),
        new(7,  "Crash",                   "Finishing"),
        new(8,  "Spin Layup",              "Finishing"),
        new(9,  "Hopstep Layup",           "Finishing"),
        new(10, "Eurostep Layup",          "Finishing"),
        new(11, "Floater",                 "Finishing"),
        new(12, "Step Through Shot",       "Finishing"),
        new(13, "Shot Under Basket",       "Shooting"),
        new(14, "Shot Close",              "Shooting"),
        new(15, "Shot Close Left",         "Shooting"),
        new(16, "Shot Close Middle",       "Shooting"),
        new(17, "Shot Close Right",        "Shooting"),
        new(18, "Shot Mid-Range",          "Shooting"),
        new(19, "Spot-Up Mid-Range",       "Shooting"),
        new(20, "Off-Screen Mid-Range",    "Shooting"),
        new(21, "Shot Mid Left",           "Shooting"),
        new(22, "Shot Mid Left-Center",    "Shooting"),
        new(23, "Shot Mid Center",         "Shooting"),
        new(24, "Shot Mid Right-Center",   "Shooting"),
        new(25, "Shot Mid Right",          "Shooting"),
        new(26, "Shot Three",              "Shooting"),
        new(27, "Spot-Up Three",           "Shooting"),
        new(28, "Off-Screen Three",        "Shooting"),
        new(29, "Shot Three Left",         "Shooting"),
        new(30, "Shot Three Left-Center",  "Shooting"),
        new(31, "Shot Three Center",       "Shooting"),
        new(32, "Shot Three Right-Center", "Shooting"),
        new(33, "Shot Three Right",        "Shooting"),
        new(34, "Contested Jumper 3PT",    "Shooting"),
        new(35, "Contested Jumper Mid",    "Shooting"),
        new(36, "Stepback Jumper 3PT",     "Shooting"),
        new(37, "Stepback Jumper Mid",     "Shooting"),
        new(38, "Spin Jumper",             "Shooting"),
        new(39, "Transition Pull-Up 3PT",  "Shooting"),
        new(40, "Drive Pull-Up 3PT",       "Shooting"),
        new(41, "Drive Pull-Up Mid",       "Shooting"),
        new(42, "Use Glass",               "Shooting"),
        new(43, "Drive",                   "Drive & Iso"),
        new(44, "Spot-Up Drive",           "Drive & Iso"),
        new(45, "Off-Screen Drive",        "Drive & Iso"),
        new(46, "Drive Right",             "Drive & Iso"),
        new(47, "Triple Threat Pump Fake", "Drive & Iso"),
        new(48, "Triple Threat Jab Step",  "Drive & Iso"),
        new(49, "Triple Threat Idle",      "Drive & Iso"),
        new(50, "Triple Threat Shoot",     "Drive & Iso"),
        new(51, "Setup Size-Up",           "Dribbling"),
        new(52, "Setup Hesitation",        "Dribbling"),
        new(53, "Setup No Dribble",        "Dribbling"),
        new(54, "Dribble Crossover",       "Dribbling"),
        new(55, "Dribble Spin",            "Dribbling"),
        new(56, "Dribble Stepback",        "Dribbling"),
        new(57, "Dribble Half-Spin",       "Dribbling"),
        new(58, "Dribble Double Cross",    "Dribbling"),
        new(59, "Dribble Behind Back",     "Dribbling"),
        new(60, "Dribble Hesitation",      "Dribbling"),
        new(61, "Dribble In & Out",        "Dribbling"),
        new(62, "Dribble Simple",          "Dribbling"),
        new(63, "Attack Strong on Drive",  "Drive & Iso"),
        new(64, "Dish to Open Man",        "Passing & IQ"),
        new(65, "Touches",                 "Passing & IQ"),
        new(66, "Post Up",                 "Post Play"),
        new(67, "Roll vs Pop",             "Passing & IQ"),
        new(68, "Transition Spot-Up",      "Passing & IQ"),
        new(69, "Iso vs Elite Defender",   "Drive & Iso"),
        new(70, "Iso vs Good Defender",    "Drive & Iso"),
        new(71, "Iso vs Average Defender", "Drive & Iso"),
        new(72, "Iso vs Poor Defender",    "Drive & Iso"),
        new(73, "Play Discipline",         "Passing & IQ"),
        new(74, "Post Shimmy Shot",        "Post Play"),
        new(75, "Post Face-Up",            "Post Play"),
        new(76, "Post Back Down",          "Post Play"),
        new(77, "Post Aggressive Backdown","Post Play"),
        new(78, "Post Shoot",              "Post Play"),
        new(79, "Post Hook Left",          "Post Play"),
        new(80, "Post Hook Right",         "Post Play"),
        new(81, "Post Fade Left",          "Post Play"),
        new(82, "Post Fade Right",         "Post Play"),
        new(83, "Post Up & Under",         "Post Play"),
        new(84, "Post Hop Shot",           "Post Play"),
        new(85, "Post Stepback Shot",      "Post Play"),
        new(86, "Post Drive",              "Post Play"),
        new(87, "Post Spin",               "Post Play"),
        new(88, "Post Dropstep Outside",   "Post Play"),
        new(89, "Post Dropstep Inside",    "Post Play"),
        new(90, "Flashy Pass",             "Passing & IQ"),
        new(91, "Alley-Oop Pass",          "Passing & IQ"),
        new(92, "Pass Interception",       "Defense"),
        new(93, "Take Charge",             "Defense"),
        new(94, "On-Ball Steal",           "Defense"),
        new(95, "Contest Shot",            "Defense"),
        new(96, "Block Shot",              "Defense"),
        new(97, "Foul",                    "Defense"),
        new(98, "Hard Foul",               "Defense"),
    };

    // Exact 64 Gameplay Badges in NBA 2K23 memory order (0x4C2 bit 5..7 -> 0x4E2 bit 0..2)
    public static readonly FieldDef[] Badges =
    {
        new(0,  "Acrobat",              "Finishing"),
        new(1,  "Aerial Wizard",        "Finishing"),
        new(2,  "Backdown Punisher",    "Finishing"),
        new(3,  "Bully",                "Finishing"),
        new(4,  "Dream Shake",          "Finishing"),
        new(5,  "Dropstepper",          "Finishing"),
        new(6,  "Fast Twitch",          "Finishing"),
        new(7,  "Fearless Finisher",    "Finishing"),
        new(8,  "Giant Slayer",         "Finishing"),
        new(9,  "Limitless Takeoff",    "Finishing"),
        new(10, "Masher",               "Finishing"),
        new(11, "Post Spin Technician", "Finishing"),
        new(12, "Posterizer",           "Finishing"),
        new(13, "Pro Touch",            "Finishing"),
        new(14, "Rise Up",              "Finishing"),
        new(15, "Slithery",             "Finishing"),
        new(16, "Agent 3",              "Shooting"),
        new(17, "Amped",                "Shooting"),
        new(18, "Blinders",             "Shooting"),
        new(19, "Catch & Shoot",        "Shooting"),
        new(20, "Claymore",             "Shooting"),
        new(21, "Clutch Shooter",       "Shooting"),
        new(22, "Comeback Kid",         "Shooting"),
        new(23, "Corner Specialist",    "Shooting"),
        new(24, "Deadeye",              "Shooting"),
        new(25, "Green Machine",        "Shooting"),
        new(26, "Guard Up",             "Shooting"),
        new(27, "Limitless Range",      "Shooting"),
        new(28, "Middy Magician",       "Shooting"),
        new(29, "Slippery Off-Ball",    "Shooting"),
        new(30, "Space Creator",        "Shooting"),
        new(31, "Volume Shooter",       "Shooting"),
        new(32, "Ankle Breaker",        "Playmaking"),
        new(33, "Bail Out",             "Playmaking"),
        new(34, "Break Starter",        "Playmaking"),
        new(35, "Clamp Breaker",        "Playmaking"),
        new(36, "Killer Combos",        "Playmaking"),
        new(37, "Dimer",                "Playmaking"),
        new(38, "Floor General",        "Playmaking"),
        new(39, "Handles For Days",     "Playmaking"),
        new(40, "Hyperdrive",           "Playmaking"),
        new(41, "Mismatch Expert",      "Playmaking"),
        new(42, "Needle Threader",      "Playmaking"),
        new(43, "Post Playmaker",       "Playmaking"),
        new(44, "Quick First Step",     "Playmaking"),
        new(45, "Special Delivery",     "Playmaking"),
        new(46, "Unpluckable",          "Playmaking"),
        new(47, "Vice Grip",            "Playmaking"),
        new(48, "Anchor",               "Defense & Rebounding"),
        new(49, "Ankle Braces",         "Defense & Rebounding"),
        new(50, "Challenger",           "Defense & Rebounding"),
        new(51, "Chase Down Artist",    "Defense & Rebounding"),
        new(52, "Clamps",               "Defense & Rebounding"),
        new(53, "Glove",                "Defense & Rebounding"),
        new(54, "Interceptor",          "Defense & Rebounding"),
        new(55, "Menace",               "Defense & Rebounding"),
        new(56, "Off-Ball Pest",        "Defense & Rebounding"),
        new(57, "Pick Dodger",          "Defense & Rebounding"),
        new(58, "Post Lockdown",        "Defense & Rebounding"),
        new(59, "Pogo Stick",           "Defense & Rebounding"),
        new(60, "Work Horse",           "Defense & Rebounding"),
        new(61, "Boxout Beast",         "Defense & Rebounding"),
        new(62, "Rebound Chaser",       "Defense & Rebounding"),
        new(63, "Brick Wall",           "Defense & Rebounding"),
    };

    // Short Indonesian descriptions matching Badges[0..63] 1-to-1 (NBA 2K23 mechanics)
    public static readonly string[] BadgeDescriptions =
    {
        /* 0  Acrobat              */ "Meningkatkan peluang masuk untuk spin, hop-step, Euro-step, cradle, reverse, dan perubahan layup di udara.",
        /* 1  Aerial Wizard        */ "Meningkatkan akurasi dan kemampuan menyelesaikan alley-oop serta putback dunk/layup dari rebound ofensif.",
        /* 2  Backdown Punisher    */ "Membuat dorongan backdown di area post lebih efektif untuk menggeser bek ke dekat ring.",
        /* 3  Bully                */ "Memungkinkan pemain mendorong bek keluar jalur saat menerobos untuk menyelesaikan layup dengan kontak fisik.",
        /* 4  Dream Shake          */ "Meningkatkan efek tipuan post fake/shimmy agar bek lebih mudah terpancing dan melompat lebih cepat.",
        /* 5  Dropstepper          */ "Meningkatkan keberhasilan gerakan dropstep dan hopstep di area post untuk melepas kawalan bek.",
        /* 6  Fast Twitch          */ "Mempercepat animasi standing layup dan standing dunk di sekitar ring sebelum bek sempat menutup.",
        /* 7  Fearless Finisher    */ "Mengurangi efek gangguan kontak fisik saat layup dan menghemat stamina ketika bertabrakan di paint.",
        /* 8  Giant Slayer         */ "Meningkatkan akurasi layup saat menghadapi bek yang lebih tinggi serta mengurangi risiko terkena block.",
        /* 9  Limitless Takeoff    */ "Memungkinkan pemain memulai animasi driving dunk dari jarak yang lebih jauh dari ring.",
        /* 10 Masher               */ "Meningkatkan efektivitas finishing jarak dekat di bawah ring, terutama melawan pemain yang lebih pendek.",
        /* 11 Post Spin Technician */ "Mempercepat dan meningkatkan peluang sukses gerakan post spin dan post drive untuk melewati bek.",
        /* 12 Posterizer           */ "Meningkatkan peluang berhasil melakukan contact dunk keras melewati bek yang menjaga ring.",
        /* 13 Pro Touch            */ "Memberi bonus akurasi ekstra pada layup saat timing pelepasan tembakan baik atau mendekati sempurna.",
        /* 14 Rise Up              */ "Meningkatkan peluang dan frekuensi melakukan standing dunk kuat di dekat ring saat dijaga bek.",
        /* 15 Slithery             */ "Mempermudah pemain menghindari kontak keras di udara saat drive untuk jalur finishing yang lebih bersih.",
        /* 16 Agent 3              */ "Meningkatkan akurasi tembakan 3PT dari dribble (pull-up, stepback, dan fadeaway).",
        /* 17 Amped                */ "Mengurangi penalti akurasi tembakan ketika pemain dalam kondisi lelah atau stamina rendah.",
        /* 18 Blinders             */ "Mengurangi gangguan kontes dari bek yang datang dari sisi samping saat melakukan jump shot.",
        /* 19 Catch & Shoot        */ "Meningkatkan akurasi tembakan jarak menengah dan 3PT segera setelah menerima operan (catch and shoot).",
        /* 20 Claymore             */ "Memberi bonus akurasi tembakan bagi shooter yang berdiri diam menunggu operan (spot-up).",
        /* 21 Clutch Shooter       */ "Meningkatkan akurasi tembakan pada menit-menit krusial kuarter 4 dan babak overtime.",
        /* 22 Comeback Kid         */ "Meningkatkan akurasi jump shot ketika tim sedang tertinggal dalam perolehan skor.",
        /* 23 Corner Specialist    */ "Meningkatkan akurasi tembakan mid-range maupun 3PT dari area sudut lapangan (corner).",
        /* 24 Deadeye              */ "Mengurangi dampak gangguan bek yang terlambat melakukan closeout saat pemain menembak.",
        /* 25 Green Machine        */ "Memperbesar jendela green release berturut-turut setelah berhasil memasukkan jump shot beruntun.",
        /* 26 Guard Up             */ "Meningkatkan akurasi tembakan ketika bek berada dekat tetapi gagal mengangkat tangan untuk kontes.",
        /* 27 Limitless Range      */ "Memperluas jarak efektif tembakan 3PT jauh dari belakang garis three-point.",
        /* 28 Middy Magician       */ "Meningkatkan akurasi tembakan mid-range dari dribble, pull-up, fadeaway, dan stepback.",
        /* 29 Slippery Off-Ball    */ "Membuat pergerakan tanpa bola melewati screen dan kawalan bek menjadi lebih lincah dan cepat lepas.",
        /* 30 Space Creator        */ "Meningkatkan akurasi stepback jumper dan peluang membuat bek terpeleset saat menciptakan ruang.",
        /* 31 Volume Shooter       */ "Memberi bonus akurasi bertahap setelah pemain mengambil beberapa percobaan tembakan dalam pertandingan.",
        /* 32 Ankle Breaker        */ "Meningkatkan peluang membuat bek goyah atau terjatuh saat melakukan gerakan dribble stepback/crossover.",
        /* 33 Bail Out             */ "Meningkatkan akurasi operan darurat yang dilakukan saat pemain sudah telanjur melompat untuk menembak/layup.",
        /* 34 Break Starter        */ "Meningkatkan akurasi operan jauh ke depan lapangan segera setelah mengamankan defensive rebound.",
        /* 35 Clamp Breaker        */ "Membantu pembawa bola melepaskan diri dari tekanan bek perimeter yang mencoba mengunci gerakan drive.",
        /* 36 Killer Combos        */ "Mempercepat dan memperlancar rangkaian dribble cepat sehingga lebih efektif membuka jalur melewati bek.",
        /* 37 Dimer                */ "Memberi bonus akurasi tembakan bagi rekan setim yang langsung menembak setelah menerima operan.",
        /* 38 Floor General        */ "Meningkatkan atribut ofensif rekan setim di lapangan serta menampilkan persentase tembakan saat HOF.",
        /* 39 Handles For Days     */ "Mengurangi konsumsi stamina secara signifikan saat melakukan rangkaian dribble berulang kali.",
        /* 40 Hyperdrive           */ "Meningkatkan kecepatan eksekusi gerakan dribble sambil berlari menuju ring atau transisi.",
        /* 41 Mismatch Expert      */ "Membantu guard lebih mudah melewati bek bertubuh lebih besar saat berhadapan satu lawan satu.",
        /* 42 Needle Threader      */ "Meningkatkan akurasi operan melewati celah pertahanan sempit di antara beberapa pemain lawan.",
        /* 43 Post Playmaker       */ "Memberi bonus akurasi tembakan bagi rekan setim yang menerima operan kick-out dari situasi post.",
        /* 44 Quick First Step     */ "Meningkatkan akselerasi langkah pertama dari posisi diam atau triple threat untuk menembus bek.",
        /* 45 Special Delivery     */ "Meningkatkan kualitas operan flashy/alley-oop serta memberi bonus Takeover saat berujung poin.",
        /* 46 Unpluckable          */ "Mengurangi peluang bola dicuri (strip/steal) oleh bek saat melakukan dribble atau memegang bola.",
        /* 47 Vice Grip            */ "Melindungi bola dari steal tepat setelah pemain menangkap operan atau mengamankan rebound.",
        /* 48 Anchor               */ "Meningkatkan kemampuan blok dan kontes tembakan di sekitar paint untuk menjaga pertahanan dalam.",
        /* 49 Ankle Braces         */ "Mengurangi peluang terpeleset atau terkena ankle breaker akibat gerakan dribble lawan.",
        /* 50 Challenger           */ "Meningkatkan efektivitas kontes jump shot di area perimeter agar tembakan lawan lebih sulit masuk.",
        /* 51 Chase Down Artist    */ "Meningkatkan kecepatan kejaran dan kemampuan memblokir lawan saat serangan balik/fast break.",
        /* 52 Clamps               */ "Memperkuat kemampuan mengunci dan menghentikan pergerakan drive lawan di perimeter.",
        /* 53 Glove                */ "Meningkatkan keberhasilan mencuri bola dari tangan pembawa bola atau saat pemain lawan drive.",
        /* 54 Interceptor          */ "Meningkatkan jangkauan dan keberhasilan memotong jalur operan lawan di lapangan.",
        /* 55 Menace               */ "Menurunkan atribut ofensif lawan ketika terus-menerus dikawal rapat di area perimeter.",
        /* 56 Off-Ball Pest        */ "Membuat bek lebih sulit dilewati saat mengawal pemain tanpa bola dan mencegah potongan bebas ke ring.",
        /* 57 Pick Dodger          */ "Membantu bek menembus atau memutari screen lawan dengan lebih cepat tanpa tersangkut lama.",
        /* 58 Post Lockdown        */ "Meningkatkan pertahanan melawan gerakan backdown, post spin, dan upaya finishing dari area post.",
        /* 59 Pogo Stick           */ "Mempercepat pemulihan setelah melompat sehingga bek bisa segera melompat lagi untuk blok atau rebound.",
        /* 60 Work Horse           */ "Meningkatkan kecepatan dan keagresifan saat berebut loose ball serta mengejar bola 50/50.",
        /* 61 Boxout Beast         */ "Memperkuat kemampuan melakukan boxout untuk mengamankan posisi rebound terhadap lawan.",
        /* 62 Rebound Chaser       */ "Meningkatkan jangkauan dan kecepatan melacak jatuhnya bola untuk merebut rebound dari jarak lebih jauh.",
        /* 63 Brick Wall           */ "Membuat screen jauh lebih kokoh sekaligus menguras stamina lawan yang menabrak screen tersebut.",
    };

    // === Bitfield Read / Write Helpers ===
    public static int ReadBitField(ReadOnlySpan<byte> buf, BitFieldDef def)
    {
        ulong cur = 0;
        int start = def.ByteOffset;
        for (int i = 0; i < 8 && start + i < buf.Length; i++)
            cur |= (ulong)buf[start + i] << (i * 8);

        ulong mask = def.BitWidth >= 64 ? ulong.MaxValue : ((1UL << def.BitWidth) - 1UL);
        ulong raw = (cur >> def.BitOffset) & mask;

        if (def.Signed && def.BitWidth < 32)
        {
            ulong signBit = 1UL << (def.BitWidth - 1);
            if ((raw & signBit) != 0)
                return (int)(raw - (1UL << def.BitWidth));
        }
        return (int)raw;
    }

    public static void WriteBitField(Span<byte> buf, BitFieldDef def, int value)
    {
        ulong mask = def.BitWidth >= 64 ? ulong.MaxValue : ((1UL << def.BitWidth) - 1UL);
        ulong packed;
        if (def.Signed)
        {
            int minS = -(1 << (def.BitWidth - 1));
            int maxS = (1 << (def.BitWidth - 1)) - 1;
            int clamped = Math.Clamp(value, minS, maxS);
            packed = (ulong)clamped & mask;
        }
        else
        {
            packed = (ulong)Math.Clamp(value, 0, def.MaxValue) & mask;
        }

        ulong cur = 0;
        int start = def.ByteOffset;
        for (int i = 0; i < 8 && start + i < buf.Length; i++)
            cur |= (ulong)buf[start + i] << (i * 8);

        cur &= ~(mask << def.BitOffset);
        cur |= packed << def.BitOffset;

        // Write back only the bytes touched by [BitOffset .. BitOffset + BitWidth - 1]
        int lastByte = (def.BitOffset + def.BitWidth - 1) >> 3;
        for (int i = 0; i <= lastByte && start + i < buf.Length; i++)
            buf[start + i] = (byte)((cur >> (i * 8)) & 0xFF);
    }

    public static int DecodeAttribute(byte raw) => Math.Clamp((raw + 1) / 3 + 25, 25, 99);
    public static byte EncodeAttribute(int rating) => (byte)Math.Clamp((rating - 25) * 3, 0, 222);

    public static int GetBadgeLevel(ReadOnlySpan<byte> playerBuf, int badgeIndex)
    {
        if (badgeIndex < 0 || badgeIndex >= 64) return 0;
        if (badgeIndex == 0) return (playerBuf[OffBadgeStart] >> 5) & 7;
        if (badgeIndex == 63) return playerBuf[OffBadgeStart + 32] & 7;
        int k = badgeIndex - 1;
        byte b = playerBuf[OffBadgeStart + 1 + (k >> 1)];
        return (k & 1) == 0 ? (b & 7) : ((b >> 3) & 7);
    }

    public static void SetBadgeLevel(Span<byte> playerBuf, int badgeIndex, int level)
    {
        if (badgeIndex < 0 || badgeIndex >= 64) return;
        int v = Math.Clamp(level, 0, 4);
        if (badgeIndex == 0)
        {
            playerBuf[OffBadgeStart] = (byte)((playerBuf[OffBadgeStart] & 0x1F) | (v << 5));
            return;
        }
        if (badgeIndex == 63)
        {
            playerBuf[OffBadgeStart + 32] = (byte)((playerBuf[OffBadgeStart + 32] & 0xF8) | v);
            return;
        }
        int k = badgeIndex - 1;
        int byteOff = OffBadgeStart + 1 + (k >> 1);
        byte b = playerBuf[byteOff];
        playerBuf[byteOff] = (k & 1) == 0
            ? (byte)((b & 0xF8) | v)
            : (byte)((b & 0xC7) | (v << 3));
    }

    // Wage..Wage6 (31-bit USD; preserves bit 31 flags like IsHistoric / IsDLeague / TwoWayWasCalledUpToday)
    public static int ReadContractWage(ReadOnlySpan<byte> playerBuf, int yearIndex)
    {
        uint raw = BinaryPrimitives.ReadUInt32LittleEndian(playerBuf.Slice(OffContractSal + yearIndex * 4, 4));
        return (int)(raw & 0x7FFFFFFFu);
    }

    public static void WriteContractWage(Span<byte> playerBuf, int yearIndex, int salaryUsd)
    {
        int off = OffContractSal + yearIndex * 4;
        uint existingBit31 = BinaryPrimitives.ReadUInt32LittleEndian(playerBuf.Slice(off, 4)) & 0x80000000u;
        uint sal = (uint)Math.Clamp(salaryUsd, 0, 500_000_000);
        BinaryPrimitives.WriteUInt32LittleEndian(playerBuf.Slice(off, 4), existingBit31 | sal);
    }

    public static string ReadUtf16(ReadOnlySpan<byte> span)
    {
        int len = 0;
        for (int i = 0; i + 1 < span.Length; i += 2)
        {
            if (span[i] == 0 && span[i + 1] == 0) break;
            len += 2;
        }
        if (len == 0) return string.Empty;
        string s = Encoding.Unicode.GetString(span.Slice(0, len)).Trim();
        foreach (char c in s) if (char.IsControl(c)) return string.Empty;
        return s;
    }

    public static void WriteUtf16(Span<byte> dest, string value)
    {
        dest.Clear();
        if (string.IsNullOrEmpty(value)) return;
        int maxChars = Math.Max(0, (dest.Length / 2) - 1);
        string trimmed = value.Length > maxChars ? value[..maxChars] : value;
        Encoding.Unicode.GetBytes(trimmed, dest);
    }

    public static int EstimateOvrIfZero(ReadOnlySpan<byte> playerBuf)
    {
        int stored = playerBuf[OffOverall];
        if (stored > 0) return stored;
        int sum = 0;
        int[] core = { 0, 5, 6, 7, 9, 11, 13, 14, 15, 24, 29, 32, 34 };
        foreach (int idx in core) sum += DecodeAttribute(playerBuf[OffAttributes + idx]);
        return Math.Clamp((int)Math.Round(sum / (double)core.Length), 40, 99);
    }

    public static string FormatHeight(double cm)
    {
        if (cm < 120 || cm > 260) return "-";
        double totalIn = cm / 2.54;
        int ft = (int)(totalIn / 12.0);
        int inch = (int)Math.Round(totalIn - ft * 12.0);
        if (inch == 12) { ft++; inch = 0; }
        return $"{ft}'{inch}\" ({cm:F1} cm)";
    }

    // === HOT ZONES (14 court zones, 2-bit HOT_ZONE_HEAT: 0=Cold, 1=Neutral, 2=Hot) ===
    public static readonly string[] HotZoneNames = { "Cold", "Neutral", "Hot" };

    public static readonly GroupedBitFieldDef[] HotZones =
    {
        new("Paint & Close", new("HotZoneUnderBasket",      "Under Basket",     0x320, 23, 2, 2)),
        new("Paint & Close", new("HotZoneCloseLeft",        "Close Left",       0x16C,  7, 2, 2)),
        new("Paint & Close", new("HotZoneCloseCenter",      "Close Center",     0x320, 25, 2, 2)),
        new("Paint & Close", new("HotZoneCloseRight",       "Close Right",      0x16C,  9, 2, 2)),

        new("Mid-Range",     new("HotZoneMedLeft",          "Mid Left",         0x324, 28, 2, 2)),
        new("Mid-Range",     new("HotZoneMedLeftCenter",    "Mid Left-Center",  0x320, 27, 2, 2)),
        new("Mid-Range",     new("HotZoneMedCenter",        "Mid Center",       0x320, 29, 2, 2)),
        new("Mid-Range",     new("HotZoneMedRightCenter",   "Mid Right-Center", 0x310, 27, 2, 2)),
        new("Mid-Range",     new("HotZoneMedRight",         "Mid Right",        0x324, 26, 2, 2)),

        new("Three-Point",   new("HotZoneThreeLeft",        "3PT Left Corner",  0x170,  4, 2, 2)),
        new("Three-Point",   new("HotZoneThreeLeftCenter",  "3PT Left Wing",    0x37C,  7, 2, 2)),
        new("Three-Point",   new("HotZoneThreeCenter",      "3PT Top Key",      0x10C,  0, 2, 2)),
        new("Three-Point",   new("HotZoneThreeRightCenter", "3PT Right Wing",   0x218, 30, 2, 2)),
        new("Three-Point",   new("HotZoneThreeRight",       "3PT Right Corner", 0x16C,  5, 2, 2)),
    };

    // === SIGNATURE MOVES / ANIMATIONS (42 fields, 100% CRC32-verified from PLAYERDATA) ===
    public static readonly string[] ShotTimingNames = { "Very Slow", "Slow", "Normal", "Quick", "Very Quick" };

    public static readonly GroupedBitFieldDef[] Signatures =
    {
        // Shooting (15)
        new("Shooting", new("ShotJumper",         "Jump Shot Base",         0x168,  0, 10, 1023)),
        new("Shooting", new("ShotRelease",        "Upper Release 1",        0x164, 10, 10, 1023)),
        new("Shooting", new("ShotRelease2",       "Upper Release 2",        0x164, 20, 10, 1023)),
        new("Shooting", new("ShotBlendingRatio",  "Animation Blend %",      0x340, 22,  7,  100)),
        new("Shooting", new("ShotTiming",         "Release Speed (0-4)",    0x328, 23,  3,    4)),
        new("Shooting", new("FreeThrow",          "Free Throw",             0x2E0,  0,  8,  255)),
        new("Shooting", new("ShotDribblePullup",  "Dribble Pull-Up",        0x328, 26,  6,   63)),
        new("Shooting", new("ShotSpin",           "Spin Jumper",            0x17C, 21,  5,   31)),
        new("Shooting", new("ShotSideHop",        "Hop Jumper",             0x31C,  7,  6,   63)),
        new("Shooting", new("ShotFromFake",       "Shimmy / Fake Shot",     0x33C, 20,  4,   15)),
        new("Shooting", new("ShotContested",      "Contested Shot",         0x16C,  0,  5,   31)),
        new("Shooting", new("PostFade",           "Post Fade",              0x17C, 15,  6,   63)),
        new("Shooting", new("PostHook",           "Post Hook",              0x16C, 18,  6,   63)),
        new("Shooting", new("PostOneStepPullup",  "Post Hop / 1-Step",      0x170,  6,  4,   15)),
        new("Shooting", new("PostSpinShot",       "Post Spin Shot",         0x170, 13,  1,    1)),

        // Playmaking & Movement (11)
        new("Playmaking & Dribble", new("MotionStyle",        "Motion Style",            0x368, 13, 6,  63)),
        new("Playmaking & Dribble", new("DribbleStyle",       "Dribble Style",           0x368, 19, 6,  63)),
        new("Playmaking & Dribble", new("IsoSizeupSig",       "Signature Size-Up",       0x36C,  0, 7, 127)),
        new("Playmaking & Dribble", new("IsoSizeupEscape",    "Size-Up Escape",          0x36C,  7, 7, 127)),
        new("Playmaking & Dribble", new("IsoCrossover",       "Moving Crossover",        0x318, 19, 5,  31)),
        new("Playmaking & Dribble", new("IsoBehindBack",      "Moving Behind Back",      0x310, 17, 4,  15)),
        new("Playmaking & Dribble", new("IsoSpin",            "Moving Spin",             0x108,  0, 5,  31)),
        new("Playmaking & Dribble", new("IsoHesitation",      "Moving Hesitation",       0x2E0,  8, 4,  15)),
        new("Playmaking & Dribble", new("IsoStepback",        "Moving Stepback",         0x16C, 13, 5,  31)),
        new("Playmaking & Dribble", new("TripleThreatStyle",  "Triple Threat Style",     0x2E4,  3, 5,  31)),
        new("Playmaking & Dribble", new("PassStyle",          "Pass Style",              0x350,  4, 4,  15)),

        // Finishing & Dunk Packages (16)
        new("Finishing & Dunks", new("LayupPackage",  "Layup Package",   0x208, 26, 6,  63)),
        new("Finishing & Dunks", new("DunkPackage1",  "Dunk Package 1",  0x314,  0, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage2",  "Dunk Package 2",  0x314,  8, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage3",  "Dunk Package 3",  0x314, 16, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage4",  "Dunk Package 4",  0x310,  9, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage5",  "Dunk Package 5",  0x2CC,  0, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage6",  "Dunk Package 6",  0x2CC,  8, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage7",  "Dunk Package 7",  0x2CC, 16, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage8",  "Dunk Package 8",  0x2CC, 24, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage9",  "Dunk Package 9",  0x2D0,  0, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage10", "Dunk Package 10", 0x2D0,  8, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage11", "Dunk Package 11", 0x2D0, 16, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage12", "Dunk Package 12", 0x2D0, 24, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage13", "Dunk Package 13", 0x2E4,  8, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage14", "Dunk Package 14", 0x2E4, 16, 8, 255)),
        new("Finishing & Dunks", new("DunkPackage15", "Dunk Package 15", 0x2E4, 24, 8, 255)),
    };
}
