using ModLib.Helper;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static ModLib.Object.UIItemBase;

namespace ModLib.Object
{
    /// <summary>
    /// Dropdown: a toggle shows the current value; a click opens the options in a UIPopupMenu right under it (2.4.9: rows of
    /// the same height, the current one chosen, scrolled when the list is long; a click outside, a right click or Escape
    /// closes it), in the look of the game's dropdowns (SelectStyle.Game, the default) or of ModLib (SelectStyle.ModLib:
    /// dark, gold border). Before 2.4.9 the options were copies of the toggle.
    /// </summary>
    public class UIItemSelect : UIItem<Toggle>
    {
        /// <summary>The look of the list of options.</summary>
        public enum SelectStyle
        {
            /// <summary>The light frames of the game's dropdowns, the font and size of the toggle.</summary>
            Game,
            /// <summary>The dark panel of ModLib (UIPopupMenu.MenuStyle.ModLib), gold border.</summary>
            ModLib,
        }

        /// <summary>The look of the dropdowns that do not choose theirs (Style null).</summary>
        public static SelectStyle DefaultStyle { get; set; } = SelectStyle.Game;

        /// <summary>The look of this dropdown (null: DefaultStyle).</summary>
        public SelectStyle? Style { get; set; }

        /// <summary>A custom look of the list (wins over Style; a new one each time: ShowBelow fits it to the toggle).</summary>
        public Func<UIPopupMenu.MenuStyle> CustomStyle { get; set; }

        /// <summary>Chooses the look of the list (fluent).</summary>
        public UIItemSelect SetStyle(SelectStyle style)
        {
            Style = style;
            return this;
        }

        /// <summary>The look of the list now (MenuStyle): CustomStyle, else Style / DefaultStyle.</summary>
        public UIPopupMenu.MenuStyle MenuStyleNow()
        {
            var custom = CustomStyle?.Invoke();
            if (custom != null) return custom;
            if ((Style ?? DefaultStyle) == SelectStyle.ModLib) return UIPopupMenu.MenuStyle.ModLib();
            Text label = null;
            try { label = Item.GetComponentInChildren<Text>(); } catch { }
            return UIPopupMenu.MenuStyle.Game(label?.font, label != null && label.fontSize > 0 ? label.fontSize : 14);
        }

        public string[] Selections { get; set; }
        /// <summary>Not filled since 2.4.9 (the options show in a UIPopupMenu: OptionMenu); kept for the mods built before.</summary>
        public List<Toggle> SelectionItems { get; } = new List<Toggle>();
        public int SelectedIndex { get; set; } = 0;
        /// <summary>The menu of the options while it is open (null: closed).</summary>
        public UIPopupMenu OptionMenu { get; private set; }
        public bool IsShownList => OptionMenu != null && OptionMenu.IsAlive;

        /// <summary>
        /// Creates the item and registers it in the owner UI (and the current page when paging is used).
        /// </summary>
        public UIItemSelect(UICustomBase ui, float x, float y, string[] selections, int def, Toggle copySource = null) : base(ui, (copySource ?? UISampleHelper.SelectSample).Copy(ui.UIBase).Pos(x, y).Size(170f, 26f).Align().Format(Color.black, 13))
        {
            Init(selections, def);
        }

        /// <summary>
        /// Creates the underlying Unity component (copied from a sample or copySource) and places it at the given position.
        /// </summary>
        protected virtual void Init(string[] selections, int def)
        {
            SetSelections(selections);
            SelectIndex(def, true);

            Item.onValueChanged.AddListener(ActionHelper.TracedUnityAction<bool>((v) => OnMainChanged(), fin: (v) => UI.UpdateUI()));
        }

        /// <summary>
        /// Sets the options (an open list is closed).
        /// </summary>
        public void SetSelections(string[] selections)
        {
            if (IsShownList) CloseList();
            Selections = selections ?? new string[0];
        }

        /// <summary>
        /// Selects an option (optionally without raising ChangeAct).
        /// </summary>
        public void SelectIndex(int index, bool ignoreNotify = false)
        {
            var isChanged = SelectedIndex != index;
            SelectedIndex = index;
            UpdateSelectedIndex();
            if (isChanged && !ignoreNotify)
                ItemWork?.ChangeAct?.Invoke(this, SelectedIndex);
        }

        /// <summary>
        /// Updates the main label from the selected option.
        /// </summary>
        public void UpdateSelectedIndex()
        {
            var text = Selections != null && SelectedIndex >= 0 && SelectedIndex < Selections.Length ? Selections[SelectedIndex] : string.Empty;
            Item.Set(false, $"\u3000{text}");
        }

        /// <summary>
        /// Returns the current value of the component.
        /// </summary>
        public override object Get()
        {
            return SelectedIndex;
        }

        /// <summary>
        /// Sets the value of the component.
        /// </summary>
        public override void Set(object input)
        {
            SelectIndex((int)input);
        }

        /// <summary>
        /// Destroys the created Unity objects and unregisters the item/UI.
        /// </summary>
        public override void Dispose()
        {
            SetSelections(new string[0]);
            base.Dispose();

        }

        /// <summary>
        /// Opens the option list: a UIPopupMenu right under the toggle, at least as wide, the current option chosen, in the
        /// look of MenuStyleNow.
        /// </summary>
        public void ShowList()
        {
            var items = new List<UIPopupMenu.Item>();
            for (var i = 0; i < (Selections?.Length ?? 0); i++)
            {
                var index = i;
                items.Add(new UIPopupMenu.Item(Selections[i], () =>
                {
                    SelectIndex(index);
                    UI.UpdateUI();
                }) { Selected = i == SelectedIndex });
            }
            Item.SetIsOnWithoutNotify(true);
            OptionMenu = UIPopupMenu.ShowBelow(((Component)Item).GetComponent<RectTransform>(), items, null, () =>
            {
                OptionMenu = null;
                try { if (Item != null) Item.SetIsOnWithoutNotify(false); } catch { }
            }, 0f, MenuStyleNow());
            if (OptionMenu == null) Item.SetIsOnWithoutNotify(false);
        }

        /// <summary>
        /// Closes the option list.
        /// </summary>
        public void CloseList()
        {
            var list = OptionMenu;
            OptionMenu = null;
            list?.Close();
            try { Item.SetIsOnWithoutNotify(false); } catch { }
        }

        /// <summary>
        /// Main toggle clicked: opens/closes the list.
        /// </summary>
        private void OnMainChanged()
        {
            if (Item.isOn)
                ShowList();
            else
                CloseList();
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
        /// Positions the option list under the main toggle (since 2.4.9 the list is placed when it opens: an open list is closed).
        /// </summary>
        public virtual void UpdatePos()
        {
            if (IsShownList) CloseList();
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override Vector2 Pos()
        {
            return base.Pos();
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override UIItemBase Pos(float x, float y)
        {
            base.Pos(x, y);
            UpdatePos();
            return this;
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override UIItemBase Pos(int col, int row)
        {
            throw new System.NotImplementedException();
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override UIItemBase Pos(Vector2 org, float x, float y)
        {
            base.Pos(org, x, y);
            UpdatePos();
            return this;
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override UIItemBase Pos(GameObject org, float x, float y)
        {
            return Pos(org.Pos(), x, y);
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override UIItemBase Pos(Component org, float x, float y)
        {
            return Pos(org.gameObject, x, y);
        }

        /// <summary>
        /// Gets or moves the component position: absolute coordinates, grid cell, or offset relative to another object (fluent).
        /// </summary>
        public override UIItemBase Pos(UIItemBase org, float x, float y)
        {
            base.Pos(org, x, y);
            UpdatePos();
            return this;
        }

        /// <summary>
        /// Sets text alignment and wrap modes (fluent).
        /// </summary>
        public UIItemSelect Align(TextAnchor tanchor = TextAnchor.MiddleLeft, VerticalWrapMode vMode = VerticalWrapMode.Overflow, HorizontalWrapMode hMode = HorizontalWrapMode.Overflow)
        {
            Item.Align(tanchor, vMode, hMode);
            return this;
        }

        /// <summary>
        /// Sets text color, font size and style (fluent).
        /// </summary>
        public UIItemSelect Format(Color? color = null, int fsize = 14, FontStyle fstype = FontStyle.Normal)
        {
            Item.Format(color, fsize, fstype);
            return this;
        }

        /// <summary>
        /// Sets the size of the component (0 keeps the current value, fluent).
        /// </summary>
        public UIItemSelect Size(float scaleX = 0f, float scaleY = 0f)
        {
            Item.Size(scaleX, scaleY);
            UpdatePos();
            return this;
        }

        /// <summary>
        /// Adds to the current size of the component (fluent).
        /// </summary>
        public UIItemSelect AddSize(float scaleX = 0f, float scaleY = 0f)
        {
            Item.AddSize(scaleX, scaleY);
            UpdatePos();
            return this;
        }

        /// <summary>
        /// Re-parents the component under another transform (fluent).
        /// </summary>
        public override UIItemBase SetParentTransform(Transform t)
        {
            base.SetParentTransform(t);
            UpdatePos();
            return this;
        }

        /// <summary>
        /// Re-parents the component under another transform (fluent).
        /// </summary>
        public override UIItemBase SetParentTransform(GameObject t)
        {
            return SetParentTransform(t.transform);
        }

        /// <summary>
        /// Re-parents the component under another transform (fluent).
        /// </summary>
        public override UIItemBase SetParentTransform(Component t)
        {
            return SetParentTransform(t.gameObject);
        }
    }
}