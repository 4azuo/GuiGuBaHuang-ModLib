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

        public static new ModMain ModObj => ModMaster.ModObj as ModMain;
        public override string ModName => "MOD_flQrxq";
        public override string ModId => "flQrxq";
        public override string Version => "2.4.10";
    }
}
