using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Helper
{
    /// <summary>
    /// The window that asks which of the mods that patched the game the player trusts (2.4.21, ModSignatureHelper.ShowWarnings):
    /// a banner, a card per mod with a checkbox (a click on the card ticks it too), "Select all", what trusting means. Nothing
    /// is ticked at first; the button "Trust" works once a mod is ticked and tells how many are. Cancel trusts none.
    /// Internal: what is ticked goes only to the caller (ModSignatureHelper), a mod cannot trust in place of the player.
    /// </summary>
    internal static class ModTrustWindow
    {
        private const float BANNER_H = 82f, CARD_H = 66f, GAP = 8f, NOTE_H = 62f, HEAD_H = 40f, CHIP_W = 120f, CHIP_H = 28f;
        /// <summary>The methods named on a card; the others are counted.</summary>
        private const int MAX_METHODS = 3;

        /// <summary>A card: its mod, its checkbox and what changes with it.</summary>
        private class Card
        {
            public ModSignatureHelper.Patcher Patcher;
            public bool On;
            public UIItemToggle Box;
            public UIItemImage Back, Strip, Chip;
            public UIItemText State;
        }

        /// <summary>What a mod patched, short (pure): "Assembly.GetTypes, File.ReadAllText (+2)", without the namespaces.</summary>
        internal static string Methods(ModSignatureHelper.Patcher p)
        {
            var names = p.Patches.Select(x => x.Substring(x.LastIndexOf('|') + 1)).Select(x =>
            {
                // the method may start with a dot (.ctor): the type is before the separator
                var method = x.EndsWith("..ctor", StringComparison.Ordinal) ? ".ctor" : x.EndsWith("..cctor", StringComparison.Ordinal) ? ".cctor" : x.Substring(x.LastIndexOf('.') + 1);
                var type = x.Length > method.Length ? x.Substring(0, x.Length - method.Length - 1) : string.Empty;
                type = type.Substring(type.LastIndexOf('.') + 1);
                return type.Length == 0 ? method : $"{type}.{method.TrimStart('.')}";
            }).Distinct().ToList();
            return string.Join(", ", names.Take(MAX_METHODS)) + (names.Count > MAX_METHODS ? $" (+{names.Count - MAX_METHODS})" : string.Empty);
        }

        /// <summary>Opens the window (the caller waits for a free one: UICustom1.WhenFree); onTrust gets the mods ticked, never none.</summary>
        public static void Open(IList<ModSignatureHelper.Patcher> patchers, Action<List<ModSignatureHelper.Patcher>> onTrust)
        {
            var cards = patchers.Select(x => new Card { Patcher = x }).ToList();
            var ui = new UICustom1(GameTool.LS("libtxt999990126"), GameTool.LS("libtxt999990188"), () =>
            {
                var on = cards.Where(x => x.On).Select(x => x.Patcher).ToList();
                if (on.Count > 0) onTrust(on);
            }, true);
            ui.UI.btnOK.interactable = false;
            Build(ui, cards);
        }

        private static void Build(UICustom1 ui, List<Card> cards)
        {
            var colors = UIPanelHelper.Colors;
            var amber = ModSignatureHelper.VerdictColor(ModSignatureHelper.Verdict.Warning);
            var red = ModSignatureHelper.VerdictColor(ModSignatureHelper.Verdict.Danger);
            float left = UIPanelHelper.Left(ui), right = UIPanelHelper.Right(ui), y = UIPanelHelper.Top(ui), bottom = UIPanelHelper.Bottom(ui);
            var w = right - left;

            //the banner
            UIPanelHelper.Box(ui, left, y, w, BANNER_H, new Color(amber.r, amber.g, amber.b, 0.14f));
            UIPanelHelper.Box(ui, left, y, 6f, BANNER_H, amber);
            var icon = ui.AddImage(left + 48f, y - BANNER_H / 2f, UIIconHelper.Get(UIIconHelper.Icon.Warning));
            icon.Size(54f, 54f);
            icon.Item.raycastTarget = false;
            UIPanelHelper.Text(ui, left + 90f, y - 27f, GameTool.LS("libtxt999990190"), amber, 21, FontStyle.Bold);
            UIPanelHelper.Text(ui, left + 90f, y - 56f, GameTool.LS("libtxt999990191"), colors.Note, 14);
            y -= BANNER_H + 10f;

            //the title of the list, "Select all" on its right (only with several mods)
            UIPanelHelper.Text(ui, left + 4f, y - HEAD_H / 2f, string.Format(GameTool.LS("libtxt999990192"), cards.Count), colors.Title, 16, FontStyle.Bold);
            UIItemButton all = null;
            var okLabel = ui.UI.btnOK.GetComponentInChildren<Text>(true);
            void Refresh()
            {
                foreach (var c in cards)
                {
                    var color = c.On ? amber : red;
                    c.Back.Item.color = c.On ? colors.CardOn : colors.Card;
                    c.Strip.Item.color = color;
                    c.Chip.Item.color = color;
                    c.State.Set(GameTool.LS(c.On ? "libtxt999990194" : "libtxt999990195"));
                }
                var n = cards.Count(x => x.On);
                ui.UI.btnOK.interactable = n > 0;
                if (okLabel != null) okLabel.text = GameTool.LS("libtxt999990188") + (n > 0 ? $" ({n})" : string.Empty);
                all?.Set(GameTool.LS(n == cards.Count ? "libtxt999990197" : "libtxt999990196"));
            }
            void Tick(Card c, bool on)
            {
                if (c.On == on) return;
                c.On = on;
                if ((bool)c.Box.Get() != on) c.Box.Set(on);
                Refresh();
            }
            if (cards.Count > 1)
            {
                all = ui.AddButton(right - 85f, y - HEAD_H / 2f, () =>
                {
                    var on = cards.Any(x => !x.On);
                    foreach (var c in cards) Tick(c, on);
                }, GameTool.LS("libtxt999990196"));
                all.Align(TextAnchor.MiddleCenter).Format(Color.black, 14).Size(170f, 32f);
            }
            y -= HEAD_H;
            UIPanelHelper.Box(ui, left, y, w, 2f, colors.Line);
            y -= 8f;

            //what trusting means, at the bottom (a little above the buttons)
            bottom += 12f;
            var note = ui.AddText(left + w / 2f, bottom + NOTE_H / 2f, GameTool.LS("libtxt999990187"));
            note.Align(TextAnchor.LowerLeft, VerticalWrapMode.Overflow, HorizontalWrapMode.Wrap).Format(colors.Note, 14);
            note.Item.rectTransform.sizeDelta = new Vector2(w - 16f, NOTE_H);

            //the cards, scrolled when they do not fit
            var h = y - (bottom + NOTE_H + 8f);
            var scroll = ui.AddScroll(left + w / 2f, y - h / 2f, w, h);
            var inner = w - UIItemScroll.THUMB_W - 6f;
            var x0 = -w / 2f;
            var top = 0f;
            UIItemText Line(string text, float x, float yy, float width, Color color, int size, FontStyle style, TextAnchor anchor = TextAnchor.MiddleLeft)
            {
                var t = ui.AddText(0f, 0f, text).Format(color, size, style).Align(anchor);
                t.Item.rectTransform.sizeDelta = new Vector2(width, 24f);
                t.Item.raycastTarget = false;
                return scroll.Attach(t, x + width / 2f, yy);
            }
            foreach (var c in cards)
            {
                var card = c;
                var mid = top + CARD_H / 2f;
                card.Back = scroll.Attach(ui.AddRect(0f, 0f, inner, CARD_H, colors.Card), x0 + inner / 2f, mid);
                card.Back.Item.raycastTarget = true;
                var click = card.Back.Item.gameObject.AddComponent<Button>();
                click.transition = Selectable.Transition.None;
                click.onClick.AddListener(ActionHelper.TracedUnityAction(() => Tick(card, !card.On)));
                card.Strip = scroll.Attach(ui.AddRect(0f, 0f, 4f, CARD_H, red), x0 + 2f, mid);
                card.Box = scroll.Attach(ui.AddToggle(0f, 0f, false), x0 + 32f, mid);
                card.Box.SetWork(new UIItemWork { ChangeAct = ActionHelper.WTracedAction<UIItemBase, object>((s, v) => Tick(card, v is bool b && b)) });
                var textW = inner - 60f - CHIP_W - 28f;
                Line(card.Patcher.Name, x0 + 60f, top + 21f, textW, colors.Text, 17, FontStyle.Bold);
                Line(string.Format(GameTool.LS("libtxt999990193"), Methods(card.Patcher)), x0 + 60f, top + 46f, textW, colors.Note, 13, FontStyle.Normal);
                var chipX = x0 + inner - CHIP_W - 14f;
                card.Chip = scroll.Attach(ui.AddRect(0f, 0f, CHIP_W, CHIP_H, red), chipX + CHIP_W / 2f, mid);
                card.State = Line(string.Empty, chipX, mid, CHIP_W, Color.white, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
                top += CARD_H + GAP;
            }
            scroll.ContentHeight = top - GAP;
            scroll.ScrollToTop();
            Refresh();
        }
    }
}
