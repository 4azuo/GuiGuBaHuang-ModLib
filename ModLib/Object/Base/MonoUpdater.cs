using System;
using UnityEngine;

namespace ModLib.Object
{
    /// <summary>
    /// Il2Cpp MonoBehaviour attached to g.root; calls UpdateFunc every frame (drives OnMonoUpdate) and LateUpdates
    /// after every Update of the frame, before it is drawn (e.g. to hold the camera over the tweens of the game).
    /// </summary>
    public class MonoUpdater : MonoBehaviour
    {
        /// <summary>
        /// Il2Cpp constructor.
        /// </summary>
        public MonoUpdater(IntPtr ptr) : base(ptr) { }

        public Action UpdateFunc { get; set; }
        /// <summary>Called every frame from LateUpdate (after the Updates and tweens of the frame, before it is drawn).</summary>
        public static event Action LateUpdates
        {
            add { _late = (Action)Delegate.Combine(_late, value); _lateList = ListOf(_late); }
            remove { _late = (Action)Delegate.Remove(_late, value); _lateList = ListOf(_late); }
        }

        private static Action _late;
        // the subscribers one by one (made when they change, not every frame)
        private static Action[] _lateList = new Action[0];

        private static Action[] ListOf(Action all) =>
            all == null ? new Action[0] : Array.ConvertAll(all.GetInvocationList(), x => (Action)x);

        //Dont delete
        void Update()
        {
            // never an exception out to Unity
            try { UpdateFunc?.Invoke(); } catch (Exception ex) { ModLib.Helper.DebugHelper.WriteLine(ex); }
        }

        //Dont delete
        void LateUpdate()
        {
            // one that fails does not stop the next ones
            foreach (var act in _lateList)
            {
                try { act(); } catch (Exception ex) { ModLib.Helper.DebugHelper.WriteLine(ex); }
            }
        }
    }
}
