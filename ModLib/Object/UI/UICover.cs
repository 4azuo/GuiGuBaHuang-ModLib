using System;
using ModLib.Helper;

namespace ModLib.Object
{
    /// <summary>
    /// Adds custom items on top of an existing game UI (grid = whole screen). Items are destroyed with the UI.
    /// </summary>
    public class UICover<T> : UICustomBase where T : UIBase
    {
        public UIType.UITypeBase UITypeBase { get; private set; }
        public override string UITypeName => UITypeBase.uiName;
        // the grid in the 16:9 box of the canvas (2.4.5): the same place on the panels of the game at any window shape
        public override float MinWidth => -(UIHelper.GetUIBoxWidth() / 2);
        public override float MaxWidth => +(UIHelper.GetUIBoxWidth() / 2);
        public override float MinHeight => +(UIHelper.GetUIBoxHeight() / 2);
        public override float MaxHeight => -(UIHelper.GetUIBoxHeight() / 2);

        public T UI { get; private set; }

        /// <summary>
        /// Covers an opened UI instance, or opens/finds the UI of the given type.
        /// </summary>
        public UICover(UIBase ui) : base()
        {
            Init(ui.uiType);
        }

        /// <summary>
        /// Covers an opened UI instance, or opens/finds the UI of the given type.
        /// </summary>
        public UICover(UIType.UITypeBase uiType) : base()
        {
            Init(uiType);
        }

        /// <summary>
        /// Binds the game UI and registers the cover in UIHelper.UIs.
        /// </summary>
        protected virtual void Init(UIType.UITypeBase uiType)
        {
            UITypeBase = uiType;

            //init
            UI = g.ui.GetUI<T>(UIType.GetUIType(UITypeName));
            UIBase = UI;

            //test
            //for (var c = 0; c < Columns.Count; c++)
            //    for (var r = 0; r < Rows.Count; r++)
            //        AddText(c, r, $"{c}/{r}");

            UIHelper.UIs.Add(this);
            DebugHelper.WriteLine($"Create a cover for {UI.uiType.uiName}");
        }

        /// <summary>
        /// Destroys added items and unregisters the cover.
        /// </summary>
        public override void Dispose()
        {
            DebugHelper.WriteLine($"Dispose the cover of {UI.uiType.uiName}");
            UIHelper.UIs.Remove(this);
            Clear();
        }
    }

    /// <summary>
    /// Cover of an opened UITextInfoLong with the grid of UICustom1 (the dialog area, not the whole screen): items
    /// placed by column/row land where they would in a UICustom1 window (e.g. a note at MidCol / LastRow, above the
    /// buttons, as in the S&amp;M configs).
    /// </summary>
    public class UICoverTextInfoLong : UICover<UITextInfoLong>
    {
        protected override float ColumnStep => UIHelper.GetUIDeltaX(UIHelper.GetTextDialogGridWidth());

        public override float MinWidth => -(UIHelper.GetTextDialogGridWidth() / 2) * 0.630f;
        public override float MaxWidth => +(UIHelper.GetTextDialogGridWidth() / 2) * 0.660f;
        public override float MinHeight => +(UIHelper.GetUIBoxHeight() / 2) * 0.640f;
        public override float MaxHeight => -(UIHelper.GetUIBoxHeight() / 2) * 0.660f;

        /// <summary>Covers the opened UITextInfoLong.</summary>
        public UICoverTextInfoLong(UIBase ui) : base(ui) { }
    }
}