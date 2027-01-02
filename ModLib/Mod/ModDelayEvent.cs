using EGameTypeData;
using ModLib.Attributes;
using ModLib.Object;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using ModLib.Helper;

namespace ModLib.Mod
{
    /// <summary>
    /// Built-in scheduler (Global, order 1, works everywhere). Runs queued event methods/actions after a delay, checked every 10 ms.
    /// </summary>
    [Cache("$DELAY$", OrderIndex = 1, CacheType = CacheAttribute.CType.Global, WorkOn = CacheAttribute.WType.All)]
    public class ModDelayEvent : ModEvent
    {
        public static ModDelayEvent Instance { get; set; }
        private static List<DelayInfo> DelayEvents { get; } = new List<DelayInfo>();

        [JsonIgnore]
        public DelayInfo ProcessingEventInfo { get; set; }

        /// <summary>
        /// Executes and removes all delayed events whose delay has elapsed; exceptions are logged unless ErrorIgnore is set.
        /// </summary>
        public override void OnTimeUpdate10ms()
        {
            base.OnTimeUpdate10ms();
            // results of the saves (queued by the save thread of the game), follow-up saves, save diagnostics
            try { GameHelper.TickSaves(); } catch (Exception ex) { DebugHelper.WriteLine($"TickSaves: {ex.Message}"); }
            // the errors of the background threads (their dialog is a UI of Unity: main thread only)
            DebugHelper.FlushThreadErrors();
            lock (DelayEvents)
            {
                // nothing waits most of the time: no work, no garbage, 100 times a second
                if (DelayEvents.Count == 0)
                    return;
                var now = DateTime.Now;
                var events = DelayEvents.Where(x => (now - x.Start).TotalMilliseconds > x.Delay).ToArray();
                if (events.Length == 0)
                    return;
                var due = new HashSet<DelayInfo>(events);
                DelayEvents.RemoveAll(due.Contains);
                foreach (var e in events)
                {
                    try
                    {
                        ProcessingEventInfo = e;
                        if (e.CustomMethod != null)
                        {
                            EventHelper.RunMinorEvent(e.Event, e.CustomMethod);
                        }
                        else
                        {
                            EventHelper.RunMinorEvent(e.Event, e.Method, e.Parameter);
                        }
                    }
                    catch (Exception ex)
                    {
                        var exMethod = ex?.GetCallingMethod();
                        if (e.Method?.GetAttributeOnMethodOrClass<ErrorIgnoreAttribute>() == null &&
                            exMethod?.GetAttributeOnMethodOrClass<ErrorIgnoreAttribute>() == null)
                        {
                            // Method is null for a custom action: an exception here lost every other event due now
                            DebugHelper.WriteLine(new Exception($"{e.Event}.{e.Method?.Name ?? e.CustomMethod?.Method.Name}({e.Parameter}) : {e.Event.ModId}, {e.Event.CacheId}, {e.Event.CacheType}, {e.Event.WorkOn}", ex));
                        }
                        else
                        {
                            // [ErrorIgnore]: no dialog, but the error is still logged (once)
                            DebugHelper.WriteIgnoredError($"{e.Event}.{e.Method?.Name ?? e.CustomMethod?.Method.Name} (delayed) : {e.Event.ModId}, {e.Event.CacheId}", ex);
                        }
                    }
                }
            }
        }

        /// <summary>The queued dramas of DramaHelper (one at a time, after the open one closes).</summary>
        public override void OnTimeUpdate500ms()
        {
            base.OnTimeUpdate500ms();
            DramaHelper.PumpDramaQueue();
        }

        /// <summary>A drama closed: the quiet period of the drama queue (DramaHelper.QueueQuietMs).</summary>
        public override void OnCloseUIEnd(CloseUIEnd e)
        {
            base.OnCloseUIEnd(e);
            DramaHelper.NoteUIClosed(e?.uiType?.uiName);
        }

        /// <summary>
        /// Queues an event method (by MethodInfo or name) or a custom action to run after delayMsec.
        /// </summary>
        public void DelayEvent(ModEvent ev, MethodInfo method, object e, int delayMsec)
        {
            lock (DelayEvents)
            {
                DelayEvents.Add(new DelayInfo
                {
                    Event = ev,
                    Method = method,
                    Parameter = e,
                    Delay = delayMsec
                });
            }
        }

        /// <summary>
        /// Queues an event method (by MethodInfo or name) or a custom action to run after delayMsec.
        /// </summary>
        public void DelayEvent(ModEvent ev, string methodName, object e, int delayMsec)
        {
            var method = ev.GetType().GetMethod(methodName);
            if (method != null)
            {
                DelayEvent(ev, method, e, delayMsec);
            }
        }

        /// <summary>
        /// Runs an action once the world map is quiet (GameHelper.IsMapIdle, and not <paramref name="busy"/>), checked every
        /// pollMsec (first after delayMsec). 2.4.0.
        /// </summary>
        public void WhenMapIdle(ModEvent ev, Action action, Func<bool> busy = null, int delayMsec = 500, int pollMsec = 1000)
        {
            DelayEvent(ev, () =>
            {
                if (GameHelper.IsMapIdle(busy)) action();
                else WhenMapIdle(ev, action, busy, pollMsec, pollMsec);
            }, delayMsec);
        }

        /// <summary>
        /// Queues an event method (by MethodInfo or name) or a custom action to run after delayMsec.
        /// </summary>
        public void DelayEvent(ModEvent ev, Action action, int delayMsec)
        {
            lock (DelayEvents)
            {
                DelayEvents.Add(new DelayInfo
                {
                    Event = ev,
                    CustomMethod = action,
                    Delay = delayMsec
                });
            }
        }
    }
}
