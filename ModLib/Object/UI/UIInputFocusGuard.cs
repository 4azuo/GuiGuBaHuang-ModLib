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
    /// While the player types in such an input, the keys read by the game (UnityEngine.Input.GetKey / GetKeyDown / GetKeyUp
    /// of a KeyCode, InputSDK.GetKey / GetKeyDown / GetKeyUp of a button) answer "not pressed": its shortcuts (bag,
    /// character, map moves...) no longer fire for the letters typed.
    /// </summary>
    public static class UIInputFocusGuard
    {
        private static readonly HashSet<IntPtr> _inputs = new HashSet<IntPtr>();
        private static bool _patched;

        /// <summary>Refusals written to the log (the first ones only).</summary>
        private static int _logged;

        /// <summary>Frame of the last look at the selection (Typing is read once a frame: the keys are read many times).</summary>
        private static int _typingFrame = -1;
        private static bool _typing;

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

        /// <summary>
        /// The player types in an input of a mod: one of them is selected and has the caret (looked at once a frame).
        /// </summary>
        public static bool Typing
        {
            get
            {
                if (_inputs.Count == 0) return false;
                var frame = Time.frameCount;
                if (frame == _typingFrame) return _typing;
                _typingFrame = frame;
                _typing = false;
                try
                {
                    var go = EventSystem.current?.currentSelectedGameObject;
                    if (go != null && _inputs.Contains(go.Pointer))
                        _typing = go.activeInHierarchy && (go.GetComponent<InputField>()?.isFocused ?? false);
                }
                catch (Exception)
                {
                    _typing = false;
                }
                return _typing;
            }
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
            // the keys of the game: each patched on its own (one missing does not stop the others)
            var keyPrefix = new HarmonyLib.HarmonyMethod(typeof(UIInputFocusGuard), nameof(KeyPrefix));
            foreach (var name in new[] { nameof(Input.GetKey), nameof(Input.GetKeyDown), nameof(Input.GetKeyUp) })
            {
                PatchKey(typeof(Input), name, typeof(KeyCode), keyPrefix);
                PatchKey(typeof(InputSDK), name, typeof(InputButton), keyPrefix);
            }
        }

        private static void PatchKey(Type type, string name, Type arg, HarmonyLib.HarmonyMethod prefix)
        {
            try
            {
                var m = HarmonyLib.AccessTools.Method(type, name, new[] { arg });
                if (m == null) { DebugHelper.WriteLine($"UIInputFocusGuard: {type.Name}.{name}({arg.Name}) not found"); return; }
                new HarmonyLib.Harmony("ModLib.UIInputFocusGuard").Patch(m, prefix: prefix);
            }
            catch (Exception ex)
            {
                DebugHelper.WriteLine($"UIInputFocusGuard: {type.Name}.{name}: {ex.Message}");
            }
        }

        /// <summary>A key of the game read while the player types in an input of a mod: not pressed.</summary>
        private static bool KeyPrefix(ref bool __result)
        {
            try
            {
                if (!Typing) return true;
                __result = false;
                return false;
            }
            catch (Exception)
            {
                return true;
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
