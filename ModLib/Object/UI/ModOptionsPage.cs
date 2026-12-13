using ModLib.Helper;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ModLib.Object
{
    /// <summary>
    /// The pages of a mod's options (ModOptions) in a settings window (UICustomBase with the grid of Columns / Rows): a
    /// title, its note, the options grouped (a group title over them), one row each (slider, toggle or select), wrapped to the
    /// next column, then to a new page; <c>onPage</c> adds the window's own items to every page (header buttons...). The
    /// getter returns the values edited (rounded to their step, within their bounds; keys of the values not in the schema
    /// kept), to be written by ModOptionsHelper.WriteValues.
    /// </summary>
    public static class ModOptionsPage
    {
        public static Color TitleColor { get; set; } = new Color(0.45f, 0.12f, 0.08f);

        /// <summary>Space kept between a description and what is on its right (px).</summary>
        public const float HINT_GAP = 12f;

        /// <summary>
        /// The pages of the options of a mod. hintRight (2.4.3): the x a description of the last column must end before
        /// (the buttons on the right of a window, read once every page is built: onPage may add them), null or 0: the last
        /// column of the window. A description longer than its room
        /// (up to the labels of the next column, or hintRight) is cut at a word with "…" and a "?" button after it
        /// shows it whole. sliderValueW: room kept before the description of a slider for a value the window shows there.
        /// </summary>
        public static Func<Dictionary<string, object>> AddPages(UICustomBase ui, string modId, ModOptions schema, IDictionary<string, object> values,
            int[] columns = null, Action<UICustomBase> onPage = null, Func<float> hintRight = null, float sliderValueW = 0f) =>
            AddPages(ui, modId, schema, values, out _, columns, onPage, hintRight, sliderValueW);

        /// <summary>
        /// The pages of the options of a mod (as the other AddPages), and <paramref name="set"/> (2.4.8): puts values on
        /// the items of the pages (key -> value, within their bounds; keys not on the pages left alone), as a difficulty
        /// preset of the window does (ModOptionsHelper.LevelValues).
        /// </summary>
        public static Func<Dictionary<string, object>> AddPages(UICustomBase ui, string modId, ModOptions schema, IDictionary<string, object> values,
            out Action<IDictionary<string, object>> set,
            int[] columns = null, Action<UICustomBase> onPage = null, Func<float> hintRight = null, float sliderValueW = 0f)
        {
            values = values ?? new Dictionary<string, object>();
            var rows = new List<KeyValuePair<ModOption, UIItemComposite>>();
            // where each item is (its page, its column): the room of the descriptions, measured once every page is built
            var placed = new List<(UIItemPage page, int ci, UIItemComposite comp, UIItemText text, string type, string hint)>();
            set = _ => { };
            if (ui == null || schema == null) { var v0 = values; return () => new Dictionary<string, object>(v0); }
            columns = (columns ?? new[] { 2, 16 }).Where(c => c >= 0 && c < ui.Columns.Count).DefaultIfEmpty(0).ToArray();
            int ci = 0, row = 0;
            void NewPage()
            {
                ui.AddPage();
                onPage?.Invoke(ui);
                ci = 0;
                row = 0;
            }
            // the next row (wrapped to the next column, then to a new page)
            int Next()
            {
                if (row > ui.LastRow)
                {
                    ci++;
                    row = 0;
                    if (ci >= columns.Length) NewPage();
                }
                return row++;
            }
            NewPage();
            // the row first: Next() may move to the next column (columns[ci] read before it put the text in the column before)
            int row0;
            if (!string.IsNullOrEmpty(schema.Title))
            {
                row0 = Next();
                placed.Add((ui.CurrentPage, ci, null, ui.AddText(columns[ci], row0, GameTool.LS(schema.Title)).Format(TitleColor, 20, FontStyle.Bold).Align(TextAnchor.MiddleRight), null, null));
            }
            if (!string.IsNullOrEmpty(schema.Note))
            {
                row0 = Next();
                placed.Add((ui.CurrentPage, ci, null, ui.AddText(columns[ci], row0, GameTool.LS(schema.Note)).Format(Color.black, 14).Align(TextAnchor.MiddleRight), null, null));
            }
            string group = null;
            foreach (var o in schema.Options.Where(x => x?.Key != null))
            {
                try
                {
                    if (!string.IsNullOrEmpty(o.Group) && o.Group != group)
                    {
                        group = o.Group;
                        var gr = Next();
                        placed.Add((ui.CurrentPage, ci, null, ui.AddText(columns[ci], gr, GameTool.LS(group)).Format(TitleColor, 17, FontStyle.Bold).Align(TextAnchor.MiddleRight), null, null));
                    }
                    var v = ModOptionsHelper.Clamp(o, values.TryGetValue(o.Key, out var raw) ? raw : null);
                    var label = string.IsNullOrEmpty(o.Label) ? o.Key : GameTool.LS(o.Label);
                    var hint = string.IsNullOrEmpty(o.Desc) ? null : GameTool.LS(o.Desc);
                    var r = Next();
                    UIItemComposite c;
                    switch ((o.Type ?? "float").ToLowerInvariant())
                    {
                        case "bool":
                            c = ui.AddCompositeToggle(columns[ci], r, label, (bool)v, hint);
                            break;
                        case "select":
                            c = ui.AddCompositeSelect(columns[ci], r, label, (o.Choices ?? new List<string>()).Select(k => GameTool.LS(k)).ToArray(), (int)v, hint);
                            break;
                        default:
                            c = ui.AddCompositeSlider(columns[ci], r, label, (float)o.Min, (float)o.Max, Convert.ToSingle(v, CultureInfo.InvariantCulture), hint);
                            break;
                    }
                    rows.Add(new KeyValuePair<ModOption, UIItemComposite>(o, c));
                    placed.Add((ui.CurrentPage, ci, c, null, (o.Type ?? "float").ToLowerInvariant(), hint));
                }
                catch (Exception ex) { DebugHelper.WriteLine($"Mod option {modId} {o.Key}: {ex.Message}"); }
            }
            try { FitHints(ui, columns, placed, hintRight?.Invoke() ?? 0f, sliderValueW); }
            catch (Exception ex) { DebugHelper.WriteLine($"Mod options {modId}: descriptions not fitted: {ex.Message}"); }
            set = vs =>
            {
                if (vs == null) return;
                foreach (var x in rows)
                {
                    if (!vs.TryGetValue(x.Key.Key, out var nv)) continue;
                    try
                    {
                        var cv = ModOptionsHelper.Clamp(x.Key, nv);
                        switch ((x.Key.Type ?? "float").ToLowerInvariant())
                        {
                            case "bool": x.Value.Set(Convert.ToBoolean(cv, CultureInfo.InvariantCulture)); break;
                            case "select": x.Value.Set(Convert.ToInt32(cv, CultureInfo.InvariantCulture)); break;
                            // an int is a slider as a float (AddCompositeSlider)
                            default: x.Value.Set(Convert.ToSingle(cv, CultureInfo.InvariantCulture)); break;
                        }
                    }
                    catch (Exception ex) { DebugHelper.WriteLine($"Mod option {modId} {x.Key.Key}: {ex.Message}"); }
                }
            };
            var vals = values;
            return () =>
            {
                var rs = new Dictionary<string, object>(vals);
                foreach (var x in rows)
                {
                    try { rs[x.Key.Key] = ModOptionsHelper.Clamp(x.Key, x.Value.Get()); }
                    catch (Exception ex) { DebugHelper.WriteLine($"Mod option {modId} {x.Key.Key}: {ex.Message}"); }
                }
                return rs;
            };
        }

        /// <summary>Cuts the descriptions longer than their room (up to the labels of the next column of their page, or
        /// hintRight in the last column) at a word with "…", a "?" button after it showing it whole.</summary>
        private static void FitHints(UICustomBase ui, int[] columns, List<(UIItemPage page, int ci, UIItemComposite comp, UIItemText text, string type, string hint)> placed, float hintRight, float sliderValueW)
        {
            foreach (var x in placed.Where(p => p.comp?.Postfix != null && !string.IsNullOrEmpty(p.hint)))
            {
                var t = x.comp.Postfix.Item;
                var left = TextLeft(t) + (x.type == "bool" || x.type == "select" ? 0f : sliderValueW);
                // the room: up to the left edge of the labels of the next column of the same page
                float right;
                if (x.ci + 1 < columns.Length)
                {
                    var lefts = placed.Where(p => p.page == x.page && p.ci == x.ci + 1)
                        .Select(p => (p.comp?.Prefix ?? p.text)?.Item).Where(l => l != null && !string.IsNullOrEmpty(l.text))
                        .Select(TextLeft).ToList();
                    right = lefts.Count > 0 ? lefts.Min() : ui.Columns[columns[x.ci + 1]];
                }
                else right = hintRight > 0f ? hintRight : ui.Columns[ui.LastCol];
                var room = right - HINT_GAP - left;
                if (room <= 0f || t.preferredWidth <= room) continue;
                // cut at a word, "…" and room for the "?" button
                const float BTN = 26f;
                var words = x.hint.Split(' ').ToList();
                while (words.Count > 1)
                {
                    words.RemoveAt(words.Count - 1);
                    x.comp.Postfix.SetFormat(string.Join(" ", words).TrimEnd(',', ';', ':', '.') + "…");
                    if (t.preferredWidth <= room - BTN - 4f) break;
                }
                // the button on the page of its option, on the row of the description
                var current = ui.CurrentPage;
                ui.CurrentPage = x.page;
                try
                {
                    ui.AddToolTipButton(left + t.preferredWidth + 4f + BTN / 2f, t.rectTransform.anchoredPosition.y, x.hint).Size(BTN, BTN);
                }
                finally { ui.CurrentPage = current; }
            }
        }

        /// <summary>The left edge of the text shown (its rect is centred on its position; the text aligned in it).</summary>
        public static float TextLeft(UnityEngine.UI.Text t)
        {
            var rt = t.rectTransform;
            var x0 = rt.anchoredPosition.x - rt.rect.width * rt.pivot.x;
            var free = rt.rect.width - t.preferredWidth;
            switch (t.alignment)
            {
                case TextAnchor.UpperRight: case TextAnchor.MiddleRight: case TextAnchor.LowerRight: return x0 + free;
                case TextAnchor.UpperCenter: case TextAnchor.MiddleCenter: case TextAnchor.LowerCenter: return x0 + free / 2f;
                default: return x0;
            }
        }
    }
}
