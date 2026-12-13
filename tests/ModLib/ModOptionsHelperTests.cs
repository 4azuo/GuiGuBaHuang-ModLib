using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModLib.Helper;
using ModLib.Object;
using System.Collections.Generic;

namespace UnitTests.ModLib
{
    /// <summary>ModOptionsHelper: options of a mod (schema, values clamped, applied to the settings object by dotted path).</summary>
    [TestClass]
    public class ModOptionsHelperTests
    {
        public class Inner { public float Rate { get; set; } = 0.5f; public int Count { get; set; } = 3; public bool On { get; set; } }
        public class Settings { public Inner Battle { get; set; } = new Inner(); public int Mode { get; set; } }

        private const string SCHEMA = @"{ ""Title"": ""t"", ""Options"": [
            { ""Key"": ""Battle.Rate"", ""Type"": ""float"", ""Min"": 0.1, ""Max"": 2, ""Step"": 0.05 },
            { ""Key"": ""Battle.Count"", ""Type"": ""int"", ""Min"": 1, ""Max"": 9, ""Step"": 1 },
            { ""Key"": ""Battle.On"", ""Type"": ""bool"" },
            { ""Key"": ""Mode"", ""Type"": ""select"", ""Choices"": [ ""a"", ""b"", ""c"" ] },
            { ""Key"": ""Battle.Missing"", ""Type"": ""int"", ""Min"": 0, ""Max"": 5 } ] }";

        [TestMethod, Description("Clamp: within the bounds, rounded to the step; int / select whole; bool parsed; null: the default")]
        public void Clamp_BoundsStepTypes()
        {
            var s = ModOptionsHelper.ParseSchema(SCHEMA);
            Check.Eq(5, s.Options.Count, "options read");
            Check.Eq(2.0, (double)ModOptionsHelper.Clamp(s.Options[0], 9.0), 1e-9, "above the max: the max");
            Check.Eq(0.75, (double)ModOptionsHelper.Clamp(s.Options[0], 0.76), 1e-9, "rounded to the step 0.05");
            Check.Eq(4, (int)ModOptionsHelper.Clamp(s.Options[1], 3.6), 0, "int rounded");
            Check.Eq(true, (bool)ModOptionsHelper.Clamp(s.Options[2], "true"), "bool from text");
            Check.Eq(2, (int)ModOptionsHelper.Clamp(s.Options[3], 7), 0, "select: the last choice at most");
        }

        [TestMethod, Description("LevelValue: 2 numbers on the line from level 0 to 10, 11 numbers one a level, a bool on from 0.5, within the bounds on the step; no levels: null")]
        public void LevelValue_Levels()
        {
            var s = ModOptionsHelper.ParseSchema(@"{ ""Options"": [
                { ""Key"": ""a"", ""Type"": ""float"", ""Min"": 0, ""Max"": 10, ""Step"": 0.5, ""Levels"": [ 1, 6 ] },
                { ""Key"": ""b"", ""Type"": ""int"", ""Min"": 0, ""Max"": 50, ""Step"": 1, ""Levels"": [ 0, 1, 2, 3, 4, 5, 6, 7, 8, 90, 100 ] },
                { ""Key"": ""c"", ""Type"": ""bool"", ""Levels"": [ 0, 1 ] },
                { ""Key"": ""d"", ""Type"": ""float"", ""Min"": 0, ""Max"": 1 },
                { ""Key"": ""e"", ""Type"": ""float"", ""Min"": 0, ""Max"": 1, ""Levels"": [ 1, 2, 3 ] } ] }");
            Check.Eq(1.0, (double)ModOptionsHelper.LevelValue(s.Options[0], 0), 1e-9, "level 0: the first");
            Check.Eq(6.0, (double)ModOptionsHelper.LevelValue(s.Options[0], 10), 1e-9, "level 10: the last");
            Check.Eq(2.0, (double)ModOptionsHelper.LevelValue(s.Options[0], 2), 1e-9, "level 2 on the line");
            Check.Eq(3.5, (double)ModOptionsHelper.LevelValue(s.Options[0], 5), 1e-9, "level 5: 3.5 on the step");
            Check.Eq(6.0, (double)ModOptionsHelper.LevelValue(s.Options[0], 15), 1e-9, "above 10: level 10");
            Check.Eq(3, (int)ModOptionsHelper.LevelValue(s.Options[1], 3), 0, "one a level");
            Check.Eq(50, (int)ModOptionsHelper.LevelValue(s.Options[1], 9), 0, "within the max");
            Check.Eq(false, (bool)ModOptionsHelper.LevelValue(s.Options[2], 4), "bool off under 0.5");
            Check.Eq(true, (bool)ModOptionsHelper.LevelValue(s.Options[2], 5), "bool on from 0.5");
            Check.True(ModOptionsHelper.LevelValue(s.Options[3], 3) == null, "no levels: null");
            Check.True(ModOptionsHelper.LevelValue(s.Options[4], 3) == null, "a list of another length: null");
            var all = ModOptionsHelper.LevelValues(s, 10);
            Check.Eq(3, all.Count, 0, "the options with levels");
        }

        [TestMethod, Description("Apply: the values set by dotted path within their bounds; unknown keys / missing properties ignored; Current reads them back")]
        public void Apply_And_Current()
        {
            var schema = ModOptionsHelper.ParseSchema(SCHEMA);
            var settings = new Settings();
            var values = ModOptionsHelper.ParseValues(@"{ ""Battle.Rate"": 5, ""Battle.Count"": 2, ""Mode"": 1, ""Unknown"": 3, ""Battle.Missing"": 1 }");
            Check.Eq(3, ModOptionsHelper.Apply(settings, schema, values), 0, "Rate, Count, Mode set (Missing: no such property)");
            Check.Eq(2f, settings.Battle.Rate, 1e-6, "clamped to its max");
            Check.Eq(2, settings.Battle.Count, 0, "count");
            Check.Eq(1, settings.Mode, 0, "select");
            Check.Eq(false, settings.Battle.On, "not in the values: unchanged");
            var current = ModOptionsHelper.Current(settings, schema);
            Check.Eq(2.0, System.Convert.ToDouble(current["Battle.Rate"]), 1e-9, "read back");
            Check.True(!current.ContainsKey("Unknown"), "only the options of the schema");
            Check.Eq(0, ModOptionsHelper.Apply(null, schema, new Dictionary<string, object>()), 0, "no settings: nothing");
        }

        [TestMethod, Description("Values file: only the values that differ from the defaults are written (with the format); a file of the first format loses the values equal to a former default, a newer one keeps them")]
        public void ValuesFile_OnlyChangedValues()
        {
            var schema = ModOptionsHelper.ParseSchema(SCHEMA);
            schema.Options[0].FormerDefaults = new List<object> { 0.8, 1 };
            var defaults = ModOptionsHelper.Current(new Settings(), schema);
            var old = ModOptionsHelper.ParseValues(@"{ ""Battle.Rate"": 0.8, ""Battle.Count"": 3, ""Battle.On"": true, ""Mode"": 0, ""Unknown"": 7 }");
            var chosen = ModOptionsHelper.Changed(ModOptionsHelper.Migrate(schema, old), defaults);
            Check.True(!chosen.ContainsKey("Battle.Rate"), "equal to a former default: never chosen");
            Check.True(!chosen.ContainsKey("Battle.Count") && !chosen.ContainsKey("Mode"), "equal to the default: left out");
            Check.True(chosen.ContainsKey("Battle.On") && chosen.ContainsKey("Unknown"), "changed values and unknown keys kept");
            var text = ModOptionsHelper.FormatValues(chosen, defaults);
            Check.True(text.Contains(ModOptionsHelper.FORMAT_KEY), "the format is written");
            var again = ModOptionsHelper.ParseValues(text);
            Check.Eq(text, ModOptionsHelper.FormatValues(ModOptionsHelper.Migrate(schema, again), defaults), "read and written again: the same");
            var picked = ModOptionsHelper.ParseValues(@"{ ""$format"": 2, ""Battle.Rate"": 0.8 }");
            Check.True(ModOptionsHelper.Migrate(schema, picked).ContainsKey("Battle.Rate"), "format 2: a former default chosen by the player is kept");
            Check.True(!ModOptionsHelper.Migrate(schema, picked).ContainsKey(ModOptionsHelper.FORMAT_KEY), "the format is no value");
        }
    }
}
