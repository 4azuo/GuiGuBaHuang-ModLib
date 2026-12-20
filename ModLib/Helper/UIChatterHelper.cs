using ModLib.Object;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ModLib.Helper
{
    /// <summary>
    /// Chatter in a window (2.4.14): speech bubbles that pop up over the speakers by themselves, one after another (a few
    /// at once), and fade away; they take no room in the layout. A speaker is a point (the top of its portrait) and what
    /// it says (asked each time it speaks: it may change). The bubble stands above the point, to its right or its left
    /// (inside the window), its tail down to the point. Runs while the window updates (Start sets IsAutoUpdate).
    /// First made for the councils of Taoist.
    /// </summary>
    public static class UIChatterHelper
    {
        /// <summary>A speaker: the point its bubble points to (the top of its portrait), what it says (null / empty: silent this time).</summary>
        public class Speaker
        {
            public float X;
            public float Y;
            public Func<string> Say;
            public Speaker(float x, float y, Func<string> say) { X = x; Y = y; Say = say; }
        }

        /// <summary>How the bubbles come and go.</summary>
        public class Options
        {
            /// <summary>Width of a bubble, font size, lines at most.</summary>
            public float Width = 200f;
            public int Size = 11;
            public int MaxLines = 3;
            /// <summary>Bubbles shown at once at most.</summary>
            public int AtOnce = 2;
            /// <summary>Seconds a bubble stays (fading in and out included), seconds between two bubbles.</summary>
            public float Shown = 3.6f;
            public float Pause = 1.1f;
            /// <summary>Seconds before the first bubble (0: at once).</summary>
            public float First = 0.3f;
            public float FadeIn = 0.25f;
            public float FadeOut = 0.45f;
        }

        private sealed class Shown
        {
            public int Speaker;
            public float Born;
            public List<UIItemBase> Items = new List<UIItemBase>();
            public List<(Graphic g, float a)> Graphics = new List<(Graphic, float)>();
        }

        private static readonly System.Random rnd = new System.Random();

        /// <summary>
        /// Starts the chatter of the speakers in the window: returns the item driving it (an invisible image; Dispose it to
        /// stop). Nothing when there is no speaker.
        /// </summary>
        public static UIItemImage Start(UICustomBase ui, IList<Speaker> speakers, Options o = null)
        {
            if (ui == null || speakers == null || speakers.Count == 0) return null;
            o = o ?? new Options();
            var list = speakers.ToList();
            var shown = new List<Shown>();
            var queue = new List<int>();
            var next = Time.unscaledTime + o.First;
            var driver = ui.AddImage(0f, 0f, null);
            driver.Item.color = new Color(0f, 0f, 0f, 0f);
            driver.Item.raycastTarget = false;
            driver.Size(1f, 1f);
            driver.SetWork(new UIItemWork
            {
                UpdateAct = ActionHelper.WTracedAction<UIItemBase>(x =>
                {
                    var now = Time.unscaledTime;
                    // the bubbles shown: fade in, stay, fade out, gone
                    foreach (var s in shown.ToList())
                    {
                        var age = now - s.Born;
                        if (age >= o.Shown)
                        {
                            foreach (var it in s.Items) it.Dispose();
                            shown.Remove(s);
                            continue;
                        }
                        var k = Mathf.Min(1f, Mathf.Min(age / Math.Max(0.01f, o.FadeIn), (o.Shown - age) / Math.Max(0.01f, o.FadeOut)));
                        foreach (var (g, a) in s.Graphics)
                        {
                            if (g == null) continue;
                            var c = g.color;
                            c.a = a * k;
                            g.color = c;
                        }
                    }
                    if (now < next || shown.Count >= Math.Max(1, o.AtOnce)) return;
                    // the next speaker: each one in turn (a new random order each round), not one speaking already
                    if (queue.Count == 0) queue.AddRange(Enumerable.Range(0, list.Count).OrderBy(i => rnd.Next()));
                    var idx = queue.FindIndex(i => shown.All(s => s.Speaker != i));
                    if (idx < 0) return;
                    var who = queue[idx];
                    queue.RemoveAt(idx);
                    next = now + o.Pause + (float)rnd.NextDouble() * o.Pause;
                    var text = list[who].Say?.Invoke();
                    if (string.IsNullOrEmpty(text)) return;
                    shown.Add(Pop(ui, list[who], who, text, o, now));
                }),
            });
            ui.IsAutoUpdate = true;
            return driver;
        }

        /// <summary>A bubble above the speaker, to its right (or its left near the right edge, or at random), inside the window.</summary>
        private static Shown Pop(UICustomBase ui, Speaker sp, int index, string text, Options o, float now)
        {
            var s = new Shown { Speaker = index, Born = now };
            var w = o.Width;
            var h = UIPanelHelper.BubbleHeight(text, w, o.Size, o.MaxLines);
            float left = UIPanelHelper.Left(ui) - 20f, right = UIPanelHelper.Right(ui) + 20f, top = UIPanelHelper.Top(ui) + UIPanelHelper.RowHeight(ui);
            // the tail near a corner of the bubble: the bubble beside the speaker, not over its face
            var toRight = sp.X + w - 24f <= right && (sp.X - w + 24f < left || rnd.Next(2) == 0);
            var bx = toRight ? sp.X - 24f : sp.X - w + 24f;
            bx = Mathf.Clamp(bx, left, right - w);
            var bTop = Math.Min(top, sp.Y + UIPanelHelper.TAIL_H - 2f + h);
            var tailAt = Mathf.Clamp01((sp.X - bx - 14f) / Math.Max(1f, w - 28f));
            UIPanelHelper.DrawBubble(ui, bx, bTop, w, text, UIPanelHelper.BubbleTail.Down, tailAt, o.Size, null, null, o.MaxLines, FontStyle.Italic, s.Items);
            foreach (var it in s.Items)
            {
                // the wrapped Unity components (no managed cast of an Il2Cpp object)
                Graphic g = it is UIItemImage im ? (Graphic)im.Item : it is UIItemText tx ? tx.Item : null;
                if (g == null) continue;
                s.Graphics.Add((g, g.color.a));
                var c = g.color;
                c.a = 0f;
                g.color = c;
            }
            return s;
        }
    }
}
