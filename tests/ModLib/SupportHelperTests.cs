using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;

namespace UnitTests.ModLib
{
    /// <summary>
    /// SupportHelper: the support pages of a mod read from its entry class (SUPPORT_URLS / SUPPORT_IMAGES, or the older
    /// SUPPORT_URL / SUPPORT_QR of one page).
    /// </summary>
    [TestClass]
    public class SupportHelperTests
    {
        private class ArraysEntry
        {
            public static readonly string[] SUPPORT_URLS = { "https://ko-fi.com/me", " https://www.patreon.com/me ", "" };
            public static readonly string[] SUPPORT_IMAGES = { "kofi-qr.png" };
            public const string SUPPORT_URL = "https://old.example.com";
        }

        private class ConstEntry
        {
            public const string SUPPORT_URL = "https://ko-fi.com/me";
            public const string SUPPORT_QR = "kofi-qr.png";
        }

        private class NoEntry
        {
            public const string SUPPORT_NAME = "Nothing";
        }

        [TestMethod, Description("ReadPages: the arrays in their order, an image missing or empty: none, an empty address skipped; before the constants")]
        public void ReadPages_Arrays()
        {
            var pages = SupportHelper.ReadPages(typeof(ArraysEntry));
            Check.Eq(2, pages.Count, "two pages (the empty one skipped)");
            Check.Eq("https://ko-fi.com/me", pages[0].Url, "first page");
            Check.Eq("kofi-qr.png", pages[0].Image, "its image");
            Check.Eq("https://www.patreon.com/me", pages[1].Url, "second page, trimmed");
            Check.Eq(null, pages[1].Image, "no image given");
        }

        [TestMethod, Description("ReadPages: SUPPORT_URL / SUPPORT_QR of an older mod give one page; nothing: no page")]
        public void ReadPages_Constants()
        {
            var pages = SupportHelper.ReadPages(typeof(ConstEntry));
            Check.Eq(1, pages.Count, "one page");
            Check.Eq("https://ko-fi.com/me", pages[0].Url, "its address");
            Check.Eq("kofi-qr.png", pages[0].Image, "its QR code");
            Check.Eq(0, SupportHelper.ReadPages(typeof(NoEntry)).Count, "no page");
            Check.Eq(0, SupportHelper.ReadPages(null).Count, "no type");
        }
    }
}
