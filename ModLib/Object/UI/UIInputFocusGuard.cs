using ModLib.Helper;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ModLib.Object
{
    /// <summary>
    /// Keeps the focus of the text inputs of the mods (UIItemInput). The game gives the selection back to a button of its
    /// window (the OK button of UITextInfoLong, "G:btnOK") as soon as an input is selected: the caret showed for a frame,
    /// nothing could be typed (Taoist, destiny filters of the character creation; every UICustom1 with an input).
    /// EventSystem.SetSelectedGameObject is patched once (prefix): while an input of a mod is selected, a new selection
    /// is refused unless the player clicks on it (the mouse pressed over that object) or the selection is cleared.
    /// </summary>
    public static class UIInputFocusGuard
    {
        private static readonly HashSet<IntPtr> _inputs = new HashSet<IntPtr>();
        private static bool _patched;

        /// <summary>Refusals written to the log (the first ones only).</summary>
        private static int _logged;

        /// <summary>An input of a mod: its focus is kept (UIItemInput registers its InputField).</summary>
        public static void Register(InputField input)
        {
            if (input == null) return;
            _inputs.Add(input.gameObject.Pointer);
            Patch();
        }

        /// <summary>The input destroyed with its window.</summary>
        public static void Unregister(InputField input)
        {
            try
            {
                if (input != null) _inputs.Remove(input.gameObject.Pointer);
            }
            catch
            {
                // already destroyed
            }
        }

        /// <summary>The selection may move from <paramref name="current"/> to <paramref name="next"/>.</summary>
        public static bool IsAllowed(GameObject current, GameObject next)
        {
            if (current == null || next == null || current.Pointer == next.Pointer) return true;
            if (!_inputs.Contains(current.Pointer)) return true;
            // the player clicks on the object: the input is left
            return (Input.GetMouseButton(0) || Input.GetMouseButton(1)) && IsUnderPointer(next);
        }

        private static bool IsUnderPointer(GameObject go)
        {
            var rt = go.transform as RectTransform;
            if (rt == null) return true;
            var canvas = go.GetComponentInParent<Canvas>()?.rootCanvas;
            var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, cam);
        }

        private static void Patch()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var h = new HarmonyLib.Harmony("ModLib.UIInputFocusGuard");
                h.Patch(HarmonyLib.AccessTools.Method(typeof(EventSystem), nameof(EventSystem.SetSelectedGameObject), new[] { typeof(GameObject), typeof(BaseEventData) }),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(UIInputFocusGuard), nameof(SetSelectedPrefix)));
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"UIInputFocusGuard.Patch: {ex.Message}");
            }
        }

        /// <summary>A selection taken from an input of a mod without a click on the new object: refused.</summary>
        private static bool SetSelectedPrefix(EventSystem __instance, GameObject __0)
        {
            try
            {
                if (_inputs.Count == 0 || __instance == null) return true;
                var current = __instance.currentSelectedGameObject;
                if (IsAllowed(current, __0)) return true;
                if (_logged < 3)
                {
                    _logged++;
                    DebugHelper.WriteLine($"UIInputFocusGuard: the focus of {current.name} kept (selection of {__0.name} refused)");
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }
}
