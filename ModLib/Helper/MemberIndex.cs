using System;
using System.Collections.Generic;

namespace ModLib.Helper
{
    /// <summary>
    /// Reverse index of lists of unit ids by key (the councils of the towns: town id -> unit ids, the teams: master id ->
    /// member ids), after the performance study of arcaneink: "the list holding a unit" scanned every list for each unit.
    /// The answer is checked against the lists (a hit still in its list is used; else the lists are scanned as before and
    /// the index fixed), so a unit removed or moved anywhere never gives a wrong answer; built again each month. A unit
    /// added to a list is forgotten (Forget): its next lookup scans the lists in their order, so a unit held by two lists
    /// still gets the first one, as the scan. No game type: unit tests. (2.3.17, gathered from Taoist.)
    /// </summary>
    public sealed class MemberIndex
    {
        private Dictionary<string, string> _of;
        private int _month = int.MinValue;
        private Dictionary<string, List<string>> _source;

        /// <summary>Builds and scans (tests).</summary>
        public int Builds { get; private set; }
        public int Scans { get; private set; }

        public void Reset() => _of = null;

        /// <summary>
        /// A unit added to a list (Hire): the next lookup scans the lists (an earlier list may hold it too, the scan gives
        /// the first one; noting the new key would give the last one added).
        /// </summary>
        public void Forget(string member)
        {
            if (_of != null && member != null) _of.Remove(member);
        }

        /// <summary>The key of the first list holding the member (as source.First(x => x.Value.Contains(member)).Key), null when none.</summary>
        public string KeyOf(Dictionary<string, List<string>> source, string member, int month)
        {
            if (source == null || member == null) return null;
            // another dictionary (a game loaded): built again for it
            if (_of == null || _month != month || !ReferenceEquals(_source, source)) Build(source, month);
            if (_of.TryGetValue(member, out var k) && source.TryGetValue(k, out var l) && l != null && l.Contains(member))
                return k;
            // not indexed, or moved since: the lists as before
            Scans++;
            foreach (var kv in source)
                if (kv.Value != null && kv.Value.Contains(member))
                {
                    _of[member] = kv.Key;
                    return kv.Key;
                }
            _of.Remove(member);
            return null;
        }

        private void Build(Dictionary<string, List<string>> source, int month)
        {
            _of = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in source)
                if (kv.Value != null)
                    foreach (var m in kv.Value)
                        if (m != null && !_of.ContainsKey(m)) _of[m] = kv.Key;
            _month = month;
            _source = source;
            Builds++;
        }
    }
}
