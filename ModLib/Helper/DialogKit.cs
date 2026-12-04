using ModLib.Enum;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// Message windows of a mod (2.3.17, from Taoist's InfoDialog). A short text keeps the game's message box; a long text
    /// (or one of several lines) opens a text window (UITextInfo, UICustom2): the lines wrapped by words, the buttons under
    /// them. Same calls as g.ui.MsgBox. An instance a mod (its ModWindows: its own windows are replaced, another mod's
    /// waited for).
    /// </summary>
    public class DialogKit
    {
        /// <summary>The windows of the mod.</summary>
        public ModWindows Windows { get; }

        public DialogKit(ModWindows windows) { Windows = windows ?? new ModWindows(); }
        /// <summary>
        /// Longer than this, or more lines: the text window. The game's message box holds a few short lines ("Cost
        /// 306.\nAre you sure?" stays a message box, with its Yes / No).
        /// </summary>
        public const int SHORT_TEXT = 120, SHORT_LINES = 3;
        public const int WRAP_CHARS = 64;

        /// <summary>Characters of a line of the game's message box (a longer line wraps: "Are you sure about adding this
        /// person?" takes 2 lines, then a cost and a reputation ran under the Yes / No buttons).</summary>
        public const int MSG_BOX_CHARS = 28;

        public static bool IsLong(string text) => !string.IsNullOrEmpty(text) && (text.Length > SHORT_TEXT
            || text.Split('\n').Sum(x => Math.Max(1, (int)Math.Ceiling(x.Length / (double)MSG_BOX_CHARS))) > SHORT_LINES);

        /// <summary>A message (OK).</summary>
        public void Msg(string title, string text)
        {
            if (!IsLong(text)) { g.ui.MsgBox(title, text); return; }
            Show(title, text);
        }

        /// <summary>A message with buttons (MsgBoxButtonEnum.YesNo: Yes runs the action).</summary>
        public void Msg(string title, string text, MsgBoxButtonEnum buttons, Action yes)
        {
            if (!IsLong(text)) { g.ui.MsgBox(title, text, buttons, yes); return; }
            if (buttons == MsgBoxButtonEnum.YesNo)
                Show(title, text, (GameTool.LS("libtxt999990068"), yes), (GameTool.LS("libtxt999990069"), null));
            else
                Show(title, text, (GameTool.LS("libtxt999990070"), yes));
        }

        /// <summary>
        /// The text window: the text wrapped by words (a paragraph a line break), the buttons in a row under it (none: the
        /// window's own OK). A button closes the window, then runs its action. The window replaces a window of the mod, and
        /// waits for the window of another mod (ModWindows): returns it, or null while it waits.
        /// </summary>
        public UICustomBase Show(string title, string text, params (string label, Action act)[] buttons) => Show(title, text, false, buttons);

        /// <summary>The text in the big window (UITextInfoLong) whatever its length (a list of lines that the small window cuts).</summary>
        public UICustomBase ShowLong(string title, string text) => Show(title, text, true);

        private UICustomBase Show(string title, string text, bool forceBig, params (string label, Action act)[] buttons)
        {
            Windows.CloseMine(false);
            Windows.CloseMine(true);
            var paras = (text ?? string.Empty).Split('\n');
            var reserved = buttons.Length > 0 ? 2 : 0;
            // the small window (UITextInfo) while the text fits; a longer one opens the big window (UITextInfoLong):
            // nothing cut (the mortal house of the estate: 12 lines), its title wide enough for "<town> - plots"
            var smallRows = (int)Math.Floor(UIHelper.GetUIScreenHeight() * 0.2f / UIHelper.GetUIDeltaY()) + 1;
            var big = forceBig || paras.Sum(x => TextWrapHelper.WrapChars(x, WRAP_CHARS).Count) > smallRows - reserved;
            UICustomBase shown = null;
            void Open()
            {
            UICustomBase ui;
            UnityEngine.UI.Button ok;
            if (big) { var u = new UICustom1(title); ui = u; ok = u.UI.btnOK; LastUIType = UIType.TextInfoLong; }
            else { var u = new UICustom2(title); ui = u; ok = u.UI.btnOK; LastUIType = UIType.TextInfo; }
            var type = LastUIType;
            LastUI = ui;
            var row = ui.FirstRow;
            foreach (var para in paras)
                foreach (var line in TextWrapHelper.WrapChars(para, big ? WRAP_CHARS_LONG : WRAP_CHARS))
                {
                    if (row >= ui.LastRow - reserved) break;
                    ui.AddText(ui.MidCol, row++, line).Format(null, 14);
                }
            if (buttons.Length > 0)
            {
                // the window's own OK only closes it: with buttons of the dialog (Yes / No...) it is hidden, a player (or a
                // test clicking "OK") would close the choice without an answer
                try { if (ok != null) ok.gameObject.SetActive(false); } catch { }
                var y = Math.Min(ui.LastRow - 1, row + 1);
                var w = Math.Min(260f, (ui.Columns[ui.LastCol] - ui.Columns[ui.FirstCol]) / buttons.Length - 10f);
                for (var i = 0; i < buttons.Length; i++)
                {
                    var b = buttons[i];
                    var x = ui.Columns[ui.FirstCol] + (ui.Columns[ui.LastCol] - ui.Columns[ui.FirstCol]) * (i + 0.5f) / buttons.Length;
                    ui.AddButton(x, ui.Rows[y], () =>
                    {
                        g.ui.CloseUI(type);
                        b.act?.Invoke();
                    }, b.label).Format(Color.black, 14).Size(w, 34f);
                }
            }
            LastText = text;
            shown = ui;
            }
            if (big) Windows.Open1(Open); else Windows.Open2(Open);
            return shown;
        }

        /// <summary>Line length of the big window (UITextInfoLong, about twice as wide as UITextInfo).</summary>
        public const int WRAP_CHARS_LONG = 110;

        /// <summary>The text of the last window (tests).</summary>
        public string LastText { get; private set; }

        /// <summary>The window of the last text: UIType.TextInfo, or UIType.TextInfoLong for a long text (tests).</summary>
        public UIType.UITypeBase LastUIType { get; private set; } = UIType.TextInfo;
        /// <summary>The last text window of Show (tests: its buttons).</summary>
        public UICustomBase LastUI { get; private set; }

        /// <summary>Another window of text (InfoSheet) tells what it shows (tests).</summary>
        public void Remember(string text, UIType.UITypeBase type)
        {
            LastText = text;
            LastUIType = type;
        }




    }
}
