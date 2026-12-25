using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

// Runbook B4g: the five static-all-* scenarios together reset every static exactly once, so a new static can't go untested.
namespace GVKDerelicts.Tests
{
    public class StaticScenarioCoverageTests
    {
        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Fact]
        public void Every_static_is_in_one_static_all_scenario()
        {
            string root = FindRoot();
            var statics = Directory.GetFiles(Path.Combine(root, "Content", "Data", "Encounters"), "*.sbc", SearchOption.AllDirectories)
                .SelectMany(file => XDocument.Load(file).Descendants("SpawnGroup"))
                .Where(group => ((string)group.Element("Description") ?? "").Contains("[StaticEncounter:true]"))
                .Select(group => (string)group.Element("Id")?.Element("SubtypeId"))
                .OrderBy(name => name, StringComparer.Ordinal);
            var reset = Directory.GetFiles(Path.Combine(root, "tests", "kharak", "scenarios"), "static-all-*.txt")
                .SelectMany(File.ReadAllLines)
                .Select(line => Regex.Match(line, @"^chat /MES\.Debug\.ResetThisStaticEncounters\.(.+?)\s*$"))
                .Where(match => match.Success)
                .Select(match => match.Groups[1].Value)
                .OrderBy(name => name, StringComparer.Ordinal);
            Assert.Equal(statics, reset);
        }
    }
}
