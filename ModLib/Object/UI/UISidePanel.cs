using ModLib.Helper;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Object
{
    /// <summary>
    /// A panel of facts beside a window of the game (2.4.16): a dark panel as high as the frame of the window, just right
    /// (or left) of it, in the look of UISideRail: a title, then sections (a gold header), rows "label   value" and notes
    /// (a grey text wrapped to the width); scrolled with the mouse wheel when it is longer than the frame.
    /// For the windows whose frame is drawn in a picture (no RectTransform of its own): the frame is given as a part of a
    /// host RectTransform (normalized: 0..1 of its rect, e.g. the picture of the background). A child of the host: it
    /// closes with the window; Show(false) hides it (another tab of the window).
    /// </summary>
    public class UISidePanel
    {
        /// <summary>A line of the panel: a section header, a row (label, value) or a note.</summary>
        public class Line
        {
            public enum Kind { Section, Row, Note }
            public Kind Type { get; set; }
            public string Label { get; set; }
            public string Value { get; set; }
            /// <summary>The color of the value (a row) or of the text (a note); null: the default.</summary>
            public Color? Color { get; set; }

            public static Line Section(string title) => new Line { Type = Kind.Section, Label = title };
            public static Line Row(string label, string value, Color? color = null) => new Line { Type = Kind.Row, Label = label, Value = value, Color = color };
            public static Line Note(string text, Color? color = null) => new Line { Type = Kind.Note, Label = text, Color = color };
        }

        public enum Side { Right, Left }

        public const float WIDTH = 260f;
        public const float MIN_WIDTH = 140f;
        public const float TITLE_H = 36f;
        public const float SECTION_H = 32f;
        public const float ROW_H = 26f;
        public const float PAD = 12f;
        /// <summary>Space between the panel and the frame (units of the host).</summary>
        public const float GAP = 6f;

        public static readonly Color PANEL = new Color(0f, 0f, 0f, 0.62f);
        public static readonly Color TITLE = new Color(1f, 0.90f, 0.55f);
        public static readonly Color SECTION = new Color(0.98f, 0.80f, 0.40f);
        public static readonly Color SECTION_RULE = new Color(0.98f, 0.80f, 0.40f, 0.45f);
        public static readonly Color LABEL = new Color(0.88f, 0.86f, 0.80f);
        public static readonly Color VALUE = new Color(1f, 0.96f, 0.86f);
        public static readonly Color NOTE = new Color(0.72f, 0.70f, 0.66f);
        /// <summary>A gain (e.g. "+47").</summary>
        public static readonly Color PLUS = new Color(0.55f, 0.90f, 0.50f);

        public RectTransform Root { get; private set; }
        public RectTransform Viewport { get; private set; }
        public RectTransform Content { get; private set; }
        public ScrollRect Scroll { get; private set; }
        public Text TitleText { get; private set; }
        public float Width { get; private set; }
        public float Height { get; private set; }
        /// <summary>The lines shown (tests): "label = value" for a row, the text for a section or a note.</summary>
        public List<string> Texts { get; } = new List<string>();

        private readonly List<GameObject> _lines = new List<GameObject>();

        /// <summary>
        /// A panel beside a frame: host = the RectTransform the frame is part of; frame = its left, bottom, right, top as
        /// shares of the rect of the host (0..1; null: the whole host); side: right or left of the frame. As wide as
        /// asked, narrower when the room beside the frame is short (at least MIN_WIDTH); as high as the frame.
        /// </summary>
        public static UISidePanel Attach(RectTransform host, string title, Rect? frame = null, float width = WIDTH, Side side = Side.Right, string name = "ModLib_SidePanel")
            => new UISidePanel(host, title, frame ?? new Rect(0f, 0f, 1f, 1f), width, side, name);

        /// <summary>The panel of this name already on the host (null: none), to fill it again.</summary>
        public static UISidePanel Find(RectTransform host, string name = "ModLib_SidePanel")
        {
            var t = host == null ? null : host.Find(name);
            if (t == null) return null;
            return _alive.TryGetValue(t.GetInstanceID(), out var p) && p.IsAlive ? p : null;
        }

        private static readonly Dictionary<int, UISidePanel> _alive = new Dictionary<int, UISidePanel>();

        private UISidePanel(RectTransform host, string title, Rect frame, float width, Side side, string name)
        {
            var hr = host.rect;
            // the frame in the units of the host, from its centre (its pivot may be anywhere: from its rect)
            float fl = hr.xMin + hr.width * frame.xMin, fr = hr.xMin + hr.width * frame.xMax;
            float fb = hr.yMin + hr.height * frame.yMin, ft = hr.yMin + hr.height * frame.yMax;
            var room = side == Side.Right ? hr.xMax - fr - 2f * GAP : fl - hr.xMin - 2f * GAP;
            Width = Mathf.Max(MIN_WIDTH, Mathf.Min(width, room));
            Height = ft - fb;

            var go = new GameObject(name);
            go.transform.SetParent(host, false);
            var back = go.AddComponent<Image>();
            back.color = PANEL;
            back.raycastTarget = true;
            Root = back.rectTransform;
            // anchored at the centre of the host's rect so the position is in its units whatever its pivot
            Root.anchorMin = Root.anchorMax = new Vector2(0.5f, 0.5f);
            Root.pivot = new Vector2(side == Side.Right ? 0f : 1f, 1f);
            var cx = hr.center.x;
            var cy = hr.center.y;
            Root.anchoredPosition = new Vector2((side == Side.Right ? fr + GAP : fl - GAP) - cx, ft - cy);
            Root.sizeDelta = new Vector2(Width, Height);

            TitleText = UISideRail.Label(Root, name + "Title", 18, FontStyle.Bold, TextAnchor.MiddleCenter);
            UISideRail.Place(TitleText.rectTransform, 0f, 0f, Width, TITLE_H);
            TitleText.color = TITLE;
            TitleText.text = UISideRail.Plain(title ?? string.Empty);

            var vp = new GameObject(name + "View");
            vp.transform.SetParent(Root, false);
            var vimg = vp.AddComponent<Image>();
            vimg.color = new Color(1f, 1f, 1f, 0.01f);   // catches the wheel
            vimg.raycastTarget = true;
            vp.AddComponent<RectMask2D>();
            Viewport = vimg.rectTransform;
            UISideRail.Place(Viewport, 0f, TITLE_H, Width, Height - TITLE_H - PAD / 2f);
            var content = new GameObject(name + "Content");
            Content = content.AddComponent<RectTransform>();
            Content.SetParent(Viewport, false);
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = new Vector2(1f, 1f);
            Content.pivot = new Vector2(0.5f, 1f);
            Content.anchoredPosition = Vector2.zero;
            Content.sizeDelta = Vector2.zero;
            Scroll = vp.AddComponent<ScrollRect>();
            Scroll.content = Content;
            Scroll.viewport = Viewport;
            Scroll.horizontal = false;
            Scroll.vertical = true;
            Scroll.movementType = ScrollRect.MovementType.Clamped;
            Scroll.inertia = true;
            Scroll.scrollSensitivity = 40f;
            _alive[go.transform.GetInstanceID()] = this;
        }

        /// <summary>The panel is still on the screen (its window open).</summary>
        public bool IsAlive
        {
            get
            {
                try { return Root != null && Root.gameObject != null; }
                catch { return false; }
            }
        }

        /// <summary>Shows or hides the panel (e.g. with a tab of the window).</summary>
        public void Show(bool on)
        {
            try { if (IsAlive && Root.gameObject.activeSelf != on) Root.gameObject.SetActive(on); } catch { }
        }

        /// <summary>The title.</summary>
        public void SetTitle(string title)
        {
            if (TitleText != null) TitleText.text = UISideRail.Plain(title ?? string.Empty);
        }

        /// <summary>The lines (made again; the scroll kept when the panel had lines).</summary>
        public void SetLines(IList<Line> lines)
        {
            var keep = _lines.Count > 0 ? Scroll.verticalNormalizedPosition : 1f;
            foreach (var o in _lines)
            {
                try { if (o != null) UnityEngine.Object.Destroy(o); } catch { }
            }
            _lines.Clear();
            Texts.Clear();
            var w = Width - 2f * PAD;
            var y = 2f;
            for (var i = 0; i < (lines?.Count ?? 0); i++)
            {
                var l = lines[i];
                switch (l.Type)
                {
                    case Line.Kind.Section:
                        {
                            if (i > 0) y += 6f;
                            var t = UISideRail.Label(Content, "Section" + i, 16, FontStyle.Bold, TextAnchor.MiddleLeft);
                            UISideRail.Place(t.rectTransform, PAD, y, w, SECTION_H - 4f);
                            t.color = SECTION;
                            t.text = UISideRail.Plain(l.Label);
                            _lines.Add(t.gameObject);
                            var rule = new GameObject("Rule" + i);
                            rule.transform.SetParent(Content, false);
                            var img = rule.AddComponent<Image>();
                            img.color = SECTION_RULE;
                            img.raycastTarget = false;
                            UISideRail.Place(img.rectTransform, PAD, y + SECTION_H - 4f, w, 1f);
                            _lines.Add(rule);
                            Texts.Add(t.text);
                            y += SECTION_H;
                            break;
                        }
                    case Line.Kind.Row:
                        {
                            var label = UISideRail.Label(Content, "Label" + i, 14, FontStyle.Normal, TextAnchor.MiddleLeft);
                            UISideRail.Place(label.rectTransform, PAD, y, w, ROW_H);
                            label.color = LABEL;
                            label.text = UISideRail.Plain(l.Label);
                            var value = UISideRail.Label(Content, "Value" + i, 14, FontStyle.Bold, TextAnchor.MiddleRight);
                            UISideRail.Place(value.rectTransform, PAD, y, w, ROW_H);
                            value.color = l.Color ?? VALUE;
                            value.text = l.Value ?? string.Empty;
                            _lines.Add(label.gameObject);
                            _lines.Add(value.gameObject);
                            Texts.Add($"{label.text} = {value.text}");
                            y += ROW_H;
                            break;
                        }
                    default:
                        {
                            var t = UISideRail.Label(Content, "Note" + i, 13, FontStyle.Italic, TextAnchor.UpperLeft);
                            t.horizontalOverflow = HorizontalWrapMode.Wrap;
                            t.color = l.Color ?? NOTE;
                            t.text = l.Label ?? string.Empty;
                            UISideRail.Place(t.rectTransform, PAD, y + 2f, w, ROW_H);
                            var h = Mathf.Max(ROW_H, t.preferredHeight + 4f);
                            UISideRail.Place(t.rectTransform, PAD, y + 2f, w, h);
                            _lines.Add(t.gameObject);
                            Texts.Add(t.text);
                            y += h + 2f;
                            break;
                        }
                }
            }
            Content.sizeDelta = new Vector2(0f, y + PAD);
            Scroll.verticalNormalizedPosition = keep;
        }

        /// <summary>Takes the panel off the window.</summary>
        public void Destroy()
        {
            try
            {
                if (Root != null)
                {
                    _alive.Remove(Root.transform.GetInstanceID());
                    UnityEngine.Object.Destroy(Root.gameObject);
                }
            }
            catch { }
            _lines.Clear();
        }
    }
}
