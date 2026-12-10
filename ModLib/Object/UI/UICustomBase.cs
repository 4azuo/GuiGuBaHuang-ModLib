using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static ModLib.Object.UIItemBase;
using ModLib.Helper;

namespace ModLib.Object
{
    /// <summary>
    /// Serves as the abstract base class for custom UI containers that manage layout, navigation, and dynamic UI item
    /// creation.
    /// </summary>
    /// <remarks><para> <see cref="UICustomBase"/> provides a flexible framework for building custom user
    /// interface panels with support for grid-based layouts, navigation between pages, and dynamic addition of various
    /// UI elements such as buttons, sliders, toggles, and more. </para> <para> The class manages collections of UI
    /// items and pages, and exposes methods for adding and organizing these elements either by grid coordinates or
    /// absolute positions. It also supports navigation controls and auto-update functionality. </para> <para> Derived
    /// classes must implement the <see cref="Dispose"/> method to release resources appropriately. The class is not
    /// thread-safe. </para></remarks>
    public abstract class UICustomBase : IDisposable
    {
        public bool IsAutoUpdate { get; set; } = false;
        public bool IsShowNavigationButtons { get; set; } = false;
        public bool UnPaging { get; set; } = false;

        public UIBase UIBase { get; set; }
        public List<float> Columns { get; } = new List<float>();
        public List<float> Rows { get; } = new List<float>();
        public List<UIItemBase> Items { get; } = new List<UIItemBase>();
        public List<UIItemPage> Pages { get; } = new List<UIItemPage>();
        public UIItemPage CurrentPage { get; set; }
        public int CurrentPageIndex => Pages.IndexOf(CurrentPage);
        /// <summary>A page shown (2.4.4): its index, after it is active (a click, the Prev / Next buttons, code).</summary>
        public event Action<int> PageChanged;
        internal void RaisePageChanged()
        {
            try { PageChanged?.Invoke(CurrentPageIndex); }
            catch (Exception ex) { DebugHelper.WriteLine($"PageChanged: {ex.Message}"); }
        }
        public UIItemBase PrevButton { get; set; }
        public UIItemBase NextButton { get; set; }
        public UICustomWork UIWork { get; set; }

        public virtual string UITypeName => throw new NotImplementedException();
        public virtual float MinWidth => throw new NotImplementedException();
        public virtual float MaxWidth => throw new NotImplementedException();
        public virtual float MinHeight => throw new NotImplementedException();
        public virtual float MaxHeight => throw new NotImplementedException();
        protected virtual float ColumnStep => UIHelper.GetUIDeltaX();
        public int FirstCol => 0;
        public int LastCol => Columns.Count - 1;
        public int MidCol => Columns.Count / 2;
        public int FirstRow => 0;
        public int LastRow => Rows.Count - 1;
        public int MidRow => Rows.Count / 2;

        /// <summary>
        /// Builds the column/row coordinates from the min/max bounds and the UI delta.
        /// </summary>
        public void InitGrid()
        {
            var columnStep = ColumnStep;
            for (var i = MinWidth; i <= MaxWidth && columnStep > 0f; i += columnStep)
                Columns.Add(i);
            for (var i = MinHeight; i >= MaxHeight; i -= UIHelper.GetUIDeltaY())
                Rows.Add(i);
        }

        /// <summary>
        /// Initializes the layout grid.
        /// </summary>
        public UICustomBase()
        {
            InitGrid();
        }

        /// <summary>
        /// Releases the UI and its items.
        /// </summary>
        public abstract void Dispose();

        /// <summary>
        /// Wraps an existing Unity component as an item.
        /// </summary>
        public UIItem Add(UIBehaviour comp)
        {
            return new UIItem(this, comp);
        }

        /// <summary>
        /// Adds a colored rectangle centered on (x, y) (an image without sprite) that does not catch the clicks: the
        /// background of a panel, a stripe, a frame (an edge rectangle under a slightly smaller one). 2.4.0.
        /// </summary>
        public UIItemImage AddRect(float x, float y, float w, float h, Color color)
        {
            var img = AddImage(x, y, null);
            img.Item.color = color;
            img.Size(w, h);
            img.Item.raycastTarget = false;
            return img;
        }

        /// <summary>Adds a straight line from (x1, y1) to (x2, y2): a thin rectangle turned to its angle. 2.4.0.</summary>
        public UIItemImage AddLine(float x1, float y1, float x2, float y2, float thickness, Color color)
        {
            var dx = x2 - x1;
            var dy = y2 - y1;
            var img = AddRect((x1 + x2) / 2f, (y1 + y2) / 2f, (float)System.Math.Sqrt(dx * dx + dy * dy), thickness, color);
            img.Item.rectTransform.localEulerAngles = new Vector3(0f, 0f, (float)(System.Math.Atan2(dy, dx) * 180.0 / System.Math.PI));
            return img;
        }

        /// <summary>
        /// Adds a scrolling area centered on (x, y), w x h (UIItemScroll: put items in it with Attach / AttachRow).
        /// </summary>
        public UIItemScroll AddScroll(float x, float y, float w, float h, Color? back = null)
        {
            return new UIItemScroll(this, x, y, w, h, back);
        }

        /// <summary>
        /// Adds a text (absolute position or grid cell).
        /// </summary>
        public UIItemText AddText(float x, float y, string format, Text copySource = null)
        {
            return new UIItemText(this, x, y, format, copySource);
        }

        /// <summary>
        /// Adds a slider.
        /// </summary>
        public UIItemSlider AddSlider(float x, float y, float min, float max, float def, Slider copySource = null)
        {
            return new UIItemSlider(this, x, y, min, max, def, copySource);
        }

        /// <summary>
        /// Adds a toggle.
        /// </summary>
        public UIItemToggle AddToggle(float x, float y, bool def, Toggle copySource = null)
        {
            return new UIItemToggle(this, x, y, def, copySource);
        }

        /// <summary>
        /// Adds a button with a click action.
        /// </summary>
        public UIItemButton AddButton(float x, float y, Action act, string format, Button copySource = null)
        {
            return new UIItemButton(this, x, y, act, format, copySource);
        }

        /// <summary>
        /// Adds a dropdown-like selection.
        /// </summary>
        public UIItemSelect AddSelect(float x, float y, string[] selections, int def, Toggle copySource = null)
        {
            return new UIItemSelect(this, x, y, selections, def, copySource);
        }

        /// <summary>
        /// Adds an image.
        /// </summary>
        public UIItemImage AddImage(float x, float y, Sprite def, Image copySource = null)
        {
            return new UIItemImage(this, x, y, def, copySource);
        }

        /// <summary>
        /// Adds an input field.
        /// </summary>
        public UIItemInput AddInput(float x, float y, string def, InputField copySource = null)
        {
            return new UIItemInput(this, x, y, def, copySource);
        }

        /// <summary>
        /// Adds "prefix + slider + postfix".
        /// </summary>
        public UIItemComposite AddCompositeSlider(float x, float y, string prefix, float min, float max, float def, string postfix = null, Slider copySource = null)
        {
            return UIItemComposite.CreateSlider(this, x, y, prefix, min, max, def, postfix, copySource);
        }

        /// <summary>
        /// Adds "prefix + toggle + postfix".
        /// </summary>
        public UIItemComposite AddCompositeToggle(float x, float y, string prefix, bool def, string postfix = null, Toggle copySource = null)
        {
            return UIItemComposite.CreateToggle(this, x, y, prefix, def, postfix, copySource);
        }

        /// <summary>
        /// Adds "prefix + selection + postfix".
        /// </summary>
        public UIItemComposite AddCompositeSelect(float x, float y, string prefix, string[] selections, int def, string postfix = null, Toggle copySource = null)
        {
            return UIItemComposite.CreateSelect(this, x, y, prefix, selections, def, postfix, copySource);
        }

        /// <summary>
        /// Adds "prefix + input + postfix".
        /// </summary>
        public UIItemComposite AddCompositeInput(float x, float y, string prefix, string def, string postfix = null, InputField copySource = null)
        {
            return UIItemComposite.CreateInput(this, x, y, prefix, def, postfix, copySource);
        }

        /// <summary>
        /// Adds a text (absolute position or grid cell).
        /// </summary>
        public UIItemText AddText(int col, int row, string format, Text copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddText(Columns[col], Rows[row], format, copySource);
        }

        /// <summary>
        /// Adds a slider.
        /// </summary>
        public UIItemSlider AddSlider(int col, int row, float min, float max, float def, Slider copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddSlider(Columns[col], Rows[row], min, max, def, copySource);
        }

        /// <summary>
        /// Adds a toggle.
        /// </summary>
        public UIItemToggle AddToggle(int col, int row, bool def, Toggle copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddToggle(Columns[col], Rows[row], def, copySource);
        }

        /// <summary>
        /// Adds a button with a click action.
        /// </summary>
        public UIItemButton AddButton(int col, int row, Action act, string format, Button copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddButton(Columns[col], Rows[row], act, format, copySource);
        }

        /// <summary>
        /// Adds a dropdown-like selection.
        /// </summary>
        public UIItemSelect AddSelect(int col, int row, string[] selections, int def, Toggle copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddSelect(Columns[col], Rows[row], selections, def, copySource);
        }

        /// <summary>
        /// Adds an image.
        /// </summary>
        public UIItemImage AddImage(int col, int row, Sprite def, Image copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddImage(Columns[col], Rows[row], def, copySource);
        }

        /// <summary>
        /// Adds an input field.
        /// </summary>
        public UIItemInput AddInput(int col, int row, string def, InputField copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddInput(Columns[col], Rows[row], def, copySource);
        }

        /// <summary>
        /// Adds "prefix + slider + postfix".
        /// </summary>
        public UIItemComposite AddCompositeSlider(int col, int row, string prefix, float min, float max, float def, string postfix = null, Slider copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddCompositeSlider(Columns[col], Rows[row], prefix, min, max, def, postfix, copySource);
        }

        /// <summary>
        /// Adds "prefix + toggle + postfix".
        /// </summary>
        public UIItemComposite AddCompositeToggle(int col, int row, string prefix, bool def, string postfix = null, Toggle copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddCompositeToggle(Columns[col], Rows[row], prefix, def, postfix, copySource);
        }

        /// <summary>
        /// Adds "prefix + selection + postfix".
        /// </summary>
        public UIItemComposite AddCompositeSelect(int col, int row, string prefix, string[] selections, int def, string postfix = null, Toggle copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddCompositeSelect(Columns[col], Rows[row], prefix, selections, def, postfix, copySource);
        }

        /// <summary>
        /// Adds "prefix + input + postfix".
        /// </summary>
        public UIItemComposite AddCompositeInput(int col, int row, string prefix, string def, string postfix = null, InputField copySource = null)
        {
            FixPosition(ref col, ref row);
            return AddCompositeInput(Columns[col], Rows[row], prefix, def, postfix, copySource);
        }

        /// <summary>
        /// Clamps a grid cell into the grid.
        /// </summary>
        public void FixPosition(ref int col, ref int row)
        {
            col = col.FixValue(0, Columns.Count - 1);
            row = row.FixValue(0, Rows.Count - 1);
        }

        /// <summary>
        /// Disposes all items.
        /// </summary>
        public void Clear()
        {
            foreach (var item in Items.ToArray())
            {
                item?.Dispose();
            }
        }

        /// <summary>
        /// Refreshes all items and runs UIWork.UpdateAct.
        /// </summary>
        public void UpdateUI()
        {
            foreach (var item in Items.ToArray())
            {
                item?.Update();
            }
            UIWork?.UpdateAct?.Invoke(this);
        }

        /// <summary>
        /// Starts a new page (optionally with a lazy loader); next items belong to it.
        /// </summary>
        public UIItemPage AddPage()
        {
            CurrentPage = new UIItemPage(this);
            Pages.Add(CurrentPage);
            return CurrentPage;
        }

        /// <summary>
        /// Starts a new page (optionally with a lazy loader); next items belong to it.
        /// </summary>
        public UIItemPage AddPage(Action<UICustomBase> loader)
        {
            CurrentPage = new UIItemPage(this, loader);
            Pages.Add(CurrentPage);
            return CurrentPage;
        }

        /// <summary>
        /// Adds an item to the current page.
        /// </summary>
        public UIItemBase AddPageItem(UIItemBase item)
        {
            if (CurrentPage == null)
                AddPage();
            CurrentPage.Items.Add(item);
            return item;
        }

        /// <summary>
        /// Activates the next page.
        /// </summary>
        public UIItemPage NextPage()
        {
            var nPageIndex = (CurrentPageIndex + 1).FixValue(0, Pages.Count - 1);
            if (CurrentPageIndex != nPageIndex)
                Pages[nPageIndex].Active();
            return CurrentPage;
        }

        /// <summary>
        /// Activates the previous page.
        /// </summary>
        public UIItemPage PrevPage()
        {
            var pPageIndex = (CurrentPageIndex - 1).FixValue(0, Pages.Count - 1);
            if (CurrentPageIndex != pPageIndex)
                Pages[pPageIndex].Active();
            return CurrentPage;
        }
    }
}