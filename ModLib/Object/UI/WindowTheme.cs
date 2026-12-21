namespace ModLib.Object
{
    /// <summary>
    /// A look of a big window (UICustom1, the game's UITextInfoLong; 2.4.16, from Taoist 6.6.7): a picture of the game
    /// (Texture/BG/&lt;Picture&gt;) laid on the window in place of its parchment, so a window is told at a glance.
    /// WindowThemeHelper.Decorate lays it; ModWindows.Open1(open, theme) opens a window with it. The ready themes below
    /// are pictures of the game measured on the screen (Fit, Inset); a mod may make its own.
    /// </summary>
    public class WindowTheme
    {
        /// <summary>The name of the theme (logs, tests: WindowThemeHelper.ThemeShown).</summary>
        public string Name;

        /// <summary>The picture of the game: Texture/BG/&lt;Picture&gt; (a sprite).</summary>
        public string Picture;

        /// <summary>The alpha of the picture (under 1: see-through; give it a Base, the parchment is hidden).</summary>
        public float Alpha = 1f;

        /// <summary>
        /// The part of the picture laid on the parchment (px of the picture, from its top left: left, top, right, bottom):
        /// its frame or its paper; the rest of the picture (a carved top, the shadow) runs out of the window. Null: all.
        /// </summary>
        public float[] Fit;

        /// <summary>
        /// Where the part lies in the paper of the parchment: its distance to each edge (left, top, right, bottom; units of
        /// the window, negative: outside). The parchment is nearly as high as the screen (its bottom 14 under the screen,
        /// its top 94 under the top of the screen): a picture stays inside it, a frame's top at most 90 above it.
        /// </summary>
        public float[] Inset = { 20f, 8f, 20f, 16f };

        /// <summary>
        /// The paper under a see-through picture (Alpha under 1): the parchment of the game is hidden under a theme, a
        /// see-through picture alone would show the map through it. Without a Base such a picture keeps the parchment.
        /// </summary>
        public WindowTheme Base;

        // the ready themes: the parts measured on the pictures of the game (their opaque area; the wooden frame: its
        // opening under the header)

        /// <summary>A carved wooden frame (zhiweijinshengkuang), its top above the parchment.</summary>
        public static readonly WindowTheme Politics = new WindowTheme { Name = "politics", Picture = "zhiweijinshengkuang", Fit = new[] { 112f, 185f, 1186f, 852f }, Inset = new[] { 40f, 85f, 40f, 30f } };

        /// <summary>A book with clouds and mountains (xianfakuang_1).</summary>
        public static readonly WindowTheme World = new WindowTheme { Name = "world", Picture = "xianfakuang_1", Fit = new[] { 34f, 87f, 1666f, 974f } };

        /// <summary>A golden frame, a misty painting and calligraphy (huodebg_better).</summary>
        public static readonly WindowTheme Cultivation = new WindowTheme { Name = "cultivation", Picture = "huodebg_better", Fit = new[] { 42f, 38f, 1485f, 918f } };

        /// <summary>
        /// A torn paper with a red rule near its top (ronghejinengbg): wider than the parchment at the right (over its
        /// shadow) and left, lower top and longer bottom (items up to the right edge of the parchment; the rule under the
        /// section titles of a window, not through them). Declared before Family (its paper).
        /// </summary>
        public static readonly WindowTheme Common = new WindowTheme { Name = "common", Picture = "ronghejinengbg", Fit = new[] { 68f, 0f, 1451f, 824f }, Inset = new[] { 0f, 16f, -70f, -10f } };

        /// <summary>An ink mountain (huodeyifu_bg, alpha 0.45) on the paper of Common.</summary>
        public static readonly WindowTheme Family = new WindowTheme { Name = "family", Picture = "huodeyifu_bg", Fit = new[] { 1f, 1f, 816f, 602f }, Alpha = 0.45f, Base = Common };

        /// <summary>A stone frame with carved corners (fabaobg_1).</summary>
        public static readonly WindowTheme Trade = new WindowTheme { Name = "trade", Picture = "fabaobg_1", Fit = new[] { 65f, 19f, 1803f, 984f } };

        /// <summary>A golden frame, bold calligraphy (huodexianfa).</summary>
        public static readonly WindowTheme Martial = new WindowTheme { Name = "martial", Picture = "huodexianfa", Fit = new[] { 124f, 91f, 918f, 563f } };

        /// <summary>Every ready theme.</summary>
        public static readonly WindowTheme[] All = { Politics, World, Cultivation, Family, Trade, Martial, Common };
    }
}
