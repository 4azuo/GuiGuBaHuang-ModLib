using ModLib.Attributes;
using ModLib.Mod;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// The translation languages of the language selector of the title screen (2.4.8+), read from languages.json in the
    /// ModConf of every loaded mod: ModLib's first, then the others in the order of the mod list of the game; a code given
    /// twice keeps its first name. A mod adds a language with its own file and its texts in ModConf/&lt;code&gt;/:
    ///   ModConf/languages.json:  [ { "code": "ko", "name": "한국어" } ]
    ///   ModConf/ko/*_localText.json
    /// A mod without the texts of the chosen language shows its default texts. The first entry of the list is always the
    /// default language of the game (code null).
    /// </summary>
    [ActionCat("Language")]
    public static class LanguageHelper
    {
        /// <summary>The file of the languages in the ModConf of a mod.</summary>
        public const string FILE = "languages.json";

        /// <summary>A translation language: the code is the name of its folder in ModConf.</summary>
        public class Language
        {
            /// <summary>Folder of the texts in ModConf (null: the default texts).</summary>
            public string Code { get; set; }
            /// <summary>Name shown in the selector (in the language itself).</summary>
            public string Name { get; set; }
        }

        /// <summary>The languages of ModLib before languages.json (and of an older global cache: TranslateIndex 1..8).</summary>
        public static readonly string[] LEGACY_CODES = { null, "de", "es", "fr", "ja", "la", "ru", "vi", "th" };

        //the languages read (null: not read yet)
        private static List<Language> _languages;

        /// <summary>The languages of the selector, the default first (read once from the loaded mods).</summary>
        public static IReadOnlyList<Language> Languages => _languages ?? (_languages = Load());

        /// <summary>The names of the selector: the default named in the language shown now (libtxt999990016).</summary>
        public static string[] Names() => Languages.Select(x => x.Code == null ? GameTool.LS("libtxt999990016") : x.Name).ToArray();

        /// <summary>The codes of <see cref="Languages"/> (null first).</summary>
        public static List<string> Codes => Languages.Select(x => x.Code).ToList();

        /// <summary>Reads the languages again (a mod enabled or its file changed).</summary>
        public static void Reload() => _languages = null;

        /// <summary>Index of a code in <see cref="Languages"/>; 0 (the default) when unknown.</summary>
        public static int IndexOf(string code)
        {
            var i = Languages.ToList().FindIndex(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? 0 : i;
        }

        /// <summary>The code of a known language (its spelling in the list); null when unknown or the default.</summary>
        public static string Known(string code) => Languages[IndexOf(code)].Code;

        private static List<Language> Load()
        {
            var files = new List<IEnumerable<Language>>();
            var ids = new List<string>();
            try
            {
                var lib = ModMaster.ModObj?.ModId;
                if (lib != null) ids.Add(lib);
                foreach (var m in g.mod.allModPaths)
                    if (g.mod.IsLoadMod(m.t1) && !ids.Contains(m.t1)) ids.Add(m.t1);
            }
            catch (Exception ex) { DebugHelper.WriteLine($"Languages: mod list not read: {ex.Message}"); }
            foreach (var id in ids)
            {
                try
                {
                    if (!File.Exists(ConfHelper.GetConfFilePath(id, FILE))) continue;
                    var list = ConfHelper.ReadConfJson<List<Language>>(id, FILE);
                    if (list == null) continue;
                    files.Add(list);
                    DebugHelper.WriteLine($"Languages: {id} gives {string.Join(", ", list.Where(x => x != null).Select(x => x.Code))}");
                }
                catch (Exception ex) { DebugHelper.WriteLine($"Languages: {FILE} of {id} not read: {ex.Message}"); }
            }
            //no file at all (ModLib's missing): the languages of ModLib before the file
            if (files.Count == 0)
                files.Add(LEGACY_CODES.Skip(1).Select(c => new Language { Code = c, Name = c }));
            return Merge(files, null);
        }

        #region pure (unit tests)

        /// <summary>A code usable as a folder of ModConf: letters, digits, '-' and '_' only.</summary>
        public static bool IsValidCode(string code) =>
            !string.IsNullOrWhiteSpace(code) && code.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

        /// <summary>The languages of several files in their order: the default first (named <paramref name="defaultName"/>),
        /// then each valid code once (its first name; no name: the code).</summary>
        public static List<Language> Merge(IEnumerable<IEnumerable<Language>> files, string defaultName)
        {
            var rs = new List<Language> { new Language { Code = null, Name = defaultName } };
            foreach (var file in files ?? Enumerable.Empty<IEnumerable<Language>>())
            {
                foreach (var l in file ?? Enumerable.Empty<Language>())
                {
                    var code = l?.Code?.Trim();
                    if (!IsValidCode(code) || rs.Any(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase))) continue;
                    rs.Add(new Language { Code = code, Name = string.IsNullOrWhiteSpace(l.Name) ? code : l.Name.Trim() });
                }
            }
            return rs;
        }

        /// <summary>The code saved by an older global cache (TranslateIndex of the languages of ModLib before 2.4.8).</summary>
        public static string FromLegacyIndex(int index) => index > 0 && index < LEGACY_CODES.Length ? LEGACY_CODES[index] : null;

        #endregion
    }
}
