using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using System;
using System.Collections.Generic;

namespace UnitTests.ModLib
{
    /// <summary>SaveRequestCoordinator: overlapping saves coalesce; callbacks match the owning request; observers see success/failure.</summary>
    [TestClass]
    public class SaveRequestCoordinatorTests
    {
        private sealed class FakeNative
        {
            public bool Saving;
            public readonly List<Action<bool>> Pending = new List<Action<bool>>();
            public readonly List<Action> Pulses = new List<Action>();

            public void Start(Action<bool> done)
            {
                Saving = true;
                Pending.Add(done);
            }

            public void CompleteOldest(bool ok)
            {
                Check.True(Pending.Count > 0, "a native save is waiting");
                var cb = Pending[0];
                Pending.RemoveAt(0);
                Saving = Pending.Count > 0;
                cb(ok);
            }

            public void Schedule(Action act) => Pulses.Add(act);

            public void PulseAll()
            {
                var batch = Pulses.ToArray();
                Pulses.Clear();
                foreach (var p in batch)
                    p();
            }
        }

        private static SaveRequestCoordinator New(FakeNative n, List<string> log = null) =>
            new SaveRequestCoordinator(
                () => n.Saving,
                n.Start,
                n.Schedule,
                log == null ? (Action<string>)null : log.Add);

        [TestMethod, Description("A lone save delivers its bool to the request callback and advances Epoch")]
        public void RequestSave_DeliversResultToOwningCallback()
        {
            var n = new FakeNative();
            var c = New(n);
            bool? got = null;
            var epoch0 = c.Epoch;
            c.RequestSave(b => got = b);
            Check.Eq(epoch0 + 1, c.Epoch, "epoch bumps when the save starts");
            Check.True(c.IsBusy, "busy while native write runs");
            n.CompleteOldest(true);
            Check.Eq(true, got, "callback of this request");
            Check.Eq(true, c.LastSucceeded, "LastSucceeded");
            Check.False(c.IsBusy, "idle after success");
        }

        [TestMethod, Description("Second SaveGame while busy attaches only to the follow-up, not the in-flight request")]
        public void RequestSave_Overlap_CoalescesFollowUpCallbacks()
        {
            var n = new FakeNative();
            var c = New(n);
            bool? first = null, second = null, third = null;
            c.RequestSave(b => first = b);
            c.RequestSave(b => second = b);
            c.RequestSave(b => third = b);
            Check.Eq(1, n.Pending.Count, "only one native save started");
            n.CompleteOldest(true);
            Check.Eq(true, first, "in-flight callback");
            Check.Eq(null, second, "follow-up callbacks wait for the second save");
            Check.Eq(null, third, "coalesced");
            Check.Eq(1, n.Pending.Count, "follow-up started after the first completed");
            n.CompleteOldest(false);
            Check.Eq(false, second, "follow-up sees its own result");
            Check.Eq(false, third, "both follow-up callbacks share that result");
            Check.Eq(false, c.LastSucceeded, "last result is the follow-up");
        }

        [TestMethod, Description("ObserveSaveSince(require) is false when no save ran; true only after a successful save since the watermark")]
        public void ObserveSaveSince_RequireSave_NeedsSuccessfulEpoch()
        {
            var n = new FakeNative();
            var c = New(n);
            bool? a = null, b = null;
            var epoch = c.Epoch;
            c.ObserveSaveSince(epoch, requireSave: true, r => a = r);
            n.PulseAll();
            Check.Eq(false, a, "idle with no save: required save missing");

            epoch = c.Epoch;
            c.RequestSave();
            c.ObserveSaveSince(epoch, requireSave: true, r => b = r);
            n.CompleteOldest(false);
            n.PulseAll();
            Check.Eq(false, b, "failed checkpoint");

            bool? cOk = null;
            epoch = c.Epoch;
            c.RequestSave();
            c.ObserveSaveSince(epoch, requireSave: true, r => cOk = r);
            n.CompleteOldest(true);
            Check.Eq(true, cOk, "successful checkpoint");
        }

        [TestMethod, Description("CancelFollowUp drops the queued save and fails its callbacks; in-flight completes normally")]
        public void CancelFollowUp_FailsQueuedOnly()
        {
            var n = new FakeNative();
            var c = New(n);
            bool? first = null, queued = null;
            c.RequestSave(b => first = b);
            c.RequestSave(b => queued = b);
            c.CancelFollowUp(invokeCallbacksAsFailure: true);
            Check.Eq(false, queued, "queued callback failed by cancel");
            n.CompleteOldest(true);
            Check.Eq(true, first, "in-flight unaffected");
            Check.Eq(0, n.Pending.Count, "no follow-up started");
        }

        [TestMethod, Description("Stale completion ids are ignored when a newer in-flight id is active (safety for delayed native callbacks)")]
        public void Complete_IgnoresStaleRequestId()
        {
            // Drive Complete indirectly: start save, capture done, start is not possible twice without complete —
            // instead complete with true then ensure a second Complete from a duplicated callback is harmless via RequestSave flow.
            var n = new FakeNative();
            var c = New(n);
            var hits = 0;
            c.RequestSave(_ => hits++);
            var done = n.Pending[0];
            n.Pending.Clear();
            n.Saving = false;
            done(true);
            done(false); // stale duplicate
            Check.Eq(1, hits, "owning callback once");
            Check.Eq(true, c.LastSucceeded, "stale false ignored");
        }
    }
}
