using ModLib.Mod;
using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// The title screen of a mod (2.3.17, the part Taoist, Dao of Creation and Myriad Races each wrote): its version button
    /// in the row of the mods (TitleModHelper; a click opens its cache folder), the label set again when the title screen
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
            VersionButton = TitleModHelper.AddModButton(VersionText(), () => Process.Start("explorer.exe", CacheHelper.GetCacheFolderName(ModId)));
            StripGameText(VersionButton);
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

        /// <summary>The labels set again when the title screen shows (the game blanks them after the character creation).</summary>
        public void Tick()
        {
            if (!g.ui.HasUI(UIType.Login)) return;
            RefreshLabel(VersionButton, VersionText());
            foreach (var l in Labels) RefreshLabel(l.button?.Invoke(), l.text?.Invoke());
        }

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
