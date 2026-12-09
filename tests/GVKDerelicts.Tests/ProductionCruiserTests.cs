using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

// Hub GVK-Settings#671 and #828. These tests read the SBC and prefab files, so they run without the game. What the grids do once
// spawned (hover, hangars, fighter wave, power) is in tests/kharak/scenarios/khaa-production-cruiser.txt and reactor-power.txt.
namespace GVKDerelicts.Tests
{
    public class ProductionCruiserTests
    {
        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "setk.ini")))
                    return dir.FullName;
            throw new InvalidOperationException("setk.ini not found above " + AppContext.BaseDirectory);
        }

        // The grids that ran on batteries alone, and the Small Reactors the owner placed in each (hub #828, 2026-11-27).
        [Theory]
        [InlineData("NUN [GAAL] Production Cruiser", 2)]
        [InlineData("NUN [KHAA] Production Cruiser", 2)]
        [InlineData("NCS [KHAA] Freighter", 4)]
        [InlineData("NUN [GAAL] Heavy Assault Hydra", 1)]
        [InlineData("NUN [GAAL] Heavy Assault Missile", 1)]
        [InlineData("NUN [GAAL] Heavy Assault Platform", 1)]
        [InlineData("NUN [KHAA] Heavy Assault Platform", 1)]
        public void The_battery_only_grid_carries_its_reactors(string prefab, int reactors)
        {
            string file = Path.Combine(Root, "Content", "Data", "Prefabs", prefab + ".sbc");
            Assert.True(File.Exists(file), "no prefab file " + file);
            int found = XDocument.Load(file).Descendants("MyObjectBuilder_CubeBlock")
                .Count(b => (string)b.Element("SubtypeName") == "LargeBlockSmallGenerator");
            Assert.Equal(reactors, found);
        }

        // The group lists the cruiser with the behavior of its group's kind: the Defense group the plain one, the Elite group the
        // Elite one (its entry used to name the Honorguard behavior).
        [Theory]
        [InlineData("Defense", "GVK-Unit-Defense-SpawnGroup-KHAANEPH-LargeHover", "GVK-Unit-All-Behavior-ProductionCruiser-KHAANEPH")]
        [InlineData("Elite", "GVK-Elite-SpawnGroup-KHAANEPH-LargeCruiserSingle", "GVK-Unit-Elite-Behavior-ProductionCruiser-KHAANEPH")]
        public void The_khaaneph_spawn_group_lists_the_production_cruiser_with_its_behavior(string kind, string group, string behavior)
        {
            string dir = Path.Combine(Root, "Content", "Data", "Encounters", "Unit", kind);
            var spawnGroup = Directory.GetFiles(dir, "*.sbc")
                .SelectMany(f => XDocument.Load(f).Descendants("SpawnGroup"))
                .Single(g => (string)g.Element("Id").Element("SubtypeId") == group);
            var cruiser = spawnGroup.Element("Prefabs").Elements("Prefab")
                .Single(p => (string)p.Attribute("SubtypeId") == "NUN [KHAA] Production Cruiser");
            Assert.Equal(behavior, (string)cruiser.Element("Behaviour"));
        }
    }
}
