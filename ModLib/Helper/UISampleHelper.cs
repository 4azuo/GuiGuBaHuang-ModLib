using TMPro;
using ModLib.Attributes;
using ModLib.Object;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Helper
{
    /// <summary>
    /// Helper for accessing sample UI components.
    /// Provides template UI elements (buttons, images, inputs, etc.) for cloning in custom UIs.
    /// </summary>
    [ActionCatIgn]
    public static class UISampleHelper
    {
        public const string PERSISTENT_CANVAS_NAME = "PersistentCanvas";
        /// <summary>Sample button for cloning</summary>
        public static Button ButtonSample { get; private set; }
        /// <summary>Sample image for cloning</summary>
        public static Image ImageSample { get; private set; }
        /// <summary>Sample input field for cloning</summary>
        public static InputField InputSample { get; private set; }
        /// <summary>Sample select (toggle) for cloning</summary>
        public static Toggle SelectSample { get; private set; }
        /// <summary>Sample slider for cloning</summary>
        public static Slider SliderSample { get; private set; }
        /// <summary>Sample text for cloning</summary>
        public static Text TextSample { get; private set; }
        /// <summary>Sample toggle for cloning</summary>
        public static Toggle ToggleSample { get; private set; }
        /// <summary>Sample TextMeshPro text (game font and sprites) for the twins of TextIconHelper</summary>
        public static TextMeshProUGUI TmpSample { get; private set; }
        /// <summary>
        /// The list of the game's language dropdown (UIGameSetting.goLanguageRoot) and one of its rows (goLanguageItem), hidden
        /// copies: the look of UIPopupMenu.MenuStyle.Game (2.4.9; null when the game has no such objects).
        /// </summary>
        public static GameObject SelectListSample { get; private set; }
        public static GameObject SelectItemSample { get; private set; }

        /// <summary>A hidden copy of a game object (a sample).</summary>
        private static GameObject CopyHidden(GameObject go, Transform parent)
        {
            if (go == null) return null;
            var clone = UnityEngine.Object.Instantiate(go, parent, false);
            clone.name = "ModLib_Sample_" + go.name;
            clone.SetActive(false);
            return clone;
        }

        /// <summary>The objects of a sample (names, components, sprites, sizes), a few levels deep: the log tells its parts.</summary>
        public static string Describe(GameObject go, int depth = 3)
        {
            if (go == null) return "null";
            var sb = new System.Text.StringBuilder();
            void Walk(Transform t, int level)
            {
                var rt = t.GetComponent<RectTransform>();
                sb.Append(new string(' ', level * 2)).Append(t.name).Append(rt != null ? $" [{rt.rect.width:0}x{rt.rect.height:0}]" : string.Empty).Append(':');
                foreach (var c in t.GetComponents<Component>())
                {
                    var name = c.GetIl2CppType().Name;
                    if (name == "RectTransform" || name == "CanvasRenderer") continue;
                    sb.Append(' ').Append(name);
                    var img = c.TryCast<Image>();
                    if (img != null) sb.Append($"({(img.sprite != null ? img.sprite.name : "-")},{img.type},{img.color})");
                    var txt = c.TryCast<Text>();
                    if (txt != null) sb.Append($"({txt.fontSize},{txt.color},{txt.alignment})");
                }
                sb.Append('\n');
                if (level < depth)
                    for (var i = 0; i < t.childCount; i++) Walk(t.GetChild(i), level + 1);
            }
            Walk(go.transform, 0);
            return sb.ToString();
        }

        /// <summary>
        /// Loads UI sample components from game UIs for cloning.
        /// Called during mod initialization.
        /// </summary>
        public static void LoadUISampples()
        {
            g.ui.Init(ActionHelper.TracedIl2Action(() =>
            {
                // Create Canvas
                Il2CppSystem.Type canvasType = Il2CppSystem.Type.GetType("UnityEngine.Canvas, UnityEngine");
                var canvasGO = new GameObject(PERSISTENT_CANVAS_NAME, new Il2CppSystem.Type[] { canvasType });
                var canvas = canvasGO.GetComponent<Canvas>();

                // Prevent Canvas from being destroyed across scenes
                UnityEngine.Object.DontDestroyOnLoad(canvasGO);

                // Hide this canvas
                canvas.gameObject.SetActive(false);

                using (var s = new UISample<UIGameSetting>(UIType.GameSetting))
                {
                    ButtonSample = s.ui.btnSystemOK.Create(canvasGO.transform);
                    SelectSample = s.ui.tglLanguage.Create(canvasGO.transform);
                    SliderSample = s.ui.sliSoundMain.Create(canvasGO.transform);
                    TextSample = s.ui.textSystemOK.Create(canvasGO.transform);
                    ToggleSample = s.ui.tglWindow.Create(canvasGO.transform);
                    try
                    {
                        SelectListSample = CopyHidden(s.ui.goLanguageRoot, canvasGO.transform);
                        SelectItemSample = CopyHidden(s.ui.goLanguageItem, canvasGO.transform);
                        DebugHelper.WriteLine($"UISample select list:\n{Describe(SelectListSample, 2)}UISample select item:\n{Describe(SelectItemSample)}");
                    }
                    catch (System.Exception ex) { DebugHelper.WriteLine($"UISample select list: {ex.Message}"); }
                }

                using (var s = new UISample<UIModWorkshopUpload>(UIType.ModWorkshopUpload))
                {
                    InputSample = s.ui.iptDesc.Create(canvasGO.transform);
                }

                using (var s = new UISample<UITextInfo>(UIType.TextInfo))
                {
                    TmpSample = s.ui.ptextInfo.Create(canvasGO.transform);
                }

                using (var s = new UISample<UIPropInfo>(UIType.PropInfo))
                {
                    ImageSample = s.ui.imgIcon.Create(canvasGO.transform);
                }
            }));
        }
    }
}