namespace ModLib.Const
{
    /// <summary>
    /// ModLib constants: file names, website, supported screen ratio, well-known item ids and default drama ids.
    /// </summary>
    public static class ModLibConst
    {
        public const string MODLIB_DLL = "ModLib.dll";
        public const string MODLIB_CONFIGS = "mod_configs.json";
        public const string MODLIB_WEBSITE = "https://github.com/4azuo/GuiGuBaHuang-ModLib";
        /// <summary>The Fouru website: base URL of its /api/integrate (FouruWebsiteHelper); empty until the website has its domain.</summary>
        public const string FOURU_API_BASE = "";
        public const int SUPPORT_SCREEN_WIDTH = 1600;
        public const int SUPPORT_SCREEN_HEIGHT = 900;
        public const float SUPPORT_SCREEN_RATIO = (SUPPORT_SCREEN_WIDTH * 1f) / (SUPPORT_SCREEN_HEIGHT * 1f);

        public const int MONEY_PROP_ID = 10001;
        public const int CONTRIBUTION_PROP_ID = 10011;
        public const int MAYOR_DEGREE_PROP_ID = 10041;

        public const int DEFAULT_TYPE1_DRAMA_ID = 999890001;
        public const int DEFAULT_TYPE2_DRAMA_ID = 999890002;
        public const int DEFAULT_TYPE3_DRAMA_ID = 999890003;
        public const int DEFAULT_TYPE4_DRAMA_ID = 999890004;
        public const int DEFAULT_TYPE5_DRAMA_ID = 999890005;
        public const int DEFAULT_TYPE6_DRAMA_ID = 999890006;
        public const int DEFAULT_TYPE7_DRAMA_ID = 999890007;
        public const int DEFAULT_TYPE8_DRAMA_ID = 999890008;
    }
}
