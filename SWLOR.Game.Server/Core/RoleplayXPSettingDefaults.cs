namespace SWLOR.Game.Server.Core
{
    /// <summary>
    /// The fallbacks <c>ApplicationSettings</c> uses for the roleplay XP settings when swlor.env leaves them blank or
    /// unreadable. They live here so the settings, which are Platform code, read no Character constant (Core is below
    /// both). <c>OOCAllowance</c> and <c>OOCDetectionLoader</c> keep a same-named constant for each, which master's
    /// code still reads.
    /// </summary>
    public static class RoleplayXPSettingDefaults
    {
        public const int DefaultDailyAllowance = 20;
        public const int DefaultDMPresentAllowance = 50;
        public static readonly int? DefaultEventAreaAllowance = null; // null = unlimited
        public const int DefaultPenaltyPercentPerMessage = 10;
        public const string DefaultFilePath = "/nwn/home/rpxp-ooc-detection.json";
    }
}
