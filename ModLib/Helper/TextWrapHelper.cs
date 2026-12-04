using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ModLib.Helper
{
    /// <summary>
    /// Lines of a text for the windows of the mods (2.3.17, gathered from Taoist): WrapChars by characters (a rich text tag
    /// never cut), WrapWidth by width (a CJK character counts 2), WrapPixels by UI units at a font size. Languages without
    /// spaces (Chinese, Japanese, Thai) are cut between characters.
    /// </summary>
    public static class TextWrapHelper
    {
        /// <summary>
        /// Lines of at most max characters, cut between words (a word longer than a line stays whole). A rich text tag
        /// ("&lt;sprite name=zm_lingshi&gt;": the icons of the texts) is never cut and does not count in the length.
        /// </summary>
        public static List<string> WrapChars(string text, int max)
        {
            text = text ?? string.Empty;
            var lines = new List<string>();
            var cur = string.Empty;
            var curLen = 0;
            var spaced = Untagged(text).Contains(' ');
            var words = spaced ? SplitWords(text) : SplitChars(text);
            var sep = spaced ? " " : string.Empty;
            foreach (var w in words)
            {
                var len = Untagged(w).Length;
                if (cur.Length > 0 && curLen + sep.Length + len > max)
                {
                    lines.Add(cur);
                    cur = w;
                    curLen = len;
                }
                else if (cur.Length == 0) { cur = w; curLen = len; }
                else { cur = cur + sep + w; curLen += sep.Length + len; }
            }
            if (cur.Length > 0 || lines.Count == 0) lines.Add(cur);
            return lines;
        }

        /// <summary>
        /// Lines of about max Latin characters: at spaces, or between two CJK characters (Chinese, Japanese have no
        /// spaces); a CJK character counts as 2 (it is twice as wide). Nothing for an empty text.
        /// </summary>
        public static List<string> WrapWidth(string text, int max)
        {
            bool Wide(char c) => c >= 0x2E80 && c <= 0xFFEF;
            var lines = new List<string>();
            var cur = new StringBuilder();
            var width = 0;
            var lastBreak = -1;
            foreach (var c in text ?? string.Empty)
            {
                cur.Append(c);
                width += Wide(c) ? 2 : 1;
                // a line may end after a space, or before a CJK character (marking after it, the line full of CJK never
                // broke: the break was always the character just added; found by its unit test)
                if (c == ' ')
                    lastBreak = cur.Length;
                else if (Wide(c))
                    lastBreak = cur.Length - 1;
                if (width > max && lastBreak > 0 && lastBreak < cur.Length)
                {
                    lines.Add(cur.ToString(0, lastBreak).TrimEnd());
                    var rest = cur.ToString(lastBreak, cur.Length - lastBreak);
                    cur.Clear().Append(rest);
                    width = rest.Sum(x => Wide(x) ? 2 : 1);
                    lastBreak = -1;
                }
            }
            if (cur.ToString().Trim().Length > 0)
                lines.Add(cur.ToString().TrimEnd());
            return lines;
        }

        /// <summary>
        /// Lines of at most <paramref name="width"/> UI units (a Latin letter ~0.55 x the font size, a CJK / Thai character
        /// ~1 x), at the spaces, or anywhere in a text without spaces. A text with icons / tags stays whole.
        /// </summary>
        public static List<string> WrapPixels(string s, float width, int fontSize)
        {
            var r = new List<string>();
            if (string.IsNullOrEmpty(s)) return r;
            if (s.IndexOf('<') >= 0 || s.IndexOf('[') >= 0) { r.Add(s); return r; }
            float W(char ch) => (ch < 0x2E80 ? 0.55f : 1f) * fontSize;
            var line = new StringBuilder();
            var lineW = 0f;
            var lastSpace = -1;
            foreach (var ch in s)
            {
                line.Append(ch);
                lineW += W(ch);
                if (ch == ' ') lastSpace = line.Length - 1;
                if (lineW <= width) continue;
                var cut = lastSpace > 0 ? lastSpace : line.Length - 1;
                var head = line.ToString(0, cut).TrimEnd();
                var tail = line.ToString(cut, line.Length - cut).TrimStart();
                if (head.Length > 0) r.Add(head);
                line.Clear().Append(tail);
                lineW = 0f;
                foreach (var c2 in tail) lineW += W(c2);
                lastSpace = -1;
            }
            if (line.Length > 0) r.Add(line.ToString());
            return r;
        }

        /// <summary>The text without its rich text tags (what is shown).</summary>
        public static string Untagged(string s) => Regex.Replace(s ?? string.Empty, "<[^<>]*>", string.Empty);

        private static List<string> SplitWords(string text)
        {
            var words = new List<string>();
            var cur = new StringBuilder();
            var inTag = false;
            foreach (var ch in text)
            {
                if (ch == '<') inTag = true;
                else if (ch == '>') inTag = false;
                if (ch == ' ' && !inTag) { words.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(ch);
            }
            words.Add(cur.ToString());
            return words;
        }

        private static List<string> SplitChars(string text)
        {
            var parts = new List<string>();
            var cur = new StringBuilder();
            var inTag = false;
            foreach (var ch in text)
            {
                cur.Append(ch);
                if (ch == '<') inTag = true;
                else if (ch == '>') inTag = false;
                else if (!inTag) { parts.Add(cur.ToString()); cur.Clear(); }
            }
            if (cur.Length > 0) parts.Add(cur.ToString());
            return parts;
        }
    }
}
