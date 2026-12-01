using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using ModLib.Object;
using System;
using System.Collections.Generic;
using TypeDescriptor = System.ComponentModel.TypeDescriptor;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace UnitTests.ModLib
{
    /// <summary>A second test enum (several entries, an extra non-enum static property).</summary>
    public class TestShapeEnum : EnumObject
    {
        public static TestShapeEnum Circle { get; } = new TestShapeEnum("c");
        public static TestShapeEnum Square { get; } = new TestShapeEnum("s");
        public static TestShapeEnum Triangle { get; } = new TestShapeEnum("t");
        public static int NotAnEnum { get; } = 7;
        private TestShapeEnum(string v) : base(v) { }
    }

    /// <summary>A plain class without a converter of its own (Parse of a reference type).</summary>
    public class TestPlainItem { public int N { get; set; } }

    public enum TestDay { Mon, Tue }

    /// <summary>
    /// The caches of ModLib 2.3.10 (performance of the monthly tick) give the results of the code before them:
    /// Parse&lt;T&gt; (same-type shortcut, converter looked up once) against a copy of the code of before over many value /
    /// type pairs; EnumObject (reflection made once a type) against the reflection of before.
    /// </summary>
    [TestClass]
    public class PerfCacheTests
    {
        [ClassInitialize]
        public static void Init(TestContext _) => RuntimeHelpers.RunClassConstructor(typeof(TestShapeEnum).TypeHandle);

        /// <summary>ParseHelper.Parse as it was before 2.3.10 (the reference).</summary>
        private static O OldParse<O>(object value, O def = default)
        {
            var t = typeof(O);
            var converter = TypeDescriptor.GetConverter(t);
            try
            {
                if (converter.CanConvertTo(t))
                    return (O)converter.ConvertTo(value, t);
                if (converter.CanConvertFrom(t))
                    return (O)converter.ConvertFrom(value);
                return (O)Convert.ChangeType(value, t);
            }
            catch (Exception)
            {
                return def;
            }
        }

        private static readonly object[] VALUES =
        {
            null, 0, 1, -5, int.MaxValue, int.MinValue, 3L, 1e20d, 2.5d, -0.5d, double.NaN, 1.5f, float.PositiveInfinity, 7m,
            true, false, "12", "1.5", "-3", "true", "abc", "", (short)4, (byte)9, 'x', TestDay.Tue, new TestPlainItem { N = 1 },
            new int[] { 1 }, new List<int>(),
        };

        private static void Same<O>(List<string> problems)
        {
            foreach (var v in VALUES)
            {
                var expected = OldParse<O>(v);
                var actual = v.Parse<O>();
                if (!Equals(expected, actual) && !(expected is double d1 && actual is double d2 && double.IsNaN(d1) && double.IsNaN(d2))
                    && !(expected is float f1 && actual is float f2 && float.IsNaN(f1) && float.IsNaN(f2)))
                    problems.Add($"Parse<{typeof(O).Name}>({(v == null ? "null" : v.GetType().Name + " " + v)}): before {expected?.ToString() ?? "null"}, now {actual?.ToString() ?? "null"}");
                // a reference type given back as it is: the same instance
                if (v != null && !v.GetType().IsValueType && v.GetType() == typeof(O) && !ReferenceEquals(v, actual))
                    problems.Add($"Parse<{typeof(O).Name}>: the same instance expected");
            }
        }

        [TestMethod, Description("Parse<T> (2.3.10: an O given back as it is, the converter looked up once) = Parse of before, for every value x type pair")]
        public void Parse_SameAsBefore()
        {
            var problems = new List<string>();
            Same<int>(problems); Same<long>(problems); Same<short>(problems); Same<byte>(problems);
            Same<float>(problems); Same<double>(problems); Same<decimal>(problems); Same<bool>(problems);
            Same<string>(problems); Same<char>(problems); Same<TestDay>(problems); Same<int?>(problems);
            Same<TestPlainItem>(problems); Same<object>(problems); Same<int[]>(problems);
            Check.None(problems, "value x type pairs where Parse differs from before", VALUES.Length * 15);
        }

        [TestMethod, Description("Parse<T> with a fallback: the fallback when the conversion fails, as before")]
        public void Parse_FallbackSameAsBefore()
        {
            Check.Eq(OldParse("abc", -1), "abc".Parse(-1), "\"abc\" -> int, fallback -1");
            Check.Eq(OldParse<int?>(null, 5), ((object)null).Parse<int?>(5), "null -> int?, fallback 5");
            Check.Eq(OldParse(1e20d, -2), (1e20d).Parse(-2), "1e20 -> int (overflow), fallback -2");
        }

        /// <summary>EnumObject lookups as they were before 2.3.10 (the reference).</summary>
        private static T[] OldAll<T>() where T : EnumObject
        {
            var t = typeof(T);
            return t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(x => t.IsAssignableFrom(x.PropertyType)).Select(x => (T)x.GetValue(null, null)).ToArray();
        }

        private static string OldName(EnumObject o) => o.GetType()
            .GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .FirstOrDefault(x => x.GetValue(null) as EnumObject == o)?.Name;

        [TestMethod, Description("EnumObject (2.3.10: reflection once a type): GetAllEnums / GetEnumByName / GetEnumByVal / Name = the reflection of before")]
        public void EnumObject_SameAsBefore()
        {
            Check.Seq(OldAll<TestShapeEnum>(), EnumObject.GetAllEnums<TestShapeEnum>(), "GetAllEnums: the same instances, same order");
            foreach (var e in OldAll<TestShapeEnum>())
            {
                var name = OldName(e);
                Check.Eq(name, e.Name, $"Name of {e.Value}");
                Check.Same(e, EnumObject.GetEnumByName<TestShapeEnum>(name), $"GetEnumByName(\"{name}\")");
                Check.Same(e, EnumObject.GetEnumByVal<TestShapeEnum>(e.Value), $"GetEnumByVal(\"{e.Value}\")");
            }
            Check.Null(EnumObject.GetEnumByName<TestShapeEnum>("Hexagon"), "GetEnumByName of an unknown name");
            Check.Null(EnumObject.GetEnumByName<TestShapeEnum>(null), "GetEnumByName(null)");
            Check.Null(EnumObject.GetEnumByName<TestShapeEnum>("NotAnEnum"), "GetEnumByName of a static property that is not an entry");
        }

        [TestMethod, Description("EnumObject.GetAllEnums returns a copy: a caller changing it changes nothing for the next ones")]
        public void EnumObject_GetAllEnumsIsACopy()
        {
            var a = EnumObject.GetAllEnums<TestShapeEnum>();
            a[0] = null;
            var b = EnumObject.GetAllEnums<TestShapeEnum>();
            Check.Same(TestShapeEnum.Circle, b[0], "first entry after a caller changed its array");
            Check.True(!ReferenceEquals(a, b), "a new array for each call");
        }
    }
}
