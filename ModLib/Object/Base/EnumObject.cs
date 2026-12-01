using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ModLib.Object
{
    /// <summary>
    /// Base of "smart enums": static properties holding instances with values and extra data. Instances are registered in AllEnums.
    /// </summary>
    public abstract class EnumObject
    {
        #region Collector
        public static List<EnumObject> AllEnums { get; } = new List<EnumObject>();
        #endregion

        public string Value { get; private set; }

        // the name of the static property holding this instance: looked up once (reflection over every property of the type)
        private string name;
        private bool nameKnown;

        public string Name
        {
            get
            {
                if (nameKnown)
                    return name;
                var rs = this.GetType()
                    .GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(x => x.GetValue(null) as EnumObject == this)?.Name;
                // not found while the type is still initializing (its static properties not all set): asked again later
                if (rs != null)
                {
                    name = rs;
                    nameKnown = true;
                }
                return rs;
            }
        }

        /// <summary>
        /// Creates and registers the instance (optionally with a value).
        /// </summary>
        public EnumObject()
        {
            Init();
        }

        /// <summary>
        /// Creates and registers the instance (optionally with a value).
        /// </summary>
        public EnumObject(string value)
        {
            Init(value);
        }

        /// <summary>
        /// Stores the value and registers the instance.
        /// </summary>
        private void Init(string value = null)
        {
            Value = value;
            AllEnums.Add(this);
        }

        /// <summary>
        /// All instances declared as static properties of T.
        /// </summary>
        /// <summary>
        /// All instances declared as static properties of T (a copy: the caller may change it). The reflection is made once
        /// a type: the static properties of an EnumObject type are set once by its type initializer.
        /// </summary>
        public static T[] GetAllEnums<T>() where T : EnumObject
        {
            return (T[])Enums<T>.All().Clone();
        }

        /// <summary>
        /// Instance of T with the given Value.
        /// </summary>
        public static T GetEnumByVal<T>(string val) where T : EnumObject
        {
            return Enums<T>.All().FirstOrDefault(x => x.Value == val);
        }

        /// <summary>
        /// Instance of T with the given property name.
        /// </summary>
        public static T GetEnumByName<T>(string nm) where T : EnumObject
        {
            return Enums<T>.ByName(nm);
        }

        /// <summary>The instances of T and their property names, read once (not while the type is still initializing).</summary>
        private static class Enums<T> where T : EnumObject
        {
            private static T[] all;
            private static Dictionary<string, T> byName;

            public static T[] All()
            {
                var rs = all;
                if (rs != null)
                    return rs;
                var t = typeof(T);
                var props = t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .Where(x => t.IsAssignableFrom(x.PropertyType)).ToArray();
                rs = props.Select(x => (T)x.GetValue(null, null)).ToArray();
                // a null: T is still initializing (a property read from its type initializer), read again next time
                if (rs.All(x => x != null))
                {
                    var names = new Dictionary<string, T>();
                    for (var i = 0; i < props.Length; i++)
                        if (!names.ContainsKey(props[i].Name)) names[props[i].Name] = rs[i];
                    byName = names;
                    all = rs;
                }
                return rs;
            }

            public static T ByName(string nm)
            {
                var items = All();
                var names = byName;
                if (names != null)
                    return nm != null && names.TryGetValue(nm, out var v) ? v : null;
                return items.FirstOrDefault(x => x != null && x.Name == nm);
            }
        }

        /// <summary>
        /// Instance of T whose property equals the value.
        /// </summary>
        public static T GetEnumByProp<T>(string propName, object propValue) where T : EnumObject
        {
            var prop = typeof(T).GetProperty(propName, BindingFlags.Public | BindingFlags.Instance);
            return GetAllEnums<T>().FirstOrDefault(x => prop.GetValue(x, null) == propValue);
        }

        /// <summary>
        /// Instance of T by property name (throws when missing).
        /// </summary>
        public static T GetEnum<T>(string enumName) where T : EnumObject
        {
            var property = typeof(T).GetProperty(enumName, BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly);
            return (T)property.GetValue(null, null);
        }

        /// <summary>
        /// TypeFullName.Name
        /// </summary>
        public override string ToString()
        {
            return $"{this.GetType().FullName}.{this.Name}";
        }
    }
}
