using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// The websites of the mods (2.4.6): a "Websites" button on the title screen (under "Powered by ModLib") opens one
    /// window, a page a website and a rail beside it listing them (UISideRail); the first page is the Fouru website
    /// (FouruWebsiteHelper: the account shared by the mods). A mod declares its own with <see cref="Register"/>: a page
    /// built by the mod, or only a link (its name, a line about it, "Open in the browser").
    /// </summary>
    public static class WebsiteHelper
    {
        public const string TXT_WEBSITES = "libtxt999990122";
        public const string TXT_OPEN = "libtxt999990123";

        /// <summary>Order of the Fouru website: always the first page.</summary>
        public const int FOURU_ORDER = int.MinValue;

        /// <summary>A website of a mod.</summary>
        public class Site
        {
            /// <summary>Unique id ("fouru", "<mod id>/<name>"): registering it again replaces it.</summary>
            public string Id { get; set; }
            /// <summary>Its name on the rail and at the top of its page (called each time: translated texts).</summary>
            public Func<string> Name { get; set; }
            /// <summary>A line under its name on the rail (null: none).</summary>
            public Func<string> Sub { get; set; }
            /// <summary>Its address: the default page has a button opening it in the browser (null: none).</summary>
            public string Url { get; set; }
            /// <summary>A line about it on the default page (null: none).</summary>
            public Func<string> Description { get; set; }
            /// <summary>Builds its page in the window (null: the default page: name, description, URL, Open button).</summary>
            public Action<UICustom1> Build { get; set; }
            /// <summary>Its page is left (another page, the window closed): drop the references to its items.</summary>
            public Action Leave { get; set; }
            /// <summary>Place on the rail: lower first, then the order of registration.</summary>
            public int Order { get; set; }

            internal int Seq;
        }

        private static readonly List<Site> _sites = new List<Site>();
        private static int _seq;

        /// <summary>Declares a website (or replaces the one of the same id).</summary>
        public static Site Register(Site site)
        {
            if (site == null || string.IsNullOrEmpty(site.Id)) throw new ArgumentException("A website needs an id");
            if (site.Name == null) throw new ArgumentException($"The website {site.Id} needs a name");
            lock (_sites)
            {
                var old = _sites.FindIndex(x => x.Id == site.Id);
                site.Seq = old >= 0 ? _sites[old].Seq : ++_seq;
                if (old >= 0) _sites[old] = site;
                else _sites.Add(site);
            }
            return site;
        }

        /// <summary>Declares a website that is only a link: its name, its address, a line about it.</summary>
        public static Site Register(string id, string name, string url, string description = null, int order = 100)
            => Register(new Site { Id = id, Name = () => name, Url = url, Description = description == null ? (Func<string>)null : () => description, Order = order });

        /// <summary>Removes a website.</summary>
        public static bool Unregister(string id)
        {
            lock (_sites) return _sites.RemoveAll(x => x.Id == id) > 0;
        }

        /// <summary>The websites in their order (the Fouru website first).</summary>
        public static List<Site> All()
        {
            FouruWebsiteHelper.EnsureRegistered();
            lock (_sites) return _sites.OrderBy(x => x.Order).ThenBy(x => x.Seq).ToList();
        }

        /// <summary>A website by its id (null: none).</summary>
        public static Site Find(string id) => All().FirstOrDefault(x => x.Id == id);

        // ------------------------------------------------------------------ title screen and window

        /// <summary>The "Websites" button of the title screen (null: none). Tests.</summary>
        public static UIItemButton TitleButton { get; private set; }

        /// <summary>The window (null: closed), its rail, the page shown. Tests.</summary>
        public static UICustom1 Window { get; private set; }
        public static UISideRail Rail { get; private set; }
        public static Site Current { get; private set; }

        private static Action _onClosed;

        /// <summary>The "Websites" button of the title screen (false, 2.4.8: off; the window and the account still work
        /// when a mod opens them: OpenWindow, FouruWebsiteHelper).</summary>
        public static bool TitleEnabled { get; set; } = false;

        /// <summary>
        /// Title screen: the "Websites" button under the "Powered by ModLib" one, on its bottom edge (centre
        /// <paramref name="x"/>, <paramref name="y"/>: under its text).
        /// </summary>
        public static void AddTitleButton(UICover<UILogin> ui, float x, float y, Transform parent)
        {
            TitleButton = null;
            if (!TitleEnabled) return;
            TitleButton = ui.AddButton(x, y, () => OpenWindow(), GameTool.LS(TXT_WEBSITES), ui.UI.btnPaperChange);
            TitleButton.Align(TextAnchor.MiddleCenter).Format(Color.white, 15);
            TitleButton.Size(180, 30).SetParentTransform(parent);
        }

        /// <summary>
        /// The window of the websites on the page of <paramref name="siteId"/> (null: the first one, the Fouru website);
        /// its own button is Cancel. <paramref name="onClosed"/>: after it closed.
        /// </summary>
        public static void OpenWindow(string siteId = null, Action onClosed = null)
        {
            UICustom1.WhenFree(() =>
            {
                _onClosed = onClosed;
                Current = null;
                Window = new UICustom1(GameTool.LS(TXT_WEBSITES), GameTool.LS(FouruWebsiteHelper.TXT_CANCEL), CloseWindow);
                Rail = null;
                var sites = All();
                var index = Math.Max(0, sites.FindIndex(x => x.Id == siteId));
                try
                {
                    Rail = UISideRail.Attach(Window, GameTool.LS(TXT_WEBSITES));
                    Rail.SetItems(sites.Select(s => new UISideRail.Entry(Text(s.Name), s.Sub == null ? null : Text(s.Sub))).ToList(), k => ShowPage(k));
                }
                catch (Exception ex) { DebugHelper.WriteLine($"Websites: the rail: {ex.Message}"); }
                ShowPage(index);
            });
        }

        /// <summary>Shows the page of the website at <paramref name="index"/> (order of All).</summary>
        public static void ShowPage(int index)
        {
            if (Window == null) return;
            var sites = All();
            if (sites.Count == 0) return;
            index = Math.Max(0, Math.Min(index, sites.Count - 1));
            LeaveCurrent();
            Window.Clear();
            Current = sites[index];
            try { Rail?.Select(index); }
            catch (Exception ex) { DebugHelper.WriteLine($"Websites: the rail: {ex.Message}"); }
            try
            {
                if (Current.Build != null) Current.Build(Window);
                else BuildDefault(Window, Current);
            }
            catch (Exception ex) { DebugHelper.WriteLine($"Websites: the page of {Current.Id}: {ex}"); }
            Window.UpdateUI();
        }

        private static void LeaveCurrent()
        {
            var leaving = Current;
            Current = null;
            if (leaving?.Leave == null) return;
            try { leaving.Leave(); }
            catch (Exception ex) { DebugHelper.WriteLine($"Websites: leaving {leaving.Id}: {ex.Message}"); }
        }

        private static void CloseWindow()
        {
            LeaveCurrent();
            Window = null;
            Rail = null;
            var after = _onClosed;
            _onClosed = null;
            after?.Invoke();
        }

        private static string Text(Func<string> f)
        {
            try { return f?.Invoke() ?? string.Empty; }
            catch (Exception ex) { DebugHelper.WriteLine(ex.Message); return string.Empty; }
        }

        /// <summary>The page of a website without its own: its name, its description, its address, Open in the browser.</summary>
        private static void BuildDefault(UICustom1 ui, Site site)
        {
            float left = ui.MinWidth + 30f, right = ui.MaxWidth - 30f, top = ui.MinHeight - 20f;
            var width = right - left;
            var cx = (left + right) / 2f;
            var brown = new Color(0.35f, 0.24f, 0.13f);
            var y = top - 30f;
            var name = ui.AddText(cx, y, Text(site.Name));
            name.Align(TextAnchor.MiddleLeft).Format(brown, 20, FontStyle.Bold);
            name.Item.rectTransform.sizeDelta = new Vector2(width, 30f);
            y -= 70f;
            if (site.Description != null)
            {
                var d = ui.AddText(cx, y, Text(site.Description));
                d.Align(TextAnchor.MiddleLeft, VerticalWrapMode.Overflow, HorizontalWrapMode.Wrap).Format(brown, 16);
                d.Item.rectTransform.sizeDelta = new Vector2(width, 90f);
                y -= 95f;
            }
            if (!string.IsNullOrEmpty(site.Url))
            {
                var u = ui.AddText(cx, y, site.Url);
                u.Align(TextAnchor.MiddleLeft).Format(new Color(0.15f, 0.30f, 0.15f), 16);
                u.Item.rectTransform.sizeDelta = new Vector2(width, 26f);
                y -= 50f;
                var url = site.Url;
                if (IsWebUrl(url))
                {
                    var open = ui.AddButton(cx, y, () => OpenUrl(url), GameTool.LS(TXT_OPEN));
                    open.Align(TextAnchor.MiddleCenter);
                    open.Size(240f, 40f);
                }
            }
        }

        /// <summary>
        /// Opens an address in the default browser (UseShellExecute: also on .NET 6, MelonLoader 0.6+). Only an absolute
        /// http / https address: the shell would also run a program or open a file given by a mod.
        /// </summary>
        public static void OpenUrl(string url)
        {
            if (!IsWebUrl(url))
            {
                DebugHelper.WriteLine($"Websites: not an http(s) address, not opened ({url})");
                return;
            }
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { DebugHelper.WriteLine($"Websites: the browser was not opened ({ex.Message})"); }
        }

        /// <summary>An absolute http / https address with a host (what <see cref="OpenUrl"/> opens).</summary>
        public static bool IsWebUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
                return false;
            return (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && !string.IsNullOrEmpty(uri.Host);
        }
    }
}
