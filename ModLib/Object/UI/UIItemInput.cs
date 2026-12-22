using UnityEngine;
using UnityEngine.UI;
using static ModLib.Object.UIItemBase;
using ModLib.Helper;

namespace ModLib.Object
{
    /// <summary>
    /// Custom text input field.
    /// </summary>
    public class UIItemInput : UIItem<InputField>
    {
        public override Text InnerText => Item.textComponent;

        /// <summary>
        /// Creates the item and registers it in the owner UI (and the current page when paging is used).
        /// </summary>
        public UIItemInput(UICustomBase ui, float x, float y, string def, InputField copySource = null) : base(ui, (copySource ?? UISampleHelper.InputSample).Copy(ui.UIBase).Pos(x, y).Size(180f, 26f).Align().Format(Color.black, 13))
        {
            Init(def);
            // the game takes the selection back to a button of its window: the focus of the input kept
            UIInputFocusGuard.Register(Item);
        }

        /// <summary>
        /// Destroys the input (its focus no longer kept).
        /// </summary>
        public override void Dispose()
        {
            UIInputFocusGuard.Unregister(Item);
            base.Dispose();
        }

        /// <summary>
        /// Creates the underlying Unity component (copied from a sample or copySource) and places it at the given position.
        /// </summary>
        protected virtual void Init(string def)
        {
            Set(def);
            // every change of the text (typed, pasted or set by Set) calls ChangeAct with the new text, as a slider / toggle
            Item.onValueChanged.AddListener(ActionHelper.TracedUnityAction<string>((v) => ItemWork?.ChangeAct?.Invoke(this, v), fin: (v) => UI.UpdateUI()));
        }

        /// <summary>
        /// Returns the current value of the component.
        /// </summary>
        public override object Get()
        {
            return Item.text;
        }

        /// <summary>
        /// Sets the value of the component.
        /// </summary>
        public override void Set(object input)
        {
            Item.text = input?.ToString();
        }

        /// <summary>
        /// Refreshes the component from its UIItemData/UIItemWork (formatter, enable/visible conditions).
        /// </summary>
        public override void Update()
        {
            base.Update();
            if (ItemWork?.EnableAct != null)
                Enable = ItemWork?.EnableAct?.Invoke(this) ?? false;
            Item.enabled = Enable;
        }

        /// <summary>
        /// The text and the placeholder fill the box (padding inside, on one line): the sample's own fixed sizes wrapped a
        /// placeholder longer than them out of a wider box (fluent).
        /// </summary>
        public UIItemInput FillBox(float padding = 8f)
        {
            foreach (var g in new[] { Item.textComponent, Item.placeholder })
            {
                var rt = g?.GetComponent<RectTransform>();
                if (rt == null) continue;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(padding, 2f);
                rt.offsetMax = new Vector2(-padding, -2f);
                var t = g.TryCast<Text>();
                if (t != null) t.Align(TextAnchor.MiddleLeft, VerticalWrapMode.Truncate, HorizontalWrapMode.Wrap);
            }
            return this;
        }

        /// <summary>
        /// Sets text alignment and wrap modes (fluent).
        /// </summary>
        public UIItemInput Align(TextAnchor tanchor = TextAnchor.MiddleLeft, VerticalWrapMode vMode = VerticalWrapMode.Overflow, HorizontalWrapMode hMode = HorizontalWrapMode.Overflow)
        {
            Item.textComponent.Align(tanchor, vMode, hMode);
            return this;
        }

        /// <summary>
        /// Sets text color, font size and style (fluent).
        /// </summary>
        public UIItemInput Format(Color? color = null, int fsize = 15, FontStyle fstype = FontStyle.Normal)
        {
            Item.textComponent.Format(color, fsize, fstype);
            return this;
        }

        /// <summary>
        /// Sets the size of the component (0 keeps the current value, fluent).
        /// </summary>
        public UIItemInput Size(float scaleX = 0f, float scaleY = 0f)
        {
            Item.Size(scaleX, scaleY);
            return this;
        }

        /// <summary>
        /// Adds to the current size of the component (fluent).
        /// </summary>
        public UIItemInput AddSize(float scaleX = 0f, float scaleY = 0f)
        {
            Item.AddSize(scaleX, scaleY);
            return this;
        }
    }
}