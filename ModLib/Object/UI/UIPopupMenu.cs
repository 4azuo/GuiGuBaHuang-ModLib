using ModLib.Helper;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Object
{
    /// <summary>
    /// A popup menu (2.4.8): a panel in a MenuStyle (ModLib: dark, gold border, as UISideRail; Game: the light frames of the
    /// game's dropdowns), above every window, opened
    /// where the player clicked (Show) or right under a component (ShowBelow: a dropdown, UIItemSelect), moved inside the
    /// screen; an optional title, then a row an item: an icon, a text, a line under it, the row lit under the mouse, the
    /// chosen item in gold; scrolled with the mouse wheel when it is higher than the screen. A click on an item closes the
    /// menu, then runs its action; a click outside it, a right click or Escape closes it (onClosed: whatever closed it).
    /// One menu at a time (a new one closes the former). Not a game UI: its own canvas, kept until it closes or the scene
    /// changes.
    /// <code>
    /// UIPopupMenu.Show(new[]
    /// {
    ///     new UIPopupMenu.Item("Check genuine mod", () => ..., UIIconHelper.Get(UIIconHelper.Icon.Ok)),
    ///     UIPopupMenu.Item.Separator(),
    ///     new UIPopupMenu.Item("Open save data folder", () => ..., UIIconHelper.Get(UIIconHelper.Icon.Folder)) { Hint = "mod/abc" },
    /// }, "Taoist 6.6.4");
    /// </code>
    /// </summary>
    public class UIPopupMenu
    {
        /// <summary>An item of the menu.</summary>
        public class Item
        {
            public string Text { get; set; }
            /// <summary>A line under the text (null: none).</summary>
            public string Hint { get; set; }
            public Sprite Icon { get; set; }
            public Action Act { get; set; }
            /// <summary>false: grey, no click.</summary>
            public bool Enabled { get; set; } = true;
            /// <summary>The item chosen (a dropdown: its value): gold, a bar on its left, scrolled into view.</summary>
            public bool Selected { get; set; }
            /// <summary>The color of the text (null: the default).</summary>
            public Color? TextColor { get; set; }
            /// <summary>A line between two groups of items (no text, no click).</summary>
            public bool IsSeparator { get; set; }

            public Item() { }
            public Item(string text, Action act, Sprite icon = null) { Text = text; Act = act; Icon = icon; }

            public static Item Separator() => new Item { IsSeparator = true, Enabled = false };
        }

        /// <summary>A row of the menu (only Item for a separator).</summary>
        public class Row
        {
            public Item Item { get; set; }
            public RectTransform Rect { get; set; }
            public Button Button { get; set; }
            public Text Label { get; set; }
            /// <summary>Top of the row in the list (canvas units).</summary>
            public float Top { get; set; }
            public float Height { get; set; }
        }

        //sizes in the units of the canvas (pixels of a 1080 high screen)
        public const float MIN_WIDTH = 160f, MAX_WIDTH = 520f;
        public const float ROW_H = 34f, ROW_H_HINT = 50f, TITLE_H = 34f, SEP_H = 9f, PAD = 5f;
        public const float ICON = 22f, ICON_LEFT = 12f, TEXT_LEFT_ICON = 44f, TEXT_LEFT = 14f, TEXT_RIGHT = 16f;
        /// <summary>The game's rows (MenuStyle.Game): this share of the spacing of the game's list between them; the list this much (canvas units) into the bottom edge of its component.</summary>
        public const float GAME_SPACING_SHARE = 0.35f, GAME_OVERLAP = 2f;
        /// <summary>The highest a menu may be: this share of the screen (then scrolled).</summary>
        public const float MAX_HEIGHT_SHARE = 0.7f;
        /// <summary>The canvas, above the windows of the game (the overlay of the signed mods is above it).</summary>
        public const int SORTING_ORDER = 31000;
        /// <summary>The height of the screen the sizes are for.</summary>
        public const float REF_HEIGHT = 1080f;

        public static Color PANEL => new Color(0.07f, 0.06f, 0.05f, 0.95f);
        public static Color BORDER => new Color(0.85f, 0.68f, 0.35f, 0.75f);
        public static Color TITLE => new Color(0.98f, 0.82f, 0.45f);
        public static Color TEXT => new Color(1f, 0.96f, 0.88f);
        public static Color HINT => new Color(0.72f, 0.70f, 0.66f);
        public static Color DISABLED => new Color(0.5f, 0.48f, 0.45f);
        public static Color HOVER => new Color(0.85f, 0.68f, 0.35f, 0.30f);
        public static Color PRESSED => new Color(0.85f, 0.68f, 0.35f, 0.45f);
        public static Color CHOSEN => new Color(0.85f, 0.68f, 0.35f, 0.20f);
        public static Color CHOSEN_BAR => new Color(0.98f, 0.80f, 0.40f, 1f);
        public static Color LINE => new Color(0.85f, 0.68f, 0.35f, 0.35f);

        /// <summary>
        /// The look of a menu: its panel, border, texts, rows. Two made ones: ModLib (dark panel, gold border, the default of
        /// Show) and Game (the light frames of the game's dropdowns: the default of UIItemSelect); a mod may make its own.
        /// </summary>
        public class MenuStyle
        {
            public Color Panel, Title, Text, Hint, Disabled, Hover, Pressed, Chosen, ChosenBar, ChosenText, Line;
            /// <summary>The border of the panel (null: none).</summary>
            public Color? Border;
            /// <summary>A dark outline under the texts (on a dark panel).</summary>
            public bool TextOutline = true;
            /// <summary>The font of the texts (null: the game's text sample).</summary>
            public Font Font;
            public int FontSize = 15, HintSize = 12, TitleSize = 15;
            /// <summary>The height of a row without hint (0: ROW_H).</summary>
            public float RowHeight;
            /// <summary>
            /// ShowBelow: the rows as high as the component and the font sizes given in its units (its canvas may be scaled
            /// otherwise than the menu): a dropdown in the size of its toggle.
            /// </summary>
            public bool FitAnchor;
            /// <summary>The panel drawn as this image of the game (its sprite, slicing, color; null: the flat Panel color).</summary>
            public Image PanelSample;
            /// <summary>
            /// A row of the game copied for each item (null: the rows of ModLib): its own frame, text, highlight; the game's
            /// scripts and click handlers taken off, its toggle mark shown on the chosen item.
            /// </summary>
            public GameObject RowSample;
            /// <summary>Space above the first row and under the last one.</summary>
            public float Padding = PAD;
            /// <summary>Space between two rows.</summary>
            public float RowSpacing;
            /// <summary>The scale of the panel (ShowBelow of a style with RowSample: the rows of the game as high as the component).</summary>
            public float Zoom = 1f;

            /// <summary>The dark panel of ModLib (as UISideRail), gold border, light texts.</summary>
            public static MenuStyle ModLib() => new MenuStyle
            {
                Panel = PANEL, Border = BORDER, Title = TITLE, Text = TEXT, Hint = HINT, Disabled = DISABLED, Hover = HOVER, Pressed = PRESSED,
                Chosen = CHOSEN, ChosenBar = CHOSEN_BAR, ChosenText = TITLE, Line = LINE, TextOutline = true,
            };

            /// <summary>
            /// The game's dropdowns: the list and the rows of the language dropdown of the game settings (UISampleHelper
            /// SelectListSample / SelectItemSample: its sprites, its texts, its highlight). Without them, a paper panel, a
            /// dark border, black texts without outline, the chosen item in the red of the game's titles; font / fontSize:
            /// those of the component it opens under (fitAnchor: its units, the rows as high as it).
            /// </summary>
            public static MenuStyle Game(Font font = null, int fontSize = 14, bool fitAnchor = true)
            {
                var style = GameFlat(font, fontSize, fitAnchor);
                try
                {
                    //the game's list is a grid of its rows, no panel: the rows copied, their spacing, no panel drawn
                    var list = UISampleHelper.SelectListSample;
                    var row = UISampleHelper.SelectItemSample;
                    if (row != null && row.GetComponentInChildren<Text>(true) != null)
                    {
                        style.RowSample = row;
                        var h = 0f;
                        var rt = row.GetComponent<RectTransform>();
                        if (rt != null) h = rt.rect.height;
                        for (var i = 0; i < row.transform.childCount; i++)
                        {
                            var c = row.transform.GetChild(i).GetComponent<RectTransform>();
                            if (c != null) h = Math.Max(h, c.rect.height);
                        }
                        if (h > 4f) style.RowHeight = h;
                        var grid = list?.GetComponent<GridLayoutGroup>();
                        //closer than in the game's settings: a dropdown, not a page of buttons
                        if (grid != null) style.RowSpacing = Math.Max(0f, grid.spacing.y * GAME_SPACING_SHARE);
                        style.PanelSample = list?.GetComponent<Image>();
                        if (style.PanelSample != null && style.PanelSample.sprite == null) style.PanelSample = null;
                        if (style.PanelSample == null) style.Panel = new Color(0f, 0f, 0f, 0f);
                        style.Border = null;
                        style.Padding = 0f;
                        style.FitAnchor = false;
                    }
                }
                catch (Exception ex) { DebugHelper.WriteLine($"UIPopupMenu game style: {ex.Message}"); }
                return style;
            }

            /// <summary>The look of the game's dropdowns in flat colors (no sample of the game).</summary>
            public static MenuStyle GameFlat(Font font = null, int fontSize = 14, bool fitAnchor = true) => new MenuStyle
            {
                Panel = new Color(0.90f, 0.88f, 0.84f, 0.98f),
                Border = new Color(0.22f, 0.19f, 0.15f, 0.95f),
                Title = new Color(0.45f, 0.12f, 0.08f),
                Text = new Color(0.10f, 0.09f, 0.08f),
                Hint = new Color(0.38f, 0.36f, 0.33f),
                Disabled = new Color(0.55f, 0.53f, 0.50f),
                Hover = new Color(0.55f, 0.42f, 0.25f, 0.20f),
                Pressed = new Color(0.55f, 0.42f, 0.25f, 0.32f),
                Chosen = new Color(0.90f, 0.66f, 0.18f, 0.22f),
                ChosenBar = new Color(0.45f, 0.12f, 0.08f, 1f),
                ChosenText = new Color(0.45f, 0.12f, 0.08f),
                Line = new Color(0.30f, 0.26f, 0.20f, 0.35f),
                TextOutline = false,
                Font = font,
                FontSize = fontSize,
                HintSize = Math.Max(10, fontSize - 2),
                TitleSize = fontSize,
                RowHeight = 28f,
                FitAnchor = fitAnchor,
            };
        }

        /// <summary>The look of this menu.</summary>
        public MenuStyle Style { get; private set; }

        /// <summary>The menu open (null: none).</summary>
        public static UIPopupMenu Current { get; private set; }

        public GameObject Root { get; private set; }
        public RectTransform Panel { get; private set; }
        public RectTransform Viewport { get; private set; }
        public RectTransform Content { get; private set; }
        public ScrollRect Scroll { get; private set; }
        public List<Row> Rows { get; } = new List<Row>();
        public float Width { get; private set; }
        public float Height { get; private set; }
        /// <summary>The list is higher than the menu (scrolled).</summary>
        public bool Scrolled { get; private set; }

        private Action _onClosed;
        /// <summary>The component the menu opened under (ShowBelow): the menu closes when it is gone or hidden (its window closed).</summary>
        private RectTransform _anchor;

        /// <summary>
        /// Opens a menu with its top left corner at a point of the screen (pixels from the bottom left; default: the mouse),
        /// moved inside the screen (to the left of it, above it, when there is no room). width: 0 = as wide as its texts.
        /// onClosed: the menu closed (an item clicked: before its action; a click outside, Escape...).
        /// </summary>
        public static UIPopupMenu Show(IList<Item> items, string title = null, Vector2? screenPoint = null, float width = 0f, Action onClosed = null, MenuStyle style = null)
        {
            var p = screenPoint ?? (Vector2)Input.mousePosition;
            var k = Scale;
            return Open(items, title, width, 0f, onClosed, style, p.x / k + 2f, p.y / k - 2f, p.x / k - 2f, p.y / k + 2f);
        }

        /// <summary>
        /// Opens a menu right under a component (a dropdown), its left edge on the left edge of the component and at least as
        /// wide; above the component when there is no room under it, its right edge on the right edge of the component when
        /// there is no room on the right.
        /// </summary>
        public static UIPopupMenu ShowBelow(RectTransform anchor, IList<Item> items, string title = null, Action onClosed = null, float width = 0f, MenuStyle style = null)
        {
            if (anchor == null) return Show(items, title, null, width, onClosed, style);
            var canvas = anchor.GetComponentInParent<Canvas>();
            var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var r = anchor.rect;
            var min = RectTransformUtility.WorldToScreenPoint(cam, anchor.TransformPoint(new Vector3(r.xMin, r.yMin, 0f)));
            var max = RectTransformUtility.WorldToScreenPoint(cam, anchor.TransformPoint(new Vector3(r.xMax, r.yMax, 0f)));
            var k = Scale;
            var anchorW = (max.x - min.x) / k;
            if (style != null && style.RowSample != null && style.RowHeight > 1f && max.y - min.y > 1f)
            {
                //the game's rows as high as the component, the list as wide, right under it (no gap)
                style.Zoom = (max.y - min.y) / k / style.RowHeight;
                //the frames of the game's rows have a clear edge: the list a little into the bottom edge of the component
                var m = Open(items, title, width, anchorW / style.Zoom, onClosed, style, min.x / k, min.y / k + GAME_OVERLAP, max.x / k, max.y / k - GAME_OVERLAP);
                if (m != null) m._anchor = anchor;
                return m;
            }
            if (style != null && style.FitAnchor && r.height > 1f)
            {
                //the units of the component -> the units of the menu
                var anchorH = (max.y - min.y) / k;
                var ratio = anchorH / r.height;
                style.RowHeight = Math.Max(22f, anchorH + 2f);
                style.FontSize = Math.Max(11, (int)Math.Round(style.FontSize * ratio));
                style.HintSize = Math.Max(10, (int)Math.Round(style.HintSize * ratio));
                style.TitleSize = Math.Max(11, (int)Math.Round(style.TitleSize * ratio));
                style.FitAnchor = false;
            }
            var menu = Open(items, title, width, anchorW, onClosed, style, min.x / k, min.y / k - 1f, max.x / k, max.y / k + 1f);
            if (menu != null) menu._anchor = anchor;
            return menu;
        }

        private static UIPopupMenu Open(IList<Item> items, string title, float width, float minWidth, Action onClosed, MenuStyle style,
            float left, float top, float flipRight, float flipBottom)
        {
            CloseCurrent();
            var menu = new UIPopupMenu { _onClosed = onClosed, Style = style ?? MenuStyle.ModLib() };
            try
            {
                menu.Build(items ?? new Item[0], title, width, minWidth, left, top, flipRight, flipBottom);
                Current = menu;
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"UIPopupMenu: {ex}");
                menu.Close();
                return null;
            }
            return menu;
        }

        /// <summary>Closes the menu open (if any).</summary>
        public static void CloseCurrent() => Current?.Close();

        private static int _frame = -1;

        /// <summary>
        /// Every frame (ModMaster.OnMonoUpdate): a right click or Escape closes the menu (a left click outside it is caught
        /// by its blocker); a menu whose scene is gone is closed.
        /// </summary>
        public static void Update()
        {
            var m = Current;
            if (m == null || _frame == Time.frameCount) return;
            _frame = Time.frameCount;
            if (!m.IsAlive || !m.AnchorShown) { m.Close(); return; }
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) m.Close();
        }

        /// <summary>The menu is on the screen.</summary>
        public bool IsAlive
        {
            get
            {
                try { return Root != null && Root.gameObject != null; }
                catch { return false; }
            }
        }

        /// <summary>The component of a dropdown is still on the screen (true: no component).</summary>
        private bool AnchorShown
        {
            get
            {
                if (ReferenceEquals(_anchor, null)) return true;
                try { return _anchor.gameObject != null && _anchor.gameObject.activeInHierarchy; }
                catch { return false; }
            }
        }

        /// <summary>Closes the menu (no action); onClosed once.</summary>
        public void Close()
        {
            try { if (Root != null) UnityEngine.Object.Destroy(Root); } catch { }
            Root = null;
            if (Current == this) Current = null;
            var closed = _onClosed;
            _onClosed = null;
            try { closed?.Invoke(); }
            catch (Exception ex) { DebugHelper.WriteLine($"UIPopupMenu closed: {ex}"); }
        }

        /// <summary>A click on an item (as the mouse; tests): the menu closed, then its action.</summary>
        public void Click(int index)
        {
            if (index < 0 || index >= Rows.Count) return;
            var item = Rows[index]?.Item;
            if (item == null || item.IsSeparator || !item.Enabled) return;
            Close();
            try { item.Act?.Invoke(); }
            catch (Exception ex) { DebugHelper.WriteLine($"UIPopupMenu {item.Text}: {ex}"); }
        }

        /// <summary>The texts of the items (separators: null; tests).</summary>
        public List<string> Texts => Rows.Select(r => r?.Item?.IsSeparator == true ? null : r?.Item?.Text).ToList();

        /// <summary>The scale of the canvas: the sizes are for a REF_HEIGHT screen.</summary>
        public static float Scale => Math.Max(0.5f, Screen.height / REF_HEIGHT);

        /// <summary>
        /// The top left corner of a menu w x h (canvas units, from the bottom left of a screen screenW x screenH), wanted at
        /// (left, top) (pure): when there is no room on the right, its right edge at flipRight; when there is no room under,
        /// its bottom at flipBottom; always inside the screen.
        /// </summary>
        public static (float x, float y) Place(float left, float top, float w, float h, float screenW, float screenH, float flipRight, float flipBottom, float margin = 4f)
        {
            var x = left;
            if (x + w > screenW - margin) x = flipRight - w;
            x = Math.Max(margin, Math.Min(x, Math.Max(margin, screenW - w - margin)));
            var y = top;
            if (y - h < margin) y = flipBottom + h;
            y = Math.Max(Math.Min(screenH - margin, h + margin), Math.Min(y, screenH - margin));
            return (x, y);
        }

        private void Build(IList<Item> items, string title, float width, float minWidth, float left, float top, float flipRight, float flipBottom)
        {
            var k = Scale;
            float screenW = Screen.width / k, screenH = Screen.height / k;
            Root = new GameObject("ModLib_PopupMenu");
            var canvas = Root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = SORTING_ORDER;
            var scaler = Root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = k;
            Root.AddComponent<GraphicRaycaster>();

            //the blocker: the whole screen, a click on it closes the menu
            var block = new GameObject("ModLib_PopupMenuBlocker");
            block.transform.SetParent(Root.transform, false);
            var blockImg = block.AddComponent<Image>();
            blockImg.color = new Color(0f, 0f, 0f, 0.001f);
            blockImg.raycastTarget = true;
            var brt = blockImg.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = brt.offsetMax = Vector2.zero;
            var blockBtn = block.AddComponent<Button>();
            blockBtn.transition = Selectable.Transition.None;
            blockBtn.onClick.AddListener(ActionHelper.TracedUnityAction(Close));

            //the panel and its border
            var panel = new GameObject("ModLib_PopupMenuPanel");
            panel.transform.SetParent(Root.transform, false);
            var back = panel.AddComponent<Image>();
            back.color = Style.Panel;
            var ps = Style.PanelSample;
            if (ps != null)
            {
                back.sprite = ps.sprite;
                back.type = ps.type;
                back.fillCenter = ps.fillCenter;
                back.color = ps.color;
            }
            back.raycastTarget = true;
            if (Style.Border.HasValue)
            {
                var border = panel.AddComponent<Outline>();
                border.effectColor = Style.Border.Value;
                border.effectDistance = new Vector2(1.5f, -1.5f);
            }
            Panel = back.rectTransform;
            Panel.anchorMin = Panel.anchorMax = Vector2.zero;
            Panel.pivot = new Vector2(0f, 1f);

            //the title (not scrolled)
            var labels = new List<(Text text, float left)>();
            Text titleText = null;
            var titleH = 0f;
            if (!string.IsNullOrEmpty(title))
            {
                titleText = Label(Panel, "ModLib_PopupMenuTitle", Style.TitleSize, FontStyle.Bold, TextAnchor.MiddleLeft, Style.Title);
                titleText.text = title;
                labels.Add((titleText, TEXT_LEFT));
                titleH = TITLE_H;
            }

            //the list: a viewport (clipped, scrolled) and its content
            var vp = new GameObject("ModLib_PopupMenuView");
            vp.transform.SetParent(Panel, false);
            var vimg = vp.AddComponent<Image>();
            vimg.color = new Color(1f, 1f, 1f, 0.01f);   // catches the wheel
            vimg.raycastTarget = true;
            Viewport = vimg.rectTransform;
            var content = new GameObject("ModLib_PopupMenuContent");
            Content = content.AddComponent<RectTransform>();
            Content.SetParent(Viewport, false);
            SetRect(Content, 0f, 0f, 0f, 0f);

            var hasIcon = items.Any(x => x != null && x.Icon != null && !x.IsSeparator);
            var textLeft = hasIcon ? TEXT_LEFT_ICON : TEXT_LEFT;
            var y = Style.Padding;
            foreach (var item in items)
            {
                if (item == null) continue;
                if (item.IsSeparator)
                {
                    Rows.Add(new Row { Item = item, Top = y, Height = SEP_H });
                    y += SEP_H;
                    continue;
                }
                var h = string.IsNullOrEmpty(item.Hint) || Style.RowSample != null ? (Style.RowHeight > 0f ? Style.RowHeight : ROW_H) : ROW_H_HINT;
                var row = Style.RowSample != null ? MakeGameRow(item, Rows.Count, labels) : MakeRow(item, Rows.Count, textLeft, labels);
                row.Top = y;
                row.Height = h;
                Rows.Add(row);
                y += h + Style.RowSpacing;
            }
            if (Rows.Count > 0) y -= Style.RowSpacing;
            var listH = y + Style.Padding;

            //the size: the widest text (measured), at least minWidth; at most MAX_HEIGHT_SHARE of the screen high
            var measured = labels.Count == 0 ? 0f : labels.Max(l => l.text.preferredWidth + l.left) + TEXT_RIGHT;
            var zoom = Style.Zoom > 0f ? Style.Zoom : 1f;
            Width = width > 0f ? width : Style.RowSample != null ? Math.Max(measured, minWidth)
                : Mathf.Clamp(Math.Max(measured, minWidth), MIN_WIDTH, Math.Max(MAX_WIDTH, minWidth));
            var viewH = Math.Min(listH, screenH * MAX_HEIGHT_SHARE / zoom - titleH);
            Scrolled = viewH < listH;
            Height = titleH + viewH;
            Panel.sizeDelta = new Vector2(Width, Height);
            Panel.localScale = new Vector3(zoom, zoom, 1f);
            SetRect(Viewport, 0f, titleH, Width, viewH);
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = new Vector2(1f, 1f);
            Content.pivot = new Vector2(0.5f, 1f);
            Content.anchoredPosition = Vector2.zero;
            Content.sizeDelta = new Vector2(0f, listH);

            if (titleText != null)
            {
                SetRect(titleText.rectTransform, TEXT_LEFT, 2f, Width - TEXT_LEFT - TEXT_RIGHT, TITLE_H - 4f);
                Line(Panel, PAD, TITLE_H - 2f, Width - 2f * PAD);
            }
            var rowW = Width - 4f;
            foreach (var row in Rows)
            {
                if (row.Item.IsSeparator) { Line(Content, PAD, row.Top + SEP_H / 2f - 0.5f, Width - 2f * PAD); continue; }
                if (Style.RowSample != null) { SetRect(row.Rect, Style.Padding, row.Top, Width - 2f * Style.Padding, row.Height); continue; }
                SetRect(row.Rect, 2f, row.Top, rowW, row.Height);
                LayoutRow(row, rowW, textLeft);
            }

            if (Scrolled)
            {
                //clipped only when scrolled (the frames of the game's rows stick out of them a little)
                vp.AddComponent<RectMask2D>();
                Scroll = vp.AddComponent<ScrollRect>();
                Scroll.content = Content;
                Scroll.viewport = Viewport;
                Scroll.horizontal = false;
                Scroll.vertical = true;
                Scroll.movementType = ScrollRect.MovementType.Clamped;
                Scroll.inertia = true;
                Scroll.scrollSensitivity = 40f;
                //the chosen item in view (in the middle when it can)
                var chosen = Rows.FirstOrDefault(r => r.Item.Selected);
                if (chosen != null)
                {
                    var scroll = Mathf.Clamp(chosen.Top + chosen.Height / 2f - viewH / 2f, 0f, listH - viewH);
                    Scroll.verticalNormalizedPosition = 1f - scroll / (listH - viewH);
                }
                else Scroll.verticalNormalizedPosition = 1f;
            }

            var corner = Place(left, top, Width * zoom, Height * zoom, screenW, screenH, flipRight, flipBottom);
            Panel.anchoredPosition = new Vector2(corner.x, corner.y);
        }

        private Row MakeRow(Item item, int index, float textLeft, List<(Text, float)> labels)
        {
            var row = new Row { Item = item };
            var go = new GameObject("ModLib_PopupMenuItem" + index);
            go.transform.SetParent(Content, false);
            var img = go.AddComponent<Image>();
            img.color = Color.white;
            img.raycastTarget = true;
            row.Rect = img.rectTransform;
            row.Button = go.AddComponent<Button>();
            row.Button.targetGraphic = img;
            var cb = row.Button.colors;
            cb.normalColor = item.Selected ? Style.Chosen : new Color(1f, 1f, 1f, 0f);
            cb.highlightedColor = Style.Hover;
            cb.pressedColor = Style.Pressed;
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(1f, 1f, 1f, 0f);
            cb.fadeDuration = 0.06f;
            row.Button.colors = cb;
            row.Button.interactable = item.Enabled;
            var i = index;
            row.Button.onClick.AddListener(ActionHelper.TracedUnityAction(() => Click(i)));
            if (item.Selected)
            {
                var bar = new GameObject("ModLib_PopupMenuBar");
                bar.transform.SetParent(row.Rect, false);
                var barImg = bar.AddComponent<Image>();
                barImg.color = Style.ChosenBar;
                barImg.raycastTarget = false;
            }
            if (item.Icon != null)
            {
                var ic = new GameObject("ModLib_PopupMenuIcon");
                ic.transform.SetParent(row.Rect, false);
                var icon = ic.AddComponent<Image>();
                icon.sprite = item.Icon;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                if (!item.Enabled) icon.color = new Color(1f, 1f, 1f, 0.4f);
            }
            var color = !item.Enabled ? Style.Disabled : item.TextColor ?? (item.Selected ? Style.ChosenText : Style.Text);
            row.Label = Label(row.Rect, "ModLib_PopupMenuText", Style.FontSize, item.Selected ? FontStyle.Bold : FontStyle.Normal, TextAnchor.MiddleLeft, color);
            row.Label.text = item.Text ?? string.Empty;
            labels.Add((row.Label, textLeft));
            if (!string.IsNullOrEmpty(item.Hint))
            {
                var hint = Label(row.Rect, "ModLib_PopupMenuHint", Style.HintSize, FontStyle.Italic, TextAnchor.MiddleLeft, item.Enabled ? Style.Hint : Style.Disabled);
                hint.text = item.Hint;
                labels.Add((hint, textLeft));
            }
            return row;
        }

        /// <summary>
        /// A row copied from the game's row (MenuStyle.RowSample): its toggle and buttons taken off (their clicks would run
        /// the game's settings), the mark of the toggle shown on the chosen item, the game's scripts taken off (they set
        /// their texts again), a button of ModLib on it (the highlight of the game's frame).
        /// </summary>
        private Row MakeGameRow(Item item, int index, List<(Text, float)> labels)
        {
            var row = new Row { Item = item };
            var go = UnityEngine.Object.Instantiate(Style.RowSample, Content, false);
            go.name = "ModLib_PopupMenuItem" + index;
            Graphic mark = null, target = null;
            foreach (var tg in go.GetComponentsInChildren<Toggle>(true))
            {
                mark = mark ?? tg.graphic;
                target = target ?? tg.targetGraphic;
                UnityEngine.Object.DestroyImmediate(tg);
            }
            foreach (var b in go.GetComponentsInChildren<Button>(true))
            {
                target = target ?? b.targetGraphic;
                UnityEngine.Object.DestroyImmediate(b);
            }
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var ns = c.GetIl2CppType().Namespace ?? string.Empty;
                var name = c.GetIl2CppType().Name;
                if (name == "EventTrigger" || !(ns.StartsWith("UnityEngine") || ns.StartsWith("TMPro"))) UnityEngine.Object.DestroyImmediate(c);
            }
            go.SetActive(true);
            row.Rect = go.GetComponent<RectTransform>();
            //the frame fills the row (the game's grid sized it; a wider frame was cut by the list: no side borders): its direct
            //children stretched on it, their own children keeping how much they stick out of their parent
            for (var c = 0; c < go.transform.childCount; c++)
            {
                var child = go.transform.GetChild(c).GetComponent<RectTransform>();
                if (child == null) continue;
                StretchKeepMargin(child, null);
            }
            foreach (var gr in go.GetComponentsInChildren<Graphic>(true)) gr.raycastTarget = false;
            if (target == null) target = go.GetComponent<Image>();
            if (mark != null) mark.enabled = item.Selected;
            if (target == null)
            {
                var img = go.AddComponent<Image>();
                img.color = new Color(1f, 1f, 1f, 0f);
                target = img;
            }
            target.raycastTarget = true;
            row.Button = go.AddComponent<Button>();
            row.Button.targetGraphic = target;
            var cb = row.Button.colors;
            var hidden = target.color.a < 0.05f;
            if (hidden)
            {
                //an invisible frame: the hover drawn by its color
                target.color = Color.white;
                cb.normalColor = item.Selected && mark == null ? Style.Chosen : new Color(1f, 1f, 1f, 0f);
                cb.highlightedColor = Style.Hover;
                cb.pressedColor = Style.Pressed;
            }
            else
            {
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1f, 0.92f, 0.72f, 1f);
                cb.pressedColor = new Color(0.85f, 0.76f, 0.58f, 1f);
            }
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(1f, 1f, 1f, 0.5f);
            cb.fadeDuration = 0.06f;
            row.Button.colors = cb;
            row.Button.interactable = item.Enabled;
            var i = index;
            row.Button.onClick.AddListener(ActionHelper.TracedUnityAction(() => Click(i)));
            row.Label = go.GetComponentInChildren<Text>(true);
            if (row.Label != null)
            {
                row.Label.text = item.Text ?? string.Empty;
                if (item.Selected) { row.Label.fontStyle = FontStyle.Bold; row.Label.color = Style.ChosenText; }
                if (!item.Enabled) row.Label.color = Style.Disabled;
                if (item.TextColor.HasValue) row.Label.color = item.TextColor.Value;
                labels.Add((row.Label, 2f * TEXT_LEFT));
            }
            return row;
        }

        /// <summary>
        /// A child stretched on its parent: margin null = exactly on it; else its children too, each keeping how much it
        /// sticks out of its parent (centered children only; the others are left as they are).
        /// </summary>
        private static void StretchKeepMargin(RectTransform rt, Vector2? margin)
        {
            var size = rt.rect.size;
            var kids = new List<(RectTransform t, Vector2 diff)>();
            for (var i = 0; i < rt.childCount; i++)
            {
                var k = rt.GetChild(i).GetComponent<RectTransform>();
                if (k == null || k.anchorMin != k.anchorMax || k.anchoredPosition.sqrMagnitude > 4f) continue;
                kids.Add((k, (k.rect.size - size) / 2f));
            }
            var m = margin ?? Vector2.zero;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = -m;
            rt.offsetMax = m;
            foreach (var (k, diff) in kids) StretchKeepMargin(k, diff);
        }

        private static void LayoutRow(Row row, float w, float textLeft)
        {
            var h = row.Height;
            var hasHint = !string.IsNullOrEmpty(row.Item.Hint);
            foreach (var t in row.Rect.GetComponentsInChildren<RectTransform>())
            {
                if (t == row.Rect) continue;
                switch (t.gameObject.name)
                {
                    case "ModLib_PopupMenuBar": SetRect(t, 0f, 4f, 3f, h - 8f); break;
                    case "ModLib_PopupMenuIcon": SetRect(t, ICON_LEFT, (h - ICON) / 2f, ICON, ICON); break;
                    case "ModLib_PopupMenuText": SetRect(t, textLeft, hasHint ? 5f : 0f, w - textLeft - TEXT_RIGHT, hasHint ? 24f : h); break;
                    case "ModLib_PopupMenuHint": SetRect(t, textLeft, 27f, w - textLeft - TEXT_RIGHT, 18f); break;
                }
            }
        }

        private void Line(RectTransform parent, float left, float top, float width)
        {
            var go = new GameObject("ModLib_PopupMenuLine");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = Style.Line;
            img.raycastTarget = false;
            SetRect(img.rectTransform, left, top, width, 1f);
        }

        /// <summary>A child by its top left corner in its parent (top down).</summary>
        private static void SetRect(RectTransform rt, float left, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(left, -top);
        }

        private Text Label(Transform parent, string name, int size, FontStyle style, TextAnchor align, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = Style.Font ?? UISampleHelper.TextSample?.font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            if (Style.TextOutline)
            {
                var o = go.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.85f);
                o.effectDistance = new Vector2(1f, -1f);
            }
            return t;
        }
    }
}
