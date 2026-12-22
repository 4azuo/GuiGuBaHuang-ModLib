using ModLib.Mod;

namespace MOD_flQrxq
{
    /// <summary>
    /// ModLib mod entry (MOD_flQrxq): the concrete ModMaster with mod name, id and version.
    /// </summary>
    public sealed class ModMain : ModMaster
    {
        /// <summary>The support pages of ModLib (Ko-fi, Patreon): the "Support" window of the title screen (SupportHelper).</summary>
        public static readonly string[] SUPPORT_URLS = { "https://ko-fi.com/fouru", "https://www.patreon.com/Fouru" };
        public static readonly string[] SUPPORT_IMAGES = { "fouru-kofi-qr.png", "fouru-patreon.png" };
        public const string SUPPORT_NAME = "ModLib";
        public const string SUPPORT_INFO = "libtxt999990067";

        /// <summary>The key source of ModLib (ModSignatureHelper, docs/guide/10-Signing.md): its public keys, served by FPage.</summary>
        public const string SIGNATURE_KEY_URL = "https://fpage.site/keys/flQrxq.json";
        public const string SIGNATURE_NAME = "ModLib";

        /// <summary>
        /// The mods of the same author ModLib cross-checks (Peers): Taoist (nE7UL2), Dao of Creation (rLvJjS), Myriad Races (tzPClH),
        /// by their public key (2026-12-taoist / -doc / -mr) or, while the Workshop items are not all signed yet, the Steam
        /// publisher of ModLib. Mods of other authors are not listed: they declare their own trusts.
        /// </summary>
        public const string SIGNATURE_TRUSTS =
            "nE7UL2=key:osJtXQkkLsTiW4AqFH7OsMYjk9YGQ4UbwHy4ScBkbS6p5qp-dAVnWFBua5WtTtLn7xgTtdYTBrfYRSYPaIYArBMNGrTarOltgiAqaeS-mzIARcFeKkRWtePzyFT4pnUJwYMuW5Tpup1N7JgrEvb1x7CM1gG3AgksXINsNGkTSEWzfbkCWdkW0CrgiV8mC8A11Ma3Fck2BzvFfKZn4FsZ7Qpzxn1TdQboVxV9Z0lBPM4ZWq0dKWKNZ72J_FmC6tpfsZUPmacN-gvzOtnLDvruAv60cfskV0pS2w1C0QC6EXBO4BmRG3a2tdoPP1kyeg9F1bdIxIa5VNN6Wv1-RboNJQ,steam:76561198246281528;" +
            "rLvJjS=key:tGfupXrNXCDP7FyzAKWhDrelxnc6chROFoS2d3NSTkeRY8W9g7Iq2L7OMsVJltlRBzpdz87EJEBKQ8OinB0T9ejgeviRU4rgaT3crYGnIkBJ5ZNomPdO8rpXUwlE7hr85dffgJk88gZtiYVaCh7WYzuGQT7qQ91Bck6RG1RgLT3MioPSCQf1JzI5AO70IyxXRgZxNhEgrfzAWRQ1Lay9NuGa5-WrsARsGvQ7H2bASobD_WpOy2VHfob9ExHcHp1FnAVE8Tn2xLdgXjx3Z_GeIk7NxpOhiAQKADJrQGKUcU50q0ZbIOllRFlrZ_VhbFoWLuBLT5asPERIGoj7s19yxQ,steam:76561198246281528;" +
            "tzPClH=key:zMeD3F61F48mEK3IU6itpZzDbC_SG-TJTQpK4tnr2ABFFrduxpn5k6IImAdlW75Rd_LIfiKEwp9VVc0de_5GF3Mq0Pj6n3KZ9DCULyn-Ct785658HR3ZKxGmj5XlS7Xh00RKbdXz8Dc9Hh_RmILHtzqC5CPRIYtpxM-MS-8RKvWA1pa8Bmoqk78i6knADGnNxzVOBCRriV3qjNFGgL34D4Cy5Oh7TqqphY7EgaO9MrF4DGiRF9mjk0LxQ8oXwoit1qTvCGbnrIT8Zs__w8E4cTNNRX0XzsiZl0w7hDIeBrA7N14fdmwEFUxh6P6weVnYr-x5ZBiG3pNskcCntNZu-Q,steam:76561198246281528;";

        public static new ModMain ModObj => ModMaster.ModObj as ModMain;
        public override string ModName => "MOD_flQrxq";
        public override string ModId => "flQrxq";
        public override string Version => "2.4.18";
    }
}
