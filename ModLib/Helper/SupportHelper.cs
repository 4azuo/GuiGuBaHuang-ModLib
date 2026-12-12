using ModLib.Attributes;
using ModLib.Mod;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// Support pages of the mods (Ko-fi, Patreon...): a mod made with ModLib gives its own with fields of its entry class:
    ///   namespace MOD_&lt;id&gt; { public class ModMain ... {
    ///       public static readonly string[] SUPPORT_URLS = { "https://ko-fi.com/me", "https://www.patreon.com/me" }; //the pages
    ///       public static readonly string[] SUPPORT_IMAGES = { "kofi-qr.png", "patreon.png" }; //optional: image of ModImg of the mod for each page (same order; null: none)
    ///       public const string SUPPORT_NAME = "My Mod";               //optional: the name shown (LICENSE_NAME, else the mod id)
    ///       public const string SUPPORT_INFO = "mymod_support_info";   //optional: localText key: a few words about the mod / what the support gives
    ///   } }
    /// One page only: SUPPORT_URL / SUPPORT_QR (string constants, before ModLib 2.4.8) still work.
    /// ModLib gives its own too (entry class of ModLib). The title screen gets one "Support" button in its bottom-right corner
    /// when a mod gives one; its window shows the chosen mod only (QR codes of several mods side by side are hard to scan:
    /// the phone reads the wrong one): the mods listed on the left in the order of the mod list of the game, the name, the
    /// words and the pages of the chosen one on the right, side by side, each with its image (a QR code, a banner), its
    /// address and its button. The window opens by itself once a day (the first title screen of the day). LicenseHelper uses
    /// the first page too when LICENSE_SUPPORT_URL / LICENSE_QR are not set.
    /// </summary>
    [ActionCat("Support")]
    public static class SupportHelper
    {
        /// <summary>Constants (string) of the entry class MOD_&lt;id&gt;.ModMain (SUPPORT_URL / SUPPORT_QR: one page only).</summary>
        public const string CONST_URL = "SUPPORT_URL", CONST_QR = "SUPPORT_QR", CONST_NAME = "SUPPORT_NAME", CONST_INFO = "SUPPORT_INFO";
        /// <summary>Static fields (string[]) of the entry class: the pages and their images, in the same order (2.4.8+).</summary>
        public const string FIELD_URLS = "SUPPORT_URLS", FIELD_IMAGES = "SUPPORT_IMAGES";
        /// <summary>Height of the row of images of the window, the side of a QR code (UI units).</summary>
        public const float QR_SIZE = 300f;
        /// <summary>Widest image of a page (a banner; UI units: its height from the picture).</summary>
        public const float IMAGE_MAX_WIDTH = 420f;
        /// <summary>Space between two pages (UI units).</summary>
        public const float PAGE_GAP = 60f;

        /// <summary>A support page of a mod.</summary>
        public class Page
        {
            /// <summary>The page.</summary>
            public string Url { get; set; }
            /// <summary>Image of ModImg of the mod (a QR code of the page, a banner); null: none.</summary>
            public string Image { get; set; }
        }

        /// <summary>The support pages of a mod.</summary>
        public class Info
        {
            /// <summary>Id of the mod.</summary>
            public string ModId { get; set; }
            /// <summary>Name shown in the window.</summary>
            public string Name { get; set; }
            /// <summary>The pages, shown side by side (at least one).</summary>
            public List<Page> Pages { get; set; } = new List<Page>();
            /// <summary>The first page.</summary>
            public string Url => Pages.FirstOrDefault()?.Url;
            /// <summary>Image of the first page (its QR code); null: none.</summary>
            public string QrImage => Pages.FirstOrDefault()?.Image;
            /// <summary>localText key: a few words about the mod / what the support gives; null: none.</summary>
            public string InfoKey { get; set; }
        }

        #region pure (unit tests)

        /// <summary>The value of a static string[] field of a type (readonly or not); null without it.</summary>
        public static string[] ReadStringArray(Type entry, string name)
        {
            var f = entry?.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (f == null || f.FieldType != typeof(string[])) return null;
            try { return (string[])f.GetValue(null); }
            catch (Exception ex) { DebugHelper.WriteLine($"Support: {entry.FullName}.{name} not read: {ex.Message}"); return null; }
        }

        /// <summary>The support pages of an entry class: SUPPORT_URLS + SUPPORT_IMAGES, else SUPPORT_URL + SUPPORT_QR; empty: none.</summary>
        public static List<Page> ReadPages(Type entry)
        {
            var urls = ReadStringArray(entry, FIELD_URLS);
            var images = ReadStringArray(entry, FIELD_IMAGES);
            if (urls == null)
            {
                urls = new[] { LicenseHelper.ReadStringConst(entry, CONST_URL) };
                images = new[] { LicenseHelper.ReadStringConst(entry, CONST_QR) };
            }
            var pages = new List<Page>();
            for (var i = 0; i < urls.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(urls[i])) continue;
                var img = images != null && i < images.Length ? images[i] : null;
                pages.Add(new Page { Url = urls[i].Trim(), Image = string.IsNullOrWhiteSpace(img) ? null : img.Trim() });
            }
            return pages;
        }

        #endregion

        //the support pages read (when ModLib lists the cache types of the mods)
        private static readonly List<Info> _mods = new List<Info>();

        /// <summary>The mods that give a support page, in the order of the mod list of the game.</summary>
        public static IReadOnlyList<Info> Mods => Ordered();

        /// <summary>The support page of a mod; null: none, or not read yet.</summary>
        public static Info Get(string modId) => _mods.FirstOrDefault(x => string.Equals(x.ModId, modId, StringComparison.OrdinalIgnoreCase));

        /// <summary>Reads the SUPPORT_* fields of the entry class of a mod (once per mod); null: no support page.</summary>
        public static Info Read(string modId, Type entry)
        {
            if (string.IsNullOrEmpty(modId) || entry == null) return null;
            var known = Get(modId);
            if (known != null) return known;
            var pages = ReadPages(entry);
            if (pages.Count == 0)
            {
                DebugHelper.WriteLine($"Support: {modId} gives no {FIELD_URLS} / {CONST_URL} ({entry.FullName})");
                return null;
            }
            var info = new Info
            {
                ModId = modId,
                Pages = pages,
                InfoKey = LicenseHelper.ReadStringConst(entry, CONST_INFO),
                Name = LicenseHelper.ReadStringConst(entry, CONST_NAME) ?? LicenseHelper.ReadStringConst(entry, LicenseHelper.CONST_NAME) ?? modId,
            };
            _mods.Add(info);
            DebugHelper.WriteLine($"Support: {modId} ({info.Name}) {string.Join(" ", pages.Select(p => p.Url))}");
            return info;
        }

        //the pages in the order of the mod list of the game (the mods not in it last, in the order they were read)
        private static List<Info> Ordered()
        {
            var order = new List<string>();
            try
            {
                foreach (var m in g.mod.allModPaths)
                    order.Add(m.t1);
            }
            catch { }
            return _mods.Select((x, i) => new { x, i })
                .OrderBy(a =>
                {
                    var k = order.FindIndex(id => string.Equals(id, a.x.ModId, StringComparison.OrdinalIgnoreCase));
                    return k < 0 ? int.MaxValue : k;
                })
                .ThenBy(a => a.i)
                .Select(a => a.x)
                .ToList();
        }

        /// <summary>The support window (null: not open). Tests.</summary>
        public static UICustom1 Window { get; private set; }

        /// <summary>The gold frame around the chosen mod of the list of the window (null: one mod, no list). Tests.</summary>
        public static UIItemImage ListGlow { get; private set; }

        /// <summary>
        /// The "Support" button of the title screen and the window of the day (false, 2.4.8: off, links to donation pages
        /// in a game may break the rules of the game's publisher; the pages are still read and OpenWindow still works).
        /// </summary>
        public static bool TitleEnabled { get; set; } = false;

        /// <summary>The "Support" button of the title screen (null: none). Tests.</summary>
        public static UIItemButton TitleButton { get; private set; }

        /// <summary>Title screen: the "Support" button in its bottom-right corner, when a mod gives a support page.</summary>
        public static void AddTitleButton()
        {
            TitleButton = null;
            if (!TitleEnabled || _mods.Count == 0) return;
            TitleButton = TitleModHelper.AddCornerButton(GameTool.LS("libtxt999990061"), () => OpenWindow(0));
        }

        /// <summary>
        /// Title screen: opens the support window once a day (the first title screen of the day, local date saved in the
        /// global cache: ModTitleEvent.SupportShownDate), when a mod gives a support page. True: opened.
        /// </summary>
        public static bool ShowDaily()
        {
            var cache = ModTitleEvent.Instance;
            if (!TitleEnabled || _mods.Count == 0 || cache == null) return false;
            var today = DateTime.Now.ToString("yyyy-MM-dd");
            if (cache.SupportShownDate == today) return false;
            cache.SupportShownDate = today;
            CacheHelper.SaveGlobalCache(cache);
            DebugHelper.WriteLine($"Support: window of the day ({today})");
            OpenWindow(0);
            return true;
        }

        /// <summary>The support window, on the mod of index <paramref name="selected"/> (of <see cref="Mods"/>).</summary>
        public static void OpenWindow(int selected)
        {
            if (_mods.Count == 0) return;
            UICustom1.WhenFree(() =>
            {
                var title = GameTool.LS("libtxt999990061");
                Window = new UICustom1(title, string.Empty, () => Window = null);
                try
                {
                    ShowTitle(Window, title);
                    BuildWindow(Window, Ordered(), selected);
                }
                catch (Exception ex) { DebugHelper.WriteLine(ex); }
            });
        }

        //the title of the window shown whatever its length (the title text of the game wraps, then cuts what does not fit)
        private static void ShowTitle(UICustom1 ui, string title)
        {
            foreach (var t in ui.UI.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                if (t.text != title) continue;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.gameObject.SetActive(true);
            }
        }

        private static void BuildWindow(UICustom1 ui, List<Info> mods, int selected)
        {
            selected = Math.Max(0, Math.Min(selected, mods.Count - 1));
            var info = mods[selected];
            var brown = new Color(0.35f, 0.24f, 0.13f);
            var red = new Color(0.45f, 0.12f, 0.08f);
            float left = ui.MinWidth + 30f, right = ui.MaxWidth - 30f, top = ui.MinHeight - 20f;

            UIItemText Block(float x, float y0, float w, float h, string text, int size, Color color, TextAnchor anchor, FontStyle style = FontStyle.Normal)
            {
                var t = ui.AddText(x, y0 - h / 2f, text);
                t.Align(anchor, VerticalWrapMode.Overflow, HorizontalWrapMode.Wrap).Format(color, size, style);
                t.Item.rectTransform.sizeDelta = new Vector2(w, h);
                return t;
            }

            //top, over the whole width: who the window is for
            Block((left + right) / 2f, top, right - left, 30f, GameTool.LS("libtxt999990065"), 18, red, TextAnchor.MiddleCenter, FontStyle.Bold);
            top -= 50f;

            //left: the mods (only when several), the chosen one framed by the pulsing gold frame (UIGlowHelper)
            if (mods.Count > 1)
            {
                var bx = left + 130f;
                UIItemBase chosen = null;
                for (var i = 0; i < mods.Count; i++)
                {
                    var k = i;
                    var b = ui.AddButton(bx, top - 20f - i * 46f, () => { ui.Clear(); BuildWindow(ui, mods, k); }, mods[k].Name)
                        .Size(240f, 38f).Align(TextAnchor.MiddleCenter);
                    if (k == selected) chosen = b;
                }
                ListGlow = UIGlowHelper.Add(ui, 240f, 38f);
                UIGlowHelper.Place(ListGlow, chosen);
                ui.IsAutoUpdate = true;
                left += 290f;
            }
            else ListGlow = null;

            //right of the list: the chosen mod, its words, its pages
            var cx = (left + right) / 2f;
            var width = right - left;
            var y = top;
            Block(cx, y, width, 30f, info.Name, 22, Color.black, TextAnchor.MiddleCenter, FontStyle.Bold);
            y -= 36f;
            if (!string.IsNullOrEmpty(info.InfoKey) && LocalTextHelper.HasText(info.InfoKey))
            {
                Block(cx, y, Math.Min(width, 640f), 70f, GameTool.LS(info.InfoKey), 16, brown, TextAnchor.UpperCenter);
                y -= 78f;
            }
            //the pages side by side in one row: each image at most QR_SIZE high and IMAGE_MAX_WIDTH wide (its shape kept),
            //under it the address and the button; the row made smaller when it does not fit
            var sprites = info.Pages.Select(p => Image(info.ModId, p.Image)).ToList();
            var sizes = sprites.Select(s =>
            {
                if (s == null) return new Vector2(Math.Min(QR_SIZE, IMAGE_MAX_WIDTH), 0f);
                var aspect = s.rect.width / Math.Max(1f, s.rect.height);
                var w = Math.Min(IMAGE_MAX_WIDTH, QR_SIZE * aspect);
                return new Vector2(w, w / aspect);
            }).ToList();
            var rowWidth = sizes.Sum(v => v.x) + PAGE_GAP * (sizes.Count - 1);
            var scale = Math.Min(1f, (width - 20f) / Math.Max(1f, rowWidth));
            var rowHeight = sizes.Max(v => v.y) * scale;
            var px0 = cx - rowWidth * scale / 2f;
            for (var i = 0; i < info.Pages.Count; i++)
            {
                var url = info.Pages[i].Url;
                float w = sizes[i].x * scale, h = sizes[i].y * scale;
                var px = px0 + w / 2f;
                if (sprites[i] != null) ui.AddImage(px, y - rowHeight / 2f, sprites[i]).Size(w, h);
                var py = rowHeight > 0f ? y - rowHeight - 12f : y;
                Block(px, py, w + PAGE_GAP * scale - 10f, 24f, url, 15, brown, TextAnchor.MiddleCenter);
                ui.AddButton(px, py - 46f, () => System.Diagnostics.Process.Start(url), GameTool.LS("libtxt999990061"))
                    .Size(200f, 36f).Align(TextAnchor.MiddleCenter);
                px0 += w + PAGE_GAP * scale;
            }
            if (rowHeight > 0f) y -= rowHeight + 12f;
            y -= 80f;
            Block(cx, y, width, 24f, GameTool.LS("libtxt999990066"), 14, brown, TextAnchor.MiddleCenter);
        }

        //an image of ModImg of a mod (null: none given, or not found: logged)
        private static Sprite Image(string modId, string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            Sprite s = null;
            try { s = SpriteHelper.GetImage(modId, file); }
            catch (Exception ex) { DebugHelper.WriteLine($"Support: image {file} not read: {ex.Message}"); }
            if (s == null) DebugHelper.WriteLine($"Support: image {SpriteHelper.GetImgFilePath(modId, file)} not found");
            return s;
        }
    }
}
