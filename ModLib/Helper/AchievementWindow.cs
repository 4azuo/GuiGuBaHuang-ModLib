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
        /// <summary>The page buttons (tests): mod id -> its button.</summary>
        public static readonly Dictionary<string, UIItemButton> PageButtons = new Dictionary<string, UIItemButton>();

        /// <summary>Builds the window (inside the mod's window helper; on the title screen: ModTitleEvent). toggle: the new
        /// save screen (achieved ones turn on / off on a click); onChange after a click; subtitle: a line under the title
        /// (the cost of the choice...); page: the mod shown first (2.4.0: a page a mod).</summary>
        public static UICustom1 Create(bool toggle = false, Action onChange = null, Func<string> subtitle = null, int page = 0)
        {
            AchievementHelper.CheckAll();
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

        private static bool _toggle;
        private static Action _onChange;
        private static Func<string> _subtitle;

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
            // the pages: a button a mod ("name  achieved / all"), the chosen one framed
            var tabRow = toggle || subtitle != null ? 3 : 2;
            if (pages.Count > 1)
            {
                var bw = Math.Min(240f, (w - 10f * (pages.Count - 1)) / pages.Count);
                var x0 = ui.Columns[ui.MidCol] - (bw * pages.Count + 10f * (pages.Count - 1)) / 2f + bw / 2f;
                UIItemBase chosen = null;
                for (var i = 0; i < pages.Count; i++)
                {
                    var k = i;
                    var defs = all.Where(x => (x.ModId ?? string.Empty) == pages[k]).ToList();
                    var label = $"{PageName(pages[k], all)}  {defs.Count(x => AchievementHelper.IsUnlocked(x.Id))}/{defs.Count}";
                    var b = (UIItemButton)ui.AddButton(x0 + i * (bw + 10f), ui.Rows[tabRow], () => ShowPage(k), label).Size(bw, 34f).Align(TextAnchor.MiddleCenter);
                    if (k == Page) { chosen = b; b.Format(HEADER, 15, FontStyle.Bold); }
                    PageButtons[pages[k]] = b;
                }
                var glow = UIGlowHelper.Add(ui, bw, 34f);
                UIGlowHelper.Place(glow, chosen);
                ui.IsAutoUpdate = true;
                tabRow++;
            }
            var shown = pages.Count == 0 ? new List<AchievementDef>() : all.Where(x => (x.ModId ?? string.Empty) == pages[Page]).ToList();
            float top = ui.Rows[tabRow + 1], bottom = ui.Rows[ui.LastRow - 1], h = top - bottom;
            var scroll = ui.AddScroll(ui.MidCol, (top + bottom) / 2f, w, h, PANEL);
            if (shown.Count == 0)
            {
                scroll.Attach(ui.AddText(0f, 0f, GameTool.LS("libtxt999990090")).Format(GREY, 15, FontStyle.Italic), 0f, dy);
                return;
            }
            var inner = w - UIItemScroll.THUMB_W - 20f;
            const int COLS = 2;
            const float GAP = 10f;
            var cw = (inner - GAP * (COLS - 1)) / COLS;
            var lineH = dy * 0.62f;
            var ch = lineH * 5.2f;
            var y = 6f;
            foreach (var group in shown.GroupBy(x => x.Group))
            {
                var name = group.Key == AchievementHelper.GAME ? GameTool.LS("libtxt999990089") : group.Key;
                var hdr = ui.AddText(0f, 0f, $"{name} ({group.Count(x => AchievementHelper.IsUnlocked(x.Id))} / {group.Count()})").Format(HEADER, 15, FontStyle.Bold).Align(TextAnchor.MiddleLeft);
                scroll.Attach(hdr, -inner / 2f + hdr.Item.rectTransform.rect.width / 2f - UIItemScroll.THUMB_W / 2f, y + lineH / 2f);
                y += lineH * 1.2f;
                var i = 0;
                foreach (var d in group)
                {
                    var col = i % COLS;
                    if (col == 0 && i > 0) y += ch + GAP;
                    var cx = -inner / 2f + cw / 2f + col * (cw + GAP) - UIItemScroll.THUMB_W / 2f;
                    Card(ui, scroll, d, cx, y, cw, ch, lineH, toggle, () =>
                    {
                        onChange?.Invoke();
                        if (sub != null && subtitle != null) sub.Set((toggle ? GameTool.LS("libtxt999990088") : string.Empty) + "  " + subtitle());
                    });
                    i++;
                }
                y += ch + GAP * 2f;
            }
            scroll.ContentHeight = y;
            scroll.ScrollToTop();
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

        /// <summary>Turns an achievement on / off like a click on its card (tests).</summary>
        public static void Click(string id)
        {
            if (!AchievementHelper.IsUnlocked(id)) return;
            AchievementHelper.SetOff(id, !AchievementHelper.IsOff(id));
            if (Toggles.TryGetValue(id, out var t))
                t.Set(GameTool.LS(AchievementHelper.IsOff(id) ? "libtxt999990087" : "libtxt999990086"));
        }
    }
}
