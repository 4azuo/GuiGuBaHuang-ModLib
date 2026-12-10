using UnhollowerBaseLib;
using ModLib.Attributes;
using ModLib.Enum;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// Helper for managing custom UI elements.
    /// Provides utilities for opening, closing, and tracking custom UI windows.
    /// </summary>
    [ActionCat("UI")]
    public static class UIHelper
    {
        public static List<UICustomBase> UIs { get; } = new List<UICustomBase>();

        /// <summary>A small "?" button of a window: a message box with a title and a text (read when clicked: the language, the numbers now).</summary>
        public static UIItemButton AddHelpButton(this UICustomBase ui, float x, float y, Func<string> title, Func<string> content, float size = 26f)
        {
            var b = ui.AddButton(x, y, () => g.ui.MsgBox(title?.Invoke() ?? string.Empty, content?.Invoke() ?? string.Empty), "?");
            b.Size(size, size);
            b.Align(TextAnchor.MiddleCenter);
            return b;
        }

        private const float UI_DELTA_X_RATE = 0.0240f;
        private const float UI_DELTA_Y_RATE = 0.0240f;

        /// <summary>
        /// Gets the screen width from game settings.
        /// </summary>
        /// <returns>Screen width</returns>
        public static float GetSettingScreenWidth()
        {
            return g.data.globle.gameSetting.screenWidth;
        }

        /// <summary>
        /// Gets the screen height from game settings.
        /// </summary>
        /// <returns>Screen height</returns>
        public static float GetSettingScreenHeight()
        {
            return g.data.globle.gameSetting.screenHeight; ;
        }

        /// <summary>
        /// Gets the UI canvas width.
        /// </summary>
        /// <returns>Canvas width</returns>
        public static float GetUIScreenWidth()
        {
            return GetUICanvasSize().x;
        }

        /// <summary>
        /// Gets the UI canvas height.
        /// </summary>
        /// <returns>Canvas height</returns>
        public static float GetUIScreenHeight()
        {
            return GetUICanvasSize().y;
        }

        /// <summary>
        /// Size of the UI canvas for the current window size. The CanvasScaler sets the canvas size on its next update:
        /// right after a change of the window size (the game starts at 1280x720, then applies the saved resolution) the
        /// RectTransform still has the old size, and a window built then would be laid out for it. So the size is
        /// computed as the scaler will set it (ScaleWithScreenSize: the mode of the game, with Expand).
        /// </summary>
        internal static Vector2 GetUICanvasSize()
        {
            var scaler = g.ui.canvasScaler;
            if (scaler != null && scaler.enabled && scaler.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize &&
                Screen.width > 0 && Screen.height > 0 && scaler.referenceResolution.x > 0 && scaler.referenceResolution.y > 0)
            {
                var r = scaler.referenceResolution;
                float w = Screen.width, h = Screen.height, scale;
                switch (scaler.screenMatchMode)
                {
                    case UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand:
                        scale = Mathf.Min(w / r.x, h / r.y);
                        break;
                    case UnityEngine.UI.CanvasScaler.ScreenMatchMode.Shrink:
                        scale = Mathf.Max(w / r.x, h / r.y);
                        break;
                    default:
                        scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w / r.x, 2f), Mathf.Log(h / r.y, 2f), scaler.matchWidthOrHeight));
                        break;
                }
                if (scale > 0f) return new Vector2(w / scale, h / scale);
            }
            return g.ui.canvas.GetComponent<RectTransform>().sizeDelta;
        }

        /// <summary>
        /// The UI canvas still has the size of the previous window size (its CanvasScaler updates it on its next frame):
        /// an item placed or moved under a game item now keeps a wrong offset once the canvas is scaled.
        /// </summary>
        internal static bool IsUICanvasOutdated()
        {
            var size = g.ui.canvas.GetComponent<RectTransform>().sizeDelta;
            var expected = GetUICanvasSize();
            return Mathf.Abs(size.x - expected.x) > 1f || Mathf.Abs(size.y - expected.y) > 1f;
        }

        /// <summary>
        /// Width of the 16:9 box of the canvas (2.4.5), in its middle: the panels of the game keep this box on a window of
        /// another shape (16:10, 21:9...), the rest of the canvas is outside them. The grids of ModLib (UICover,
        /// UICustom1 / 2) and the steps GetUIDeltaX / Y are measured in it, so an item keeps its place on a panel.
        /// </summary>
        public static float GetUIBoxWidth() => Mathf.Min(GetUIScreenWidth(), GetUIScreenHeight() * (16f / 9f));

        /// <summary>Height of the 16:9 box of the canvas (2.4.5; GetUIBoxWidth).</summary>
        public static float GetUIBoxHeight() => Mathf.Min(GetUIScreenHeight(), GetUIScreenWidth() * (9f / 16f));

        internal static float GetTextDialogGridWidth() => GetUIBoxWidth();

        internal static float GetUIDeltaX(float gridWidth) => gridWidth * UI_DELTA_X_RATE;

        /// <summary>
        /// Gets the horizontal UI delta offset.
        /// </summary>
        /// <returns>Delta X</returns>
        public static float GetUIDeltaX()
        {
            // a step of the 16:9 box (2.4.5; was of the canvas: the columns spread out on a wide window)
            return GetUIDeltaX(GetUIBoxWidth());
        }

        /// <summary>
        /// Gets the vertical UI delta offset.
        /// </summary>
        /// <returns>Delta Y</returns>
        public static float GetUIDeltaY()
        {
            // a step of the 16:9 box (2.4.5; was of the canvas: the rows spread out on a high window)
            return GetUIBoxHeight() * UI_DELTA_Y_RATE;
        }

        /// <summary>
        /// Opens UI with safe error handling.
        /// </summary>
        /// <typeparam name="T">UI type</typeparam>
        /// <param name="g">UI manager</param>
        /// <param name="t">UI type base</param>
        /// <returns>Opened UI</returns>
        public static T OpenUISafe<T>(this UIMgr g, UIType.UITypeBase t) where T : UIBase
        {
            var ui = g.OpenUI<T>(t);
            //...
            return ui;
        }

        /// <summary>
        /// Checks if UI is currently open (see <see cref="IsExists"/>).
        /// </summary>
        /// <param name="g">UI manager</param>
        /// <param name="t">UI type</param>
        /// <returns>True if open</returns>
        public static bool HasUI(this UIMgr g, UIType.UITypeBase t)
        {
            return g.GetUI(t).IsExists();
        }

        /// <summary>
        /// Checks if UI exists and is active.
        /// A UI destroyed by the game (closed, scene changed) keeps its C# wrapper: it is not null for <c>?.</c>,
        /// but reading its gameObject throws an Il2Cpp NullReferenceException. Such a UI is not open.
        /// </summary>
        /// <param name="ui">UI instance</param>
        /// <returns>True if exists</returns>
        public static bool IsExists(this UIBase ui)
        {
            if (ui == null)
                return false;
            try
            {
                // Unity's == also tells a destroyed object from a live one
                var go = ui.gameObject;
                return go != null && go.active;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Shows a message box dialog.
        /// </summary>
        /// <param name="g">UI manager</param>
        /// <param name="title">Title text</param>
        /// <param name="content">Content text</param>
        /// <param name="type">Button type</param>
        /// <param name="onYesCall">Yes button callback</param>
        /// <param name="onNoCall">No button callback</param>
        public static void MsgBox(this UIMgr g, string title, string content, MsgBoxButtonEnum type = MsgBoxButtonEnum.Ok, Action onYesCall = null, Action onNoCall = null)
        {
            var uiConfirm = g.OpenUISafe<UICheckPopup>(UIType.CheckPopup);
            uiConfirm.InitData(title, content, type.Parse<int>(),
                ActionHelper.TracedIl2Action(() => onYesCall?.Invoke()),
                ActionHelper.TracedIl2Action(() => onNoCall?.Invoke()));
            // icons: the texts again through Set (a TextMeshPro twin when they have a sprite; the popup is reused)
            uiConfirm.textTitle?.Set(title);
            uiConfirm.textContent?.Set(content);
            // the popup type 2/3 labels its buttons "Enable"/"Disable": a question needs Yes/No (game texts)
            if (type == MsgBoxButtonEnum.YesNo || type == MsgBoxButtonEnum.YesNoCancel)
            {
                if (uiConfirm.textBtn1 != null) uiConfirm.textBtn1.text = GameTool.LS("common_shi");
                if (uiConfirm.textBtn2 != null) uiConfirm.textBtn2.text = GameTool.LS("common_fou");
                if (type == MsgBoxButtonEnum.YesNoCancel && uiConfirm.textBtn3 != null) uiConfirm.textBtn3.text = GameTool.LS("common_quxiao");
            }
            // a message (one button): "OK", not "Yes"
            else if (type == MsgBoxButtonEnum.Ok && uiConfirm.textBtn1 != null) uiConfirm.textBtn1.text = GameTool.LS("common_queding");
        }

        /// <summary>
        /// Updates all custom UIs matching predicate.
        /// </summary>
        /// <param name="predicate">Filter predicate (null = all)</param>
        public static void UpdateAllUI(Func<UICustomBase, bool> predicate = null)
        {
            if (predicate == null)
                predicate = (x) => true;
            foreach (var ui in UIs.Where(predicate).ToArray())
            {
                try
                {
                    if (IsAlive(ui))
                        ui?.UpdateUI();
                    else
                        ui?.Dispose();
                }
                catch
                {
                    ui?.Dispose();
                }
            }
        }

        /// <summary>
        /// The game UI of a cover / custom UI is still open: the same instance (a UI opened again is a new instance:
        /// the cover of the old one is stale).
        /// </summary>
        public static bool IsAlive(UICustomBase ui)
        {
            try
            {
                var b = ui?.UIBase;
                if (b == null || b.gameObject == null || !g.ui.HasUI(b.uiType)) return false;
                var cur = g.ui.GetUI(b.uiType);
                return cur != null && cur.Pointer == b.Pointer;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Disposes the covers / custom UIs whose game UI was closed (every 100 ms, ModUIEvent): without it a cover
        /// that is not auto-updated stayed in UIs forever with its destroyed Unity objects (memory leak, stale covers
        /// returned by GetUICustomBase).
        /// </summary>
        public static int DisposeClosedUI()
        {
            var n = 0;
            foreach (var ui in UIs.ToArray())
            {
                if (IsAlive(ui)) continue;
                try { ui.Dispose(); } catch { UIs.Remove(ui); }
                n++;
            }
            return n;
        }

        /// <summary>
        /// Gets all custom UIs of specified type.
        /// </summary>
        /// <param name="uiType">UI type</param>
        /// <returns>List of custom UIs</returns>
        public static List<UICustomBase> GetUICustomBase(UIType.UITypeBase uiType)
        {
            return UIs.Where(x => x.UITypeName == uiType.uiName && IsAlive(x)).ToList();
        }

        /// <summary>
        /// Disposes all UIs in collection.
        /// </summary>
        /// <param name="uis">UIs to dispose</param>
        public static void Dispose(this IEnumerable<UICustomBase> uis)
        {
            foreach (var ui in uis)
            {
                ui.Dispose();
            }
        }

        /// <summary>The 4 corners of a rect in world space (bottom-left, top-left, top-right, bottom-right).</summary>
        public static Vector3[] GetWorldCorners(this RectTransform rt)
        {
            var c = new Il2CppStructArray<Vector3>(4);
            rt.GetWorldCorners(c);
            return new[] { c[0], c[1], c[2], c[3] };
        }
    }
}