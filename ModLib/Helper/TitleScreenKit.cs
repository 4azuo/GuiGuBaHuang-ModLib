using ModLib.Mod;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Helper
{
    /// <summary>
    /// The title screen of a mod (2.4.0, the part Taoist, Dao of Creation and Myriad Races each wrote): its version button
    /// in the row of the mods (TitleModHelper; the icon of the verdict of its checks, ModSignatureHelper; a click opens a
    /// window: its check window, its save data folder), the label set again when the title screen
    /// comes back, the warning when ModLib is older than the mod needs (and the mod's own requirements: another mod, an
    /// API version), the description of its Steam Workshop page (once per game start, or at every title screen). An
    /// instance a mod: call OnLogin from OnOpenUIEnd(Login) and Tick from OnTimeUpdate1000ms.
    /// </summary>
    public class TitleScreenKit
    {
        public string ModId { get; }
        /// <summary>The label of the version button ("Taoist 6.6.0").</summary>
        public Func<string> VersionText { get; }
        public string RequiredModLib { get; }
        /// <summary>The Workshop page (its description is shown; null: none).</summary>
        public string WorkshopUrl { get; set; }
        /// <summary>Title of the warning windows (a localText of the mod; default ModLib's "Warning").</summary>
        public Func<string> WarningTitle { get; set; } = () => GameTool.LS("libtxt999990000");
        /// <summary>Text of "ModLib too old": (installed, required) -> text (a localText of the mod; default ModLib's).</summary>
        public Func<string, string, string> ModLibTooOld { get; set; }
        /// <summary>Title of the description window (default: the version text).</summary>
        public Func<string> IntroTitle { get; set; }
        /// <summary>The description at every title screen (Taoist) instead of once per game start.</summary>
        public bool IntroEveryTime { get; set; }
        /// <summary>The description even when a warning is shown.</summary>
        public bool IntroWithWarnings { get; set; }
        /// <summary>No description by itself (autotest runs).</summary>
        public bool NoIntro { get; set; }

        public UIItemButton VersionButton { get; private set; }
        public bool IntroShown { get; private set; }
        /// <summary>Other buttons whose label is set again (Tick): (button, its text).</summary>
        public readonly List<(Func<UIItemButton> button, Func<string> text)> Labels = new List<(Func<UIItemButton>, Func<string>)>();

        public TitleScreenKit(string modId, Func<string> versionText, string requiredModLib, string workshopUrl = null)
        {
            ModId = modId;
            VersionText = versionText;
            RequiredModLib = requiredModLib;
            WorkshopUrl = workshopUrl;
        }

        /// <summary>
        /// The title screen opened: the version button, then the first warning that applies (ModLib too old, then each
        /// requirement: failed -> its text), else (or also, IntroWithWarnings) the Workshop description.
        /// </summary>
        public void OnLogin(params (Func<bool> failed, Func<string> text)[] requirements)
        {
            VersionButton = TitleModHelper.AddModButton(VersionText(), OpenMenu);
            StripGameText(VersionButton);
            AddVerdictIcon();
            string warning = null;
            if (!string.IsNullOrEmpty(RequiredModLib) && !CompareVersion(RequiredModLib, ModMaster.ModObj.Version))
                warning = ModLibTooOld?.Invoke(ModMaster.ModObj.Version, RequiredModLib)
                    ?? string.Format(GameTool.LS("libtxt999990081"), VersionText(), ModMaster.ModObj.Version, RequiredModLib);
            else
                foreach (var r in requirements ?? new (Func<bool>, Func<string>)[0])
                    if (r.failed?.Invoke() ?? false) { warning = r.text?.Invoke(); break; }
            if (warning != null)
                UICustom2.WhenFree(() => g.ui.OpenUISafe<UITextInfo>(UIType.TextInfo).InitData(WarningTitle(), warning));
            if ((warning == null || IntroWithWarnings) && !NoIntro && (IntroEveryTime || !IntroShown))
            {
                IntroShown = true;
                ShowIntro();
            }
        }

        /// <summary>The labels set again when the title screen shows (the game blanks them after the character creation); the icon of the verdict.</summary>
        public void Tick()
        {
            if (!g.ui.HasUI(UIType.Login)) return;
            RefreshLabel(VersionButton, VersionText());
            foreach (var l in Labels) RefreshLabel(l.button?.Invoke(), l.text?.Invoke());
            RefreshVerdictIcon();
        }

        /// <summary>Side of the icon of the verdict on the version button, and its space left of the label (UI units).</summary>
        public const float ICON_SIDE = 26f, ICON_SPACE = 32f;

        /// <summary>The icon of the version button (ModSignatureHelper.VerdictIcon of the mod).</summary>
        public Image VerdictImage { get; private set; }
        /// <summary>The verdict the icon shows.</summary>
        public ModSignatureHelper.Verdict? ShownVerdict { get; private set; }

        /// <summary>
        /// The icon of the verdict of the checks of the mod (ModSignatureHelper: confirmed, warning, danger) left of the label
        /// of the version button: the button is made wider by ICON_SPACE and the row laid out again.
        /// </summary>
        private void AddVerdictIcon()
        {
            VerdictImage = null;
            ShownVerdict = null;
            if (VersionButton == null) return;
            try
            {
                VersionButton.AddSize(ICON_SPACE, 0f);
                var label = VersionButton.ButtonLabel?.rectTransform;
                if (label != null) label.anchoredPosition = new Vector2(label.anchoredPosition.x + ICON_SPACE / 2f, label.anchoredPosition.y);
                var go = new GameObject("SignatureVerdictIcon");
                go.transform.SetParent(((Component)VersionButton.Component).transform, false);
                VerdictImage = go.AddComponent<Image>();
                VerdictImage.raycastTarget = false;
                var rt = VerdictImage.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(14f, 0f);
                rt.sizeDelta = new Vector2(ICON_SIDE, ICON_SIDE);
                TitleModHelper.Layout();
                RefreshVerdictIcon();
            }
            catch (Exception ex) { DebugHelper.WriteLine($"TitleScreenKit {ModId}: verdict icon: {ex.Message}"); }
        }

        /// <summary>The icon set again when the verdict changed (the checks end in the background).</summary>
        public void RefreshVerdictIcon()
        {
            try
            {
                if (VerdictImage == null) return;
                var v = ModSignatureHelper.VerdictOf(ModId);
                if (ShownVerdict == v) return;
                ShownVerdict = v;
                VerdictImage.sprite = ModSignatureHelper.VerdictIcon(v);
            }
            catch (Exception ex) { DebugHelper.WriteLine($"TitleScreenKit {ModId}: verdict icon: {ex.Message}"); VerdictImage = null; }
        }

        /// <summary>
        /// A click on the version button: a popup menu at the mouse (UIPopupMenu) with its two actions, the check window of
        /// the mod (is it the one of its author: the icon and the name of its verdict) and its save data folder; when the
        /// player ignored warnings, one more shows them again; when mods are trusted to patch the game, one more asks again.
        /// </summary>
        public void OpenMenu()
        {
            var verdict = ModSignatureHelper.VerdictOf(ModId);
            var items = new List<UIPopupMenu.Item>
            {
                new UIPopupMenu.Item(GameTool.LS("libtxt999990164"), () => ModSignatureHelper.OpenCheckWindow(ModId, VersionText()), ModSignatureHelper.VerdictIcon(verdict))
                {
                    Hint = ModSignatureHelper.VerdictTitle(verdict),
                },
                new UIPopupMenu.Item(GameTool.LS("libtxt999990165"), OpenSaveFolder, UIIconHelper.Get(UIIconHelper.Icon.Folder)),
            };
            if (ModSignatureHelper.HasIgnored)
                items.Add(new UIPopupMenu.Item(GameTool.LS("libtxt999990184"), ModSignatureHelper.ShowIgnoredAgain, UIIconHelper.Get(UIIconHelper.Icon.Warning)));
            if (ModSignatureHelper.HasTrusted)
                items.Add(new UIPopupMenu.Item(GameTool.LS("libtxt999990189"), ModSignatureHelper.AskTrustAgain, UIIconHelper.Get(UIIconHelper.Icon.Warning)));
            UIPopupMenu.Show(items, VersionText());
        }

        /// <summary>The save data folder of the mod (its cache folder) in the file explorer.</summary>
        public void OpenSaveFolder() => Process.Start("explorer.exe", CacheHelper.GetCacheFolderName(ModId));

        /// <summary>The description of the Workshop page as rich text ("" when it is not reached: offline, Steam busy).</summary>
        public string WorkshopDescription() => string.IsNullOrEmpty(WorkshopUrl) ? string.Empty : HttpHelper.GetWorkshopDescription(WorkshopUrl);

        /// <summary>The Workshop description in the game's UITextInfoLong, after the window of its type open now (no window
        /// when it is not reached). True when shown now.</summary>
        public bool ShowIntro() => UICustom1.WhenFree(() =>
        {
            var text = WorkshopDescription();
            if (string.IsNullOrWhiteSpace(text))
            {
                DebugHelper.WriteLine($"TitleScreenKit {ModId}: no Workshop description (offline or empty page): no window");
                return;
            }
            g.ui.OpenUISafe<UITextInfoLong>(UIType.TextInfoLong).InitData(IntroTitle?.Invoke() ?? VersionText(), text);
        });

        public static void RefreshLabel(UIItemButton btn, string text)
        {
            if (btn?.ButtonLabel == null || text == null) return;
            if (string.IsNullOrEmpty(btn.ButtonLabel.text)) btn.Set(text);
        }

        /// <summary>
        /// A button copied from a game button keeps the game's own components on its label (the game sets their text again
        /// when the title screen comes back from the character creation: the label went blank). Only the Unity ones stay.
        /// </summary>
        public static void StripGameText(UIItemButton btn)
        {
            var label = btn?.ButtonLabel;
            if (label == null) return;
            foreach (var comp in label.gameObject.GetComponents<Component>())
            {
                var name = comp.GetIl2CppType().Name;
                if (name == "Text" || name == "RectTransform" || name == "CanvasRenderer" || name == "Outline" || name == "Shadow" || name.StartsWith("TextMeshPro"))
                    continue;
                UnityEngine.Object.Destroy(comp);
            }
        }

        /// <summary>True when curVersion &gt;= reqVersion (numeric parts).</summary>
        public static bool CompareVersion(string reqVersion, string curVersion)
        {
            var req = Regex.Split(reqVersion ?? string.Empty, @"\D");
            var cur = Regex.Split(curVersion ?? string.Empty, @"\D");
            for (var i = 0; i < req.Length && i < cur.Length; i++)
            {
                var r = req[i].Parse<int>();
                var c = cur[i].Parse<int>();
                if (c < r) return false;
                if (c > r) return true;
            }
            return true;
        }
    }
}
