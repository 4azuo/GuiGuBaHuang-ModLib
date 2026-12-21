using ModLib.Helper;
using System;

namespace ModLib.Object
{
    /// <summary>
    /// The windows of one mod (2.4.0, from Taoist): UICustom1 (the game's UITextInfoLong) and UICustom2 (UITextInfo), the
    /// game keeping one of each. A window of this mod open in that UI is replaced at once (a refresh, the next page...); a
    /// window of another mod or of the game in it (a notice, the error reports consent of ModLib) is never written over:
    /// this one waits until it is closed (UICustom1.WhenFree / UICustom2.WhenFree). Each mod keeps its own instance
    /// (e.g. a static field): "mine" is the windows it opened. Used by DialogKit, SheetKit and PanelKit.
    /// </summary>
    public class ModWindows
    {
        private UICustomBase mine1, mine2;

        /// <summary>Opens a UICustom1 (open makes and fills it). True when opened now, false when it waits.</summary>
        public bool Open1(Action open) => Open(true, open);

        /// <summary>
        /// Opens a UICustom1 with the picture of a theme in place of its parchment (2.4.16; null: the parchment of the game,
        /// WindowThemeHelper.Decorate). True when opened now, false when it waits.
        /// </summary>
        public bool Open1(Action open, WindowTheme theme) => open != null && Open(true, () =>
        {
            open();
            WindowThemeHelper.Decorate(theme);
        });

        /// <summary>Opens a UICustom2 (open makes and fills it). True when opened now, false when it waits.</summary>
        public bool Open2(Action open) => Open(false, open);

        private static UIType.UITypeBase TypeOf(bool big) => big ? UIType.TextInfoLong : UIType.TextInfo;

        /// <summary>The UI (UITextInfoLong when big, else UITextInfo) shows a window of this mod.</summary>
        public bool MineOpen(bool big)
        {
            var last = big ? (UICustomBase)UICustom1.LastUICustom : UICustom2.LastUICustom;
            return last != null && last == (big ? mine1 : mine2) && g.ui.HasUI(TypeOf(big));
        }

        /// <summary>Closes the UI only when it shows a window of this mod (never the window of another mod).</summary>
        public void CloseMine(bool big)
        {
            if (MineOpen(big)) g.ui.CloseUI(TypeOf(big));
        }

        private bool Open(bool big, Action open)
        {
            if (open == null) return false;
            if (MineOpen(big)) { Run(big, open); return true; }
            return big ? UICustom1.WhenFree(() => Run(true, open)) : UICustom2.WhenFree(() => Run(false, open));
        }

        private void Run(bool big, Action open)
        {
            open();
            if (big) mine1 = UICustom1.LastUICustom;
            else mine2 = UICustom2.LastUICustom;
        }
    }
}
