using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UnitTests.ModLib
{
    /// <summary>
    /// SaveRequestCoordinator: one native save at a time, overlapping requests share one follow-up, results and callbacks
    /// only in Tick (main thread), a save that never ends fails after the timeout, observers see every save since a mark.
    /// </summary>
    [TestClass]
    public class SaveRequestCoordinatorTests
    {
        private sealed class FakeGame
        {
            public bool Saving;                       // DataMgr.isSaveData
            public long Now;                          // ms
            public bool ThrowOnStart;
            public long Session = 1;                  // GameHelper.GameSession
            public bool InGame = true;                // GameHelper.IsInGame
            public readonly List<Action<bool>> Pending = new List<Action<bool>>();
            public readonly List<string> Log = new List<string>();

            public void Start(Action<bool> done)
            {
                if (ThrowOnStart) throw new InvalidOperationException("no save");
                Saving = true;
                Pending.Add(done);
            }

            /// <summary>The game ends its oldest save (its flag goes off first, as the game does).</summary>
            public void Finish(bool ok)
            {
                Check.True(Pending.Count > 0, "a native save is running");
                var cb = Pending[0];
                Pending.RemoveAt(0);
                Saving = Pending.Count > 0;
                cb(ok);
            }
        }

        private const int TIMEOUT = 1000;

        private static SaveRequestCoordinator New(FakeGame f) =>
            new SaveRequestCoordinator(() => f.Saving, f.Start, () => f.Now, f.Log.Add, TIMEOUT, () => f.Session, () => f.InGame);

        [TestMethod, Description("A lone save starts at once; its callback gets the result in the next Tick, not before")]
        public void Save_ResultInTick()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? got = null;
            var e0 = c.Epoch;
            c.RequestSave(b => got = b);
            Check.Eq(1, f.Pending.Count, "the native save started");
            Check.Eq(e0 + 1, c.Epoch, "epoch moved");
            Check.True(c.IsBusy, "busy while it runs");
            f.Finish(true);
            Check.Null(got, "no callback outside Tick");
            c.Tick();
            Check.Eq(true, got, "callback of the request");
            Check.Eq(true, c.LastSucceeded, "LastSucceeded");
            Check.False(c.IsBusy, "idle after");
        }

        [TestMethod, Description("Requests while a save runs share one follow-up, started in the Tick after the first one ends")]
        public void Overlap_OneFollowUp()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? a = null, b = null, d = null;
            c.RequestSave(x => a = x);
            c.RequestSave(x => b = x);
            c.RequestSave(x => d = x);
            Check.Eq(1, f.Pending.Count, "one native save");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, a, "first request");
            Check.Null(b, "the follow-up has not ended");
            Check.Eq(1, f.Pending.Count, "the follow-up started");
            f.Finish(false);
            c.Tick();
            Check.Eq(false, b, "follow-up result (second)");
            Check.Eq(false, d, "follow-up result (third)");
            Check.Eq(0, f.Pending.Count, "no other save");
        }

        [TestMethod, Description("A request while the game saves by itself waits for its flag, then saves (never two native saves)")]
        public void GameSaving_Waits()
        {
            var f = new FakeGame { Saving = true };
            var c = New(f);
            bool? got = null;
            c.RequestSave(x => got = x);
            Check.Eq(0, f.Pending.Count, "not started while the game saves");
            c.Tick();
            Check.Eq(0, f.Pending.Count, "still waiting");
            f.Saving = false;
            c.Tick();
            Check.Eq(1, f.Pending.Count, "started once the game is done");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, got, "result");
        }

        [TestMethod, Description("The completion of the save thread is only queued: the callback runs in Tick, on the Tick's thread")]
        public void Completion_FromOtherThread()
        {
            var f = new FakeGame();
            var c = New(f);
            var thread = -1;
            c.RequestSave(_ => thread = Thread.CurrentThread.ManagedThreadId);
            var done = f.Pending[0];
            f.Pending.Clear();
            f.Saving = false;
            Task.Run(() => done(true)).Wait();
            Check.Eq(-1, thread, "nothing ran on the save thread");
            c.Tick();
            Check.Eq(Thread.CurrentThread.ManagedThreadId, thread, "callback on the thread of Tick");
        }

        [TestMethod, Description("A save never completed fails after the timeout; its late completion is ignored")]
        public void Timeout_Fails()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? got = null;
            c.RequestSave(x => got = x);
            f.Now = TIMEOUT / 2;
            c.Tick();
            Check.Null(got, "still waiting before the timeout");
            f.Now = TIMEOUT + 1;
            c.Tick();
            Check.Eq(false, got, "failed by the timeout");
            Check.Eq(false, c.LastSucceeded, "LastSucceeded");
            f.Finish(true);
            c.Tick();
            Check.Eq(false, c.LastSucceeded, "late completion ignored");
            Check.True(f.Log.Exists(x => x.Contains("ignored")), "logged");
        }

        [TestMethod, Description("After a timeout the follow-up still waits while the game is saving (hung save: no second save)")]
        public void Timeout_FollowUpWaitsForGame()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? b = null;
            c.RequestSave();
            c.RequestSave(x => b = x);
            f.Now = TIMEOUT + 1;
            c.Tick();
            Check.Eq(1, f.Pending.Count, "the follow-up did not start: the game still saves");
            f.Finish(false);
            c.Tick();
            Check.Eq(1, f.Pending.Count, "the follow-up started once the game is done");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, b, "follow-up result");
        }

        [TestMethod, Description("A native save that cannot start fails (in Tick) and the queue goes on")]
        public void StartThrows_Fails()
        {
            var f = new FakeGame { ThrowOnStart = true };
            var c = New(f);
            bool? got = null;
            c.RequestSave(x => got = x);
            c.Tick();
            Check.Eq(false, got, "failed");
            Check.False(c.IsBusy, "idle");
        }

        [TestMethod, Description("ObserveSaveSince: every save since the mark must succeed; with requireSave at least one")]
        public void Observe_AllSavesSinceMark()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? none = null, noneOk = null;
            c.ObserveSaveSince(c.Epoch, true, x => none = x);
            c.ObserveSaveSince(c.Epoch, false, x => noneOk = x);
            Check.Eq(false, none, "required save missing (idle: answered at once)");
            Check.Eq(true, noneOk, "nothing required");

            bool? mixed = null;
            var mark = c.Epoch;
            c.RequestSave();
            c.ObserveSaveSince(mark, true, x => mixed = x);
            f.Finish(false);
            c.Tick();
            c.RequestSave();
            f.Finish(true);
            c.Tick();
            Check.Eq(false, mixed, "a failed save since the mark (answered when idle after it)");

            bool? ok = null;
            mark = c.Epoch;
            c.RequestSave();
            c.ObserveSaveSince(mark, true, x => ok = x);
            Check.Null(ok, "waits while the save runs");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, ok, "successful save since the mark");
        }

        [TestMethod, Description("An observer waiting on a game that never stops saving is answered false after the timeout")]
        public void Observe_TimeoutWhileGameSaves()
        {
            var f = new FakeGame { Saving = true };
            var c = New(f);
            bool? got = null;
            c.ObserveSaveSince(c.Epoch, false, x => got = x);
            c.Tick();
            Check.Null(got, "waits while the game saves");
            f.Now = TIMEOUT + 1;
            c.Tick();
            Check.Eq(false, got, "failed by the timeout");
        }

        [TestMethod, Description("CancelFollowUp fails the queued callbacks only; the running save ends normally")]
        public void CancelFollowUp_QueuedOnly()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? first = null, queued = null;
            c.RequestSave(x => first = x);
            c.RequestSave(x => queued = x);
            c.CancelFollowUp();
            Check.Eq(false, queued, "queued callback failed");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, first, "running save");
            Check.Eq(0, f.Pending.Count, "no follow-up");
        }

        [TestMethod, Description("A callback that throws does not stop the other callbacks of the same save")]
        public void CallbackThrows_OthersRun()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? b = null;
            c.RequestSave();
            c.RequestSave(_ => throw new Exception("boom"));
            c.RequestSave(x => b = x);
            f.Finish(true);
            c.Tick();
            f.Finish(true);
            c.Tick();
            Check.Eq(true, b, "second callback of the follow-up ran");
        }

        [TestMethod, Description("Out of a game (title screen) the queued follow-up waits; another game loaded drops it with false")]
        public void FollowUp_NotOnTitle_DroppedOnOtherGame()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? first = null, queued = null;
            c.RequestSave(x => first = x);
            c.RequestSave(x => queued = x);
            f.InGame = false;                         // back to the title screen
            f.Finish(true);
            c.Tick();
            Check.Eq(true, first, "running save");
            Check.Eq(0, f.Pending.Count, "no save on the title screen");
            Check.Null(queued, "the follow-up waits");
            f.Session = 2;                            // another game loaded
            f.InGame = true;
            c.Tick();
            Check.Eq(false, queued, "follow-up of the game left: false");
            Check.Eq(0, f.Pending.Count, "the other game is not saved by it");
            Check.False(c.IsBusy, "idle");
        }

        [TestMethod, Description("Another game loaded while a save runs: its callbacks and observers get false at once, no save starts before it ends")]
        public void OtherGame_FailsWaitingCallbacks()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? running = null, obs = null, next = null;
            var mark = c.Epoch;
            c.RequestSave(x => running = x);
            c.ObserveSaveSince(mark, true, x => obs = x);
            f.Session = 2;
            c.Tick();
            Check.Eq(false, running, "callback of the running save");
            Check.Eq(false, obs, "observer");
            c.RequestSave(x => next = x);
            Check.Eq(1, f.Pending.Count, "the new game's save waits for the running native save");
            f.Finish(true);
            c.Tick();
            Check.Eq(1, f.Pending.Count, "then starts");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, next, "save of the new game");
            Check.Eq(false, running, "the old callback ran once (false)");
        }

        [TestMethod, Description("The saving state of the game throws: the completion taken is still delivered, no follow-up starts until it answers")]
        public void NativeQueryThrows_CallbacksKept()
        {
            var f = new FakeGame();
            var throwing = false;
            var c = new SaveRequestCoordinator(() => { if (throwing) throw new InvalidOperationException("il2cpp"); return f.Saving; },
                f.Start, () => f.Now, f.Log.Add, TIMEOUT, () => f.Session, () => f.InGame);
            bool? a = null, b = null;
            c.RequestSave(x => a = x);
            c.RequestSave(x => b = x);
            f.Finish(true);
            throwing = true;
            c.Tick();
            Check.Eq(true, a, "callback of the completed save delivered");
            Check.Eq(0, f.Pending.Count, "no follow-up while the state is unknown");
            Check.True(f.Log.Exists(x => x.Contains("unknown")), "logged");
            throwing = false;
            c.Tick();
            Check.Eq(1, f.Pending.Count, "follow-up once the game answers");
            f.Finish(true);
            c.Tick();
            Check.Eq(true, b, "follow-up result");
        }

        [TestMethod, Description("Same game: nothing dropped (the session only changes when a game is loaded)")]
        public void SameGame_NothingDropped()
        {
            var f = new FakeGame();
            var c = New(f);
            bool? b = null;
            c.RequestSave();
            c.RequestSave(x => b = x);
            f.Finish(true);
            c.Tick();
            f.Finish(true);
            c.Tick();
            Check.Eq(true, b, "follow-up");
            Check.False(f.Log.Exists(x => x.Contains("another game")), "no drop logged");
        }
    }
}