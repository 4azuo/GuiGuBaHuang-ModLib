using System;
using System.Collections.Generic;

namespace ModLib.Helper
{
    /// <summary>
    /// The errors that come again and again (a handler failing at every frame, timer or unit): the first one is written in
    /// full and shown, the next ones are only counted, so one fault does not fill the log and the screen. Thread safe.
    /// </summary>
    public sealed class ErrorRepeat
    {
        /// <summary>What to do with an error.</summary>
        public enum Act
        {
            /// <summary>New, or silent for QuietTime: log, report, dialog.</summary>
            Full,
            /// <summary>Seen again: one line in the log (the 10th, 100th, 1000th... time).</summary>
            Count,
            /// <summary>Seen again: nothing.</summary>
            Skip,
        }

        private sealed class Entry
        {
            public int Times;
            public DateTime Last;
        }

        private readonly Dictionary<string, Entry> _seen = new Dictionary<string, Entry>();

        /// <summary>An error not seen for this long is a new one.</summary>
        public TimeSpan QuietTime { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Distinct errors kept (all forgotten beyond it: the memory stays bounded).</summary>
        public int MaxKeys { get; set; } = 500;

        /// <summary>Notes an error; times: how many times it came since it was last written in full.</summary>
        public Act Note(string key, DateTime now, out int times)
        {
            key = key ?? string.Empty;
            lock (_seen)
            {
                if (!_seen.TryGetValue(key, out var e))
                {
                    if (_seen.Count >= MaxKeys) _seen.Clear();
                    _seen[key] = e = new Entry();
                }
                else if (now - e.Last >= QuietTime)
                {
                    e.Times = 0;
                }
                e.Last = now;
                times = ++e.Times;
            }
            if (times == 1) return Act.Full;
            for (var n = 10L; n <= times; n *= 10)
                if (n == times) return Act.Count;
            return Act.Skip;
        }
    }
}
