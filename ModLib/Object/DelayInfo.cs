using ModLib.Mod;
using System;
using System.Reflection;

namespace ModLib.Object
{
    /// <summary>
    /// A queued delayed call of ModDelayEvent (event, method or custom action, parameter, delay, start time).
    /// </summary>
    public class DelayInfo
    {
        public ModEvent Event { get; set; }
        public MethodInfo Method { get; set; }
        public Action CustomMethod { get; set; }
        public object Parameter {  get; set; }
        public int Delay { get; set; }
        public DateTime Start { get; } = DateTime.Now;
        /// <summary>
        /// When true (default for method handlers), <see cref="Mod.ModDelayEvent"/> keeps this item queued while a
        /// native save is in progress so world data is not mutated mid-serialization. Custom actions ignore this
        /// unless set explicitly.
        /// </summary>
        public bool DeferDuringSave { get; set; } = true;
    }
}
