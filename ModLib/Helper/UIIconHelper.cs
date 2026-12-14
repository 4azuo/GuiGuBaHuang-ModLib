using System;
using System.Collections.Generic;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// Small icons drawn by code (2.4.8; no file, no atlas of the game): a disc with a check mark, '!', a cross, three dots,
    /// 'i', and a folder. For the windows and menus of ModLib (UIPopupMenu, the check window of the signed mods): a sprite
    /// of ICON_SIZE pixels, drawn once, kept for the whole game.
    /// </summary>
    public static class UIIconHelper
    {
        public enum Icon
        {
            /// <summary>Green disc, white check mark (passed, confirmed).</summary>
            Ok,
            /// <summary>Amber disc, white '!' (warning).</summary>
            Warning,
            /// <summary>Red disc, white cross (failed, danger).</summary>
            Danger,
            /// <summary>Grey disc, three white dots (not ended).</summary>
            Pending,
            /// <summary>Blue disc, white 'i' (information).</summary>
            Info,
            /// <summary>A tan folder.</summary>
            Folder,
        }

        /// <summary>Side of the icons (pixels).</summary>
        public const int ICON_SIZE = 64;

        /// <summary>The icons drawn (a nested class: its Unity types load only when an icon is needed; the unit tests load the helpers without Unity).</summary>
        private static class Drawn
        {
            public static readonly Dictionary<Icon, Sprite> Sprites = new Dictionary<Icon, Sprite>();
        }

        /// <summary>The sprite of an icon (drawn the first time).</summary>
        public static Sprite Get(Icon icon)
        {
            if (Drawn.Sprites.TryGetValue(icon, out var s) && s != null) return s;
            var tex = new Texture2D(ICON_SIZE, ICON_SIZE, TextureFormat.RGBA32, false);
            for (var y = 0; y < ICON_SIZE; y++)
                for (var x = 0; x < ICON_SIZE; x++)
                {
                    var (r, g, b, a) = Pixel(icon, x + 0.5f, y + 0.5f);
                    tex.SetPixel(x, y, new Color(r, g, b, a));
                }
            tex.Apply();
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            s = Sprite.Create(tex, new Rect(0, 0, ICON_SIZE, ICON_SIZE), new Vector2(0.5f, 0.5f));
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Drawn.Sprites[icon] = s;
            return s;
        }

        /// <summary>The color of a pixel of an icon (pure: r, g, b, a in 0..1; x, y from the bottom left corner).</summary>
        public static (float r, float g, float b, float a) Pixel(Icon icon, float px, float py)
        {
            const float c = ICON_SIZE / 2f, radius = c - 2f, thick = 4.2f;
            if (icon == Icon.Folder)
            {
                //the body and its tab, a darker edge, a lighter flap
                var body = RoundRectDistance(px, py, 32f, 27f, 27f, 18f, 5f);
                var tab = RoundRectDistance(px, py, 19f, 45f, 12f, 6f, 3f);
                var shape = Math.Min(body, tab);
                var flap = RoundRectDistance(px, py, 32f, 22f, 27f, 13f, 4f);
                var alpha = Clamp01(0.5f - shape);
                float fr = 0.86f, fg = 0.66f, fb = 0.30f;
                if (flap <= 0f) { fr = 0.95f; fg = 0.78f; fb = 0.42f; }
                var edge = Clamp01(shape + 3f);
                return (Lerp(fr, fr * 0.55f, edge), Lerp(fg, fg * 0.55f, edge), Lerp(fb, fb * 0.55f, edge), alpha);
            }
            float r, g, b;
            switch (icon)
            {
                case Icon.Ok: r = 0.15f; g = 0.62f; b = 0.25f; break;
                case Icon.Warning: r = 0.93f; g = 0.62f; b = 0.08f; break;
                case Icon.Danger: r = 0.82f; g = 0.14f; b = 0.10f; break;
                case Icon.Info: r = 0.18f; g = 0.42f; b = 0.78f; break;
                default: r = 0.55f; g = 0.55f; b = 0.55f; break;
            }
            var d = (float)Math.Sqrt((px - c) * (px - c) + (py - c) * (py - c));
            var a = Clamp01(radius - d + 0.5f);
            float glyph;
            switch (icon)
            {
                case Icon.Ok: glyph = Math.Min(SegmentDistance(px, py, 17f, 33f, 27f, 22f), SegmentDistance(px, py, 27f, 22f, 47f, 43f)); break;
                case Icon.Warning: glyph = Math.Min(SegmentDistance(px, py, c, 48f, c, 29f), Dot(px, py, c, 17f)); break;
                case Icon.Danger: glyph = Math.Min(SegmentDistance(px, py, 21f, 21f, 43f, 43f), SegmentDistance(px, py, 21f, 43f, 43f, 21f)); break;
                case Icon.Info: glyph = Math.Min(SegmentDistance(px, py, c, 16f, c, 35f), Dot(px, py, c, 46f)); break;
                default: glyph = Math.Min(Dot(px, py, 19f, c), Math.Min(Dot(px, py, c, c), Dot(px, py, 45f, c))); break;
            }
            var w = Clamp01(thick - glyph + 0.5f);
            //a darker rim
            var rim = Clamp01(d - (radius - 4f)) * 0.45f;
            r = Lerp(r * (1f - rim), 1f, w);
            g = Lerp(g * (1f - rim), 1f, w);
            b = Lerp(b * (1f - rim), 1f, w);
            return (r, g, b, a);
        }

        /// <summary>The distance of a point to a segment.</summary>
        public static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            var len = dx * dx + dy * dy;
            var t = len <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((px - ax) * dx + (py - ay) * dy) / len));
            float ex = px - (ax + t * dx), ey = py - (ay + t * dy);
            return (float)Math.Sqrt(ex * ex + ey * ey);
        }

        /// <summary>The signed distance of a point to a rounded rectangle (centre, half sizes, corner radius): negative inside.</summary>
        public static float RoundRectDistance(float px, float py, float cx, float cy, float hw, float hh, float radius)
        {
            var qx = Math.Abs(px - cx) - (hw - radius);
            var qy = Math.Abs(py - cy) - (hh - radius);
            var ox = Math.Max(qx, 0f);
            var oy = Math.Max(qy, 0f);
            return (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0f) - radius;
        }

        /// <summary>A round dot (the stroke of the glyphs makes its radius).</summary>
        private static float Dot(float px, float py, float x, float y) => Math.Max(0f, (float)Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y)) - 1.5f);

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
