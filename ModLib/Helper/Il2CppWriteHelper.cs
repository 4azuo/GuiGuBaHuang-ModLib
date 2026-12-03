using System;
using System.Collections.Generic;
using UnhollowerBaseLib;

namespace ModLib.Helper
{
    /// <summary>
    /// Writes a reference (a string, an object) into an object or an array of the game WITH the write barrier of its
    /// incremental GC. The setters and indexers of Unhollower store the pointer directly: while the GC is marking, the
    /// new object can stay unmarked and be collected while the game still points to it; its memory is then given to
    /// another object and the save of the game fails ("Fail to save the game": InvalidCastException Int32 -> String at
    /// allUnit.&lt;id&gt;.f[i], f = the heart art slots, abilitys, of a unit). Use these for every reference written into
    /// saved data of the game (strings of unitData, slots of its arrays, lists / dictionaries set on it).
    /// </summary>
    public static class Il2CppWriteHelper
    {
        /// <summary>Bytes before the first item of an Il2Cpp array: object header (class, monitor), bounds, max_length.</summary>
        private static readonly int ArrayHeader = 4 * IntPtr.Size;

        private static readonly Dictionary<Tuple<IntPtr, string>, int> _offsets = new Dictionary<Tuple<IntPtr, string>, int>();

        /// <summary>Writes a string into a slot of an array of strings of the game (Il2CppStringArray[index] = value, with the GC write barrier).</summary>
        public static void SetItem(Il2CppStringArray array, int index, string value)
        {
            SetItemPtr(array, index, IL2CPP.ManagedStringToIl2Cpp(value));
        }

        /// <summary>Writes an object into a slot of an array of objects of the game (with the GC write barrier).</summary>
        public static void SetItem<T>(Il2CppReferenceArray<T> array, int index, T value) where T : Il2CppObjectBase
        {
            SetItemPtr(array, index, IL2CPP.Il2CppObjectBaseToPtr(value));
        }

        private static void SetItemPtr(Il2CppObjectBase array, int index, IntPtr value)
        {
            var a = IL2CPP.Il2CppObjectBaseToPtrNotNull(array);
            var length = (long)IL2CPP.il2cpp_array_length(a);
            if (index < 0 || index >= length)
                throw new IndexOutOfRangeException($"index {index} out of {length}");
            IL2CPP.il2cpp_gc_wbarrier_set_field(a, IntPtr.Add(a, ArrayHeader + index * IntPtr.Size), value);
        }

        /// <summary>Sets a string field of an object of the game (obj.field = value, with the GC write barrier).</summary>
        public static void SetField(Il2CppObjectBase obj, string field, string value)
        {
            SetFieldPtr(obj, field, IL2CPP.ManagedStringToIl2Cpp(value));
        }

        /// <summary>Sets an object field of an object of the game (obj.field = value, with the GC write barrier).</summary>
        public static void SetField(Il2CppObjectBase obj, string field, Il2CppObjectBase value)
        {
            SetFieldPtr(obj, field, IL2CPP.Il2CppObjectBaseToPtr(value));
        }

        private static void SetFieldPtr(Il2CppObjectBase obj, string field, IntPtr value)
        {
            var o = IL2CPP.Il2CppObjectBaseToPtrNotNull(obj);
            var cls = IL2CPP.il2cpp_object_get_class(o);
            var key = Tuple.Create(cls, field);
            int offset;
            lock (_offsets)
            {
                if (!_offsets.TryGetValue(key, out offset))
                {
                    var f = IntPtr.Zero;
                    for (var c = cls; f == IntPtr.Zero && c != IntPtr.Zero; c = IL2CPP.il2cpp_class_get_parent(c))
                        f = IL2CPP.GetIl2CppField(c, field);
                    if (f == IntPtr.Zero)
                        throw new MissingFieldException(obj.GetType().FullName, field);
                    offset = (int)IL2CPP.il2cpp_field_get_offset(f);
                    _offsets[key] = offset;
                }
            }
            IL2CPP.il2cpp_gc_wbarrier_set_field(o, IntPtr.Add(o, offset), value);
        }

        /// <summary>A new array of strings of the game holding these values (its slots written with the GC write barrier).</summary>
        public static Il2CppStringArray NewStringArray(params string[] values)
        {
            var array = new Il2CppStringArray(values.Length);
            for (var i = 0; i < values.Length; i++)
                SetItem(array, i, values[i]);
            return array;
        }

        /// <summary>A copy of an array of strings of the game (a new array, its slots written with the GC write barrier).</summary>
        public static Il2CppStringArray Copy(Il2CppStringArray source)
        {
            if (source == null) return null;
            var copy = new Il2CppStringArray(source.Length);
            for (var i = 0; i < source.Length; i++)
                SetItem(copy, i, source[i]);
            return copy;
        }
    }
}
