using ModLib.Helper;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Object
{
    /// <summary>
    /// A rail beside a window (2.4.4): a dark panel just left of the parchment of a UITextInfoLong (UICustom1), in the look
    /// of the panels of the world map and of the battle (a title, a row an entry: its name and a line under it, white
    /// on a shade), the chosen row in gold; scrolled with the mouse wheel when it is longer than the window. A click on a
    /// row runs the action given with the entries; ForPages ties it to the pages of the window (a row a page, the row of
    /// the page shown chosen, also when the page changes by its Prev / Next buttons).
    /// A child of the canvas of the window: it closes with it, it is not an item of a page (it stays when the window
    /// clears its items: build it once, then SetItems / Select).
    /// </summary>
    public class UISideRail
    {
        /// <summary>An entry: its name, a line under it (null: none) and the color of that line (null: grey).</summary>
        public class Entry
        {
            public string Name { get; set; }
            public string Sub { get; set; }
            public Color? SubColor { get; set; }
            public Entry(string name, string sub = null, Color? subColor = null) { Name = name; Sub = sub; SubColor = subColor; }
        }

        /// <summary>A row of the rail.</summary>
        public class Row
        {
            public int Index { get; set; }
            public RectTransform Rect { get; set; }
            public Button Button { get; set; }
            public Image Back { get; set; }
            public Image Bar { get; set; }
            public Text Name { get; set; }
            public Text Sub { get; set; }
        }

        public const float WIDTH = 220f;
        public const float MIN_WIDTH = 120f;
        public const float TITLE_H = 32f;
        public const float ROW_H = 32f;
        public const float ROW_H_SUB = 46f;
        /// <summary>Space between the rail and the parchment (px).</summary>
        public const float GAP = 12f;
        /// <summary>The left edge of the parchment of UITextInfoLong: this share of the half width of its 16:9 box.</summary>
        public const float FRAME_RATE = 0.705f;
        /// <summary>The top of the rail: this share of the half height of the 16:9 box (level with the top of the parchment);
        /// its bottom at most as low.</summary>
        public const float TOP_RATE = 0.80f;

        public static readonly Color PANEL = new Color(0f, 0f, 0f, 0.55f);
        public static readonly Color CHOSEN = new Color(0.85f, 0.68f, 0.35f, 0.42f);
        public static readonly Color CHOSEN_BAR = new Color(0.98f, 0.80f, 0.40f, 1f);
        public static readonly Color NAME = new Color(1f, 0.96f, 0.86f);
        public static readonly Color NAME_CHOSEN = new Color(1f, 0.90f, 0.55f);
        public static readonly Color SUB = new Color(0.78f, 0.76f, 0.72f);

        public UICustomBase UI { get; private set; }
        public RectTransform Root { get; private set; }
        public RectTransform Viewport { get; private set; }
        public RectTransform Content { get; private set; }
        public ScrollRect Scroll { get; private set; }
        public Text TitleText { get; private set; }
        public List<Row> Rows { get; } = new List<Row>();
        /// <summary>The row chosen (-1: none).</summary>
        public int Selected { get; private set; } = -1;
        public float Width { get; private set; }
        /// <summary>The highest the rail may be (px).</summary>
        public float MaxHeight { get; private set; }

        private Action<int> _onClick;

        /// <summary>A rail beside the window, no entry yet (SetItems).</summary>
        public static UISideRail Attach(UICustomBase ui, string title, float width = WIDTH) => new UISideRail(ui, title, width);

        /// <summary>A rail of the pages of the window: a row a page (names: in the order of the pages), a click shows
        /// it; the row of the page shown follows the page (Prev / Next buttons, code).</summary>
        public static UISideRail ForPages(UICustomBase ui, string title, IList<string> names, float width = WIDTH)
        {
            var rail = Attach(ui, title, width);
            rail.SetItems(names.Select(n => new Entry(n)).ToList(), i =>
            {
                if (i >= 0 && i < ui.Pages.Count && i != ui.CurrentPageIndex) ui.Pages[i].Active();
            });
            ui.PageChanged += i => rail.Select(i);
            rail.Select(ui.CurrentPageIndex);
            return rail;
        }

        private UISideRail(UICustomBase ui, string title, float width)
        {
            UI = ui;
            var gridW = UIHelper.GetTextDialogGridWidth();
            var screenW = UIHelper.GetUIScreenWidth();
            // the parchment keeps the 16:9 box: its top and height from the box (the canvas is higher at 16:10)
            var screenH = UIHelper.GetUIBoxHeight();
            var frameLeft = -gridW / 2f * FRAME_RATE;
            // as wide as asked, narrower when the space left of the parchment is short (a narrow window)
            var room = frameLeft + screenW / 2f - 2f * GAP;
            Width = Mathf.Max(MIN_WIDTH, Mathf.Min(width, room));
            MaxHeight = screenH * TOP_RATE;

            var go = new GameObject("ModLib_SideRail");
            go.transform.SetParent(ui.UIBase.canvas.transform, false);
            var back = go.AddComponent<Image>();
            back.color = PANEL;
            back.raycastTarget = true;
            Root = back.rectTransform;
            Root.anchorMin = Root.anchorMax = new Vector2(0.5f, 0.5f);
            Root.pivot = new Vector2(1f, 1f);
            Root.anchoredPosition = new Vector2(frameLeft - GAP, screenH / 2f * TOP_RATE);
            Root.sizeDelta = new Vector2(Width, TITLE_H);

            TitleText = Label(Root, "ModLib_SideRailTitle", 15, FontStyle.Bold, TextAnchor.MiddleCenter);
            Place(TitleText.rectTransform, 0f, 0f, Width, TITLE_H);
            TitleText.text = Plain(title ?? string.Empty);

            // the rows under the title, clipped and scrolled
            var vp = new GameObject("ModLib_SideRailView");
            vp.transform.SetParent(Root, false);
            var vimg = vp.AddComponent<Image>();
            vimg.color = new Color(1f, 1f, 1f, 0.01f);   // catches the wheel
            vimg.raycastTarget = true;
            vp.AddComponent<RectMask2D>();
            Viewport = vimg.rectTransform;
            Place(Viewport, 0f, TITLE_H, Width, 0f);
            var content = new GameObject("ModLib_SideRailContent");
            Content = content.AddComponent<RectTransform>();
            Content.SetParent(Viewport, false);
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = new Vector2(1f, 1f);
            Content.pivot = new Vector2(0.5f, 1f);
            Content.anchoredPosition = Vector2.zero;
            Content.sizeDelta = new Vector2(0f, 0f);
            Scroll = vp.AddComponent<ScrollRect>();
            Scroll.content = Content;
            Scroll.viewport = Viewport;
            Scroll.horizontal = false;
            Scroll.vertical = true;
            Scroll.movementType = ScrollRect.MovementType.Clamped;
            Scroll.inertia = true;
            Scroll.scrollSensitivity = 40f;
        }

        /// <summary>The rail is still on the screen (its window open).</summary>
        public bool IsAlive
        {
            get
            {
                try { return Root != null && Root.gameObject != null; }
                catch { return false; }
            }
        }

        /// <summary>The entries (the rows made again); onClick gets the index of the row clicked. The rail as high as its
        /// rows, at most MaxHeight (then scrolled).</summary>
        public void SetItems(IList<Entry> entries, Action<int> onClick)
        {
            _onClick = onClick;
            foreach (var r in Rows)
            {
                try { if (r.Rect != null) UnityEngine.Object.Destroy(r.Rect.gameObject); } catch { }
            }
            Rows.Clear();
            var y = 2f;
            for (var i = 0; i < (entries?.Count ?? 0); i++)
            {
                var e = entries[i];
                var hasSub = !string.IsNullOrEmpty(e.Sub);
                var h = hasSub ? ROW_H_SUB : ROW_H;
                var k = i;
                var row = new Row { Index = i };
                var go = new GameObject("ModLib_SideRailRow" + i);
                go.transform.SetParent(Content, false);
                row.Back = go.AddComponent<Image>();
                row.Back.color = Color.white;
                row.Back.raycastTarget = true;
                row.Rect = row.Back.rectTransform;
                Place(row.Rect, 0f, y, Width, h);
                row.Button = go.AddComponent<Button>();
                row.Button.targetGraphic = row.Back;
                row.Button.onClick.AddListener(ActionHelper.TracedUnityAction(() => Click(k)));
                // the bar at the left of the chosen row
                var bar = new GameObject("ModLib_SideRailBar");
                bar.transform.SetParent(row.Rect, false);
                row.Bar = bar.AddComponent<Image>();
                row.Bar.color = CHOSEN_BAR;
                row.Bar.raycastTarget = false;
                Place(row.Bar.rectTransform, 0f, 3f, 4f, h - 6f);
                row.Name = Label(row.Rect, "ModLib_SideRailName", 14, FontStyle.Bold, TextAnchor.MiddleLeft);
                Place(row.Name.rectTransform, 12f, hasSub ? 3f : 0f, Width - 18f, hasSub ? 22f : h);
                row.Name.text = Fit(row.Name, Plain(e.Name ?? string.Empty), Width - 18f);
                if (hasSub)
                {
                    row.Sub = Label(row.Rect, "ModLib_SideRailSub", 12, FontStyle.Italic, TextAnchor.MiddleLeft);
                    Place(row.Sub.rectTransform, 12f, 24f, Width - 18f, 18f);
                    row.Sub.color = e.SubColor ?? SUB;
                    row.Sub.text = Fit(row.Sub, Plain(e.Sub), Width - 18f);
                }
                Rows.Add(row);
                y += h + 2f;
            }
            var contentH = y + 2f;
            Content.sizeDelta = new Vector2(0f, contentH);
            var viewH = Mathf.Min(contentH, MaxHeight - TITLE_H);
            Viewport.sizeDelta = new Vector2(Width, viewH);
            Root.sizeDelta = new Vector2(Width, TITLE_H + viewH);
            Scroll.verticalNormalizedPosition = 1f;
            var sel = Selected;
            Selected = -1;
            Select(sel);
        }

        /// <summary>Chooses a row (its tint; scrolled into view). No click action.</summary>
        public void Select(int index)
        {
            Selected = index >= 0 && index < Rows.Count ? index : -1;
            foreach (var r in Rows)
            {
                var on = r.Index == Selected;
                var cb = r.Button.colors;
                cb.normalColor = on ? CHOSEN : new Color(1f, 1f, 1f, 0f);
                cb.highlightedColor = on ? CHOSEN : new Color(1f, 1f, 1f, 0.14f);
                cb.pressedColor = new Color(1f, 1f, 1f, 0.24f);
                cb.selectedColor = cb.normalColor;
                cb.disabledColor = new Color(1f, 1f, 1f, 0f);
                r.Button.colors = cb;
                r.Back.color = Color.white;
                r.Bar.enabled = on;
                r.Name.color = on ? NAME_CHOSEN : NAME;
            }
            if (Selected >= 0) ScrollTo(Selected);
        }

        /// <summary>A click on a row (as the mouse; tests): chosen, then its action.</summary>
        public void Click(int index)
        {
            if (index < 0 || index >= Rows.Count) return;
            Select(index);
            _onClick?.Invoke(index);
        }

        /// <summary>Where the rows are scrolled (1: the top, 0: the bottom), to keep it when the rows are made again.</summary>
        public float ScrollPosition
        {
            get => Scroll != null ? Scroll.verticalNormalizedPosition : 1f;
            set { if (Scroll != null) Scroll.verticalNormalizedPosition = Mathf.Clamp01(value); }
        }

        /// <summary>The names of the rows (tests).</summary>
        public List<string> Names => Rows.Select(r => r.Name.text).ToList();

        /// <summary>Scrolls the least that shows the row whole.</summary>
        public void ScrollTo(int index)
        {
            if (index < 0 || index >= Rows.Count) return;
            var contentH = Content.sizeDelta.y;
            var viewH = Viewport.sizeDelta.y;
            if (contentH <= viewH + 0.5f) return;
            var rt = Rows[index].Rect;
            var top = -rt.anchoredPosition.y;
            var bottom = top + rt.sizeDelta.y;
            var scrolled = (1f - Scroll.verticalNormalizedPosition) * (contentH - viewH);
            if (top < scrolled) scrolled = top;
            else if (bottom > scrolled + viewH) scrolled = bottom - viewH;
            Scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(scrolled / (contentH - viewH));
        }

        /// <summary>Takes the rail off the window.</summary>
        public void Destroy()
        {
            try { if (Root != null) UnityEngine.Object.Destroy(Root.gameObject); } catch { }
            Rows.Clear();
        }

        private static readonly Regex ICON = new Regex(@"\[icon:[^\]]*\]\s*|<sprite[^>]*>\s*");

        /// <summary>The text without its icon tokens (a raw Text does not draw them).</summary>
        public static string Plain(string text) => ICON.Replace(text ?? string.Empty, string.Empty).Trim().TrimEnd(':', '：').Trim();

        /// <summary>The text cut with "…" to fit the width.</summary>
        private static string Fit(Text t, string text, float width)
        {
            t.text = text;
            if (t.preferredWidth <= width) return text;
            var s = text;
            while (s.Length > 1)
            {
                s = s.Substring(0, s.Length - 1);
                t.text = s.TrimEnd() + "…";
                if (t.preferredWidth <= width) break;
            }
            return t.text;
        }

        internal static void Place(RectTransform rt, float left, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(left, -top);
        }

        internal static Text Label(Transform parent, string name, int size, FontStyle style, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = UISampleHelper.TextSample?.font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = NAME;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1f, -1f);
            return t;
        }
    }
}
