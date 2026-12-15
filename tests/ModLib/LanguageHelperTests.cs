using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using UnitTests;

namespace UnitTests.ModLib
{
    /// <summary>
    /// LanguageHelper: the languages of the selector from languages.json of the mods (ModLib's first, a code once), the
    /// codes of an older global cache, and ModLib's own file.
    /// </summary>
    [TestClass]
    public class LanguageHelperTests
    {
        private static List<LanguageHelper.Language> Read(string json) => JsonConvert.DeserializeObject<List<LanguageHelper.Language>>(json);

        [TestMethod, Description("Merge: the default first, the files in their order, a code once (its first name), bad codes skipped")]
        public void Merge_Files()
        {
            var lib = Read("[{\"code\":\"de\",\"name\":\"Deutsch\"},{\"code\":\"vi\",\"name\":\"Tiếng Việt\"}]");
            var other = Read("[{\"code\":\"VI\",\"name\":\"Vietnamese\"},{\"code\":\"ko\",\"name\":\"한국어\"},{\"code\":\"../x\",\"name\":\"bad\"},{\"code\":\" pt-BR \"},null]");
            var rs = LanguageHelper.Merge(new[] { lib, other, null }, "Default");
            Check.Eq(5, rs.Count, "default + de, vi, ko, pt-BR");
            Check.Eq(null, rs[0].Code, "the default first");
            Check.Eq("Default", rs[0].Name, "its name");
            Check.Eq("Tiếng Việt", rs[2].Name, "vi given twice: the first name (ModLib's)");
            Check.Eq("ko", rs[3].Code, "a language added by another mod");
            Check.Eq("pt-BR", rs[4].Code, "trimmed");
            Check.Eq("pt-BR", rs[4].Name, "no name: the code");
        }

        [TestMethod, Description("IsValidCode: a folder name only (letters, digits, - and _)")]
        public void IsValidCode_FolderNames()
        {
            Check.Eq(true, LanguageHelper.IsValidCode("zh-TW"), "zh-TW");
            Check.Eq(false, LanguageHelper.IsValidCode("a/b"), "a path");
            Check.Eq(false, LanguageHelper.IsValidCode(".."), "parent folder");
            Check.Eq(false, LanguageHelper.IsValidCode(" "), "blank");
            Check.Eq(false, LanguageHelper.IsValidCode(null), "null");
        }

        [TestMethod, Description("FromLegacyIndex: the index of an older cache in the fixed list of ModLib")]
        public void FromLegacyIndex_Codes()
        {
            Check.Eq(null, LanguageHelper.FromLegacyIndex(0), "default");
            Check.Eq("de", LanguageHelper.FromLegacyIndex(1), "Deutsch");
            Check.Eq("vi", LanguageHelper.FromLegacyIndex(7), "Tiếng Việt");
            Check.Eq("th", LanguageHelper.FromLegacyIndex(8), "ไทย");
            Check.Eq(null, LanguageHelper.FromLegacyIndex(9), "out of the list");
        }

        [TestMethod, Description("ModLib's languages.json: the languages of before first, in the same order (new ones after them), each with its ModConf folder")]
        public void ModLibFile_KeepsTheLanguages()
        {
            //ModLib's repository, or a mod repository with ModLib as its submodule
            var conf = TestSetup.Repo("3385996759", "ModProject", "ModConf");
            if (!Directory.Exists(conf)) conf = TestSetup.Repo("GuiGuBaHuang-ModLib", "3385996759", "ModProject", "ModConf");
            if (!Directory.Exists(conf)) Assert.Inconclusive("the ModConf of ModLib is not in this repository");
            var file = Read(File.ReadAllText(Path.Combine(conf, LanguageHelper.FILE)));
            var rs = LanguageHelper.Merge(new[] { file }, "Default");
            Check.Eq(true, rs.Count >= LanguageHelper.LEGACY_CODES.Length, "at least the languages of before");
            for (var i = 1; i < rs.Count; i++)
            {
                if (i < LanguageHelper.LEGACY_CODES.Length) Check.Eq(LanguageHelper.LEGACY_CODES[i], rs[i].Code, $"language {i}");
                Check.Eq(true, Directory.Exists(Path.Combine(conf, rs[i].Code)), $"ModConf/{rs[i].Code} exists");
            }
        }
    }
}
