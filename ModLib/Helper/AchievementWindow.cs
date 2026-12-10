using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// The window of the achievements (2.4.0, AchievementHelper): every achievement of every mod (and of the game, when a
    /// mod registered them) as a card coloured by its level (1 white .. 6 red), its name, how to get it, what it gives and
    /// whether it is achieved; a page a mod (2.4.0: buttons on top), grouped in a scrolled area. Toggle mode (the new save screen): a click on an achieved
    /// one turns it on / off for the new save (onChange after each click). Create it inside the window helper of the mod
    /// (ModWindows.Open1), e.g. TaoistWindows.Open1(() => AchievementWindow.Create(false)).
    /// </summary>
    public static class AchievementWindow
    {
        public static readonly Color[] LEVEL_COLORS =
        {
            Color.black, new Color(0.35f, 0.35f, 0.35f), new Color(0.1f, 0.45f, 0.1f), new Color(0.1f, 0.3f, 0.65f),
            new Color(0.45f, 0.15f, 0.6f), new Color(0.65f, 0.42f, 0f), new Color(0.75f, 0.1f, 0.08f),
        };
        private static readonly Color PANEL = new Color(1f, 0.97f, 0.88f, 0.5f);
        private static readonly Color GREY = new Color(0.45f, 0.45f, 0.45f);
        private static readonly Color GIVES = new Color(0.1f, 0.4f, 0.18f);
        private static readonly Color HEADER = new Color(0.45f, 0.2f, 0.08f);

        public static Color LevelColor(int level) => LEVEL_COLORS[Math.Max(1, Math.Min(6, level))];

        /// <summary>A light background of a card of the level (achieved: stronger).</summary>
        public static Color CardColor(int level, bool achieved)
        {
            var c = LevelColor(level);
            return new Color(c.r + (1 - c.r) * 0.75f, c.g + (1 - c.g) * 0.75f, c.b + (1 - c.b) * 0.75f, achieved ? 0.85f : 0.35f);
        }

        public static UICustom1 Window { get; private set; }
        /// <summary>The card of each achievement shown (tests): id -> its on / off label (toggle mode).</summary>
        public static readonly Dictionary<string, UIItemText> Toggles = new Dictionary<string, UIItemText>();
        /// <summary>The cards (tests): id -> its background.</summary>
        public static readonly Dictionary<string, UIItemImage> Cards = new Dictionary<string, UIItemImage>();

        /// <summary>The pages of the window: one a mod (its ModId; the game's achievements first), in the order of All().</summary>
        public static List<string> Pages(List<AchievementDef> all) =>
            all.Select(x => x.ModId ?? string.Empty).Distinct().OrderBy(x => x == AchievementHelper.GAME ? 0 : 1).ToList();

        /// <summary>The name of a page: "Game" for the game's achievements, else the shortest group name of the mod (its
        /// groups are "Mod", "Mod - Storylines"...), else its id.</summary>
        public static string PageName(string modId, List<AchievementDef> all)
        {
            if (modId == AchievementHelper.GAME) return GameTool.LS("libtxt999990089");
            var groups = all.Where(x => x.ModId == modId).Select(x => x.Group).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            return groups.Count == 0 ? modId : groups.OrderBy(x => x.Length).First();
        }

        /// <summary>The page shown (index in Pages; tests).</summary>
        public static int Page { get; private set; }
        /// <summary>The search box (tests).</summary>
        public static UIItemInput SearchBox { get; private set; }
        /// <summary>The page buttons before 2.4.5 (mod id -> its button); empty since the pages are on the rail (Rail).</summary>
        public static readonly Dictionary<string, UIItemButton> PageButtons = new Dictionary<string, UIItemButton>();
        /// <summary>The rail of the pages beside the window (2.4.5: a row a page, its name and "achieved / all"; null with
        /// one page; tests).</summary>
        public static UISideRail Rail { get; private set; }
        /// <summary>Width of the rail of the pages.</summary>
        public const float RAIL_W = 230f;

        /// <summary>Builds the window (inside the mod's window helper; on the title screen: ModTitleEvent). toggle: the new
        /// save screen (achieved ones turn on / off on a click); onChange after a click; subtitle: a line under the title
        /// (the cost of the choice...); page: the mod shown first (2.4.0: a page a mod).</summary>
        public static UICustom1 Create(bool toggle = false, Action onChange = null, Func<string> subtitle = null, int page = 0)
        {
            AchievementHelper.CheckAll();
            Query = string.Empty;
            Filter = AchievementFilter.All;
            var ui = Window = new UICustom1(GameTool.LS("libtxt999990082"));
            Build(ui, toggle, onChange, subtitle, page);
            return ui;
        }

        /// <summary>Shows another page of the open window (tests: as a click on its button).</summary>
        public static void ShowPage(int page)
        {
            if (Window == null) return;
            Window.Clear();
            Build(Window, _toggle, _onChange, _subtitle, page);
        }

        /// <summary>The cards built at a time (2.4.0: a mod with hundreds of achievements): the first ones, then the next
        /// ones each time the list is scrolled near its end (an endless list).</summary>
        public const int BATCH_SIZE = 20;
        /// <summary>The cards of the page shown (its search applied; tests).</summary>
        public static int Total => _list?.Count ?? 0;
        /// <summary>The cards built so far (tests).</summary>
        public static int Loaded { get; private set; }

        private static bool _toggle;
        private static Action _onChange;
        private static Func<string> _subtitle;

        /// <summary>The search of the window (2.4.0): the cards of the page whose name, condition or bonus has it (case
        /// ignored); empty: every card. Kept from page to page.</summary>
        public static string Query { get; private set; } = string.Empty;

        /// <summary>Searches the page shown (as the Search button or Enter in the search box; tests).</summary>
        public static void Search(string query)
        {
            Query = (query ?? string.Empty).Trim();
            ShowPage(Page);
        }

        /// <summary>The filter of the window (2.4.0, two checkboxes "Achieved" / "Not achieved" on the left of the search
        /// row): both checked: every card; one: those only. Kept from page to page, with the search.</summary>
        public static AchievementFilter Filter { get; private set; } = AchievementFilter.All;

        /// <summary>Shows the cards of a filter (as a click on the filter button; tests).</summary>
        public static void SetFilter(AchievementFilter filter)
        {
            Filter = filter;
            ShowPage(Page);
        }

        /// <summary>The next filter (all -> achieved -> not achieved -> all; tests).</summary>
        public static AchievementFilter NextFilter(AchievementFilter f) => (AchievementFilter)(((int)f + 1) % 3);

        /// <summary>Whether an achievement passes a filter.</summary>
        public static bool Passes(AchievementDef d, AchievementFilter filter) =>
            filter == AchievementFilter.All || AchievementHelper.IsUnlocked(d.Id) == (filter == AchievementFilter.Achieved);

        /// <summary>The filter after a click on a checkbox (achieved: the "Achieved" one, else "Not achieved") that turns it
        /// to on: unchecking the last checked one checks the other (never an empty filter).</summary>
        public static AchievementFilter Toggle(AchievementFilter f, bool achieved, bool on)
        {
            bool a = f != AchievementFilter.NotAchieved, n = f != AchievementFilter.Achieved;
            if (achieved) a = on; else n = on;
            if (!a && !n) { a = !achieved; n = achieved; }
            return a && n ? AchievementFilter.All : a ? AchievementFilter.Achieved : AchievementFilter.NotAchieved;
        }

        /// <summary>The checkboxes of the filter (tests): "Achieved", "Not achieved".</summary>
        public static UIItemComposite FilterAchieved { get; private set; }
        public static UIItemComposite FilterNotAchieved { get; private set; }

        /// <summary>A click on a checkbox of the filter (as the player; tests).</summary>
        public static void ClickFilter(bool achieved, bool on) => SetFilter(Toggle(Filter, achieved, on));

        /// <summary>Whether an achievement matches a search: its name, how to get it or what it gives has every word of it.</summary>
        public static bool Matches(AchievementDef d, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            var text = string.Join("\n", AchievementHelper.Text(d.Name), AchievementHelper.Text(d.Condition), AchievementHelper.DescribeOf(d) ?? string.Empty);
            return query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .All(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void Build(UICustom1 ui, bool toggle, Action onChange, Func<string> subtitle, int page)
        {
            _toggle = toggle; _onChange = onChange; _subtitle = subtitle;
            var all = AchievementHelper.All();
            var pages = Pages(all);
            Page = pages.Count == 0 ? 0 : Math.Max(0, Math.Min(page, pages.Count - 1));
            Toggles.Clear();
            Cards.Clear();
            PageButtons.Clear();
            var left = ui.Columns[0];
            var w = ui.Columns[ui.LastCol] - left;
            var dy = UIHelper.GetUIDeltaY();
            var achieved = all.Count(x => AchievementHelper.IsUnlocked(x.Id));
            ui.AddText(ui.MidCol, ui.Rows[1], string.Format(GameTool.LS("libtxt999990083"), achieved, all.Count)).Format(HEADER, 15, FontStyle.Bold);
            UIItemText sub = null;
            if (toggle || subtitle != null)
                sub = ui.AddText(ui.MidCol, ui.Rows[2], (toggle ? GameTool.LS("libtxt999990088") : string.Empty) + (subtitle != null ? "  " + subtitle() : string.Empty)).Format(HEADER, 13, FontStyle.Italic);
            // the pages on a rail beside the window (2.4.5; were buttons above the search): a row a mod, its name and
            // "achieved / all", the page shown chosen; the rail stays when the window is built again (ShowPage)
            var tabRow = toggle || subtitle != null ? 3 : 2;
            if (pages.Count > 1)
            {
                if (Rail == null || !Rail.IsAlive || Rail.UI != ui)
                    Rail = UISideRail.Attach(ui, GameTool.LS("libtxt999990103"), RAIL_W);
                Rail.SetItems(pages.Select(p =>
                {
                    var defs = all.Where(x => (x.ModId ?? string.Empty) == p).ToList();
                    return new UISideRail.Entry(PageName(p, all), $"{defs.Count(x => AchievementHelper.IsUnlocked(x.Id))} / {defs.Count}");
                }).ToList(), k => ShowPage(k));
                Rail.Select(Page);
            }
            else if (Rail != null && Rail.IsAlive && Rail.UI == ui)
            {
                Rail.Destroy();
                Rail = null;
            }
            // the search: a box in the middle under the pages, a little lower than their row (the box is taller than a
            // text), the Search button on its right (Enter searches too), the clear button after it; the count found on the
            // right of the row
            var searchY = ui.Rows[tabRow] - dy * 0.55f;
            var mid = ui.Columns[ui.MidCol];
            var sw = Math.Min(480f, w * 0.45f);
            const float BTN_W = 100f;
            var boxX = mid - (BTN_W + 10f) / 2f;
            var input = ui.AddInput(boxX, searchY, Query).Size(sw, 32f).Format(Color.black, 14).FillBox();
            input.Item.onEndEdit.AddListener(ActionHelper.TracedUnityAction<string>(q => { if ((q ?? string.Empty).Trim() != Query) Search(q); }));
            // the hint inside the box while it is empty (the placeholder of the game's input sample had its own text)
            var hint = input.Item.placeholder?.TryCast<UnityEngine.UI.Text>();
            if (hint != null)
            {
                hint.text = GameTool.LS("libtxt999990095");
                hint.Format(GREY, 13, FontStyle.Italic);
            }
            var btnX = boxX + sw / 2f + 10f + BTN_W / 2f;
            ui.AddButton(btnX, searchY, () => Search(input.Item.text), GameTool.LS("libtxt999990098")).Size(BTN_W, 32f).Align(TextAnchor.MiddleCenter);
            if (!string.IsNullOrEmpty(Query))
                ui.AddButton(btnX + BTN_W / 2f + 30f, searchY, () => Search(string.Empty), "✕").Size(40f, 32f).Align(TextAnchor.MiddleCenter);
            SearchBox = input;
            // the filter on the left of the row: two checkboxes, "Achieved" and "Not achieved" (both: every card)
            var fx = left + 4f;
            FilterAchieved = FilterBox(ui, ref fx, searchY, true);
            FilterNotAchieved = FilterBox(ui, ref fx, searchY, false);
            tabRow++;
            _list = pages.Count == 0 ? new List<AchievementDef>() : all.Where(x => (x.ModId ?? string.Empty) == pages[Page] && Passes(x, Filter) && Matches(x, Query)).ToList();
            // the new save screen: "All on" / "All off" on the right of the row (the achieved cards shown: this page, its
            // search and filter), the count found before them
            var countX = ui.Columns[ui.LastCol];
            AllOn = AllOff = null;
            if (toggle && _list.Any(x => AchievementHelper.IsUnlocked(x.Id)))
            {
                const float ALL_W = 110f;
                AllOff = (UIItemButton)ui.AddButton(countX - ALL_W / 2f, searchY, () => SetAllOff(true), GameTool.LS("libtxt999990102")).Size(ALL_W, 32f).Align(TextAnchor.MiddleCenter);
                AllOn = (UIItemButton)ui.AddButton(countX - ALL_W * 1.5f - 8f, searchY, () => SetAllOff(false), GameTool.LS("libtxt999990101")).Size(ALL_W, 32f).Align(TextAnchor.MiddleCenter);
                countX -= ALL_W * 2f + 20f;
            }
            if (!string.IsNullOrEmpty(Query) || Filter != AchievementFilter.All)
                ui.AddText(countX, searchY, string.Format(GameTool.LS("libtxt999990096"), _list.Count)).Format(HEADER, 13, FontStyle.Bold).Align(TextAnchor.MiddleRight);
            float top = ui.Rows[tabRow + 1] - dy * 0.3f, bottom = ui.Rows[ui.LastRow - 1], h = top - bottom;
            var scroll = _scroll = ui.AddScroll(ui.MidCol, (top + bottom) / 2f, w, h, PANEL);
            Loaded = 0;
            if (_list.Count == 0)
            {
                scroll.Attach(ui.AddText(0f, 0f, GameTool.LS("libtxt999990090")).Format(GREY, 15, FontStyle.Italic), 0f, dy);
                return;
            }
            _ui = ui;
            _inner = w - UIItemScroll.THUMB_W - 20f;
            _cw = (_inner - GAP * (COLS - 1)) / COLS;
            _lineH = dy * 0.62f;
            _ch = _lineH * 5.2f;
            _y = 6f;
            _group = null;
            _col = 0;
            _changed = () =>
            {
                onChange?.Invoke();
                if (sub != null && subtitle != null) sub.Set((toggle ? GameTool.LS("libtxt999990088") : string.Empty) + "  " + subtitle());
            };
            // a header a group only when the page has several (the counts are on the page buttons)
            _headers = _list.Select(x => x.Group ?? string.Empty).Distinct().Count() > 1;
            LoadMore();
            scroll.ScrollToTop();
            scroll.OnNearEnd = () => LoadMore();
            scroll.CheckNearEnd();
        }

        /// <summary>A checkbox of the filter, its box at x then its label; x moved after it.</summary>
        private static UIItemComposite FilterBox(UICustom1 ui, ref float x, float y, bool achieved)
        {
            var on = achieved ? Filter != AchievementFilter.NotAchieved : Filter != AchievementFilter.Achieved;
            var comp = ui.AddCompositeToggle(x, y, string.Empty, on, GameTool.LS(achieved ? "libtxt999990099" : "libtxt999990100"));
            // the visible box is the toggle's target graphic (not always centered on the toggle)
            var toggle = (comp.MainComponent as UIItemToggle).Item;
            var box = toggle.targetGraphic != null ? toggle.targetGraphic.rectTransform : toggle.GetComponent<RectTransform>();
            var boxW = box.rect.width * box.localScale.x;
            var boxOffset = box == toggle.transform ? 0f : box.localPosition.x;
            comp.MainComponent.Pos(x + boxW / 2f - boxOffset, y);
            comp.Postfix.Format(HEADER, 14, FontStyle.Bold).Align(TextAnchor.MiddleLeft);
            var lw = comp.Postfix.Item.rectTransform.rect.width;
            comp.Postfix.Pos(x + boxW + 6f + lw / 2f, y);
            x += boxW + 6f + comp.Postfix.Item.preferredWidth + 18f;
            comp.SetWork(new UIItemWork
            {
                ChangeAct = ActionHelper.WTracedAction<UIItemBase, object>((s, v) => ClickFilter(achieved, v.Parse<bool>()))
            });
            return comp;
        }

        private const int COLS = 2;
        private const float GAP = 10f;
        private static List<AchievementDef> _list;
        private static UICustom1 _ui;
        private static UIItemScroll _scroll;
        private static float _inner, _cw, _lineH, _ch, _y;
        private static string _group;
        private static int _col;
        private static Action _changed;
        private static bool _headers;

        /// <summary>Builds the next BATCH_SIZE cards of the page shown, under the others (as a scroll near the end of the
        /// list; tests). False when every card is built.</summary>
        public static bool LoadMore()
        {
            if (_list == null || _scroll == null || _ui == null || Loaded >= _list.Count || _loading) return false;
            _loading = true;
            try { Append(); }
            finally { _loading = false; }
            return true;
        }

        private static bool _loading;

        private static void Append()
        {
            var end = Math.Min(_list.Count, Loaded + BATCH_SIZE);
            for (var k = Loaded; k < end; k++)
            {
                var d = _list[k];
                var key = d.Group ?? string.Empty;
                if (key != _group)
                {
                    // a new group: the row of the cards before it closed, its header
                    if (_group != null) _y += _ch + GAP * 2f;
                    _group = key;
                    _col = 0;
                    if (_headers)
                    {
                        var name = key == AchievementHelper.GAME ? GameTool.LS("libtxt999990089") : key;
                        var hdr = _ui.AddText(0f, 0f, name).Format(HEADER, 15, FontStyle.Bold).Align(TextAnchor.MiddleLeft);
                        _scroll.Attach(hdr, -_inner / 2f + hdr.Item.rectTransform.rect.width / 2f - UIItemScroll.THUMB_W / 2f, _y + _lineH / 2f);
                        _y += _lineH * 1.2f;
                    }
                }
                else if (_col == 0)
                    _y += _ch + GAP;
                var cx = -_inner / 2f + _cw / 2f + _col * (_cw + GAP) - UIItemScroll.THUMB_W / 2f;
                Card(_ui, _scroll, d, cx, _y, _cw, _ch, _lineH, _toggle, _changed);
                _col = (_col + 1) % COLS;
            }
            Loaded = end;
            // the content down to the last row of cards
            _scroll.ContentHeight = _y + _ch + GAP * 2f;
            _scroll.UpdateThumb();
        }

        private static void Card(UICustom1 ui, UIItemScroll scroll, AchievementDef d, float cx, float top, float cw, float ch, float lineH, bool toggle, Action changed)
        {
            var got = AchievementHelper.IsUnlocked(d.Id);
            var level = d.SafeLevel;
            var bg = ui.AddRect(0f, 0f, cw, ch, CardColor(level, got));
            scroll.Attach(bg, cx, top + ch / 2f);
            Cards[d.Id] = bg;
            var strip = ui.AddRect(0f, 0f, 6f, ch, LevelColor(level));
            scroll.Attach(strip, cx - cw / 2f + 3f, top + ch / 2f);
            var x0 = cx - cw / 2f + 14f;
            var y = top + lineH * 0.7f;
            UIItemText Line(string text, Color color, int size, FontStyle style = FontStyle.Normal)
            {
                var t = ui.AddText(0f, 0f, text).Format(color, size, style).Align(TextAnchor.MiddleLeft);
                scroll.Attach(t, x0 + t.Item.rectTransform.rect.width / 2f, y);
                y += lineH;
                return t;
            }
            var icon = string.IsNullOrEmpty(d.Icon) ? string.Empty : TextIconHelper.ToSprites($"[icon:{d.Icon}] ");
            Line(icon + AchievementHelper.Text(d.Name), got ? LevelColor(level) : GREY, 15, FontStyle.Bold);
            var width = cw - 28f;
            foreach (var l in TextWrapHelper.WrapPixels(string.Format(GameTool.LS("libtxt999990092"), AchievementHelper.Text(d.Condition)), width, 12).Take(2))
                Line(l, got ? Color.black : GREY, 12);
            var gives = AchievementHelper.DescribeOf(d);
            if (!string.IsNullOrEmpty(gives))
                foreach (var l in TextWrapHelper.WrapPixels(string.Format(GameTool.LS("libtxt999990091"), gives), width, 12).Take(1))
                    Line(l, got ? GIVES : GREY, 12, FontStyle.Bold);
            // the state: achieved (when, by whom) / not yet; the on / off of the save on the right
            var rec = AchievementHelper.RecordOf(d.Id);
            var state = got ? string.Format(GameTool.LS("libtxt999990084"), rec?.Player != null ? $"{rec.Player}, {rec.At:yyyy-MM-dd}" : $"{rec?.At:yyyy-MM-dd}") : GameTool.LS("libtxt999990085");
            y = top + ch - lineH * 0.55f;
            Line(state, got ? HEADER : GREY, 11, FontStyle.Italic);
            if (!got) return;
            var onOff = ui.AddText(0f, 0f, string.Empty).Format(null, 14, FontStyle.Bold).Align(TextAnchor.MiddleRight);
            void Show()
            {
                var off = AchievementHelper.IsOff(d.Id);
                onOff.Set(GameTool.LS(off ? "libtxt999990087" : "libtxt999990086"));
                onOff.Format(off ? GREY : GIVES, 14, FontStyle.Bold);
                bg.Item.color = off ? CardColor(level, false) : CardColor(level, true);
            }
            scroll.Attach(onOff, cx + cw / 2f - 12f - onOff.Item.rectTransform.rect.width / 2f, top + lineH * 0.7f);
            Toggles[d.Id] = onOff;
            Show();
            if (!toggle) return;
            // the whole card a button: on / off for the new save
            var btn = ui.AddButton(0f, 0f, () => { AchievementHelper.SetOff(d.Id, !AchievementHelper.IsOff(d.Id)); Show(); changed?.Invoke(); }, string.Empty);
            btn.Size(cw, ch);
            foreach (var img in btn.Item.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                img.color = new Color(1f, 1f, 1f, 0f);
            scroll.Attach(btn, cx, top + ch / 2f);
        }

        /// <summary>The "All on" / "All off" buttons of the new save screen (null elsewhere, or no achieved card shown).</summary>
        public static UIItemButton AllOn { get; private set; }
        public static UIItemButton AllOff { get; private set; }

        /// <summary>Turns every achieved card shown (the page, its search and filter) on (off false) or off, as the "All
        /// on" / "All off" buttons (2.4.3); the cards shown again. The number changed.</summary>
        public static int SetAllOff(bool off)
        {
            var n = 0;
            foreach (var d in (_list ?? new List<AchievementDef>()).Where(x => AchievementHelper.IsUnlocked(x.Id) && AchievementHelper.IsOff(x.Id) != off))
            {
                AchievementHelper.SetOff(d.Id, off);
                n++;
            }
            if (n > 0)
            {
                _onChange?.Invoke();
                ShowPage(Page);
            }
            return n;
        }

        /// <summary>Turns an achievement on / off like a click on its card (tests).</summary>
        public static void Click(string id)
        {
            if (!AchievementHelper.IsUnlocked(id)) return;
            AchievementHelper.SetOff(id, !AchievementHelper.IsOff(id));
            if (Toggles.TryGetValue(id, out var t))
                t.Set(GameTool.LS(AchievementHelper.IsOff(id) ? "libtxt999990087" : "libtxt999990086"));
        }
    }

    /// <summary>The cards shown by the achievements window (its filter button).</summary>
    public enum AchievementFilter
    {
        All,
        Achieved,
        NotAchieved,
    }
}
