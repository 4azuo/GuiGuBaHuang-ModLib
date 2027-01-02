using System;
using System.Linq;
using UnityEngine;

namespace ModLib.Helper
{
    /// <summary>
    /// The layer the mods draw on over the world map (pictures with a SpriteRenderer at MapWorldMgr.PointToWorld). Some
    /// windows opened from the map build a battle scene of their own over it (BATTLE_WINDOWS, e.g. the award ceremony after
    /// a sect war): the map is still drawn behind it, so a picture put straight under the map's root shows in that
    /// scene. The layer is hidden unless the map is shown.
    /// </summary>
    public static class MapLayerHelper
    {
        public const string LAYER_NAME = "ModLib_MapLayer";

        private static GameObject _layer;
        private static int _rootId;

        /// <summary>The windows of the game that build a battle scene over the map: the award ceremony of a sect war, the preview of an art.</summary>
        private static readonly UIType.UITypeBase[] BATTLE_WINDOWS = { UIType.SchoolWarCommendation, UIType.MartialBattlePreview };

        /// <summary>The world map is what the player sees: in a game, no battle, no battle scene at all (its end, BATTLE_WINDOWS).</summary>
        public static bool IsMapShown
        {
            get
            {
                try
                {
                    return GameHelper.IsInGame() && !GameHelper.IsInBattlle() && SceneType.battle == null && !BATTLE_WINDOWS.Any(x => g.ui.HasUI(x));
                }
                catch { return false; }
            }
        }

        /// <summary>
        /// The parent of the pictures on the world map, at the place and scale of the map's root (made again with the map
        /// scene); null while the map is not shown: nothing to draw then, try again later.
        /// </summary>
        public static Transform Layer()
        {
            if (!IsMapShown) { Refresh(); return null; }
            try
            {
                var root = SceneType.map?.world?.mapRoot;
                if (root == null) return null;
                if (!Alive(_layer) || _rootId != root.GetInstanceID())
                {
                    if (Alive(_layer)) UnityEngine.Object.Destroy(_layer);
                    _layer = new GameObject(LAYER_NAME);
                    _layer.transform.SetParent(root, false);
                    _rootId = root.GetInstanceID();
                }
                Refresh();
                return _layer.transform;
            }
            catch (Exception ex)
            {
                DebugHelper.WriteIgnoredError("MapLayerHelper.Layer", ex);
                return null;
            }
        }

        /// <summary>Shows or hides the layer with the map (ModUIEvent, every 100 ms).</summary>
        public static void Refresh()
        {
            if (!Alive(_layer)) return;
            var shown = IsMapShown;
            if (_layer.activeSelf != shown) _layer.SetActive(shown);
        }

        /// <summary>A Unity object that still exists (the game destroys those of a scene it leaves).</summary>
        private static bool Alive(GameObject o)
        {
            try { return o != null && !o.WasCollected && o.transform != null; }
            catch { return false; }
        }
    }
}
