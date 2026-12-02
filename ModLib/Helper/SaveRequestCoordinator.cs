using System;
using System.Collections.Generic;

namespace ModLib.Helper
{
    /// <summary>
    /// Result-aware save queue: one native save at a time, callbacks tied to the request that owns them,
    /// overlapping calls coalesce into a single follow-up save. Pure state machine — GameHelper wires
    /// native <c>SaveData</c>; unit tests inject fakes.
    /// </summary>
    public sealed class SaveRequestCoordinator
    {
        private readonly object _gate = new object();
        private readonly Func<bool> _isNativeSaving;
        private readonly Action<Action<bool>> _startNativeSave;
        private readonly Action<Action> _scheduleIdlePulse;
        private readonly Action<string> _log;

        private int _nextId = 1;
        private int _inflightId;
        private Action<bool> _inflightCallbacks;
        private bool _followUpRequested;
        private Action<bool> _followUpCallbacks;
        private bool _idlePulseScheduled;
        private int _epoch;
        private int _lastCompletedId;
        private bool? _lastSucceeded;
        private readonly List<SaveObserver> _observers = new List<SaveObserver>();

        private struct SaveObserver
        {
            public int EpochBefore;
            public bool RequireSave;
            public Action<bool> OnResult;
        }

        /// <summary>Creates a coordinator. <paramref name="scheduleIdlePulse"/> runs an action once native traffic may have cleared (e.g. ModDelayEvent).</summary>
        public SaveRequestCoordinator(
            Func<bool> isNativeSaving,
            Action<Action<bool>> startNativeSave,
            Action<Action> scheduleIdlePulse,
            Action<string> log = null)
        {
            _isNativeSaving = isNativeSaving ?? throw new ArgumentNullException(nameof(isNativeSaving));
            _startNativeSave = startNativeSave ?? throw new ArgumentNullException(nameof(startNativeSave));
            _scheduleIdlePulse = scheduleIdlePulse ?? throw new ArgumentNullException(nameof(scheduleIdlePulse));
            _log = log;
        }

        /// <summary>Increments when a save owned by this coordinator begins.</summary>
        public int Epoch { get { lock (_gate) return _epoch; } }

        /// <summary>Request id of the last completed coordinator save (0 if none).</summary>
        public int LastCompletedRequestId { get { lock (_gate) return _lastCompletedId; } }

        /// <summary>Result of the last completed coordinator save; null if none yet.</summary>
        public bool? LastSucceeded { get { lock (_gate) return _lastSucceeded; } }

        /// <summary>True while this coordinator has an in-flight save or a follow-up queued, or the native flag is set.</summary>
        public bool IsBusy
        {
            get
            {
                lock (_gate)
                    return _inflightId != 0 || _followUpRequested || _isNativeSaving();
            }
        }

        /// <summary>
        /// Queues a save. If one is already running (ours or native), coalesces into one follow-up and attaches
        /// <paramref name="onComplete"/> to that follow-up only (not the in-flight request).
        /// </summary>
        public void RequestSave(Action<bool> onComplete = null)
        {
            Action start = null;
            lock (_gate)
            {
                if (_inflightId != 0 || _isNativeSaving())
                {
                    _followUpRequested = true;
                    if (onComplete != null)
                        _followUpCallbacks += onComplete;
                    Log($"SaveGame: queued follow-up (inflight={_inflightId}, native={_isNativeSaving()})");
                    EnsureIdlePulseUnlocked();
                    return;
                }
                start = BeginUnlocked(onComplete);
            }
            start?.Invoke();
        }

        /// <summary>
        /// Invokes <paramref name="onResult"/> once idle after this call.
        /// If <paramref name="requireSave"/>, a save that started after <paramref name="epochBefore"/> must have succeeded.
        /// A failed save since <paramref name="epochBefore"/> yields false even when not required.
        /// </summary>
        public void ObserveSaveSince(int epochBefore, bool requireSave, Action<bool> onResult)
        {
            if (onResult == null)
                return;
            List<Action> invoke = null;
            lock (_gate)
            {
                _observers.Add(new SaveObserver
                {
                    EpochBefore = epochBefore,
                    RequireSave = requireSave,
                    OnResult = onResult
                });
                invoke = TakeReadyObserversUnlocked();
                if (invoke == null)
                    EnsureIdlePulseUnlocked();
            }
            RunAll(invoke);
        }

        /// <summary>Runs <paramref name="act"/> when not busy. Does not require a successful save.</summary>
        public void WhenIdle(Action act)
        {
            if (act == null)
                return;
            ObserveSaveSince(Epoch, requireSave: false, onResult: _ => act());
        }

        /// <summary>Drops the coalesced follow-up; optional failure callbacks. In-flight native save is left alone.</summary>
        public void CancelFollowUp(bool invokeCallbacksAsFailure = true)
        {
            Action<bool> cbs;
            lock (_gate)
            {
                cbs = _followUpCallbacks;
                _followUpCallbacks = null;
                _followUpRequested = false;
            }
            if (invokeCallbacksAsFailure)
                SafeInvoke(cbs, false);
        }

        /// <summary>Called when native saving may have cleared; starts a queued follow-up or flushes observers.</summary>
        public void OnIdlePulse()
        {
            Action start = null;
            List<Action> invoke = null;
            lock (_gate)
            {
                _idlePulseScheduled = false;
                if (_inflightId != 0)
                    return;
                if (_isNativeSaving())
                {
                    EnsureIdlePulseUnlocked();
                    return;
                }
                if (_followUpRequested)
                {
                    var cbs = _followUpCallbacks;
                    _followUpCallbacks = null;
                    _followUpRequested = false;
                    start = BeginUnlocked(cbs);
                }
                else
                {
                    invoke = TakeReadyObserversUnlocked();
                }
            }
            start?.Invoke();
            RunAll(invoke);
        }

        /// <summary>Returns a starter that must run outside the lock (calls into native save).</summary>
        private Action BeginUnlocked(Action<bool> onComplete)
        {
            var id = _nextId++;
            _inflightId = id;
            _inflightCallbacks = onComplete;
            _epoch++;
            Log($"SaveGame: start request={id} epoch={_epoch}");
            var capturedId = id;
            return () => _startNativeSave(success => Complete(capturedId, success));
        }

        private void Complete(int requestId, bool success)
        {
            Action<bool> callbacks;
            Action startFollowUp = null;
            List<Action> invoke = null;
            lock (_gate)
            {
                if (requestId != _inflightId)
                {
                    Log($"SaveGame: ignore stale completion request={requestId} inflight={_inflightId}");
                    return;
                }
                callbacks = _inflightCallbacks;
                _inflightCallbacks = null;
                _inflightId = 0;
                _lastCompletedId = requestId;
                _lastSucceeded = success;
                Log($"SaveGame: done request={requestId} success={success}");

                if (_followUpRequested)
                {
                    if (_isNativeSaving())
                    {
                        EnsureIdlePulseUnlocked();
                    }
                    else
                    {
                        var cbs = _followUpCallbacks;
                        _followUpCallbacks = null;
                        _followUpRequested = false;
                        startFollowUp = BeginUnlocked(cbs);
                    }
                }
                else
                {
                    invoke = TakeReadyObserversUnlocked();
                    if (invoke == null && (_followUpRequested || _isNativeSaving() || _observers.Count > 0))
                        EnsureIdlePulseUnlocked();
                }
            }

            SafeInvoke(callbacks, success);
            startFollowUp?.Invoke();
            RunAll(invoke);
        }

        /// <summary>If idle, removes and returns observer invocations; otherwise null (still waiting).</summary>
        private List<Action> TakeReadyObserversUnlocked()
        {
            if (_inflightId != 0 || _followUpRequested || _isNativeSaving() || _observers.Count == 0)
                return null;

            var epoch = _epoch;
            var lastOk = _lastSucceeded;
            var due = _observers.ToArray();
            _observers.Clear();
            var invoke = new List<Action>(due.Length);
            foreach (var o in due)
            {
                bool ok;
                if (epoch > o.EpochBefore)
                    ok = lastOk == true;
                else if (o.RequireSave)
                    ok = false;
                else
                    ok = true;
                var cb = o.OnResult;
                var result = ok;
                invoke.Add(() => SafeInvoke(cb, result));
            }
            return invoke;
        }

        private void EnsureIdlePulseUnlocked()
        {
            if (_idlePulseScheduled)
                return;
            _idlePulseScheduled = true;
            _scheduleIdlePulse(OnIdlePulse);
        }

        private static void RunAll(List<Action> actions)
        {
            if (actions == null)
                return;
            foreach (var a in actions)
                a();
        }

        private void SafeInvoke(Action<bool> cb, bool value)
        {
            if (cb == null)
                return;
            try { cb(value); }
            catch (Exception ex) { Log($"SaveGame: callback error: {ex}"); }
        }

        private void Log(string msg) => _log?.Invoke(msg);
    }
}
