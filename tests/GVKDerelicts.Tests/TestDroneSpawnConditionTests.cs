using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

// MES master checks a drone spawn's grid distance against the world's MinDistanceFromOtherEntities (MES PR #486), the
// admin's own vehicle included. The admin drone test conditions sit within a few hundred metres of the admin, so they
// must set [SkipGridSpawnChecks:true] or they never spawn (GVK-Settings#867).
namespace GVKDerelicts.Tests
{
    public class TestDroneSpawnConditionTests
    {
        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        [Fact]
        public void Drone_test_conditions_skip_grid_spawn_checks()
        {
            var path = Path.Combine(FindRoot(), "Content", "Data", "Encounters", "Test", "GVK-Test-SpawnGroups.sbc");
            var text = File.ReadAllText(path);
            var blocks = Regex.Matches(text, @"<SubtypeId>(GVK-Test-SpawnCondition-[^<]+)</SubtypeId>\s*</Id>\s*<Description>(.*?)</Description>", RegexOptions.Singleline);
            var drones = blocks.Cast<Match>().Where(m => m.Groups[2].Value.Contains("[DroneEncounter:true]")).ToList();
            Assert.NotEmpty(drones);
            var bad = drones.Where(m => !m.Groups[2].Value.Contains("[SkipGridSpawnChecks:true]"))
                            .Select(m => m.Groups[1].Value).ToList();
            Assert.True(bad.Count == 0, "Drone test conditions without [SkipGridSpawnChecks:true]: " + string.Join(", ", bad));
        }
    }
}
