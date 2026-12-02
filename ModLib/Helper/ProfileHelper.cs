using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace ModLib.Helper
{
    /// <summary>
    /// Time spent by sections of code while it measures (tests, a load scenario): a section opened by Now() and closed by
    /// Add(name, mark) - the work of a frame, a hook of the game; ModLib measures its own dispatch of the game events
    /// ("game:OnBattleUnitHit"...: CallEvents) and every handler of a mod ("DOC_Event.OnBattleUnitHit": EventHelper). Sections
    /// nest: each has its whole time and its own (less the sections inside it); a section marked as the game's work (a hit of
    /// the game made by a mod: its damage, effects, the hooks of every mod) is not counted as time of the mods. Frame(dt) once a
    /// frame notes the frames and the mods' own time in each. Off: nothing is measured (one bool read); every Now() is closed
    /// by one Add() (try / finally).
    /// </summary>
    public static class ProfileHelper
    {
        public class Section
        {
            public int Calls;
            /// <summary>Whole time (ms), own time (less the sections inside), longest whole time.</summary>
            public double TotalMs, SelfMs, MaxMs;
            /// <summary>Work of the game, not of the mod.</summary>
            public bool Game;
        }

        /// <summary>Measuring now.</summary>
        public static bool On { get; private set; }
        public static Dictionary<string, Section> Sections { get; } = new Dictionary<string, Section>();
        private static readonly List<float> _frames = new List<float>();
        private static readonly List<double> _modFrames = new List<double>();
        private static readonly List<double> _mineFrames = new List<double>();
        private static double _mineThisFrame;

        /// <summary>The sections of one mod (by name; null: every section): its own time a frame is noted apart (MineAvgMs...),
        /// e.g. a load scenario of a mod with other mods loaded.</summary>
        public static Func<string, bool> Mine { get; set; }
        /// <summary>Time of the sections inside each open one.</summary>
        private static readonly Stack<double> _inner = new Stack<double>();
        private static double _modThisFrame;
        private static readonly double MS = 1000.0 / Stopwatch.Frequency;

        /// <summary>Measuring from now (all numbers cleared).</summary>
        public static void Start()
        {
            Sections.Clear();
            _frames.Clear();
            _modFrames.Clear();
            _mineFrames.Clear();
            _inner.Clear();
            _modThisFrame = 0;
            _mineThisFrame = 0;
            On = true;
        }

        public static void Stop() => On = false;

        /// <summary>A section opened (0 when off): close it with Add.</summary>
        public static long Now()
        {
            if (!On) return 0L;
            _inner.Push(0);
            return Stopwatch.GetTimestamp();
        }

        /// <summary>The section opened at <paramref name="from"/> closed; <paramref name="game"/>: work of the game.</summary>
        public static void Add(string name, long from, bool game = false)
        {
            if (!On || from == 0L || _inner.Count == 0) return;
            var ms = (Stopwatch.GetTimestamp() - from) * MS;
            var inner = _inner.Pop();
            var self = Math.Max(0, ms - inner);
            if (_inner.Count > 0) _inner.Push(_inner.Pop() + ms);
            if (!Sections.TryGetValue(name, out var s)) Sections[name] = s = new Section { Game = game };
            s.Calls++;
            s.TotalMs += ms;
            s.SelfMs += self;
            if (ms > s.MaxMs) s.MaxMs = ms;
            if (!game)
            {
                _modThisFrame += self;
                if (Mine == null || Mine(name)) _mineThisFrame += self;
            }
        }

        /// <summary>A frame of the game ended (its length, s): the time of the mod in it noted.</summary>
        public static void Frame(float dt)
        {
            if (!On) return;
            _frames.Add(dt * 1000f);
            _modFrames.Add(_modThisFrame);
            _mineFrames.Add(_mineThisFrame);
            _modThisFrame = 0;
            _mineThisFrame = 0;
            // a section left open by an exception: dropped
            if (_inner.Count > 0) _inner.Clear();
        }

        public static int Frames => _frames.Count;
        public static double FrameAvgMs => _frames.Count == 0 ? 0 : _frames.Average();
        public static double FrameP95Ms => Pct(_frames.Select(x => (double)x).ToList(), 0.95);
        public static double FrameMaxMs => _frames.Count == 0 ? 0 : _frames.Max();
        /// <summary>Own time of the mod in a frame (the work of the game inside its sections left out).</summary>
        public static double ModAvgMs => _modFrames.Count == 0 ? 0 : _modFrames.Average();
        public static double ModP95Ms => Pct(_modFrames, 0.95);
        public static double ModMaxMs => _modFrames.Count == 0 ? 0 : _modFrames.Max();
        /// <summary>Own time of the sections of Mine in a frame.</summary>
        public static double MineAvgMs => _mineFrames.Count == 0 ? 0 : _mineFrames.Average();
        public static double MineP95Ms => Pct(_mineFrames, 0.95);
        public static double MineMaxMs => _mineFrames.Count == 0 ? 0 : _mineFrames.Max();

        /// <summary>Time of the game's work started by the mod (its hits) in a frame, on average.</summary>
        public static double GameAvgMs => _frames.Count == 0 ? 0 : Sections.Values.Where(x => x.Game).Sum(x => x.TotalMs) / _frames.Count;

        private static double Pct(List<double> v, double p)
        {
            if (v.Count == 0) return 0;
            var s = v.OrderBy(x => x).ToList();
            return s[Math.Min(s.Count - 1, (int)Math.Floor(p * s.Count))];
        }

        /// <summary>The numbers in one line.</summary>
        public static string Report() =>
            $"frames {Frames}: avg {FrameAvgMs:0.0} ms, p95 {FrameP95Ms:0.0}, max {FrameMaxMs:0.0}; mods (own) a frame: avg {ModAvgMs:0.00} ms, p95 {ModP95Ms:0.00}, max {ModMaxMs:0.00}; {(Mine != null ? $"mine a frame: avg {MineAvgMs:0.00} ms, p95 {MineP95Ms:0.00}, max {MineMaxMs:0.00}; " : "")}game work started by the mod a frame: avg {GameAvgMs:0.00} ms; "
            + string.Join(", ", Sections.OrderByDescending(x => x.Value.SelfMs).Select(x => $"{x.Key}{(x.Value.Game ? " [game]" : "")} {x.Value.Calls}x total {x.Value.TotalMs:0} self {x.Value.SelfMs:0} max {x.Value.MaxMs:0.0}"));
    }
}
