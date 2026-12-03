using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace ModLib.Helper
{
    /// <summary>
    /// Result-aware save queue: one native save at a time, callbacks tied to the request that owns them, overlapping calls
    /// coalesced into one follow-up save. Driven by <see cref="Tick"/> on the main thread (ModDelayEvent, every 10 ms): the
    /// native completion may come from the save thread of the game, it is only queued there; callbacks, follow-ups and
    /// observers always run in Tick. A save whose completion never comes counts as failed after the timeout (the follow-up
    /// still waits until the game is no longer saving: a second native save while one is writing hangs the game).
    /// Pure state machine: GameHelper wires the native save, unit tests inject fakes.
    /// </summary>
    public sealed class SaveRequestCoordinator
    {
        public const int DEFAULT_TIMEOUT_MS = 180000;

        private readonly object _gate = new object();
        private readonly Func<bool> _isNativeSaving;
        private readonly Action<Action<bool>> _startNativeSave;
        private readonly Func<long> _nowMs;
        private readonly Func<long> _session;
        private readonly Func<bool> _canStartFollowUp;
        private readonly Action<string> _log;
        private long _lastSession;
        private readonly int _timeoutMs;
        private readonly ConcurrentQueue<KeyValuePair<int, bool>> _completions = new ConcurrentQueue<KeyValuePair<int, bool>>();

        private int _nextId = 1;
        private int _inflightId;
        private int _inflightEpoch;
        private long _inflightStart;
        private Action<bool> _inflightCallbacks;
        private bool _followUpRequested;
        private Action<bool> _followUpCallbacks;
        private int _epoch;
        private int _lastFailedEpoch;
        private int _lastCompletedId;
        private bool? _lastSucceeded;
        private readonly List<Observer> _observers = new List<Observer>();

        private sealed class Observer
        {
            public int EpochBefore;
            public bool RequireSave;
            public long Since;
            public Action<bool> OnResult;
        }

        /// <summary>
        /// Creates a coordinator; <paramref name="nowMs"/> is a monotonic clock in milliseconds; <paramref name="session"/>
        /// identifies the game loaded (changes when another game is loaded); <paramref name="canStartFollowUp"/>: a queued
        /// follow-up may start now (in a game, not on the title screen: it waits, and is dropped if another game loads).
        /// </summary>
        public SaveRequestCoordinator(Func<bool> isNativeSaving, Action<Action<bool>> startNativeSave, Func<long> nowMs,
            Action<string> log = null, int timeoutMs = DEFAULT_TIMEOUT_MS, Func<long> session = null, Func<bool> canStartFollowUp = null)
        {
            _isNativeSaving = isNativeSaving ?? throw new ArgumentNullException(nameof(isNativeSaving));
            _startNativeSave = startNativeSave ?? throw new ArgumentNullException(nameof(startNativeSave));
            _nowMs = nowMs ?? throw new ArgumentNullException(nameof(nowMs));
            _session = session ?? (() => 0L);
            _canStartFollowUp = canStartFollowUp ?? (() => true);
            _log = log;
            _timeoutMs = Math.Max(1, timeoutMs);
            try { _lastSession = _session(); } catch { _lastSession = 0; }
        }

        /// <summary>
        /// Another game loaded: the queued follow-up is dropped (it would save the other game), the callbacks of the
        /// running save and the observers get false now (they belong to the game left). The
        /// running native save is still awaited (its completion or the timeout) before any other save starts.
        /// </summary>
        private List<Action> SessionCheckUnlocked()
        {
            long cur;
            try { cur = _session(); } catch { return null; }   // unknown: nothing dropped
            if (cur == _lastSession) return null;
            Log($"SaveGame: another game loaded ({_lastSession} -> {cur}): queued save dropped, waiting callbacks failed");
            _lastSession = cur;
            var rs = new List<Action>();
            var inflight = _inflightCallbacks;
            _inflightCallbacks = null;
            if (inflight != null) rs.Add(() => SafeInvoke(inflight, false));
            var follow = _followUpCallbacks;
            _followUpCallbacks = null;
            _followUpRequested = false;
            if (follow != null) rs.Add(() => SafeInvoke(follow, false));
            foreach (var o in _observers)
            {
                var cb = o.OnResult;
                rs.Add(() => SafeInvoke(cb, false));
            }
            _observers.Clear();
            return rs;
        }

        /// <summary>Increments when a save of this coordinator starts.</summary>
        public int Epoch { get { lock (_gate) return _epoch; } }

        /// <summary>Request id of the last completed save (0 if none).</summary>
        public int LastCompletedRequestId { get { lock (_gate) return _lastCompletedId; } }

        /// <summary>Result of the last completed save (a timeout is a failure); null if none yet.</summary>
        public bool? LastSucceeded { get { lock (_gate) return _lastSucceeded; } }

        /// <summary>A save of this coordinator is running or queued, or the game is saving.</summary>
        public bool IsBusy { get { lock (_gate) return BusyUnlocked(); } }

        private bool BusyUnlocked() => _inflightId != 0 || _followUpRequested || NativeSaving();

        private bool _nativeSavingErrorLogged;

        private bool CanStartFollowUp()
        {
            try { return _canStartFollowUp(); }
            catch (Exception ex) { Log($"SaveGame: in a game unknown ({ex.Message}): follow-up waits"); return false; }
        }

        /// <summary>The game is saving; a query that throws counts as saving (no second save, the completions already taken are kept).</summary>
        private bool NativeSaving()
        {
            try { return _isNativeSaving(); }
            catch (Exception ex)
            {
                if (!_nativeSavingErrorLogged) { _nativeSavingErrorLogged = true; Log($"SaveGame: saving state of the game unknown ({ex.Message}): taken as saving"); }
                return true;
            }
        }

        /// <summary>
        /// Saves now when nothing is saving; otherwise one follow-up save (shared by every call meanwhile) starts once the
        /// running save is done, and <paramref name="onComplete"/> gets the result of that follow-up.
        /// </summary>
        public void RequestSave(Action<bool> onComplete = null)
        {
            Action start = null;
            List<Action> left;
            lock (_gate)
            {
                left = SessionCheckUnlocked();
                if (BusyUnlocked())
                {
                    _followUpRequested = true;
                    if (onComplete != null) _followUpCallbacks += onComplete;
                    Log($"SaveGame: follow-up queued (running request {_inflightId}, game saving {NativeSaving()})");
                }
                else start = BeginUnlocked(onComplete);
            }
            RunAll(left);
            start?.Invoke();
        }

        /// <summary>
        /// <paramref name="onResult"/> runs (in a Tick, or now when idle) once no save is running or queued: true when every
        /// save started after <paramref name="epochBefore"/> succeeded and, with <paramref name="requireSave"/>, at least one
        /// did. False after the timeout when the saves never end.
        /// </summary>
        public void ObserveSaveSince(int epochBefore, bool requireSave, Action<bool> onResult)
        {
            if (onResult == null) return;
            List<Action> ready, left;
            lock (_gate)
            {
                left = SessionCheckUnlocked();
                _observers.Add(new Observer { EpochBefore = epochBefore, RequireSave = requireSave, Since = _nowMs(), OnResult = onResult });
                ready = TakeObserversUnlocked();
            }
            RunAll(left);
            RunAll(ready);
        }

        /// <summary>Runs <paramref name="act"/> once no save is running or queued (success not required).</summary>
        public void WhenIdle(Action act)
        {
            if (act == null) return;
            ObserveSaveSince(Epoch, false, _ => act());
        }

        /// <summary>Drops the queued follow-up (its callbacks get false when asked); a running save is left alone.</summary>
        public void CancelFollowUp(bool invokeCallbacksAsFailure = true)
        {
            Action<bool> cbs;
            lock (_gate)
            {
                cbs = _followUpCallbacks;
                _followUpCallbacks = null;
                _followUpRequested = false;
            }
            if (invokeCallbacksAsFailure) SafeInvoke(cbs, false);
        }

        /// <summary>
        /// Main thread, every few ms: completions of the game, the timeout of a save that never ends, the queued follow-up,
        /// the observers.
        /// </summary>
        public void Tick()
        {
            var done = new List<KeyValuePair<Action<bool>, bool>>();
            Action start = null;
            List<Action> ready, left;
            lock (_gate)
            {
                left = SessionCheckUnlocked();
                while (_completions.TryDequeue(out var c))
                {
                    if (c.Key != _inflightId) { Log($"SaveGame: completion of request {c.Key} ignored (running: {_inflightId})"); continue; }
                    done.Add(new KeyValuePair<Action<bool>, bool>(CompleteUnlocked(c.Value), c.Value));
                }
                if (_inflightId != 0 && _nowMs() - _inflightStart > _timeoutMs)
                {
                    Log($"SaveGame: request {_inflightId} not completed after {_timeoutMs / 1000} s: failed");
                    done.Add(new KeyValuePair<Action<bool>, bool>(CompleteUnlocked(false), false));
                }
                if (_inflightId == 0 && _followUpRequested && !NativeSaving() && CanStartFollowUp())
                {
                    var cbs = _followUpCallbacks;
                    _followUpCallbacks = null;
                    _followUpRequested = false;
                    start = BeginUnlocked(cbs);
                }
                ready = TakeObserversUnlocked();
            }
            RunAll(left);
            foreach (var d in done) SafeInvoke(d.Key, d.Value);
            start?.Invoke();
            RunAll(ready);
        }

        private Action BeginUnlocked(Action<bool> onComplete)
        {
            var id = _nextId++;
            _inflightId = id;
            _inflightEpoch = ++_epoch;
            _inflightStart = _nowMs();
            _inflightCallbacks = onComplete;
            Log($"SaveGame: request {id} starts (epoch {_epoch})");
            return () =>
            {
                try { _startNativeSave(ok => _completions.Enqueue(new KeyValuePair<int, bool>(id, ok))); }
                catch (Exception ex)
                {
                    Log($"SaveGame: request {id} could not start: {ex.Message}");
                    _completions.Enqueue(new KeyValuePair<int, bool>(id, false));
                }
            };
        }

        private Action<bool> CompleteUnlocked(bool success)
        {
            var cbs = _inflightCallbacks;
            Log($"SaveGame: request {_inflightId} done, success {success}");
            if (!success) _lastFailedEpoch = _inflightEpoch;
            _lastCompletedId = _inflightId;
            _lastSucceeded = success;
            _inflightCallbacks = null;
            _inflightId = 0;
            return cbs;
        }

        private List<Action> TakeObserversUnlocked()
        {
            if (_observers.Count == 0) return null;
            var idle = !BusyUnlocked();
            var now = _nowMs();
            List<Action> rs = null;
            for (var i = _observers.Count - 1; i >= 0; i--)
            {
                var o = _observers[i];
                bool ok;
                if (idle)
                    ok = _epoch > o.EpochBefore ? _lastFailedEpoch <= o.EpochBefore : !o.RequireSave;
                else if (now - o.Since > _timeoutMs)
                {
                    ok = false;
                    Log($"SaveGame: observer since epoch {o.EpochBefore} still waiting after {_timeoutMs / 1000} s: failed");
                }
                else continue;
                _observers.RemoveAt(i);
                var cb = o.OnResult;
                (rs = rs ?? new List<Action>()).Insert(0, () => SafeInvoke(cb, ok));
            }
            return rs;
        }

        private static void RunAll(List<Action> actions)
        {
            if (actions == null) return;
            foreach (var a in actions) a();
        }

        private void SafeInvoke(Action<bool> cb, bool value)
        {
            if (cb == null) return;
            foreach (Action<bool> one in cb.GetInvocationList())
            {
                try { one(value); }
                catch (Exception ex) { Log($"SaveGame: callback error: {ex}"); }
            }
        }

        private void Log(string msg) => _log?.Invoke(msg);
    }
}
