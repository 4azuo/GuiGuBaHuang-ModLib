using ModLib.Helper;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Object
{
    /// <summary>
    /// A scrolling area (2.4.0): a frame (an image of the sample, its color the background) that clips its content
    /// (RectMask2D) and scrolls it up and down (ScrollRect: the mouse wheel over it, a drag, the thumb at its right edge).
    /// Items made by the UI (AddButton, AddText...) are put in it with Attach / AttachRow: their position is then relative
    /// to the top of the content (x from the middle of the frame, y down from the top). ContentHeight sets how far it scrolls
    /// (AttachRow grows it by itself).
    /// </summary>
    public class UIItemScroll : UIItemImage
    {
        /// <summary>The scrolled object (the items are its children).</summary>
        public RectTransform Content { get; private set; }
        public ScrollRect Scroll { get; private set; }
        /// <summary>The thumb at the right edge (where the view is in the content); hidden when everything fits.</summary>
        public UIItemImage Thumb { get; private set; }
        public float Width { get; private set; }
        public float Height { get; private set; }
        /// <summary>Width of the thumb (a strip of the frame kept free for it).</summary>
        public const float THUMB_W = 6f;

        public UIItemScroll(UICustomBase ui, float x, float y, float w, float h, Color? back = null) : base(ui, x, y, null)
        {
            Width = w;
            Height = h;
            Size(w, h);
            Item.color = back ?? new Color(1f, 1f, 1f, 0.01f);   // almost clear: still catches the wheel and drags
            Item.raycastTarget = true;
            var go = Item.gameObject;
            go.AddComponent<RectMask2D>();

            var content = new GameObject("ScrollContent");
            Content = content.AddComponent<RectTransform>();
            Content.SetParent(go.transform, false);
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = new Vector2(1f, 1f);
            Content.pivot = new Vector2(0.5f, 1f);
            Content.anchoredPosition = Vector2.zero;
            Content.sizeDelta = new Vector2(0f, h);

            Scroll = go.AddComponent<ScrollRect>();
            Scroll.content = Content;
            Scroll.viewport = Item.rectTransform;
            Scroll.horizontal = false;
            Scroll.vertical = true;
            Scroll.movementType = ScrollRect.MovementType.Clamped;
            Scroll.inertia = true;
            Scroll.scrollSensitivity = 40f;

            // the thumb: an image over the frame (not clipped: a sibling of the content's mask would clip it)
            Thumb = new UIItemImage(ui, x + w / 2f - THUMB_W / 2f - 1f, y, null);
            Thumb.Item.color = new Color(0.35f, 0.25f, 0.12f, 0.55f);
            Thumb.Item.raycastTarget = false;
            Thumb.Size(THUMB_W, h);
            Scroll.onValueChanged.AddListener(ActionHelper.TracedUnityAction<Vector2>(_ => { UpdateThumb(); CheckNearEnd(); }));
            UpdateThumb();
        }

        /// <summary>Height of the content (at least the frame's): how far it scrolls.</summary>
        public float ContentHeight
        {
            get => Content.sizeDelta.y;
            set { Content.sizeDelta = new Vector2(0f, Math.Max(Height, value)); UpdateThumb(); }
        }

        /// <summary>Puts an item of the UI in the scrolled content: x from the middle of the frame, y down from the top.</summary>
        public T Attach<T>(T item, float x, float yFromTop) where T : UIItemBase
        {
            if (item?.Component == null) return item;
            var rt = item.Component.GetComponent<RectTransform>();
            if (rt == null) return item;
            rt.SetParent(Content, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(x, -yFromTop);
            item.Parent = this;
            return item;
        }

        /// <summary>Puts an item on a row of the content (row 0 at the top, centered in the row), the content grown to hold it.</summary>
        public T AttachRow<T>(T item, float x, int row, float rowHeight) where T : UIItemBase
        {
            var bottom = (row + 1) * rowHeight;
            if (bottom > ContentHeight) ContentHeight = bottom;
            return Attach(item, x, row * rowHeight + rowHeight / 2f);
        }

        /// <summary>Moves an item already in the content to another place (a list filtered again).</summary>
        public void Move(UIItemBase item, float x, float yFromTop)
        {
            var rt = item?.Component?.GetComponent<RectTransform>();
            if (rt != null) rt.anchoredPosition = new Vector2(x, -yFromTop);
        }

        /// <summary>
        /// Called when the view comes near the bottom of the content (less than half a frame left, or a content that does
        /// not fill the frame): an endless list adds its next items there (2.4.0). Once per height of the content: the
        /// content must grow before it is called again.
        /// </summary>
        public Action OnNearEnd { get; set; }
        private float _nearEndAt = -1f;

        /// <summary>Calls OnNearEnd when the view is near the bottom (after a scroll; and after the content was filled).</summary>
        public void CheckNearEnd()
        {
            if (OnNearEnd == null) return;
            var ch = ContentHeight;
            var left = ch <= Height ? 0f : (ch - Height) * Mathf.Clamp01(Scroll.verticalNormalizedPosition);
            if (left > Height * 0.5f || Math.Abs(_nearEndAt - ch) < 0.5f) return;
            _nearEndAt = ch;
            OnNearEnd();
        }

        /// <summary>Back to the top of the content.</summary>
        public void ScrollToTop()
        {
            Scroll.StopMovement();
            Scroll.verticalNormalizedPosition = 1f;
            UpdateThumb();
        }

        /// <summary>Scrolled down by this share (0 at the top, 1 at the bottom; tests).</summary>
        public float ScrolledShare => ContentHeight <= Height ? 0f : 1f - Scroll.verticalNormalizedPosition;

        /// <summary>The thumb: its length is the share of the content in view, its place where the view is.</summary>
        public void UpdateThumb()
        {
            if (Thumb?.Component == null) return;
            var ch = ContentHeight;
            if (ch <= Height + 0.5f) { Thumb.Active(false); return; }
            Thumb.Active(IsActive());
            var len = Math.Max(20f, Height * Height / ch);
            var t = 1f - Scroll.verticalNormalizedPosition;
            var rt = Item.rectTransform;
            var thumb = Thumb.Item.rectTransform;
            thumb.sizeDelta = new Vector2(THUMB_W, len);
            var top = rt.anchoredPosition.y + Height / 2f - len / 2f;
            thumb.anchoredPosition = new Vector2(rt.anchoredPosition.x + Width / 2f - THUMB_W / 2f - 1f, top - (Height - len) * Mathf.Clamp01(t));
        }

        public override UIItemBase Active(bool flg)
        {
            base.Active(flg);
            if (Thumb != null) UpdateThumb();
            return this;
        }
    }
}
