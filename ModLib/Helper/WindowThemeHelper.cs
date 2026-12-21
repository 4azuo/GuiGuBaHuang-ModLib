using ModLib.Object;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Helper
{
    /// <summary>
    /// Lays the picture of a WindowTheme on the big window (UITextInfoLong, UICustom1; 2.4.16, from Taoist 6.6.7): the
    /// picture becomes the first child of the parchment (Root/Image: under the title, the buttons and every item of the
    /// window) and the parchment of the game is hidden (its Image only), so its paper and edges do not show around the
    /// picture. A window without a theme (or whose picture cannot be loaded) shows the parchment again.
    /// </summary>
    public static class WindowThemeHelper
    {
        /// <summary>The name of the object holding the pictures in the parchment.</summary>
        public const string HOLDER_NAME = "ModLib_WindowTheme";

        /// <summary>The shadow of the parchment of the game at its right (units of the window): not paper.</summary>
        public const float PARCHMENT_SHADOW = 54f;

        /// <summary>The shadow of the parchment at its bottom (the pictures ran under the paper; measured on the screen).</summary>
        public const float PARCHMENT_SHADOW_BOTTOM = 90f;

        /// <summary>The sizes of the last picture laid (tests).</summary>
        public static string LastLayout { get; private set; }

        /// <summary>The theme of the big window shown now (tests): null when none.</summary>
        public static string ThemeShown { get; private set; }

        // made at its first use: a Unity type in the static constructor breaks the unit tests (no Unity there)
        private static Dictionary<string, Sprite> _pictures;
        private static Dictionary<string, Sprite> Pictures => _pictures ?? (_pictures = new Dictionary<string, Sprite>());

        /// <summary>The picture of a theme (cached; null when the game has none of this name).</summary>
        public static Sprite PictureOf(WindowTheme t)
        {
            if (t?.Picture == null) return null;
            if (Pictures.TryGetValue(t.Picture, out var s) && s != null) return s;
            try { s = g.res.Load<Sprite>("Texture/BG/" + t.Picture); }
            catch (Exception ex) { DebugHelper.WriteLine($"WindowThemeHelper: theme {t.Name}: {ex.Message}"); s = null; }
            Pictures[t.Picture] = s;
            return s;
        }

        /// <summary>
        /// Lays the picture of a theme on the big window open now (null: none, the parchment of the game shown); the
        /// picture of a window before it is taken away.
        /// </summary>
        public static void Decorate(WindowTheme theme)
        {
            ThemeShown = null;
            try
            {
                var ui = g.ui.GetUI(UIType.TextInfoLong);
                var parchment = ui?.transform.Find("Root/Image");
                if (parchment == null) return;
                var old = parchment.Find(HOLDER_NAME);
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
                var paper = parchment.GetComponent<Image>();
                if (paper != null) paper.enabled = true;
                if (theme == null) return;
                var sprite = PictureOf(theme);
                if (sprite == null) return;
                var baseSprite = theme.Base == null ? null : PictureOf(theme.Base);
                // a see-through picture without a paper of its own (Base) keeps the parchment under it
                if (paper != null) paper.enabled = theme.Alpha < 1f && baseSprite == null;
                // one holder at the centre of the parchment: the paper of the theme (Base), then its picture
                var go = new GameObject(HOLDER_NAME);
                var holder = go.AddComponent<RectTransform>();
                go.transform.SetParent(parchment, false);
                go.transform.SetAsFirstSibling();
                holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 0.5f);
                holder.sizeDelta = Vector2.zero;
                holder.anchoredPosition = Vector2.zero;
                // the paper seen: the picture of the parchment has its shadow at the right and the bottom (measured on the
                // screen)
                var area = parchment.GetComponent<RectTransform>().rect;
                area = new UnityEngine.Rect(area.xMin, area.yMin + PARCHMENT_SHADOW_BOTTOM, area.width - PARCHMENT_SHADOW, area.height - PARCHMENT_SHADOW_BOTTOM);
                if (baseSprite != null) Lay(go.transform, theme.Base, baseSprite, area, "Base");
                var rt = Lay(go.transform, theme, sprite, area, "Picture");
                ThemeShown = theme.Name;
                LastLayout = $"{theme.Name}: picture {sprite.rect.width}x{sprite.rect.height} (texture rect {sprite.textureRect.width}x{sprite.textureRect.height}, ppu {sprite.pixelsPerUnit}), parchment {area.width}x{area.height} scale {parchment.lossyScale.x:0.###}, size {rt.sizeDelta.x:0}x{rt.sizeDelta.y:0} at {rt.anchoredPosition.x:0},{rt.anchoredPosition.y:0}, base {theme.Base?.Picture ?? "none"}, parchment shown {paper != null && paper.enabled}, images of the window: {ImagesOf(ui.transform)}";
            }
            catch (Exception ex)
            {
                DebugHelper.WriteIgnoredError("WindowThemeHelper.Decorate", ex);
            }
        }

        /// <summary>
        /// Lays a picture in the holder (at the centre of the parchment): the part Fit of the picture on its box in the
        /// paper of the parchment (Inset), the scale of each axis, the picture moved so the centre of the part is on the
        /// centre of the box.
        /// </summary>
        private static RectTransform Lay(Transform holder, WindowTheme theme, Sprite sprite, UnityEngine.Rect area, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, theme.Alpha);
            float w = sprite.rect.width, h = sprite.rect.height;
            var f = theme.Fit ?? new[] { 0f, 0f, w, h };
            var ins = theme.Inset ?? new float[4];
            // the box of the part in the parchment (y up)
            float bl = area.xMin + ins[0], br = area.xMax - ins[2], bt = area.yMax - ins[1], bb = area.yMin + ins[3];
            var sx = (br - bl) / Math.Max(1f, f[2] - f[0]);
            var sy = (bt - bb) / Math.Max(1f, f[3] - f[1]);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w * sx, h * sy);
            rt.anchoredPosition = new Vector2((bl + br) / 2f - ((f[0] + f[2]) / 2f - w / 2f) * sx, (bt + bb) / 2f + ((f[1] + f[3]) / 2f - h / 2f) * sy);
            return rt;
        }

        /// <summary>The images drawn by the window itself, outside the parchment (tests: what still shows around a picture).</summary>
        private static string ImagesOf(Transform root)
        {
            var list = new List<string>();
            foreach (var img in root.GetComponentsInChildren<Image>(false))
            {
                if (!img.enabled || img.sprite == null) continue;
                var path = img.transform.name;
                for (var p = img.transform.parent; p != null && p != root; p = p.parent) path = p.name + "/" + path;
                if (path.Contains("Root/Image/")) continue;
                var r = img.rectTransform.rect;
                list.Add($"{path} ({img.sprite.name} {r.width:0}x{r.height:0})");
            }
            return list.Count == 0 ? "none" : string.Join("; ", list);
        }
    }
}
