using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;

namespace UnitTests.ModLib
{
    /// <summary>WebsiteHelper: the addresses OpenUrl hands to the shell.</summary>
    [TestClass]
    public class WebsiteHelperTests
    {
        [TestMethod, Description("WebsiteHelper.IsWebUrl: only an absolute http / https address, never a program or a file")]
        public void IsWebUrl_OnlyHttp()
        {
            Check.Eq(true, WebsiteHelper.IsWebUrl("https://fouru.example/forum"), "https");
            Check.Eq(true, WebsiteHelper.IsWebUrl("http://localhost:4321/"), "http");
            Check.Eq(true, WebsiteHelper.IsWebUrl(" https://ko-fi.com/fouru "), "spaces around");
            Check.Eq(false, WebsiteHelper.IsWebUrl(null), "null");
            Check.Eq(false, WebsiteHelper.IsWebUrl(""), "empty");
            Check.Eq(false, WebsiteHelper.IsWebUrl("cmd.exe"), "a program");
            Check.Eq(false, WebsiteHelper.IsWebUrl(@"C:\Windows\System32\calc.exe"), "a path");
            Check.Eq(false, WebsiteHelper.IsWebUrl("file:///C:/Windows/System32/calc.exe"), "file:");
            Check.Eq(false, WebsiteHelper.IsWebUrl(@"\\server\share\x.exe"), "UNC");
            Check.Eq(false, WebsiteHelper.IsWebUrl("ms-settings:"), "another scheme");
            Check.Eq(false, WebsiteHelper.IsWebUrl("javascript:alert(1)"), "javascript:");
            Check.Eq(false, WebsiteHelper.IsWebUrl("fouru.example/forum"), "relative");
        }
    }
}
